using System.Text.Json;
using Librory.Domain.Models;
using Librory.Infrastructure.Recognition;
using Librory.Infrastructure.Recommendations;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Librory.Api.Tests;

public sealed class AgentBookRecommendationAdvisorTests
{
    private const string OneToTen = """{"books":[{"id":1,"fit":0.5},{"id":2,"fit":0.5},{"id":3},{"id":4},{"id":5},{"id":6},{"id":7},{"id":8},{"id":9},{"id":10}]}""";

    [Fact]
    public async Task Books_judged_before_a_timeout_are_kept()
    {
        var advisor = CreateAdvisor(async (request, token) =>
        {
            if (request > 1) await Task.Delay(Timeout.Infinite, token);
            return OneToTen;
        });
        advisor.Timeout = TimeSpan.FromMilliseconds(500);
        var candidates = CreateCandidates(12);

        var judgments = await advisor.JudgeAsync(CreateProfile(), candidates, CancellationToken.None);

        Assert.Equal(candidates.Take(10).Select(candidate => candidate.Id).Order(), judgments.Keys.Order());
    }

    [Theory]
    [InlineData("""{"id":1,"fit":1.5,"reasonEnglish":"Good.","reasonChinese":"很好。"}""")]
    [InlineData("""{"id":1,"youngestReader":12,"oldestReader":6}""")]
    [InlineData("""{"id":1,"youngestReader":-1}""")]
    [InlineData("""{"id":1,"genres":["Horror",null],"styles":["Fantasy"]}""")]
    [InlineData("""{"id":0,"fit":1},{"id":3,"fit":1},null""")]
    public async Task A_book_with_only_invalid_values_stays_unjudged(string books)
    {
        var advisor = CreateAdvisor((_, _) => Task.FromResult($$"""{"books":[{{books}},{"id":2,"fit":0.5}]}"""));
        var candidates = CreateCandidates(2);

        var judgments = await advisor.JudgeAsync(CreateProfile(), candidates, CancellationToken.None);

        Assert.Equal(candidates[1].Id, Assert.Single(judgments).Key);
    }

    [Fact]
    public async Task Valid_values_are_kept_without_the_invalid_ones()
    {
        var advisor = CreateAdvisor((_, _) => Task.FromResult(
            """{"books":[{"id":1,"fit":2},{"id":1,"fit":1.5,"genres":["Fantasy","Horror"],"youngestReader":-1},{"id":1,"fit":1}]}"""));

        var judgment = Assert.Single(await advisor.JudgeAsync(CreateProfile(), CreateCandidates(1), CancellationToken.None)).Value;

        Assert.Equal(["Fantasy"], judgment.Genres);
        Assert.Equal((null, null), (judgment.YoungestReader, judgment.Fit));
    }

    [Theory]
    [InlineData("""{"id":1},{"id":1,"fit":1}""")]
    [InlineData("""{"id":1,"genres":[],"styles":[],"fit":null,"reasonEnglish":"Unknown book."}""")]
    public async Task An_answer_that_the_book_cannot_be_judged_is_final(string books)
    {
        var advisor = CreateAdvisor((_, _) => Task.FromResult($$"""{"books":[{{books}}]}"""));

        var judgment = Assert.Single(await advisor.JudgeAsync(CreateProfile(), CreateCandidates(1), CancellationToken.None)).Value;

        Assert.Empty(judgment.Genres);
        Assert.Empty(judgment.Styles);
        Assert.Equal((null, null, null, null), (judgment.YoungestReader, judgment.OldestReader, judgment.Fit, judgment.Explanation));
    }

    [Theory]
    [InlineData("Good.", null)]
    [InlineData("Good.", "Good.")]
    [InlineData(" ", "很好。")]
    public async Task An_explanation_needs_both_languages(string english, string? chinese)
    {
        var book = JsonSerializer.Serialize(new { id = 1, fit = 0.9, reasonEnglish = english, reasonChinese = chinese });
        var advisor = CreateAdvisor((_, _) => Task.FromResult($$"""{"books":[{{book}}]}"""));

        var judgment = Assert.Single(await advisor.JudgeAsync(CreateProfile(), CreateCandidates(1), CancellationToken.None)).Value;

        Assert.Equal(0.9m, judgment.Fit);
        Assert.Null(judgment.Explanation);
    }

    private static RecommendationProfile CreateProfile() =>
        RecommendationProfile.Create(Family.Create("The Yans").AddMember("Mia"), favoriteGenres: ["Fantasy"]);

    private static List<ScanCandidate> CreateCandidates(int count) =>
        Enumerable.Range(1, count).Select(number => ScanCandidate.Create($"Book {number}", "High")).ToList();

    private static AgentBookRecommendationAdvisor CreateAdvisor(Func<int, CancellationToken, Task<string>> answer) =>
        new(
            new FakeChatClient(answer),
            Options.Create(new AgentFrameworkOptions { DeploymentName = "model" }),
            NullLogger<AgentBookRecommendationAdvisor>.Instance);

    private sealed class FakeChatClient(Func<int, CancellationToken, Task<string>> answer) : IBookVisionChatClientFactory, IChatClient
    {
        private int _requests;

        public IChatClient CreateChatClient() => this;

        public async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            new(new ChatMessage(ChatRole.Assistant, await answer(++_requests, cancellationToken)));

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
