namespace Librory.Domain.Models;

public sealed class BookEdition
{
    public Guid Id { get; private set; }
    public Guid BookWorkId { get; private set; }
    public const int MaxCoverImageUrlLength = 2000;

    public string? Isbn { get; set; }
    public string? Format { get; set; }
    public LocalizedText? Subtitle { get; set; }
    public int? PublicationYear { get; set; }
    public string? CoverImageUrl { get; private set; }
    public bool IsProvisional { get; set; }
    public MetadataProvenance? SubtitleProvenance { get; set; }
    public MetadataProvenance? PublicationYearProvenance { get; set; }
    public BookWork BookWork { get; private set; } = null!;
    public bool IsAttachedToWork => BookWorkId != Guid.Empty;

    public void ConfirmVersion()
    {
        if (string.IsNullOrWhiteSpace(Isbn) && string.IsNullOrWhiteSpace(Format) && !PublicationYear.HasValue)
        {
            throw new InvalidOperationException("At least one version field is required to confirm an edition.");
        }

        IsProvisional = false;
    }

    public void UpdateVersion(string? isbn, string? format, int? publicationYear)
    {
        Isbn = Normalize(isbn) ?? Isbn;
        Format = Normalize(format) ?? Format;
        if (publicationYear.HasValue)
        {
            PublicationYear = publicationYear;
            PublicationYearProvenance = new MetadataProvenance(
                "Manual",
                "publication-year",
                1m,
                DateTimeOffset.UtcNow);
        }

        ConfirmVersion();
    }

    public BookEdition()
    {
        Id = Guid.NewGuid();
    }

    public void AssignToWork(BookWork work)
    {
        ArgumentNullException.ThrowIfNull(work);

        if (IsAttachedToWork && BookWorkId != work.Id)
        {
            throw new InvalidOperationException("Edition already belongs to a different work.");
        }

        BookWorkId = work.Id;
        BookWork = work;
        work.RegisterEdition(this);
    }

    /// <summary>
    /// Saves the cover address, or clears it when it is not a Google Books image. Editions are shared between
    /// families and the address comes from the client, so other hosts are not accepted.
    /// </summary>
    public void SetCoverImageUrl(string? url)
    {
        CoverImageUrl = NormalizeCoverImageUrl(url);
    }

    /// <summary>Returns the https address of a Google Books cover, or null for any other address.</summary>
    public static string? NormalizeCoverImageUrl(string? url)
    {
        if (!Uri.TryCreate(Normalize(url), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !uri.IsDefaultPort
            || uri.UserInfo.Length > 0
            || uri.Host is not ("books.google.com" or "books.googleusercontent.com"))
        {
            return null;
        }

        // Google Books returns http thumbnail links, which browsers block on an https page.
        if (uri.Scheme == Uri.UriSchemeHttp)
        {
            uri = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
        }

        return uri.AbsoluteUri.Length <= MaxCoverImageUrlLength ? uri.AbsoluteUri : null;
    }

    private static string? Normalize(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
