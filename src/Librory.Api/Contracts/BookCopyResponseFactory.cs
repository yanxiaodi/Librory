using Librory.Domain.Models;

namespace Librory.Api.Contracts;

public static class BookCopyResponseFactory
{
    public static BookCopyResponse Create(BookCopy copy)
    {
        ArgumentNullException.ThrowIfNull(copy);

        return new BookCopyResponse(
            copy.Id,
            copy.FamilyId,
            copy.MemberId,
            copy.BookEditionId,
            copy.DuplicateStatus,
            copy.Condition,
            copy.PurchaseStore,
            copy.PurchasePrice,
            copy.ShelfLocation,
            copy.PurchasedAt,
            copy.IntakeNotes,
            copy.PurchasedByMemberId);
    }

    public static BookCopyDetailResponse CreateDetail(BookCopy copy, PreferredLanguage preferredLanguage)
    {
        ArgumentNullException.ThrowIfNull(copy);

        var edition = copy.BookEdition;
        var work = edition.BookWork;

        return new BookCopyDetailResponse(
            copy.Id,
            copy.FamilyId,
            copy.MemberId,
            copy.BookEditionId,
            copy.DuplicateStatus,
            copy.Condition,
            copy.PurchaseStore,
            copy.PurchasePrice,
            copy.ShelfLocation,
            copy.PurchasedAt,
            copy.IntakeNotes,
            copy.PurchasedByMemberId,
            copy.Member.DisplayName,
            copy.PurchasedByMember?.DisplayName,
            work.CanonicalTitle,
            edition.Subtitle?.GetValue(preferredLanguage),
            work.CanonicalAuthor,
            work.Summary?.GetValue(preferredLanguage),
            edition.CoverImageUrl,
            edition.Isbn,
            edition.Format,
            edition.PublicationYear,
            edition.IsProvisional);
    }
}
