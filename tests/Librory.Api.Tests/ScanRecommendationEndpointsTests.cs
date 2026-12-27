using System.Net;
using System.Net.Http.Json;
using Librory.Api.Contracts;
using Librory.Application.Recommendations;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Librory.Infrastructure.Recognition;
using Librory.Infrastructure.Recommendations;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Librory.Api.Tests;

public sealed class ScanRecommendationEndpointsTests : IAsyncLifetime
{
    private readonly FakeAi _ai = new();
    private ApiFactory _database = null!;
    private WebApplicationFactory<Program> _factory = null!;

    public async Task InitializeAsync()
    {
        _database = await ApiFactory.CreateAsync();

        // Tests run the processor themselves, so that they control when jobs run.
        _factory = _database.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Remove(services.Single(service => service.ImplementationType == typeof(RecommendationJobHostedService)));
            services.RemoveAll<IBookVisionChatClientFactory>();
            services.AddSingleton<IBookVisionChatClientFactory>(_ai);
        }));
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

        await UpdateJobAsync(set => set.SetProperty(x => x.LeaseExpiresAt, DateTimeOffset.UtcNow));
        await RunJobsAsync();
        Assert.Equal(ScanRecommendationStatus.Ready, (await GetAsync(client, session)).Status);

        // A second job is interrupted on every attempt.
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "Poetry" } });
        await StartAsync(client, session);
        for (var remaining = RecommendationJob.MaxAttempts; remaining > 0; remaining--)
        {
            await InterruptAsync(DateTimeOffset.UtcNow - (remaining * RecommendationJob.LeaseDuration));
        }

        await RunJobsAsync();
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
        slowAttempt.TryStartAttempt(DateTimeOffset.UtcNow - RecommendationJob.LeaseDuration);
        await db.SaveChangesAsync();

        await InterruptAsync();

        slowAttempt.Complete("[]", DateTimeOffset.UtcNow);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Ai_adds_genres_and_a_reason_that_book_data_lacks()
    {
        using var client = CreateClient();
        await LoginAsync(client, "Mia");
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "奇幻" }, excludedGenres = new[] { "Horror" }, preferenceNotes = "Secret" });
        _ai.Answer = Books(
            """{"id":1,"genres":["奇幻","Made up"],"fit":0.9,"reasonEnglish":"A girl with magic powers.","reasonChinese":"主角是一个有魔力的女孩。"}""",
            """{"id":2,"genres":["Horror"],"fit":1,"reasonEnglish":"Great.","reasonChinese":"很好。"}""",
            """{"id":3,"fit":null}""",
            """{"id":99,"fit":1}""");
        // The answers above use the order of the request, which follows the recognition rank.
        var session = await CreateSessionAsync(
            client,
            Candidate("Matilda", null, "Fiction") with { RecognitionRank = 3 },
            Candidate("Scary", null, "Fiction") with { RecognitionRank = 2 },
            Candidate("Unknown") with { RecognitionRank = 1 });

        await StartAsync(client, session);
        await RunJobsAsync();

        var response = await GetAsync(client, session);
        Assert.Equal(ScanRecommendationStatus.Ready, response.Status);
        var results = session.Candidates.OrderByDescending(candidate => candidate.RecognitionRank)
            .Select(candidate => response.Results.Single(result => result.CandidateId == candidate.Id)).ToList();
        Assert.Equal((0.825m, RecommendationStrength.Strong), (results[0].Score, results[0].Strength));
        Assert.Equal(new RecommendationReasonResponse(RecommendationReasonCode.FavoriteGenre, "Fantasy"), Assert.Single(results[0].Reasons));
        Assert.Equal(new RecommendationExplanationResponse("A girl with magic powers.", "主角是一个有魔力的女孩。"), results[0].Explanation);
        Assert.Equal((RecommendationStrength.Weak, null), (results[1].Strength, results[1].Explanation));
        Assert.Null(results[2].Score);

        // Names never leave the server, and notes need the owner's consent.
        var request = Assert.Single(_ai.Requests);
        Assert.Contains("Matilda", request);
        Assert.DoesNotContain("Mia", request);
        Assert.DoesNotContain("Reading Family", request);
        Assert.DoesNotContain("Secret", request);
    }

    [Fact]
    public async Task Text_from_private_notes_is_shown_only_to_their_owner()
    {
        using var ownerClient = CreateClient();
        using var otherClient = CreateClient();
        await LoginAsync(otherClient, "Admin");
        await LoginAsync(ownerClient, "Mia");
        await SavePreferencesAsync(ownerClient, new { preferenceNotes = "Loves dragons", sendPrivateNotesToAi = true });
        _ai.Answer = Books("""{"id":1,"fit":0.9,"reasonEnglish":"It has dragons.","reasonChinese":"书里有龙。"}""");
        var session = await CreateSessionAsync(ownerClient, Candidate("Eragon"));
        await StartAsync(ownerClient, session);
        await RunJobsAsync();

        Assert.Contains("Loves dragons", Assert.Single(_ai.Requests));
        Assert.Equal("It has dragons.", Assert.Single((await GetAsync(ownerClient, session)).Results).Explanation?.English);
        var other = Assert.Single((await GetAsync(otherClient, session)).Results);
        Assert.Null(other.Explanation);
        Assert.Equal(RecommendationReasonCode.OverallPreferences, Assert.Single(other.Reasons).Code);

        // Withdrawing consent makes the result outdated at once, and notes alone no longer count.
        await SavePreferencesAsync(ownerClient, new { sendPrivateNotesToAi = false });
        Assert.Equal(ScanRecommendationStatus.NoPreferences, (await GetAsync(ownerClient, session)).Status);
        await SavePreferencesAsync(ownerClient, new { favoriteGenres = new[] { "Fantasy" } });
        Assert.Empty((await GetAsync(ownerClient, session)).Results);

        // A page from an earlier version sends the old field, whose label did not mention AI. That is not consent.
        await SavePreferencesAsync(ownerClient, new { usePrivateNotesInFamilyRecommendations = true });
        await StartAsync(ownerClient, session);
        await RunJobsAsync();
        Assert.Equal(2, _ai.Requests.Count);
        Assert.DoesNotContain("Loves dragons", _ai.Requests[1]);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"books":[{"id":1,"fit":1.5}]}""")]
    [InlineData(null)]
    public async Task Rules_are_used_when_ai_fails_and_ai_is_asked_again_later(string? answer)
    {
        using var client = CreateClient();
        await LoginAsync(client, "Mia");
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "Fantasy" } });
        _ai.Handler = _ => answer is null ? throw new HttpRequestException("Unavailable") : Task.FromResult(answer);
        var session = await CreateSessionAsync(client, Candidate("Matilda", null, "Fantasy"));
        await StartAsync(client, session);
        await RunJobsAsync();

        var response = await GetAsync(client, session);
        Assert.Equal(ScanRecommendationStatus.Ready, response.Status);
        Assert.Equal(0.75m, Assert.Single(response.Results).Score);

        // Opening the scan again soon does not repeat the request.
        Assert.Equal(ScanRecommendationStatus.Ready, (await StartAsync(client, session)).Status);

        _ai.Answer = Books("""{"id":1,"fit":1}""");
        await UpdateJobAsync(set => set.SetProperty(x => x.UpdatedAt, DateTimeOffset.UtcNow - ScanRecommendationService.AiRetryDelay));
        var retry = await StartAsync(client, session);
        Assert.Equal((ScanRecommendationStatus.Running, 1), (retry.Status, retry.Results.Count));
        await RunJobsAsync();
        Assert.Equal(0.875m, Assert.Single((await GetAsync(client, session)).Results).Score);
        Assert.Equal(ScanRecommendationStatus.Ready, (await StartAsync(client, session)).Status);
    }

    [Fact]
    public async Task Correcting_one_book_asks_ai_only_about_that_book()
    {
        using var client = CreateClient();
        await LoginAsync(client, "Mia");
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "Fantasy" } });
        _ai.Answer = Books("""{"id":1,"fit":0.9}""", """{"id":2,"fit":0.9}""");
        var session = await CreateSessionAsync(client, Candidate("Matilda"), Candidate("Dune"));
        await StartAsync(client, session);
        await RunJobsAsync();

        (await client.PutAsJsonAsync($"{Path(session)}/candidates/{session.Candidates[0].Id}", Candidate("Emma"))).EnsureSuccessStatusCode();
        await StartAsync(client, session);
        await RunJobsAsync();

        Assert.Equal(2, _ai.Requests.Count);
        Assert.Contains("Emma", _ai.Requests[1]);
        Assert.DoesNotContain("Dune", _ai.Requests[1]);
        Assert.Equal(ScanRecommendationStatus.Ready, (await GetAsync(client, session)).Status);
    }

    [Fact]
    public async Task Changes_while_ai_works_are_not_covered_by_its_answer()
    {
        using var client = CreateClient();
        await LoginAsync(client, "Mia");
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "Fantasy" } });
        var session = await CreateSessionAsync(client, Candidate("Matilda", null, "Fantasy"), Candidate("Dune"));
        _ai.Handler = async _ =>
        {
            // The rules are already visible at this point.
            var progress = await GetAsync(client, session);
            Assert.Equal((ScanRecommendationStatus.Running, 2), (progress.Status, progress.Results.Count));

            (await client.PutAsJsonAsync($"{Path(session)}/candidates/{session.Candidates[0].Id}", Candidate("Emma"))).EnsureSuccessStatusCode();
            return Books("""{"id":1,"fit":0.9}""", """{"id":2,"fit":0.9}""");
        };
        await StartAsync(client, session);
        await RunJobsAsync();

        var response = await GetAsync(client, session);
        Assert.Equal(ScanRecommendationStatus.NotStarted, response.Status);
        Assert.Equal(session.Candidates[1].Id, Assert.Single(response.Results).CandidateId);
    }

    [Fact]
    public async Task A_shutdown_during_an_ai_request_queues_the_job_again()
    {
        using var client = CreateClient();
        await LoginAsync(client, "Mia");
        await SavePreferencesAsync(client, new { favoriteGenres = new[] { "Fantasy" } });
        var session = await CreateSessionAsync(client, Candidate("Matilda"));
        await StartAsync(client, session);

        using var shutdown = new CancellationTokenSource();
        _ai.Handler = async token =>
        {
            await shutdown.CancelAsync();
            token.ThrowIfCancellationRequested();
            return Books();
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunJobsAsync(shutdown.Token));

        _ai.Answer = Books("""{"id":1,"fit":0.9}""");
        await RunJobsAsync();
        Assert.Equal(ScanRecommendationStatus.Ready, (await GetAsync(client, session)).Status);
    }

    private static string Books(params string[] books) => $$"""{"books":[{{string.Join(',', books)}}]}""";

    private async Task RunJobsAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RecommendationJobProcessor>()
            .ProcessJobsAsync(cancellationToken);
    }

    private async Task UpdateJobAsync(Action<UpdateSettersBuilder<RecommendationJob>> update)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LibroryDbContext>().RecommendationJobs.ExecuteUpdateAsync(update);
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

    /// <summary>Behaves as an unconfigured service until a test sets an answer.</summary>
    private sealed class FakeAi : IBookVisionChatClientFactory, IChatClient
    {
        public Func<CancellationToken, Task<string>>? Handler { get; set; }

        public string Answer
        {
            set => Handler = _ => Task.FromResult(value);
        }

        public List<string> Requests { get; } = [];

        public IChatClient? CreateChatClient() => Handler is null ? null : this;

        public async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Requests.Add(string.Concat(messages.Select(message => message.Text)));
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, await Handler!(cancellationToken)));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
