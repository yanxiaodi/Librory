using Librory.Application.Families;
using Librory.Application.Intake;
using Librory.Application.Metadata;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Librory.Infrastructure.Intake;

/// <summary>
/// The purchase rules that scan and wishlist purchases share. The caller owns the transaction and saves the changes.
/// </summary>
internal static class BookPurchaseRecorder
{
    public static async Task<(Family Family, Member Purchaser)> LoadFamilyAndPurchaserAsync(
        LibroryDbContext db,
        CurrentFamilyContext current,
        CancellationToken cancellationToken)
    {
        var family = await db.Families
            .AsSplitQuery()
            .Include(family => family.Members)
            .Include(family => family.BookCopies)
                .ThenInclude(copy => copy.BookEdition)
                    .ThenInclude(edition => edition.BookWork)
            .SingleOrDefaultAsync(family => family.Id == current.FamilyId, cancellationToken)
            ?? throw new KeyNotFoundException("Family not found.");
        var purchaser = family.Members.SingleOrDefault(member => member.Id == current.MemberId);
        if (purchaser is null || !purchaser.IsActive)
        {
            throw new UnauthorizedAccessException("The current family member is not active.");
        }

        return (family, purchaser);
    }

    public static async Task<ManualBookIntakeResult> RecordAsync(
        LibroryDbContext db,
        IBookMetadataImportService importer,
        Family family,
        Member purchaser,
        BookPurchaseRequest request,
        CancellationToken cancellationToken)
    {
        var owner = family.Members.SingleOrDefault(member => member.Id == request.OwnerMemberId)
            ?? throw new KeyNotFoundException("Owner member not found in the current family.");

        var edition = await ResolveEditionAsync(db, importer, request, cancellationToken);
        var duplicateDetection = family.DetectPotentialDuplicate(edition);
        if (request.DuplicateResolution == DuplicateResolution.ExistingEdition
            && !MatchesExistingEditionTitle(family, request, edition.Id))
        {
            throw new ArgumentException(
                "The selected edition does not match the title of the purchased book.",
                nameof(request.ExistingBookEditionId));
        }

        ValidateSelectedResolution(request, duplicateDetection);

        return ManualBookIntakeRecorder.RecordWithDuplicateDetection(
            family,
            new ManualBookIntakeRequest(
                edition,
                owner,
                ResolveDuplicateStatus(request, duplicateDetection),
                request.Condition,
                request.PurchaseStore,
                request.PurchasePrice,
                request.ShelfLocation,
                request.PurchasedAt,
                request.IntakeNotes,
                purchaser));
    }

    private static async Task<BookEdition> ResolveEditionAsync(
        LibroryDbContext db,
        IBookMetadataImportService importer,
        BookPurchaseRequest request,
        CancellationToken cancellationToken)
    {
        ValidateResolutionShape(request);

        if (request.DuplicateResolution == DuplicateResolution.ExistingEdition)
        {
            var existingEdition = await db.BookEditions
                .Include(edition => edition.BookWork)
                    .ThenInclude(work => work.Editions)
                .SingleOrDefaultAsync(edition => edition.Id == request.ExistingBookEditionId!.Value, cancellationToken);
            return existingEdition
                ?? throw new KeyNotFoundException("Selected book edition not found.");
        }

        if (request.DuplicateResolution == DuplicateResolution.SameWorkNewEdition)
        {
            var existingWork = await db.BookWorks
                .Include(work => work.Editions)
                .SingleOrDefaultAsync(work => work.Id == request.ExistingBookWorkId!.Value, cancellationToken);
            if (existingWork is null)
            {
                throw new KeyNotFoundException("Selected book work not found.");
            }

            var targetMetadata = RequireMetadata(request);
            var targetImportResult = await importer.ImportAsync(
                targetMetadata,
                cancellationToken,
                new BookMetadataImportOptions(
                    AllowProvisionalEdition: true,
                    Isbn: SelectIsbn(request),
                    Format: request.Format,
                    PublicationYear: request.PublicationYear,
                    ReuseExistingEditionByIsbn: false,
                    TargetWork: existingWork));
            return targetImportResult.Edition
                ?? throw new InvalidOperationException("Metadata import did not create a book edition.");
        }

        // The links are only a default. "New work" says that the bought book is a different one.
        var useLinks = request.DuplicateResolution == DuplicateResolution.NotSpecified;
        if (useLinks && request.LinkedEdition is not null)
        {
            return request.LinkedEdition;
        }

        var metadata = RequireMetadata(request);
        var importResult = await importer.ImportAsync(
            metadata,
            cancellationToken,
            new BookMetadataImportOptions(
                AllowProvisionalEdition: true,
                Isbn: SelectIsbn(request),
                Format: request.Format,
                PublicationYear: request.PublicationYear,
                ReuseExistingEditionByIsbn: false,
                TargetWork: useLinks ? request.LinkedWork : null));

        return importResult.Edition
            ?? throw new InvalidOperationException("Metadata import did not create a book edition.");
    }

