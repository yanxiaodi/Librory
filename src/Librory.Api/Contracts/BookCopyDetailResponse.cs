using Librory.Domain.Models;

namespace Librory.Api.Contracts;

public sealed record BookCopyDetailResponse(
    Guid BookCopyId,
    Guid FamilyId,
    Guid MemberId,
    Guid BookEditionId,
    BookCopyDuplicateStatus DuplicateStatus,
    string? Condition,
    string? PurchaseStore,
    decimal? PurchasePrice,
    string? ShelfLocation,
    DateTimeOffset? PurchasedAt,
    string? IntakeNotes,
    Guid? PurchasedByMemberId,
    string MemberDisplayName,
    string? PurchasedByMemberDisplayName,
    string Title,
    string? Subtitle,
    string? Author,
    string? Summary,
    string? CoverImageUrl,
    string? Isbn,
    string? Format,
    int? PublicationYear,
    bool IsProvisional);
