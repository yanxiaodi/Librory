using Librory.Domain.Models;
using Xunit;

namespace Librory.Domain.Tests;

public sealed class RecommendationJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_running_job_can_start_again_only_after_its_lease_expires()
    {
        var job = RecommendationJob.Create(Guid.NewGuid(), Now);
        Assert.True(job.TryStartAttempt(Now));
        var firstLease = job.LeaseId;

        Assert.Throws<InvalidOperationException>(() => job.TryStartAttempt(Now.AddSeconds(1)));

        Assert.True(job.TryStartAttempt(Now + RecommendationJob.LeaseDuration));
        Assert.NotEqual(firstLease, job.LeaseId);
        Assert.Equal(2, job.AttemptCount);
    }

    [Fact]
    public void A_job_fails_when_no_attempts_are_left_and_can_be_queued_again()
    {
        var job = RecommendationJob.Create(Guid.NewGuid(), Now);
        var time = Now;
        for (var attempt = 0; attempt < RecommendationJob.MaxAttempts; attempt++)
        {
            Assert.True(job.TryStartAttempt(time));
            time += RecommendationJob.LeaseDuration;
        }

        Assert.False(job.TryStartAttempt(time));
        Assert.Equal(RecommendationJobStatus.Failed, job.Status);
        Assert.Null(job.LeaseId);

        job.Requeue(time);
        Assert.Equal((RecommendationJobStatus.Queued, 0), (job.Status, job.AttemptCount));
    }

    [Fact]
    public void Only_a_running_job_can_complete()
    {
        var job = RecommendationJob.Create(Guid.NewGuid(), Now);
        Assert.Throws<InvalidOperationException>(() => job.Complete("[]", Now));

        job.TryStartAttempt(Now);
        job.Complete("[]", Now);

        Assert.Equal(RecommendationJobStatus.Succeeded, job.Status);
        Assert.Null(job.LeaseExpiresAt);
        Assert.Throws<InvalidOperationException>(() => job.TryStartAttempt(Now));
    }
}
