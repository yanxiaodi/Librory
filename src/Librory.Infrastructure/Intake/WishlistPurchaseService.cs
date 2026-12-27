using System.Data;
using Librory.Application.Families;
using Librory.Application.Intake;
using Librory.Application.Metadata;
using Librory.Application.Wishlist;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Librory.Infrastructure.Intake;

public sealed class WishlistPurchaseService(
    IServiceScopeFactory scopeFactory,
    ICurrentFamilyContextAccessor currentFamilyContextAccessor) : IWishlistPurchaseService
{
    public Task<BookCopy> PurchaseAsync(WishlistPurchaseRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var current = currentFamilyContextAccessor.Current
            ?? throw new UnauthorizedAccessException("Current family context is required.");

        return PurchaseRetry.RunAsync(() => ExecuteAttemptAsync(request, current, cancellationToken));
    }

    private async Task<BookCopy> ExecuteAttemptAsync(
        WishlistPurchaseRequest request,
        CurrentFamilyContext current,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
        var importer = scope.ServiceProvider.GetRequiredService<IBookMetadataImportService>();
        // Serializable, so that two people who buy the same item at the same time create only one copy.
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var (family, purchaser) = await BookPurchaseRecorder.LoadFamilyAndPurchaserAsync(db, current, cancellationToken);
        var item = await db.WishlistItems
            .Include(x => x.BookWork)
            .Include(x => x.BookEdition)
            .SingleOrDefaultAsync(
                x => x.Id == request.WishlistItemId && x.FamilyId == current.FamilyId,
                cancellationToken)
            ?? throw new KeyNotFoundException("Wishlist item not found.");

        var intake = await BookPurchaseRecorder.RecordAsync(
            db,
            importer,
            family,
            purchaser,
            new BookPurchaseRequest(
                request.OwnerMemberId,
                item.Title,
                WishlistMetadata.Read(item) ?? CreateManualMetadata(item),
                request.DuplicateResolution,
                request.DuplicateStatus,
                request.ExistingBookEditionId,
                request.ExistingBookWorkId,
                Condition: request.Condition,
                PurchaseStore: request.PurchaseStore,
                PurchasePrice: request.PurchasePrice,
                ShelfLocation: request.ShelfLocation,
                PurchasedAt: request.PurchasedAt ?? DateTimeOffset.UtcNow,
                IntakeNotes: request.IntakeNotes,
                LinkedEdition: item.BookEdition,
                LinkedWork: item.BookWork),
            cancellationToken);

        db.WishlistItems.Remove(item);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return intake.Copy;
    }

    private static BookMetadataCandidate CreateManualMetadata(WishlistItem item)
    {
        return new BookMetadataCandidate(
            "Manual",
            $"wishlist:{item.Id:N}",
            item.Title,
            Subtitle: null,
            item.Author is null ? [] : [item.Author],
            Publisher: null,
            PublishedDate: null,
            Language: null,
            Description: null,
            Isbn10: null,
            Isbn13: null,
            ThumbnailUrl: null,
            InfoUrl: null);
    }
}
