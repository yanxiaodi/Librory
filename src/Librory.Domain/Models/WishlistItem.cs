namespace Librory.Domain.Models;

public sealed class WishlistItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FamilyId { get; private set; }
    public Guid? BookWorkId { get; private set; }
    public Guid? BookEditionId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Author { get; private set; }
    public string? MetadataJson { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public Family Family { get; private set; } = null!;
    public BookWork? BookWork { get; private set; }
    public BookEdition? BookEdition { get; private set; }

    public static WishlistItem Create(
        Family family,
        string title,
        string? author = null,
        BookWork? bookWork = null,
        BookEdition? bookEdition = null)
    {
        ArgumentNullException.ThrowIfNull(family);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var resolvedBookWork = bookWork ?? bookEdition?.BookWork;

        if (bookEdition is not null && !bookEdition.IsAttachedToWork)
        {
            throw new InvalidOperationException("Edition must belong to a work before it can be added to the wishlist.");
        }

        if (bookEdition is not null && resolvedBookWork is not null && bookEdition.BookWorkId != resolvedBookWork.Id)
        {
            throw new InvalidOperationException("Edition must belong to the same work as the wishlist item.");
        }

        var item = new WishlistItem
        {
            Title = title.Trim(),
            Author = Normalize(author),
            BookWork = resolvedBookWork,
            BookWorkId = resolvedBookWork?.Id,
            BookEdition = bookEdition,
            BookEditionId = bookEdition?.Id,
            Family = family,
            FamilyId = family.Id,
        };

        return item;
    }

    /// <summary>
    /// Whether the title and author describe this book. Spelling differences in case, spaces and punctuation are ignored,
    /// and a missing author matches any author.
    /// </summary>
    public bool IsSameBook(string title, string? author)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        if (ToComparisonKey(Title) != ToComparisonKey(title))
        {
            return false;
        }

        if (Author is null || string.IsNullOrWhiteSpace(author))
        {
            return true;
        }

        var ownAuthor = ToComparisonKey(Author);
        var otherAuthor = ToComparisonKey(author);
        return ownAuthor.Contains(otherAuthor, StringComparison.Ordinal)
            || otherAuthor.Contains(ownAuthor, StringComparison.Ordinal);
    }

    /// <summary>Saves the book details that a person chose from a metadata search.</summary>
    public void SaveMetadata(string title, string? author, string metadataJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(metadataJson);

        Title = title.Trim();
        Author = Normalize(author) ?? Author;
        MetadataJson = metadataJson;
    }

    private static string ToComparisonKey(string value)
    {
        // A title such as "?!" has no letters or digits, so compare it as written.
        var key = DuplicateDetectionResult.NormalizeTitle(value);
        return key.Length > 0 ? key : value.Trim();
    }

    private static string? Normalize(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
