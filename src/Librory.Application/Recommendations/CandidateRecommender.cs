using System.Security.Cryptography;
using System.Text.Json;
using Librory.Application.Scanning;
using Librory.Domain.Models;

namespace Librory.Application.Recommendations;

public static class CandidateRecommender
{
    public static CandidateRecommendation Recommend(RecommendationProfile profile, ScanCandidate candidate) =>
        new(candidate.Id, CreateFingerprint(profile, candidate), BookRecommendationRules.Score(profile, GetTraits(candidate)));

    /// <summary>Hashes everything that the rules read, so that any relevant change makes a saved result outdated.</summary>
    public static string CreateFingerprint(RecommendationProfile profile, ScanCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var input = JsonSerializer.SerializeToUtf8Bytes(new
        {
            BookRecommendationRules.Version,
            profile.MemberId,
            profile.MinimumAge,
            profile.MaximumAge,
            profile.FavoriteAuthors,
            profile.ExcludedAuthors,
            profile.FavoriteGenres,
            profile.ExcludedGenres,
            profile.FavoriteStyles,
            profile.ExcludedStyles,
            profile.PreferredBookLanguages,
            Book = GetTraits(candidate),
        });

        return Convert.ToHexString(SHA256.HashData(input));
    }

    private static BookTraits GetTraits(ScanCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        // The first match is the best one, and the scan page selects it by default.
        var match = ScanCandidateMetadataSnapshotSerializer.Deserialize(candidate.MetadataMatchesJson)?.Matches.FirstOrDefault();
        IReadOnlyList<string> authors = match?.Authors is { Count: > 0 } matchAuthors
            ? matchAuthors
            : candidate.Author is null ? [] : [candidate.Author];

        return new BookTraits(authors, match?.Categories ?? [], ParseLanguage(match?.Language) ?? candidate.DetectedLanguage);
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
