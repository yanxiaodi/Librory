using Librory.Application.Metadata;

namespace Librory.Api.Contracts;

public sealed record BookMetadataImportCandidateRequest(
    string Source,
    string SourceId,
    string Title,
    string? Subtitle,
    IReadOnlyList<string>? Authors,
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
    /// <summary>Trims a request that MetadataCandidateValidation has accepted.</summary>
    internal BookMetadataCandidate ToCandidate()
    {
        return new BookMetadataCandidate(
            Source.Trim(),
            SourceId.Trim(),
            Title.Trim(),
            TrimToNull(Subtitle),
            (Authors ?? []).Select(author => author.Trim()).ToArray(),
            TrimToNull(Publisher),
            TrimToNull(PublishedDate),
            TrimToNull(Language),
            TrimToNull(Description),
            TrimToNull(Isbn10),
            TrimToNull(Isbn13),
            TrimToNull(ThumbnailUrl),
            TrimToNull(InfoUrl),
            Categories?.Select(category => category.Trim()).ToArray());
    }

    private static string? TrimToNull(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
