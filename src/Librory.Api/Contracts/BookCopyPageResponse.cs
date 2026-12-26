namespace Librory.Api.Contracts;

public sealed record BookCopyPageResponse(
    IReadOnlyList<BookCopySummaryResponse> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record BookCopySummaryResponse(
    Guid BookCopyId,
    string Title,
    string? Author,
    string? CoverImageUrl,
    string? Format,
    int? PublicationYear,
    Guid MemberId,
    string MemberDisplayName,
    string? PurchaseStore,
    string? ShelfLocation,
    DateTimeOffset? PurchasedAt);
