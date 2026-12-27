using Librory.Domain.Models;

namespace Librory.Application.Wishlist;

public static class WishlistItemDtoFactory
{
    public static WishlistItemDto Create(WishlistItem wishlistItem)
    {
        ArgumentNullException.ThrowIfNull(wishlistItem);

        var metadata = WishlistMetadata.Read(wishlistItem);

        return new WishlistItemDto(
            wishlistItem.Id,
            wishlistItem.BookWorkId,
            wishlistItem.BookEditionId,
            wishlistItem.Title,
            wishlistItem.Author,
            BookEdition.NormalizeCoverImageUrl(metadata?.ThumbnailUrl),
            metadata?.Isbn13 ?? metadata?.Isbn10,
            metadata?.GetPublicationYear(),
            wishlistItem.CreatedAt);
    }
}
