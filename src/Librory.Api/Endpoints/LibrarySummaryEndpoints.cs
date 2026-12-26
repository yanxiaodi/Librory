using Librory.Api.Contracts;
using Librory.Application.Families;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Librory.Api.Endpoints;

internal static class LibrarySummaryEndpoints
{
    public static IEndpointRouteBuilder MapLibrarySummaryEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/api/family/current/summary", GetLibrarySummaryAsync)
            .RequireAuthorization()
            .WithTags("Family")
            .WithName("GetLibrarySummary")
            .WithSummary("Get the numbers for the home screen.")
            .WithDescription("Returns how many books the current family owns and how many scans have not expired.")
            .Produces<LibrarySummaryResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }

    private static async Task<IResult> GetLibrarySummaryAsync(
        LibroryDbContext db,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        var now = DateTimeOffset.UtcNow;
        var bookCount = await db.BookCopies
            .CountAsync(x => x.FamilyId == current.FamilyId, cancellationToken);
        var recentScanCount = await db.ScanSessions
            .CountAsync(x => x.FamilyId == current.FamilyId && x.ExpiresAt > now, cancellationToken);

        return Results.Ok(new LibrarySummaryResponse(bookCount, recentScanCount));
    }
}
