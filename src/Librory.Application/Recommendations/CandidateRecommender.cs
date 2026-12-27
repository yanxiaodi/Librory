using System.Security.Cryptography;
using System.Text.Json;
using Librory.Domain.Models;

namespace Librory.Application.Recommendations;

/// <summary>Combines a member's preferences, a scanned book, and an optional AI judgment.</summary>
/// <param name="aiVersion">The version of the AI advisor, or null when AI is not configured.</param>
public sealed class CandidateRecommender(RecommendationProfile profile, string? aiVersion)
{
    public bool HasUsablePreferences =>
        profile.HasScorablePreferences || (aiVersion is not null && profile.NotesForRecommendations is not null);

    /// <summary>
    /// Scores a book. Without a judgment, the result is provisional when AI is configured, so that AI can replace it later.
    /// </summary>
    public CandidateRecommendation Recommend(ScanCandidate candidate, BookJudgment? judgment = null)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        return new CandidateRecommendation(
            candidate.Id,
            CreateFingerprint(candidate),
            BookRecommendationRules.Score(profile, BookFacts.From(candidate).Traits, judgment),
            IsProvisional: aiVersion is not null && judgment is null);
    }

    /// <summary>Hashes everything that a result depends on, so that any relevant change makes a saved result outdated.</summary>
    public string CreateFingerprint(ScanCandidate candidate)
    {
        var book = BookFacts.From(candidate);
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
            Book = book.Traits,
            Ai = aiVersion is null ? null : new { aiVersion, profile.NotesForRecommendations, Book = book },
        });

        return Convert.ToHexString(SHA256.HashData(input));
    }
}
