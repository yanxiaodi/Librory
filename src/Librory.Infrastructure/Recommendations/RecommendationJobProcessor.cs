using Librory.Application.Recommendations;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Librory.Infrastructure.Recommendations;

public sealed class RecommendationJobProcessor(
    LibroryDbContext db,
    IBookRecommendationAdvisor advisor,
    ILogger<RecommendationJobProcessor> logger)
{
    private const int MaxJobsPerSweep = 20;

    /// <summary>Runs waiting jobs, and jobs whose lease has expired because an earlier attempt stopped.</summary>
    public async Task ProcessJobsAsync(CancellationToken cancellationToken)
    {
        for (var count = 0; count < MaxJobsPerSweep; count++)
        {
            db.ChangeTracker.Clear();
            var job = await ClaimNextJobAsync(cancellationToken);
            if (job is null)
            {
                return;
            }

            if (job.Status == RecommendationJobStatus.Failed)
            {
                logger.LogError(
                    "Recommendation job {JobId} failed after {AttemptCount} attempts.",
                    job.Id,
                    job.AttemptCount);
                continue;
            }

            try
            {
                await RunAttemptAsync(job, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                logger.LogInformation("Recommendation job {JobId} was taken over or its session was deleted.", job.Id);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The job stays claimed until its lease expires, which leaves time before the next attempt.
                logger.LogWarning(exception, "Recommendation job {JobId} did not finish.", job.Id);
            }
        }
    }

    private async Task<RecommendationJob?> ClaimNextJobAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // AI can take a minute for an earlier job in the sweep, so each claim needs the current time.
        var now = DateTimeOffset.UtcNow;
        var job = await db.RecommendationJobs
            .FromSqlInterpolated($"""
                SELECT * FROM librory.recommendation_jobs
                WHERE "Status" = {(int)RecommendationJobStatus.Queued}
                   OR ("Status" = {(int)RecommendationJobStatus.Running} AND "LeaseExpiresAt" <= {now})
                ORDER BY "UpdatedAt"
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .SingleOrDefaultAsync(cancellationToken);
        if (job is null)
        {
            return null;
        }

        job.TryStartAttempt(now);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return job;
    }

    private async Task RunAttemptAsync(RecommendationJob job, CancellationToken cancellationToken)
    {
        try
        {
            var results = await RecommendAsync(job, cancellationToken);
            job.Complete(RecommendationResultSerializer.Serialize(results), DateTimeOffset.UtcNow);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested && job.Status == RecommendationJobStatus.Running)
        {
            job.ReturnToQueue(DateTimeOffset.UtcNow);
        }

        // Save the outcome even while the API is shutting down.
        await db.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<IReadOnlyList<CandidateRecommendation>> RecommendAsync(
        RecommendationJob job,
        CancellationToken cancellationToken)
    {
        var session = await db.ScanSessions
            .AsNoTracking()
            .Include(x => x.Candidates)
            .SingleAsync(x => x.Id == job.ScanSessionId, cancellationToken);
        var profile = await db.FindTargetProfileAsync(session, cancellationToken);
        if (profile is null || session.IsExpired())
        {
            return [];
        }

        var recommender = new CandidateRecommender(profile, advisor.Version);
        var candidates = session.Candidates
            .Where(candidate => candidate.PurchaseStatus == PurchaseStatus.Pending)
            .OrderByDescending(candidate => candidate.RecognitionRank)
            .ToList();

        // Keep finished results, so that correcting one book does not ask AI about the others again.
        var finished = RecommendationResultSerializer.Deserialize(job.ResultJson)
            .Where(result => !result.IsProvisional)
            .ToDictionary(result => (result.CandidateId, result.Fingerprint));
        var results = candidates.ToDictionary(
            candidate => candidate.Id,
            candidate => finished.GetValueOrDefault((candidate.Id, recommender.CreateFingerprint(candidate)))
                ?? recommender.Recommend(candidate));

        var unjudged = candidates.Where(candidate => results[candidate.Id].IsProvisional).ToList();
        if (unjudged.Count == 0 || !recommender.HasUsablePreferences)
        {
            return [.. results.Values];
        }

        // The rules are ready at once, so show them while AI works.
        job.SaveProgress(RecommendationResultSerializer.Serialize([.. results.Values]), DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(cancellationToken);

        var judgments = await advisor.JudgeAsync(profile, unjudged, cancellationToken);
        foreach (var candidate in unjudged)
        {
            results[candidate.Id] = recommender.Recommend(candidate, judgments.GetValueOrDefault(candidate.Id));
        }

        return [.. results.Values];
    }
}
