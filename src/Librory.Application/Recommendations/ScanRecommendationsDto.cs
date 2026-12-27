using Librory.Domain.Models;

namespace Librory.Application.Recommendations;

public sealed record ScanRecommendationsDto(
    ScanRecommendationStatus Status,
    IReadOnlyList<CandidateRecommendation> Results);

/// <summary>A saved result. The fingerprint identifies the preferences and book data that it was calculated from.</summary>
/// <param name="IsProvisional">Whether AI is configured but has not judged the book, for example because it failed.</param>
public sealed record CandidateRecommendation(
    Guid CandidateId,
    string Fingerprint,
    BookRecommendation Recommendation,
    bool IsProvisional = false);

public enum ScanRecommendationStatus
{
    /// <summary>Some books have no result for the current data and preferences. Starting a job calculates them.</summary>
    NotStarted = 0,
    Running = 1,
    Ready = 2,
    Failed = 3,

    /// <summary>The target member has not saved any preferences that can be used.</summary>
    NoPreferences = 4,

    /// <summary>The target member's profile may not be used for the current member.</summary>
    ProfileNotAllowed = 5,
}
