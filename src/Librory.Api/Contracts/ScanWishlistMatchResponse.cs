namespace Librory.Api.Contracts;

public sealed record ScanWishlistMatchResponse(Guid CandidateId, Guid WishlistItemId, string Title);
