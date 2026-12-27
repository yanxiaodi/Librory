namespace Librory.Application.Wishlist;

public sealed record WishlistItemDto(
    Guid WishlistItemId,
    Guid? BookWorkId,
    Guid? BookEditionId,
    string Title,
    string? Author,
    string? CoverImageUrl,
    string? Isbn,
    int? PublicationYear,
    DateTimeOffset CreatedAt);
