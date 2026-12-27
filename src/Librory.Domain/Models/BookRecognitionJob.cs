namespace Librory.Domain.Models;

/// <summary>
/// Recognizes the books in one photo. A running job holds a lease. When the process stops, the lease expires and another
/// attempt can start.
/// </summary>
public sealed class BookRecognitionJob
{
    public const int MaxAttempts = 3;

    /// <summary>Must be longer than one attempt is allowed to take, or a slow attempt would be started twice.</summary>
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(3);

    private const int MaxSourcePhotoPathLength = 400;
    private const int MaxLanguageLength = 16;
    private const int MaxFailureMessageLength = 2_000;

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid FamilyId { get; private set; }
    public string SourcePhotoPath { get; private set; } = string.Empty;
    public string? Language { get; private set; }
    public BookRecognitionJobStatus Status { get; private set; }
    public int AttemptCount { get; private set; }

    /// <summary>Identifies the attempt that holds the lease, so an attempt that lost it cannot save its result.</summary>
    public Guid? LeaseId { get; private set; }
    public DateTimeOffset? LeaseExpiresAt { get; private set; }
    public string? ResultJson { get; private set; }
    public string? FailureMessage { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public Family Family { get; private set; } = null!;

    public static BookRecognitionJob Create(Guid familyId, string sourcePhotoPath, string? language, DateTimeOffset createdAt)
    {
        if (familyId == Guid.Empty)
        {
            throw new ArgumentException("Family id is required.", nameof(familyId));
        }

        var normalizedPhotoPath = NormalizeSourcePhotoPath(sourcePhotoPath);
        var normalizedLanguage = NormalizeLanguage(language);

        return new BookRecognitionJob
        {
            FamilyId = familyId,
            SourcePhotoPath = normalizedPhotoPath,
            Language = normalizedLanguage,
            Status = BookRecognitionJobStatus.Queued,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
        };
    }

    /// <summary>Takes the lease for a new attempt. Returns false and fails the job when no attempts are left.</summary>
    public bool TryStartAttempt(DateTimeOffset now)
    {
        var isAvailable = Status == BookRecognitionJobStatus.Queued
            || (Status == BookRecognitionJobStatus.Running && LeaseExpiresAt <= now);
        if (!isAvailable)
        {
            throw new InvalidOperationException("The recognition job is not available.");
        }

        if (AttemptCount >= MaxAttempts)
        {
            Status = BookRecognitionJobStatus.Failed;
            FailureMessage = "Recognition was interrupted too many times.";
            UpdatedAt = now;
            ReleaseLease();
            return false;
        }

        Status = BookRecognitionJobStatus.Running;
        AttemptCount++;
        LeaseId = Guid.NewGuid();
        LeaseExpiresAt = now.Add(LeaseDuration);
        UpdatedAt = now;
        return true;
    }

    /// <summary>Returns an interrupted job to the queue, so the next attempt does not wait for the lease to expire.</summary>
    public void ReturnToQueue(DateTimeOffset now)
    {
        EnsureRunning();

        Status = BookRecognitionJobStatus.Queued;
        UpdatedAt = now;
        ReleaseLease();
    }

    public void MarkSucceeded(string resultJson, DateTimeOffset updatedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resultJson);
        EnsureRunning();

        Status = BookRecognitionJobStatus.Succeeded;
        ResultJson = resultJson.Trim();
        FailureMessage = null;
        UpdatedAt = updatedAt;
        ReleaseLease();
    }

    public void MarkFailed(string failureMessage, DateTimeOffset updatedAt)
    {
        var normalizedFailure = NormalizeFailureMessage(failureMessage);
        EnsureRunning();

        Status = BookRecognitionJobStatus.Failed;
        FailureMessage = normalizedFailure;
        UpdatedAt = updatedAt;
        ReleaseLease();
    }

    private void EnsureRunning()
    {
        if (Status != BookRecognitionJobStatus.Running)
        {
            throw new InvalidOperationException("The recognition job is not running.");
        }
    }

    private void ReleaseLease()
    {
        LeaseId = null;
        LeaseExpiresAt = null;
    }

    private static string NormalizeSourcePhotoPath(string sourcePhotoPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePhotoPath);

        var normalized = sourcePhotoPath.Trim();
        if (normalized.Length > MaxSourcePhotoPathLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sourcePhotoPath),
                normalized,
                $"Source photo path must be {MaxSourcePhotoPathLength} characters or fewer.");
        }

        return normalized;
    }

    private static string? NormalizeLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }

        var normalized = language.Trim();
        if (normalized.Length > MaxLanguageLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(language),
                normalized,
                $"Language must be {MaxLanguageLength} characters or fewer.");
        }

        return normalized;
    }

    private static string NormalizeFailureMessage(string failureMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureMessage);

        var normalized = failureMessage.Trim();
        if (normalized.Length > MaxFailureMessageLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(failureMessage),
                normalized,
                $"Failure message must be {MaxFailureMessageLength} characters or fewer.");
        }

        return normalized;
    }
}
