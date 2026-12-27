using System.Text.Json;
using Librory.Application.Recognition;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Librory.Infrastructure.Recognition;

public sealed class BookRecognitionJobProcessor
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int MaxFailureMessageLength = 2_000;
    private const int MaxJobsPerSweep = 5;

    private readonly LibroryDbContext _db;
    private readonly IBookRecognitionPipeline _pipeline;
    private readonly ILogger<BookRecognitionJobProcessor> _logger;

    public BookRecognitionJobProcessor(
        LibroryDbContext db,
        IBookRecognitionPipeline pipeline,
        ILogger<BookRecognitionJobProcessor> logger)
    {
        _db = db;
        _pipeline = pipeline;
        _logger = logger;
    }

    /// <summary>The longest one attempt may run. Keep it shorter than <see cref="BookRecognitionJob.LeaseDuration"/>.</summary>
    public TimeSpan AttemptTimeout { get; set; } = BookRecognitionJob.LeaseDuration - TimeSpan.FromSeconds(30);

    /// <summary>Runs waiting jobs, and jobs whose lease has expired because an earlier attempt stopped.</summary>
    public async Task<int> ProcessQueuedJobsAsync(CancellationToken cancellationToken)
    {
        var processed = 0;
        for (var count = 0; count < MaxJobsPerSweep; count++)
        {
            _db.ChangeTracker.Clear();
            var job = await ClaimNextJobAsync(cancellationToken);
            if (job is null)
            {
                break;
            }

            if (job.Status == BookRecognitionJobStatus.Failed)
            {
                _logger.LogError(
                    "Book recognition job {JobId} failed after {AttemptCount} interrupted attempts.",
                    job.Id,
                    job.AttemptCount);
                continue;
            }

            await RunAttemptAsync(job, cancellationToken);
            processed++;
        }

        return processed;
    }

    private async Task RunAttemptAsync(BookRecognitionJob job, CancellationToken cancellationToken)
    {
        _logger.LogInformation(
            "Processing book recognition job {JobId} for family {FamilyId} from {SourcePhotoPath}, attempt {AttemptCount}.",
            job.Id,
            job.FamilyId,
            job.SourcePhotoPath,
            job.AttemptCount);

        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        attempt.CancelAfter(AttemptTimeout);

        try
        {
            var result = await _pipeline.RecognizeAsync(job.SourcePhotoPath, job.Language, attempt.Token);
            job.MarkSucceeded(JsonSerializer.Serialize(result, JsonOptions), DateTimeOffset.UtcNow);
            _logger.LogInformation(
                "Book recognition job {JobId} succeeded with {CandidateCount} candidate(s) and {WarningCount} warning(s).",
                job.Id,
                result.Candidates.Count,
                result.Warnings.Count);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            job.ReturnToQueue(DateTimeOffset.UtcNow);
            _logger.LogInformation("Book recognition job {JobId} was interrupted by shutdown and queued again.", job.Id);
        }
        catch (Exception exception)
        {
            var message = attempt.IsCancellationRequested ? "Recognition took too long." : CreateFailureMessage(exception);
            job.MarkFailed(message, DateTimeOffset.UtcNow);
            _logger.LogWarning(
                exception,
                "Book recognition job {JobId} failed for family {FamilyId}.",
                job.Id,
                job.FamilyId);
        }

        try
        {
            // Save the outcome even while the API is shutting down.
            await _db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            _logger.LogInformation("Book recognition job {JobId} was taken over or deleted.", job.Id);
        }
    }

    private async Task<BookRecognitionJob?> ClaimNextJobAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        // Earlier jobs in the sweep can take minutes, so each claim needs the current time.
        var now = DateTimeOffset.UtcNow;
        var job = await _db.BookRecognitionJobs
            .FromSqlInterpolated($"""
                SELECT * FROM librory.book_recognition_jobs
                WHERE "Status" = {(int)BookRecognitionJobStatus.Queued}
                   OR ("Status" = {(int)BookRecognitionJobStatus.Running} AND "LeaseExpiresAt" <= {now})
                ORDER BY "CreatedAt"
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .SingleOrDefaultAsync(cancellationToken);
        if (job is null)
        {
            return null;
        }

        job.TryStartAttempt(now);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return job;
    }

    private static string CreateFailureMessage(Exception exception)
    {
        var message = exception.Message.Trim();
        if (string.IsNullOrWhiteSpace(message))
        {
            return "Recognition failed.";
        }

        if (message.Length > MaxFailureMessageLength)
        {
            return message[..MaxFailureMessageLength].Trim();
        }

        return message;
    }
}
