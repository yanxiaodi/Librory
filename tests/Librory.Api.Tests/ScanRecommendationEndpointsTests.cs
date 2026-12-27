using System.Net;
using System.Net.Http.Json;
using Librory.Api.Contracts;
using Librory.Application.Recommendations;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Librory.Infrastructure.Recommendations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Librory.Api.Tests;

public sealed class ScanRecommendationEndpointsTests : IAsyncLifetime
{
    private ApiFactory _database = null!;
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        _database = await ApiFactory.CreateAsync();

        // Tests run the processor themselves, so that they control when jobs run.
        _factory = _database.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Remove(services.Single(service => service.ImplementationType == typeof(RecommendationJobHostedService)))));
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _database.DisposeAsync();
    }

    [Fact]
    public async Task A_scan_gets_saved_scores_with_reasons()
    {
        using var client = CreateClient();
        await LoginAsync(client, "Mia");
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "奇幻" }, excludedAuthors = new[] { "Someone Else" } });
        var session = await CreateSessionAsync(
            client,
            Candidate("Matilda", "Roald Dahl", "Juvenile Fiction / Fantasy & Magic"),
            Candidate("Other", "Someone Else", "Fantasy"),
            Candidate("Unknown"));

        Assert.Equal(ScanRecommendationStatus.NotStarted, (await GetAsync(client, session)).Status);
        Assert.Equal(ScanRecommendationStatus.Running, (await StartAsync(client, session)).Status);
        Assert.Equal(ScanRecommendationStatus.Running, (await StartAsync(client, session)).Status);
        await RunJobsAsync();

        var response = await GetAsync(client, session);

        Assert.Equal(ScanRecommendationStatus.Ready, response.Status);
        var results = response.Results.ToDictionary(result => result.CandidateId);
        var matilda = results[session.Candidates[0].Id];
        Assert.Equal((0.75m, RecommendationStrength.Strong), (matilda.Score, matilda.Strength));
        Assert.Equal(new RecommendationReasonResponse(RecommendationReasonCode.FavoriteGenre, "Fantasy"), Assert.Single(matilda.Reasons));
        Assert.Equal(RecommendationStrength.Weak, results[session.Candidates[1].Id].Strength);
        Assert.Null(results[session.Candidates[2].Id].Score);

        // Nothing changed, so starting again returns the saved results.
        Assert.Equal(ScanRecommendationStatus.Ready, (await StartAsync(client, session)).Status);
    }

    [Fact]
    public async Task Corrections_and_new_preferences_make_results_outdated()
    {
        using var client = CreateClient();
        await LoginAsync(client, "Mia");
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "Fantasy" } });
        var session = await CreateSessionAsync(client, Candidate("Matilda", null, "Fantasy"), Candidate("Dune", null, "Science Fiction"));
        await StartAsync(client, session);
        await RunJobsAsync();

        var correction = Candidate("Matilda", null, "Poetry");
        (await client.PutAsJsonAsync($"{Path(session)}/candidates/{session.Candidates[0].Id}", correction)).EnsureSuccessStatusCode();

        var corrected = await GetAsync(client, session);
        Assert.Equal(ScanRecommendationStatus.NotStarted, corrected.Status);
        Assert.Equal(session.Candidates[1].Id, Assert.Single(corrected.Results).CandidateId);

        Assert.Equal(ScanRecommendationStatus.Running, (await StartAsync(client, session)).Status);
        await RunJobsAsync();
        Assert.Equal(ScanRecommendationStatus.Ready, (await GetAsync(client, session)).Status);

        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "Science Fiction" } });
        var changed = await GetAsync(client, session);
        Assert.Equal(ScanRecommendationStatus.NotStarted, changed.Status);
        Assert.Empty(changed.Results);
    }

    [Fact]
    public async Task Removed_and_purchased_books_have_no_result()
    {
        using var client = CreateClient();
        var member = await LoginAsync(client, "Mia");
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "Fantasy" } });
        var session = await CreateSessionAsync(
            client, Candidate("Matilda", null, "Fantasy"), Candidate("Dune", null, "Fantasy"), Candidate("Emma", null, "Fantasy"));
        await StartAsync(client, session);
        await RunJobsAsync();

        (await client.DeleteAsync($"{Path(session)}/candidates/{session.Candidates[0].Id}")).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"{Path(session)}/candidates/{session.Candidates[1].Id}/purchase", new
        {
            purchaseRequestId = Guid.NewGuid(),
            ownerMemberId = member.MemberId,
            manualTitle = "Dune",
        })).EnsureSuccessStatusCode();

        var response = await GetAsync(client, session);
        Assert.Equal(ScanRecommendationStatus.Ready, response.Status);
        Assert.Equal(session.Candidates[2].Id, Assert.Single(response.Results).CandidateId);
    }

    [Fact]
    public async Task A_member_without_usable_preferences_gets_no_scores()
    {
        using var client = CreateClient();
        await LoginAsync(client, "Mia");
        var session = await CreateSessionAsync(client, Candidate("Matilda", null, "Fantasy"));

        Assert.Equal(ScanRecommendationStatus.NoPreferences, (await StartAsync(client, session)).Status);

        await SavePreferencesAsync(client, new { preferenceNotes = "Likes dragons" });
        Assert.Equal(ScanRecommendationStatus.NoPreferences, (await StartAsync(client, session)).Status);
    }

    [Theory]
    [InlineData(ProfileVisibility.Private, true)]
    [InlineData(ProfileVisibility.Family, false)]
    public async Task Results_from_an_unshared_profile_are_shown_only_to_its_owner(ProfileVisibility visibility, bool share)
    {
        using var ownerClient = CreateClient();
        using var otherClient = CreateClient();
        await LoginAsync(otherClient, "Admin");
        await LoginAsync(ownerClient, "Mia");
        await SavePreferencesAsync(ownerClient, new
        {
            favoriteGenres = new[] { "Fantasy" },
            profileVisibility = visibility,
            useInFamilyRecommendations = share,
        });
        var session = await CreateSessionAsync(ownerClient, Candidate("Matilda", null, "Fantasy"));
        await StartAsync(ownerClient, session);
        await RunJobsAsync();

        Assert.Single((await GetAsync(ownerClient, session)).Results);
        foreach (var response in new[] { await GetAsync(otherClient, session), await StartAsync(otherClient, session) })
        {
            Assert.Equal(ScanRecommendationStatus.ProfileNotAllowed, response.Status);
            Assert.Empty(response.Results);
        }
    }

    [Fact]
    public async Task Expired_sessions_and_other_families_get_not_found()
    {
        using var client = CreateClient();
        using var strangerClient = CreateClient();
        await LoginAsync(client, "Mia");
        await LoginAsync(strangerClient, "Stranger", "Other Family");
        var session = await CreateSessionAsync(client, Candidate("Matilda"));

        await AssertNotFoundAsync(strangerClient, session);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
            await db.ScanSessions.ExecuteUpdateAsync(set => set.SetProperty(x => x.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        await AssertNotFoundAsync(client, session);
    }

    [Fact]
    public async Task An_interrupted_job_is_retried_and_then_fails()
    {
        using var client = CreateClient();
        await LoginAsync(client, "Mia");
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "Fantasy" } });
        var session = await CreateSessionAsync(client, Candidate("Matilda", null, "Fantasy"));
        await StartAsync(client, session);

        await InterruptAsync();
        await RunJobsAsync();
        Assert.Equal(ScanRecommendationStatus.Running, (await GetAsync(client, session)).Status);

        await RunJobsAsync(DateTimeOffset.UtcNow + RecommendationJob.LeaseDuration);
        Assert.Equal(ScanRecommendationStatus.Ready, (await GetAsync(client, session)).Status);

        // A second job is interrupted on every attempt.
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "Poetry" } });
        await StartAsync(client, session);
        var time = DateTimeOffset.UtcNow;
        for (var attempt = 0; attempt < RecommendationJob.MaxAttempts; attempt++)
        {
            await InterruptAsync(time);
            time += RecommendationJob.LeaseDuration;
        }

        await RunJobsAsync(time);
        Assert.Equal(ScanRecommendationStatus.Failed, (await GetAsync(client, session)).Status);

        // The person can try again.
        Assert.Equal(ScanRecommendationStatus.Running, (await StartAsync(client, session)).Status);
        await RunJobsAsync();
        Assert.Equal(ScanRecommendationStatus.Ready, (await GetAsync(client, session)).Status);
    }

    [Fact]
    public async Task An_attempt_that_lost_its_lease_cannot_save()
    {
        using var client = CreateClient();
        await LoginAsync(client, "Mia");
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "Fantasy" } });
        await StartAsync(client, await CreateSessionAsync(client, Candidate("Matilda")));

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
        var slowAttempt = await db.RecommendationJobs.SingleAsync();
        slowAttempt.TryStartAttempt(DateTimeOffset.UtcNow);
        await db.SaveChangesAsync();

        await InterruptAsync(DateTimeOffset.UtcNow + RecommendationJob.LeaseDuration);

        slowAttempt.Complete("[]", DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
    }

    private async Task RunJobsAsync(DateTimeOffset? now = null)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RecommendationJobProcessor>()
            .ProcessJobsAsync(now ?? DateTimeOffset.UtcNow, CancellationToken.None);
    }

    /// <summary>Starts an attempt and leaves it unfinished, as when the API stops.</summary>
    private async Task InterruptAsync(DateTimeOffset? now = null)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
        Assert.True((await db.RecommendationJobs.SingleAsync()).TryStartAttempt(now ?? DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
    }

    private HttpClient CreateClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    private static string Path(ScanSessionResponse session) => $"/api/family/current/scan-sessions/{session.ScanSessionId}";

    private static CreateScanCandidateRequest Candidate(string title, string? author = null, string? category = null) =>
        new(title, "High", author, MetadataMatches:
        [
            new("GoogleBooks", title, title, null, author is null ? [] : [author], null, null, null, null, null, null, null, null,
                category is null ? null : [category]),
        ]);

    private static async Task<DevLoginResponse> LoginAsync(HttpClient client, string member, string family = "Reading Family")
    {
        var response = await client.PostAsJsonAsync("/dev/auth/login", new DevLoginRequest(family, member, PreferredLanguage.English));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DevLoginResponse>())!;
    }

    private static async Task SavePreferencesAsync(HttpClient client, object preferences) =>
        (await client.PutAsJsonAsync("/api/family/current/recommendation-profile", preferences)).EnsureSuccessStatusCode();

    private static async Task<ScanSessionResponse> CreateSessionAsync(HttpClient client, params CreateScanCandidateRequest[] candidates)
    {
        var recognitionJobId = await client.UploadRecognitionPhotoAsync();
        var response = await client.PostAsJsonAsync("/api/family/current/scan-sessions", new { recognitionJobId, candidates });
        response.EnsureSuccessStatusCode();
        var session = (await response.Content.ReadFromJsonAsync<ScanSessionResponse>())!;
        return session with
        {
            Candidates = candidates.Select(candidate => session.Candidates.Single(x => x.DisplayTitle == candidate.DisplayTitle)).ToList(),
        };
    }

    private static async Task<ScanRecommendationsResponse> GetAsync(HttpClient client, ScanSessionResponse session) =>
        (await client.GetFromJsonAsync<ScanRecommendationsResponse>($"{Path(session)}/recommendations"))!;

    private static async Task<ScanRecommendationsResponse> StartAsync(HttpClient client, ScanSessionResponse session)
    {
        var response = await client.PostAsync($"{Path(session)}/recommendations", content: null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ScanRecommendationsResponse>())!;
    }

    private static async Task AssertNotFoundAsync(HttpClient client, ScanSessionResponse session)
    {
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Path(session)}/recommendations")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"{Path(session)}/recommendations", null)).StatusCode);
    }
}
