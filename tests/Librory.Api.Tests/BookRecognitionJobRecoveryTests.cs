using Librory.Application.Recognition;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Librory.Infrastructure.Recognition;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Librory.Api.Tests;

public sealed class BookRecognitionJobRecoveryTests
{
    [Fact]
    public async Task A_job_interrupted_by_shutdown_is_queued_and_finishes_in_the_next_sweep()
    {
        await using var app = await RecoveryApp.CreateAsync();
        var jobId = await app.AddJobAsync();
        using var shutdown = new CancellationTokenSource();
        app.Pipeline.Handler = async token =>
        {
            await shutdown.CancelAsync();
            await Task.Delay(Timeout.Infinite, token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => app.SweepAsync(shutdown.Token));
        Assert.Equal(BookRecognitionJobStatus.Queued, (await app.GetJobAsync(jobId)).Status);

        app.Pipeline.Handler = _ => Task.CompletedTask;
        Assert.Equal(1, await app.SweepAsync());
        Assert.Equal(BookRecognitionJobStatus.Succeeded, (await app.GetJobAsync(jobId)).Status);
    }

    [Fact]
    public async Task A_job_left_running_by_a_crash_finishes_after_its_lease_expires()
    {
        await using var app = await RecoveryApp.CreateAsync();
        var abandoned = await app.AddJobAsync(job => job.TryStartAttempt(DateTimeOffset.UtcNow - BookRecognitionJob.LeaseDuration));
        var stillRunning = await app.AddJobAsync(job => job.TryStartAttempt(DateTimeOffset.UtcNow));

        Assert.Equal(1, await app.SweepAsync());

        var recovered = await app.GetJobAsync(abandoned);
        Assert.Equal((BookRecognitionJobStatus.Succeeded, 2), (recovered.Status, recovered.AttemptCount));
        Assert.Equal(BookRecognitionJobStatus.Running, (await app.GetJobAsync(stillRunning)).Status);
    }

    [Fact]
    public async Task A_job_that_keeps_being_interrupted_fails_without_another_attempt()
    {
        await using var app = await RecoveryApp.CreateAsync();
        var jobId = await app.AddJobAsync(job =>
        {
            for (var remaining = BookRecognitionJob.MaxAttempts; remaining > 0; remaining--)
            {
                job.TryStartAttempt(DateTimeOffset.UtcNow - (remaining * BookRecognitionJob.LeaseDuration));
            }
        });

        Assert.Equal(0, await app.SweepAsync());

        var job = await app.GetJobAsync(jobId);
        Assert.Equal(BookRecognitionJobStatus.Failed, job.Status);
        Assert.NotNull(job.FailureMessage);
        Assert.Equal(0, app.Pipeline.InvocationCount);
    }

    [Fact]
    public async Task An_attempt_that_takes_too_long_fails()
    {
        await using var app = await RecoveryApp.CreateAsync();
        var jobId = await app.AddJobAsync();
        app.Pipeline.Handler = token => Task.Delay(Timeout.Infinite, token);

        await app.SweepAsync(attemptTimeout: TimeSpan.FromMilliseconds(50));

        var job = await app.GetJobAsync(jobId);
        Assert.Equal((BookRecognitionJobStatus.Failed, "Recognition took too long."), (job.Status, job.FailureMessage));
    }

    [Fact]
    public async Task An_attempt_that_lost_its_lease_cannot_overwrite_the_new_attempt()
    {
        await using var app = await RecoveryApp.CreateAsync();
        var jobId = await app.AddJobAsync();
        Guid? newLease = null;
        app.Pipeline.Handler = async _ => newLease = await app.TakeOverAsync(jobId);

        await app.SweepAsync();

        var job = await app.GetJobAsync(jobId);
        Assert.Equal((BookRecognitionJobStatus.Running, newLease), (job.Status, job.LeaseId));
    }

    [Fact]
    public async Task The_migration_recovers_jobs_that_were_already_stuck()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await using var db = new LibroryDbContext(
            new DbContextOptionsBuilder<LibroryDbContext>().UseNpgsql(database.ConnectionString).Options);
        await db.GetService<IMigrator>().MigrateAsync("20261226233535_AddRecommendationJobs");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO librory.families ("Id", "Name") VALUES ('00000000-0000-0000-0000-000000000001', 'Test');
            INSERT INTO librory.book_recognition_jobs ("Id", "FamilyId", "SourcePhotoPath", "Status", "CreatedAt", "UpdatedAt")
            VALUES ('00000000-0000-0000-0000-000000000002', '00000000-0000-0000-0000-000000000001', 'shelf.jpg', 1, now(), now());
            """);

        await db.Database.MigrateAsync();

        var job = await db.BookRecognitionJobs.SingleAsync();
        Assert.True(job.TryStartAttempt(DateTimeOffset.UtcNow.AddSeconds(1)));
    }

    private sealed class RecoveryApp(ApiFactory root, WebApplicationFactory<Program> factory, StubPipeline pipeline)
        : IAsyncDisposable
    {
        public StubPipeline Pipeline => pipeline;

        public static async Task<RecoveryApp> CreateAsync()
        {
            var root = await ApiFactory.CreateAsync();
            var pipeline = new StubPipeline();
            var factory = root.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                // The tests run each sweep themselves, so the background sweep must not take the jobs.
                services.Remove(services.Single(x => x.ImplementationType == typeof(BookRecognitionJobProcessorHostedService)));
                services.RemoveAll<IBookRecognitionPipeline>();
                services.AddSingleton<IBookRecognitionPipeline>(pipeline);
            }));
            using var client = factory.CreateClient();
            (await client.PostAsync("/dev/bootstrap", content: null)).EnsureSuccessStatusCode();
            return new RecoveryApp(root, factory, pipeline);
        }

        public async Task<Guid> AddJobAsync(Action<BookRecognitionJob>? arrange = null)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
            var familyId = await db.Families.Select(x => x.Id).SingleAsync();
            var job = BookRecognitionJob.Create(familyId, "shelf.jpg", null, DateTimeOffset.UtcNow.AddHours(-1));
            arrange?.Invoke(job);
            db.BookRecognitionJobs.Add(job);
            await db.SaveChangesAsync();
            return job.Id;
        }

        public async Task<BookRecognitionJob> GetJobAsync(Guid jobId)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<LibroryDbContext>()
                .BookRecognitionJobs.AsNoTracking().SingleAsync(x => x.Id == jobId);
        }

        /// <summary>Starts a new attempt as if the lease of the current one had expired.</summary>
        public async Task<Guid?> TakeOverAsync(Guid jobId)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
            var job = await db.BookRecognitionJobs.SingleAsync(x => x.Id == jobId);
            job.TryStartAttempt(DateTimeOffset.UtcNow + BookRecognitionJob.LeaseDuration);
            await db.SaveChangesAsync();
            return job.LeaseId;
        }

        public async Task<int> SweepAsync(CancellationToken cancellationToken = default, TimeSpan? attemptTimeout = null)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var processor = scope.ServiceProvider.GetRequiredService<BookRecognitionJobProcessor>();
            processor.AttemptTimeout = attemptTimeout ?? processor.AttemptTimeout;
            return await processor.ProcessQueuedJobsAsync(cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            await factory.DisposeAsync();
            await root.DisposeAsync();
        }
    }

    private sealed class StubPipeline : IBookRecognitionPipeline
    {
        public Func<CancellationToken, Task> Handler { get; set; } = _ => Task.CompletedTask;

        public int InvocationCount { get; private set; }

        public async Task<BookRecognitionJobResult> RecognizeAsync(
            string sourcePhotoPath,
            string? language,
            CancellationToken cancellationToken)
        {
            InvocationCount++;
            await Handler(cancellationToken);
            return new BookRecognitionJobResult(sourcePhotoPath, [], []);
        }
    }
}
