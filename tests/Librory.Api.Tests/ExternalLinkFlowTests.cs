using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Librory.Api.Contracts;
using Librory.Domain.Models;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.MicrosoftAccount;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Librory.Api.Tests;

/// <summary>Runs the real OAuth handlers, with only the provider's own servers replaced.</summary>
public sealed class ExternalLinkFlowTests
{
    [Fact]
    public async Task Linking_adds_the_provider_to_the_account_that_started_it()
    {
        await using var database = await ApiFactory.CreateAsync();
        await using var factory = WithFakeProviders(database);
        using var client = CreateClient(factory);
        await SignInAsync(client, "google", "alice");

        var callback = await ReturnFromProviderAsync(client, "microsoft", await StartAsync(client, "/auth/microsoft/link"), "alice-ms");

        Assert.Equal("/app/settings?signInMethod=linked", await FollowAsync(client, callback));
        Assert.Equal([ExternalIdentityProvider.Google, ExternalIdentityProvider.Microsoft], await ListProvidersAsync(client));
    }

    [Fact]
    public async Task Switching_accounts_before_the_callback_links_nothing()
    {
        await using var database = await ApiFactory.CreateAsync();
        await using var factory = WithFakeProviders(database);
        using var client = CreateClient(factory);
        await SignInAsync(client, "google", "alice");
        var state = await StartAsync(client, "/auth/microsoft/link");

        await client.PostAsync("/auth/logout", content: null);
        await SignInAsync(client, "google", "bob");
        var callback = await ReturnFromProviderAsync(client, "microsoft", state, "alice-ms");

        Assert.Equal("/app/settings?signInMethod=account_changed", await FollowAsync(client, callback));
        Assert.Equal([ExternalIdentityProvider.Google], await ListProvidersAsync(client));

        // The external cookie is gone, so repeating the callback has nothing to work with.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(callback)).StatusCode);
    }

    [Fact]
    public async Task Signing_out_before_the_callback_links_nothing_and_clears_the_external_cookie()
    {
        await using var database = await ApiFactory.CreateAsync();
        await using var factory = WithFakeProviders(database);
        using var client = CreateClient(factory);
        await SignInAsync(client, "google", "alice");
        var state = await StartAsync(client, "/auth/microsoft/link");

        await client.PostAsync("/auth/logout", content: null);
        var callback = await ReturnFromProviderAsync(client, "microsoft", state, "alice-ms");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(callback)).StatusCode);

        await SignInAsync(client, "google", "alice");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(callback)).StatusCode);
        Assert.Equal([ExternalIdentityProvider.Google], await ListProvidersAsync(client));
    }

    [Theory]
    [InlineData("/auth/microsoft/start", "/auth/microsoft/link/callback", "/app/settings?signInMethod=account_changed")]
    [InlineData("/auth/microsoft/link", "/auth/microsoft/callback", "/login?error=sign_in_failed")]
    [InlineData("/auth/microsoft/link", "/auth/google/link/callback", "/app/settings?signInMethod=account_changed")]
    public async Task A_flow_cannot_finish_at_a_callback_for_another_purpose_or_provider(
        string start,
        string callback,
        string expected)
    {
        await using var database = await ApiFactory.CreateAsync();
        await using var factory = WithFakeProviders(database);
        using var client = CreateClient(factory);
        await SignInAsync(client, "google", "alice");

        await ReturnFromProviderAsync(client, "microsoft", await StartAsync(client, start), "alice-ms");

        Assert.Equal(expected, await FollowAsync(client, callback));
        Assert.Equal([ExternalIdentityProvider.Google], await ListProvidersAsync(client));
    }

    private static WebApplicationFactory<Program> WithFakeProviders(ApiFactory factory) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Configure<GoogleOptions>("Google", options => options.Backchannel = new HttpClient(new FakeProvider()));
            services.Configure<MicrosoftAccountOptions>("Microsoft", options => options.Backchannel = new HttpClient(new FakeProvider()));
        }));

    private static HttpClient CreateClient(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = false,
        });

    private static async Task SignInAsync(HttpClient client, string provider, string subject)
    {
        var callback = await ReturnFromProviderAsync(client, provider, await StartAsync(client, $"/auth/{provider}/start"), subject);
        Assert.Equal("/app/home", await FollowAsync(client, callback));
    }

    private static async Task<string> StartAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return QueryHelpers.ParseQuery(response.Headers.Location!.Query)["state"].ToString();
    }

    private static Task<string> ReturnFromProviderAsync(HttpClient client, string provider, string state, string subject) =>
        FollowAsync(client, QueryHelpers.AddQueryString(
            $"/signin-{provider}",
            new Dictionary<string, string?> { ["code"] = subject, ["state"] = state }));

    private static async Task<string> FollowAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response.Headers.Location!.ToString();
    }

    private static async Task<ExternalIdentityProvider[]> ListProvidersAsync(HttpClient client)
    {
        var methods = await client.GetFromJsonAsync<SignInMethodResponse[]>("/api/account/sign-in-methods");
        return methods!.Select(x => x.Provider).ToArray();
    }

    /// <summary>Accepts any code and uses it as the access token, the subject and the start of the email.</summary>
    private sealed class FakeProvider : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            object body;
            if (request.Method == HttpMethod.Post)
            {
                var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync(cancellationToken));
                body = new { access_token = form["code"].ToString(), token_type = "Bearer" };
            }
            else
            {
                var subject = request.Headers.Authorization!.Parameter!;
                var email = $"{subject}@example.com";
                body = new { sub = subject, id = subject, name = subject, displayName = subject, email, mail = email };
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json") };
        }
    }
}
