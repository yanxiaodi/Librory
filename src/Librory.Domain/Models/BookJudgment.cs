namespace Librory.Domain.Models;

/// <summary>What AI says about one book for one member. Every part is optional.</summary>
/// <param name="Genres">The member's genre preferences, in the member's words, that describe the book.</param>
/// <param name="Styles">The member's style preferences, in the member's words, that describe the book.</param>
/// <param name="OldestReader">Null when there is no upper limit.</param>
/// <param name="Fit">From 0 to 1, or null when AI does not know the book well enough.</param>
public sealed record BookJudgment(
    IReadOnlyList<string> Genres,
    IReadOnlyList<string> Styles,
    int? YoungestReader,
    int? OldestReader,
    decimal? Fit,
    RecommendationExplanation? Explanation);

/// <summary>One sentence in both interface languages, because every family member can read the saved result.</summary>
public sealed record RecommendationExplanation(string English, string Chinese);
