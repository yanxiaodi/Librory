namespace Librory.Application.Recommendations;

/// <summary>Both methods return null when the session has expired or does not belong to the family.</summary>
public interface IScanRecommendationService
{
    Task<ScanRecommendationsDto?> StartAsync(Guid familyId, Guid memberId, Guid scanSessionId, CancellationToken cancellationToken);

    Task<ScanRecommendationsDto?> GetAsync(Guid familyId, Guid memberId, Guid scanSessionId, CancellationToken cancellationToken);
}
