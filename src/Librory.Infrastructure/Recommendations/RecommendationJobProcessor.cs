using Librory.Application.Recommendations;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Librory.Infrastructure.Recommendations;

public sealed class RecommendationJobProcessor(LibroryDbContext db, ILogger<RecommendationJobProcessor> logger)
{
    private const int MaxJobsPerSweep = 20;

    /// <summary>Runs waiting jobs, and jobs whose lease has expired because an earlier attempt stopped.</summary>
    public async Task ProcessJobsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        for (var count = 0; count < MaxJobsPerSweep; count++)
        {
            db.ChangeTracker.Clear();
            var job = await ClaimNextJobAsync(now, cancellationToken);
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
                var results = await RecommendAsync(job.ScanSessionId, cancellationToken);
                job.Complete(RecommendationResultSerializer.Serialize(results), DateTimeOffset.UtcNow);
                await db.SaveChangesAsync(cancellationToken);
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

    private async Task<RecommendationJob?> ClaimNextJobAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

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

    private async Task<IReadOnlyList<CandidateRecommendation>> RecommendAsync(
        Guid scanSessionId,
        CancellationToken cancellationToken)
    {
        var session = await db.ScanSessions
            .AsNoTracking()
            .Include(x => x.Candidates)
            .SingleAsync(x => x.Id == scanSessionId, cancellationToken);
        var profile = await db.FindTargetProfileAsync(session, cancellationToken);
        if (profile is null)
        {
            return [];
        }

        return session.Candidates
            .Where(candidate => candidate.PurchaseStatus == PurchaseStatus.Pending)
            .Select(candidate => CandidateRecommender.Recommend(profile, candidate))
            .ToList();
    }
}
