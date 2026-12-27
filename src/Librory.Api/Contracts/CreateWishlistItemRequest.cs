namespace Librory.Api.Contracts;

/// <summary>When <paramref name="Metadata"/> is set, its title and authors replace the ones in the request.</summary>
public sealed record CreateWishlistItemRequest(
    string? Title = null,
    string? Author = null,
    Guid? BookWorkId = null,
    Guid? BookEditionId = null,
    BookMetadataImportCandidateRequest? Metadata = null);
