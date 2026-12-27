using Librory.Application.Scanning;
using Librory.Domain.Models;

namespace Librory.Application.Recommendations;

/// <summary>The book data that recommendations use. AI receives exactly these values.</summary>
public sealed record BookFacts(
    string Title,
    string? Subtitle,
    IReadOnlyList<string> Authors,
    string? PublishedDate,
    PreferredLanguage? Language,
    IReadOnlyList<string> Categories,
    string? Description)
{
    private const int MaxDescriptionLength = 800;

    public BookTraits Traits => new(Authors, Categories, Language);

    public static BookFacts From(ScanCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        // The first match is the best one, and the scan page selects it by default.
        var match = ScanCandidateMetadataSnapshotSerializer.Deserialize(candidate.MetadataMatchesJson)?.Matches.FirstOrDefault();
        IReadOnlyList<string> authors = match?.Authors is { Count: > 0 } matchAuthors
            ? matchAuthors
            : candidate.Author is null ? [] : [candidate.Author];

        return new BookFacts(
            match?.Title ?? candidate.DisplayTitle,
            match?.Subtitle,
            authors,
            match?.PublishedDate,
            ParseLanguage(match?.Language) ?? candidate.DetectedLanguage,
            match?.Categories ?? [],
            Shorten(match?.Description));
    }

    private static string? Shorten(string? description)
    {
        if (description is not { Length: > MaxDescriptionLength })
        {
            return description;
        }

        // Half of a character such as an emoji cannot be written as JSON.
        var length = char.IsHighSurrogate(description[MaxDescriptionLength - 1]) ? MaxDescriptionLength - 1 : MaxDescriptionLength;
        return description[..length];
    }

    /// <summary>Reads codes such as "en" and "zh-CN".</summary>
    private static PreferredLanguage? ParseLanguage(string? code) =>
        code?.Split('-', '_')[0].Trim().ToLowerInvariant() switch
        {
            "en" => PreferredLanguage.English,
            "zh" => PreferredLanguage.Chinese,
            _ => null,
        };
}
