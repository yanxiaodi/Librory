using Librory.Application.Metadata;
using Librory.Domain.Models;

namespace Librory.Application.Intake;

/// <summary>
/// A bought book, whichever screen it was bought from. <paramref name="Metadata"/> can be missing only when an existing
/// or linked edition is used.
/// </summary>
public sealed record BookPurchaseRequest(
    Guid OwnerMemberId,
    string Title,
    BookMetadataCandidate? Metadata,
    DuplicateResolution DuplicateResolution = DuplicateResolution.NotSpecified,
    BookCopyDuplicateStatus DuplicateStatus = BookCopyDuplicateStatus.Unchecked,
    Guid? ExistingBookEditionId = null,
    Guid? ExistingBookWorkId = null,
    string? Isbn = null,
    string? Format = null,
    int? PublicationYear = null,
    string? Condition = null,
    string? PurchaseStore = null,
    decimal? PurchasePrice = null,
    string? ShelfLocation = null,
    DateTimeOffset? PurchasedAt = null,
    string? IntakeNotes = null,
    BookEdition? LinkedEdition = null,
    BookWork? LinkedWork = null);
