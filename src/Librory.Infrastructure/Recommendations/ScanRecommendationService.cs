using System.Text.Json;
using Librory.Application.Recommendations;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Librory.Infrastructure.Recommendations;

public sealed class ScanRecommendationService(LibroryDbContext db) : IScanRecommendationService
{
    public async Task<ScanRecommendationsDto?> StartAsync(
        Guid familyId,
        Guid memberId,
        Guid scanSessionId,
        CancellationToken cancellationToken)
    {
        var current = await GetAsync(familyId, memberId, scanSessionId, cancellationToken);
        if (current is not { Status: ScanRecommendationStatus.NotStarted or ScanRecommendationStatus.Failed })
        {
            return current;
        }

        var now = DateTimeOffset.UtcNow;
        var job = await db.RecommendationJobs.SingleOrDefaultAsync(x => x.ScanSessionId == scanSessionId, cancellationToken);
        if (job is null)
        {
            db.RecommendationJobs.Add(RecommendationJob.Create(scanSessionId, now));
        }
        else if (job.IsFinished)
        {
            job.Requeue(now);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another request started the job first, so this one can wait for the same result.
        }

        return current with { Status = ScanRecommendationStatus.Running };
    }

    public async Task<ScanRecommendationsDto?> GetAsync(
        Guid familyId,
        Guid memberId,
        Guid scanSessionId,
        CancellationToken cancellationToken)
    {
        var session = await db.ScanSessions
            .AsNoTracking()
            .Include(x => x.Candidates)
            .SingleOrDefaultAsync(x => x.FamilyId == familyId && x.Id == scanSessionId, cancellationToken);
        if (session is null || session.IsExpired())
        {
            return null;
        }

        var profile = await db.FindTargetProfileAsync(session, cancellationToken);

        // Sessions are visible to the whole family, so check the member who asks, not only the one who scanned.
        if (profile is not null && !profile.CanBeUsedBy(memberId))
        {
            return new ScanRecommendationsDto(ScanRecommendationStatus.ProfileNotAllowed, []);
        }

        if (profile is null || !profile.HasScorablePreferences)
        {
            return new ScanRecommendationsDto(ScanRecommendationStatus.NoPreferences, []);
        }

        var job = await db.RecommendationJobs
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.ScanSessionId == scanSessionId, cancellationToken);

        // A saved result counts only while the book is still unbought and its data and the preferences are unchanged.
        var pending = session.Candidates
            .Where(candidate => candidate.PurchaseStatus == PurchaseStatus.Pending)
            .ToDictionary(candidate => candidate.Id, candidate => CandidateRecommender.CreateFingerprint(profile, candidate));
        var results = RecommendationResultSerializer.Deserialize(job?.ResultJson)
            .Where(result => pending.GetValueOrDefault(result.CandidateId) == result.Fingerprint)
            .ToList();

        var status = job switch
        {
            { IsFinished: false } => ScanRecommendationStatus.Running,
            _ when results.Count == pending.Count => ScanRecommendationStatus.Ready,
            { Status: RecommendationJobStatus.Failed } => ScanRecommendationStatus.Failed,
            _ => ScanRecommendationStatus.NotStarted,
        };
        return new ScanRecommendationsDto(status, results);
    }
}

internal static class RecommendationResultSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize(IReadOnlyList<CandidateRecommendation> results) => JsonSerializer.Serialize(results, Options);

    public static IReadOnlyList<CandidateRecommendation> Deserialize(string? json) =>
        json is null ? [] : JsonSerializer.Deserialize<List<CandidateRecommendation>>(json, Options) ?? [];
}

internal static class RecommendationQueries
{
    /// <summary>Finds the profile of the member that the session is for. A deactivated member has no usable profile.</summary>
    public static Task<RecommendationProfile?> FindTargetProfileAsync(
        this LibroryDbContext db,
        ScanSession session,
        CancellationToken cancellationToken) =>
        db.RecommendationProfiles
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.MemberId == session.TargetMemberId && x.Member.FamilyId == session.FamilyId && x.Member.IsActive,
                cancellationToken);
}
