using Librory.Application.Intake;
using Librory.Domain.Models;

namespace Librory.Api.Contracts;

public sealed record ConfirmWishlistPurchaseRequest(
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
