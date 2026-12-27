using Librory.Application.Recommendations;
using Librory.Domain.Models;

namespace Librory.Api.Contracts;

public sealed record ScanRecommendationsResponse(
    ScanRecommendationStatus Status,
    IReadOnlyList<CandidateRecommendationResponse> Results)
{
    public static ScanRecommendationsResponse Create(ScanRecommendationsDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        return new ScanRecommendationsResponse(
            dto.Status,
            dto.Results
                .Select(result => new CandidateRecommendationResponse(
                    result.CandidateId,
                    result.Recommendation.Score,
                    result.Recommendation.Strength,
                    result.Recommendation.AgeFit,
                    result.Recommendation.Reasons
                        .Select(reason => new RecommendationReasonResponse(reason.Code, reason.Value))
                        .ToList()))
                .ToList());
    }
}

public sealed record CandidateRecommendationResponse(
    Guid CandidateId,
    decimal? Score,
    RecommendationStrength? Strength,
    AgeFit AgeFit,
    IReadOnlyList<RecommendationReasonResponse> Reasons);

public sealed record RecommendationReasonResponse(RecommendationReasonCode Code, string? Value);
