using System.Data;
using Librory.Application.Families;
using Librory.Application.Intake;
using Librory.Application.Metadata;
using Librory.Application.Scanning;
using Librory.Application.Wishlist;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Librory.Infrastructure.Intake;

public sealed class ScanPurchaseService : IScanPurchaseService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ICurrentFamilyContextAccessor _currentFamilyContextAccessor;

    public ScanPurchaseService(
        IServiceScopeFactory scopeFactory,
        ICurrentFamilyContextAccessor currentFamilyContextAccessor)
    {
        ArgumentNullException.ThrowIfNull(scopeFactory);
        ArgumentNullException.ThrowIfNull(currentFamilyContextAccessor);

        _scopeFactory = scopeFactory;
        _currentFamilyContextAccessor = currentFamilyContextAccessor;
    }

    public async Task<ScanPurchaseResult> PurchaseAsync(
        ScanPurchaseRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);

        var current = _currentFamilyContextAccessor.Current
            ?? throw new UnauthorizedAccessException("Current family context is required.");

        return await PurchaseRetry.RunAsync(
            () => ExecuteAttemptAsync(request, current, cancellationToken),
            IsPurchaseRequestUniqueConstraint);
    }

    private async Task<ScanPurchaseResult> ExecuteAttemptAsync(
        ScanPurchaseRequest request,
        CurrentFamilyContext current,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
        var importer = scope.ServiceProvider.GetRequiredService<IBookMetadataImportService>();
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var (family, purchaser) = await BookPurchaseRecorder.LoadFamilyAndPurchaserAsync(db, current, cancellationToken);

        var session = await db.ScanSessions
            .Include(scan => scan.Candidates)
            .SingleOrDefaultAsync(
                scan => scan.Id == request.ScanSessionId && scan.FamilyId == current.FamilyId,
                cancellationToken);
        if (session is null || session.IsExpired())
        {
            throw new KeyNotFoundException("Scan session not found.");
        }

        var candidate = session.Candidates.SingleOrDefault(item => item.Id == request.CandidateId);
        if (candidate is null)
        {
            throw new KeyNotFoundException("Scan candidate not found.");
        }

        var existingRequest = await db.ScanCandidates
            .SingleOrDefaultAsync(
                item => item.PurchaseRequestId == request.PurchaseRequestId && item.Id != candidate.Id,
                cancellationToken);
        if (existingRequest is not null)
        {
            throw new InvalidOperationException("This purchase request id has already been used for another scan candidate.");
        }

        if (candidate.PurchaseStatus == PurchaseStatus.Purchased)
        {
            if (candidate.PurchaseRequestId != request.PurchaseRequestId || !candidate.PurchasedBookCopyId.HasValue)
            {
                throw new InvalidOperationException("This scan candidate has already been purchased.");
            }

            var previousCopy = family.BookCopies.SingleOrDefault(copy => copy.Id == candidate.PurchasedBookCopyId.Value);
            if (previousCopy is null)
            {
                throw new InvalidOperationException("The purchased book copy could not be restored.");
            }

            await LoadWorkEditionsAsync(db, previousCopy.BookEdition.BookWorkId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new ScanPurchaseResult(
                previousCopy,
                previousCopy.BookEdition.BookWork,
                previousCopy.BookEdition,
                family.DetectPotentialDuplicate(previousCopy.BookEdition),
                true);
        }

        var purchaseMetadata = request.SelectedMetadata
            ?? (string.IsNullOrWhiteSpace(request.ManualTitle) ? null : CreateManualMetadata(request));
        var purchasedAt = request.PurchasedAt ?? DateTimeOffset.UtcNow;
        var intake = await BookPurchaseRecorder.RecordAsync(
            db,
            importer,
            family,
            purchaser,
            new BookPurchaseRequest(
                request.OwnerMemberId,
                candidate.DisplayTitle,
                purchaseMetadata,
                request.DuplicateResolution,
                request.DuplicateStatus,
                request.ExistingBookEditionId,
                request.ExistingBookWorkId,
                request.Isbn,
                request.Format,
                request.PublicationYear,
                request.Condition,
                request.PurchaseStore,
                request.PurchasePrice,
                request.ShelfLocation,
                purchasedAt,
                request.IntakeNotes),
            cancellationToken);
        var edition = intake.Copy.BookEdition;

        if (request.WishlistItemId.HasValue)
        {
            // Compare with the book that was saved. A duplicate choice can replace the scanned title and author, and the
            // scanned author only fills in for a saved book that has none.
            var boughtAuthor = !string.IsNullOrWhiteSpace(edition.BookWork.CanonicalAuthor)
                ? edition.BookWork.CanonicalAuthor
                : purchaseMetadata is null ? candidate.Author : WishlistMetadata.JoinAuthors(purchaseMetadata);
            var wishlistItem = await db.WishlistItems.SingleOrDefaultAsync(
                item => item.Id == request.WishlistItemId.Value && item.FamilyId == current.FamilyId,
                cancellationToken);
            // The purchase is valid without the wish. Someone may have removed it, or the person bought another book.
            if (wishlistItem?.IsSameBook(edition.BookWork.CanonicalTitle, boughtAuthor) == true)
            {
                db.WishlistItems.Remove(wishlistItem);
            }
        }

        if (purchaseMetadata is not null)
        {
            var existingSnapshot = ScanCandidateMetadataSnapshotSerializer.Deserialize(candidate.MetadataMatchesJson);
            IReadOnlyList<BookMetadataCandidate> persistedMatches = request.SelectedMetadata is null
                ? []
                : [purchaseMetadata];
            candidate.ApplyPurchaseMetadata(purchaseMetadata.Title, purchaseMetadata.Authors.FirstOrDefault());
            candidate.ReplaceMetadataMatches(
                ScanCandidateMetadataSnapshotSerializer.Serialize(persistedMatches, existingSnapshot?.EvidenceText),
                resetReviewState: false);
        }

        candidate.MarkPurchased(intake.Copy.Id, request.PurchaseRequestId, purchasedAt);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsPurchaseRequestUniqueConstraint(exception))
        {
            throw new InvalidOperationException(
                "This purchase request id has already been used for another scan candidate.",
                exception);
        }
        await LoadWorkEditionsAsync(db, edition.BookWorkId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ScanPurchaseResult(intake.Copy, edition.BookWork, edition, intake.DuplicateDetection, false);
    }

    private static BookMetadataCandidate CreateManualMetadata(ScanPurchaseRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ManualTitle))
        {
            throw new ArgumentException("Selected metadata or a manual title is required.", nameof(request));
        }

        return new BookMetadataCandidate(
            "Manual",
            $"purchase:{request.PurchaseRequestId:N}",
            request.ManualTitle.Trim(),
            null,
            string.IsNullOrWhiteSpace(request.ManualAuthor) ? [] : [request.ManualAuthor.Trim()],
            null,
            request.PublicationYear?.ToString(),
            null,
            null,
            Isbn10: null,
            Isbn13: request.Isbn,
            ThumbnailUrl: null,
            InfoUrl: null);
    }

    private static Task LoadWorkEditionsAsync(
        LibroryDbContext db,
        Guid bookWorkId,
        CancellationToken cancellationToken)
    {
        return db.BookEditions
            .Where(edition => edition.BookWorkId == bookWorkId)
            .LoadAsync(cancellationToken);
    }

    private static void ValidateRequest(ScanPurchaseRequest request)
    {
        if (request.ScanSessionId == Guid.Empty)
        {
            throw new ArgumentException("Scan session id is required.", nameof(request));
        }

        if (request.CandidateId == Guid.Empty)
        {
            throw new ArgumentException("Scan candidate id is required.", nameof(request));
        }

        if (request.PurchaseRequestId == Guid.Empty)
        {
            throw new ArgumentException("Purchase request id is required.", nameof(request));
        }

        if (request.OwnerMemberId == Guid.Empty)
        {
            throw new ArgumentException("Owner member id is required.", nameof(request));
        }
    }

    private static bool IsPurchaseRequestUniqueConstraint(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: "23505", ConstraintName: "IX_scan_candidates_PurchaseRequestId" })
            {
                return true;
            }
        }

        return false;
    }
}
