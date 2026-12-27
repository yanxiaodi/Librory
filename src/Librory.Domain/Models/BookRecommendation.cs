namespace Librory.Domain.Models;

/// <summary>
/// How well one book suits a member. Score and strength are null when nothing about the book relates to the preferences.
/// </summary>
public sealed record BookRecommendation(
    decimal? Score,
    RecommendationStrength? Strength,
    AgeFit AgeFit,
    IReadOnlyList<RecommendationReason> Reasons,
    RecommendationExplanation? Explanation = null)
{
    /// <summary>Removes the text that AI wrote, which can reveal private notes.</summary>
    public BookRecommendation WithoutExplanation() => this with
    {
        Explanation = null,
        Reasons = Score is not null && Reasons.Count == 0
            ? [new RecommendationReason(RecommendationReasonCode.OverallPreferences)]
            : Reasons,
    };
}

/// <summary>A reason as a code, so that the client can show it in the reader's language.</summary>
public sealed record RecommendationReason(RecommendationReasonCode Code, string? Value = null);

public enum RecommendationStrength
{
    Weak = 0,
    Possible = 1,
    Strong = 2,
}

public enum AgeFit
{
    Unknown = 0,
    Fits = 1,
    TooYoung = 2,
    TooOld = 3,
}

public enum RecommendationReasonCode
{
    ExcludedAuthor = 0,
    ExcludedGenre = 1,
    ExcludedStyle = 2,
    ForYoungerReaders = 3,
    ForOlderReaders = 4,
    FavoriteGenre = 5,
    FavoriteStyle = 6,
    FavoriteAuthor = 7,
    PreferredLanguage = 8,
    AgeFits = 9,

    /// <summary>AI compared the book with all preferences, and there is no more specific reason to show.</summary>
    OverallPreferences = 10,
}
