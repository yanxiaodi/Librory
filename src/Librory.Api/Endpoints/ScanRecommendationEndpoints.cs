using Librory.Api.Contracts;
using Librory.Application.Families;
using Librory.Application.Recommendations;

namespace Librory.Api.Endpoints;

internal static class ScanRecommendationEndpoints
{
    public static IEndpointRouteBuilder MapScanRecommendationEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/family/current/scan-sessions/{scanSessionId:guid}/recommendations")
            .RequireAuthorization()
            .WithTags("Scanning");

        group.MapPost(string.Empty, StartRecommendationsAsync)
            .WithName("StartScanRecommendations")
            .WithSummary("Start recommendations for a scan session.")
            .WithDescription("Starts scoring the scanned books for the target member, or returns the current results when nothing has changed.")
            .Produces<ScanRecommendationsResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet(string.Empty, GetRecommendationsAsync)
            .WithName("GetScanRecommendations")
            .WithSummary("Get recommendations for a scan session.")
            .WithDescription("Returns the recommendation status and the results that still match the books and preferences.")
            .Produces<ScanRecommendationsResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> StartRecommendationsAsync(
        Guid scanSessionId,
        IScanRecommendationService service,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var current = accessor.Current;
        return current is null
            ? Results.Unauthorized()
            : ToResult(await service.StartAsync(current.FamilyId, current.MemberId, scanSessionId, cancellationToken));
    }

    private static async Task<IResult> GetRecommendationsAsync(
        Guid scanSessionId,
        IScanRecommendationService service,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var current = accessor.Current;
        return current is null
            ? Results.Unauthorized()
            : ToResult(await service.GetAsync(current.FamilyId, current.MemberId, scanSessionId, cancellationToken));
    }

    private static IResult ToResult(ScanRecommendationsDto? dto) =>
        dto is null ? Results.NotFound() : Results.Ok(ScanRecommendationsResponse.Create(dto));
}
