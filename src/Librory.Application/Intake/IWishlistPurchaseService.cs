using Librory.Domain.Models;

namespace Librory.Application.Intake;

public interface IWishlistPurchaseService
{
    /// <summary>Creates a copy of the wished book and removes the wishlist item in one transaction.</summary>
    Task<BookCopy> PurchaseAsync(WishlistPurchaseRequest request, CancellationToken cancellationToken);
}

public sealed record WishlistPurchaseRequest(
    Guid WishlistItemId,
    Guid OwnerMemberId,
    DuplicateResolution DuplicateResolution = DuplicateResolution.NotSpecified,
    BookCopyDuplicateStatus DuplicateStatus = BookCopyDuplicateStatus.Unchecked,
    Guid? ExistingBookEditionId = null,
    Guid? ExistingBookWorkId = null,
    string? Condition = null,
    string? PurchaseStore = null,
    decimal? PurchasePrice = null,
    string? ShelfLocation = null,
    DateTimeOffset? PurchasedAt = null,
    string? IntakeNotes = null);
