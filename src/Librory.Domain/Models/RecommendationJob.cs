namespace Librory.Domain.Models;

/// <summary>
/// Calculates recommendations for one scan session. A running job holds a lease. When the process stops, the lease expires
/// and another attempt can start.
/// </summary>
public sealed class RecommendationJob
{
    public const int MaxAttempts = 3;
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ScanSessionId { get; private set; }
    public RecommendationJobStatus Status { get; private set; }
    public int AttemptCount { get; private set; }

    /// <summary>Identifies the attempt that holds the lease, so an attempt that lost it cannot save its result.</summary>
    public Guid? LeaseId { get; private set; }
    public DateTimeOffset? LeaseExpiresAt { get; private set; }
    public string? ResultJson { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsFinished => Status is RecommendationJobStatus.Succeeded or RecommendationJobStatus.Failed;

    public static RecommendationJob Create(Guid scanSessionId, DateTimeOffset createdAt)
    {
        if (scanSessionId == Guid.Empty)
        {
            throw new ArgumentException("Scan session id is required.", nameof(scanSessionId));
        }

        return new RecommendationJob
        {
            ScanSessionId = scanSessionId,
            Status = RecommendationJobStatus.Queued,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
        };
    }

    /// <summary>Queues a finished job again. The earlier results stay available until new ones replace them.</summary>
    public void Requeue(DateTimeOffset now)
    {
        if (!IsFinished)
        {
            throw new InvalidOperationException("Only a finished recommendation job can be queued again.");
        }

        Status = RecommendationJobStatus.Queued;
        AttemptCount = 0;
        UpdatedAt = now;
    }

    /// <summary>Takes the lease for a new attempt. Returns false and fails the job when no attempts are left.</summary>
    public bool TryStartAttempt(DateTimeOffset now)
    {
        if (IsFinished || (Status == RecommendationJobStatus.Running && LeaseExpiresAt > now))
        {
            throw new InvalidOperationException("The recommendation job is not available.");
        }

        UpdatedAt = now;
        if (AttemptCount >= MaxAttempts)
        {
            Status = RecommendationJobStatus.Failed;
            ReleaseLease();
            return false;
        }

        Status = RecommendationJobStatus.Running;
        AttemptCount++;
        LeaseId = Guid.NewGuid();
        LeaseExpiresAt = now.Add(LeaseDuration);
        return true;
    }

    /// <summary>Returns an interrupted job to the queue, so the next attempt does not wait for the lease to expire.</summary>
    public void ReturnToQueue(DateTimeOffset now)
    {
        EnsureRunning();

        Status = RecommendationJobStatus.Queued;
        UpdatedAt = now;
        ReleaseLease();
    }

    /// <summary>Saves results that can already be shown while the attempt goes on.</summary>
    public void SaveProgress(string resultJson, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resultJson);
        EnsureRunning();

        ResultJson = resultJson;
        UpdatedAt = now;
    }

    public void Complete(string resultJson, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resultJson);
        EnsureRunning();

        Status = RecommendationJobStatus.Succeeded;
        ResultJson = resultJson;
        UpdatedAt = now;
        ReleaseLease();
    }

    private void EnsureRunning()
    {
        if (Status != RecommendationJobStatus.Running)
        {
            throw new InvalidOperationException("The recommendation job is not running.");
        }
    }

    private void ReleaseLease()
    {
        LeaseId = null;
        LeaseExpiresAt = null;
    }
}
