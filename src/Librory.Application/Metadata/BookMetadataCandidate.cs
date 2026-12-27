namespace Librory.Application.Metadata;

public sealed record BookMetadataCandidate(
    string Source,
    string SourceId,
    string Title,
    string? Subtitle,
    IReadOnlyList<string> Authors,
    string? Publisher,
    string? PublishedDate,
    string? Language,
    string? Description,
    string? Isbn10,
    string? Isbn13,
    string? ThumbnailUrl,
    string? InfoUrl,
    IReadOnlyList<string>? Categories = null)
{
    public const int MaxCategoryCount = 20;
    public const int MaxCategoryLength = 200;

    /// <summary>The year at the start of the published date, such as "1988-10-01" or "1988".</summary>
    public int? GetPublicationYear()
    {
        var date = PublishedDate?.Trim();
        return date?.Length >= 4 && int.TryParse(date[..4], out var year) && year is >= 1000 and <= 9999
            ? year
            : null;
    }
}