    private static BookMetadataCandidate RequireMetadata(BookPurchaseRequest request)
    {
        return request.Metadata
            ?? throw new ArgumentException("Selected metadata or a manual title is required.", nameof(request));
    }

    private static BookCopyDuplicateStatus ResolveDuplicateStatus(
        BookPurchaseRequest request,
        DuplicateDetectionResult duplicateDetection)
    {
        if (!duplicateDetection.HasPotentialDuplicate)
        {
            return BookCopyDuplicateStatus.ConfirmedUnique;
        }

        if (request.DuplicateStatus != BookCopyDuplicateStatus.ConfirmedDuplicate
            || request.DuplicateResolution == DuplicateResolution.NotSpecified)
        {
            throw new DuplicateConfirmationRequiredException(duplicateDetection);
        }

        return BookCopyDuplicateStatus.ConfirmedDuplicate;
    }

    private static void ValidateResolutionShape(BookPurchaseRequest request)
    {
        if (!Enum.IsDefined(request.DuplicateResolution))
        {
            throw new ArgumentException("Duplicate resolution is invalid.", nameof(request));
        }

        if (!Enum.IsDefined(request.DuplicateStatus))
        {
            throw new ArgumentException("Duplicate status is invalid.", nameof(request));
        }

        switch (request.DuplicateResolution)
        {
            case DuplicateResolution.NotSpecified when request.ExistingBookEditionId.HasValue || request.ExistingBookWorkId.HasValue:
                throw new ArgumentException("Canonical ids require an explicit duplicate resolution.", nameof(request));
            case DuplicateResolution.ExistingEdition when !request.ExistingBookEditionId.HasValue:
                throw new ArgumentException("An existing book edition id is required for this resolution.", nameof(request));
            case DuplicateResolution.ExistingEdition when request.ExistingBookWorkId.HasValue:
                throw new ArgumentException("A book work id is not valid for an existing edition resolution.", nameof(request));
            case DuplicateResolution.SameWorkNewEdition when !request.ExistingBookWorkId.HasValue:
                throw new ArgumentException("An existing book work id is required for this resolution.", nameof(request));
            case DuplicateResolution.SameWorkNewEdition when request.ExistingBookEditionId.HasValue:
                throw new ArgumentException("An edition id is not valid for a same-work resolution.", nameof(request));
            case DuplicateResolution.NewWork when request.ExistingBookEditionId.HasValue || request.ExistingBookWorkId.HasValue:
                throw new ArgumentException("Existing canonical ids are not valid for a new-work resolution.", nameof(request));
        }
    }

    private static void ValidateSelectedResolution(
        BookPurchaseRequest request,
        DuplicateDetectionResult duplicateDetection)
    {
        if (request.DuplicateResolution == DuplicateResolution.ExistingEdition
            && !duplicateDetection.Matches.Any(match => match.BookEditionId == request.ExistingBookEditionId))
        {
            throw new ArgumentException("The selected edition is not one of the detected duplicate matches.", nameof(request));
        }

        if (request.DuplicateResolution == DuplicateResolution.SameWorkNewEdition
            && !duplicateDetection.Matches.Any(match => match.BookWorkId == request.ExistingBookWorkId))
        {
            throw new ArgumentException("The selected work is not one of the detected duplicate matches.", nameof(request));
        }
    }

    private static bool MatchesExistingEditionTitle(Family family, BookPurchaseRequest request, Guid bookEditionId)
    {
        return HasMatch(request.Title) || (request.Metadata is not null && HasMatch(request.Metadata.Title));

        bool HasMatch(string title) =>
            family.DetectPotentialDuplicate(title).Matches.Any(match => match.BookEditionId == bookEditionId);
    }

    private static string? SelectIsbn(BookPurchaseRequest request)
    {
        return Normalize(request.Isbn)
            ?? Normalize(request.Metadata?.Isbn13)
            ?? Normalize(request.Metadata?.Isbn10);
    }

    private static string? Normalize(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
