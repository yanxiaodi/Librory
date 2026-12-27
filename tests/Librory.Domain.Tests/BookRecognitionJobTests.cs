using Librory.Domain.Models;
using Xunit;

namespace Librory.Domain.Tests;

public sealed class BookRecognitionJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_running_job_can_start_again_only_after_its_lease_expires()
    {
        var job = CreateJob();
        Assert.True(job.TryStartAttempt(Now));
        var firstLease = job.LeaseId;

        Assert.Throws<InvalidOperationException>(() => job.TryStartAttempt(Now.AddSeconds(1)));

        Assert.True(job.TryStartAttempt(Now + BookRecognitionJob.LeaseDuration));
        Assert.NotEqual(firstLease, job.LeaseId);
        Assert.Equal(2, job.AttemptCount);
    }

    [Fact]
    public void An_interrupted_job_can_start_again_immediately_until_no_attempts_are_left()
    {
        var job = CreateJob();
        for (var attempt = 0; attempt < BookRecognitionJob.MaxAttempts; attempt++)
        {
            Assert.True(job.TryStartAttempt(Now));
            job.ReturnToQueue(Now);
            Assert.Equal(BookRecognitionJobStatus.Queued, job.Status);
        }

        Assert.False(job.TryStartAttempt(Now));
        Assert.Equal(BookRecognitionJobStatus.Failed, job.Status);
        Assert.NotNull(job.FailureMessage);
        Assert.Null(job.LeaseId);
    }

    [Fact]
    public void Only_a_running_job_can_finish()
    {
        var job = CreateJob();
        Assert.Throws<InvalidOperationException>(() => job.MarkSucceeded("{}", Now));
        Assert.Throws<InvalidOperationException>(() => job.MarkFailed("Failed.", Now));

        job.TryStartAttempt(Now);
        job.MarkSucceeded("{}", Now);

        Assert.Null(job.LeaseExpiresAt);
        Assert.Throws<InvalidOperationException>(() => job.TryStartAttempt(Now));
    }

    private static BookRecognitionJob CreateJob() => BookRecognitionJob.Create(Guid.NewGuid(), "shelf.jpg", null, Now);
}
