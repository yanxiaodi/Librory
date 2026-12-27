using Librory.Domain.Models;

namespace Librory.Application.Recommendations;

/// <summary>Asks AI how well books suit a member.</summary>
public interface IBookRecommendationAdvisor
{
    /// <summary>
    /// Identifies the model and prompt, so that results are calculated again when either changes. Null when AI is not
    /// configured.
    /// </summary>
    string? Version { get; }

    /// <summary>
    /// Returns a judgment by candidate id. Books that AI could not judge are missing, for example after an error or a
    /// timeout. Throws only when <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, BookJudgment>> JudgeAsync(
        RecommendationProfile profile,
        IReadOnlyList<ScanCandidate> candidates,
        CancellationToken cancellationToken);
}
