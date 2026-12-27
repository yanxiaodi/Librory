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

        var resolvedBookWork = ResolveBookWork(bookWork, bookEdition);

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

        if (ToKey(Title) != ToKey(title))
        {
            return false;
        }

        return Author is null || string.IsNullOrWhiteSpace(author) || IsSameAuthor(Author, author);
    }

    /// <summary>
    /// Finds the item for a book. Returns null when no item fits, or when several fit and the author does not single one out.
    /// </summary>
    public static WishlistItem? FindSameBook(IEnumerable<WishlistItem> items, string title, string? author)
    {
        ArgumentNullException.ThrowIfNull(items);

        var matches = items.Where(item => item.IsSameBook(title, author)).ToList();
        if (matches.Count > 1 && !string.IsNullOrWhiteSpace(author))
        {
            // An item that names the author fits better than one without an author.
            var byAuthor = matches.Where(item => item.Author is not null).ToList();
            var exact = byAuthor.Where(item => ToKey(item.Author!) == ToKey(author)).ToList();
            matches = exact.Count > 0 ? exact : byAuthor;
        }

        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>Adds an author and catalog links that the item does not have yet.</summary>
    public void FillMissingDetails(string? author, BookWork? bookWork, BookEdition? bookEdition)
    {
        var resolvedBookWork = ResolveBookWork(bookWork, bookEdition);

        Author ??= Normalize(author);
        if (BookWorkId is null && BookEditionId is null)
        {
            BookWork = resolvedBookWork;
            BookWorkId = resolvedBookWork?.Id;
            BookEdition = bookEdition;
            BookEditionId = bookEdition?.Id;
        }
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

    private static BookWork? ResolveBookWork(BookWork? bookWork, BookEdition? bookEdition)
    {
        var resolvedBookWork = bookWork ?? bookEdition?.BookWork;

        if (bookEdition is not null && !bookEdition.IsAttachedToWork)
        {
            throw new InvalidOperationException("Edition must belong to a work before it can be added to the wishlist.");
        }

        if (bookEdition is not null && resolvedBookWork is not null && bookEdition.BookWorkId != resolvedBookWork.Id)
        {
            throw new InvalidOperationException("Edition must belong to the same work as the wishlist item.");
        }

        return resolvedBookWork;
    }

    /// <summary>
    /// Whether two author texts agree: "J.K. Rowling" and "JK Rowling", "Dahl" and "Roald Dahl", or one author of several.
    /// Whole words are compared, so "Ann Lee" is not "Joann Lee".
    /// </summary>
    private static bool IsSameAuthor(string first, string second)
    {
        if (ToKey(first) == ToKey(second))
        {
            return true;
        }

        var firstWords = GetAuthorWords(first);
        var secondWords = GetAuthorWords(second);
        return firstWords.Count > 0
            && secondWords.Count > 0
            && (firstWords.IsSubsetOf(secondWords) || secondWords.IsSubsetOf(firstWords));
    }

    private static HashSet<string> GetAuthorWords(string author)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        var initials = string.Empty;
        var separated = string.Concat(author.Select(character => char.IsLetterOrDigit(character) ? character : ' '));
        foreach (var word in separated.ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Length == 1)
            {
                initials += word;
                continue;
            }

            AddInitials();
            words.Add(word);
        }

        AddInitials();
        return words;

        void AddInitials()
        {
            if (initials.Length > 0)
            {
                words.Add(initials);
                initials = string.Empty;
            }
        }
    }

    private static string ToKey(string value) => DuplicateDetectionResult.NormalizeTitle(value);

    private static string? Normalize(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
