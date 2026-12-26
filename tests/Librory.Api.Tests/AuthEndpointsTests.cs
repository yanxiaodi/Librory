using System.Net;
using System.Net.Http.Json;
using Librory.Api.Contracts;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Librory.Api.Tests;

public sealed class AuthEndpointsTests
{
    [Fact]
    public async Task Google_login_redirects_and_issues_the_app_cookie()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            AllowAutoRedirect = false,
        });

        var start = await client.GetAsync("/auth/google/start");
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);

        var callbackRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/google/callback");
        callbackRequest.Headers.Add("X-Test-Provider-Subject", "google-subject-123");
        callbackRequest.Headers.Add("X-Test-Provider-Email", "alice@example.com");
        callbackRequest.Headers.Add("X-Test-Provider-Name", "Alice");

        var callback = await client.SendAsync(callbackRequest);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.EndsWith("/app/home", callback.Headers.Location!.ToString());

        var current = await client.GetAsync("/api/family/current");
        current.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Microsoft_login_redirects_and_issues_the_app_cookie()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            AllowAutoRedirect = false,
        });

        var start = await client.GetAsync("/auth/microsoft/start");
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);

        var callbackRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/microsoft/callback");
        callbackRequest.Headers.Add("X-Test-Provider-Subject", "microsoft-subject-456");
        callbackRequest.Headers.Add("X-Test-Provider-Email", "bob@example.com");
        callbackRequest.Headers.Add("X-Test-Provider-Name", "Bob");

        var callback = await client.SendAsync(callbackRequest);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.EndsWith("/app/home", callback.Headers.Location!.ToString());

        var current = await client.GetAsync("/api/family/current");
        current.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Logout_clears_the_app_auth_cookie()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            AllowAutoRedirect = false,
        });

        var callbackRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/google/callback");
        callbackRequest.Headers.Add("X-Test-Provider-Subject", "google-subject-789");
        callbackRequest.Headers.Add("X-Test-Provider-Email", "carol@example.com");
        callbackRequest.Headers.Add("X-Test-Provider-Name", "Carol");

        var callback = await client.SendAsync(callbackRequest);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

        var logout = await client.PostAsync("/auth/logout", content: null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var response = await client.GetAsync("/api/family/current");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Callback_without_provider_subject_returns_unauthorized()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true,
            AllowAutoRedirect = false,
        });

        var callbackRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/google/callback");
        callbackRequest.Headers.Add("X-Test-Provider-Email", "alice@example.com");
        callbackRequest.Headers.Add("X-Test-Provider-Name", "Alice");

        var callback = await client.SendAsync(callbackRequest);

        Assert.Equal(HttpStatusCode.Unauthorized, callback.StatusCode);
    }

    [Fact]
    public async Task Callback_preserves_a_safe_local_return_url()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var callbackRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/google/callback?returnUrl=%2Ffamily-invitations%2Ftoken");
        callbackRequest.Headers.Add("X-Test-Provider-Subject", "google-subject-return-url");
        callbackRequest.Headers.Add("X-Test-Provider-Email", "invitee@example.com");
        callbackRequest.Headers.Add("X-Test-Provider-Name", "Invitee");

        var callback = await client.SendAsync(callbackRequest);

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal("/family-invitations/token", callback.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData("librory_language=zh", PreferredLanguage.Chinese)]
    [InlineData("librory_language=en", PreferredLanguage.English)]
    [InlineData("librory_language=xx", PreferredLanguage.English)]
    [InlineData(null, PreferredLanguage.English)]
    public async Task First_login_starts_in_the_language_of_the_login_page(string? cookie, PreferredLanguage expected)
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = false,
            AllowAutoRedirect = false,
        });

        var callbackRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/google/callback");
        callbackRequest.Headers.Add("X-Test-Provider-Subject", "google-subject-language");
        callbackRequest.Headers.Add("X-Test-Provider-Email", "mei@example.com");
        callbackRequest.Headers.Add("X-Test-Provider-Name", "Mei");
        if (cookie is not null) callbackRequest.Headers.Add("Cookie", cookie);

        var callback = await client.SendAsync(callbackRequest);

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
        Assert.Equal(expected, (await db.Members.SingleAsync()).PreferredLanguage);
    }

    [Fact]
    public async Task Callback_rejects_an_external_return_url()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var callbackRequest = new HttpRequestMessage(HttpMethod.Get, "/auth/google/callback?returnUrl=https%3A%2F%2Fevil.example");
        callbackRequest.Headers.Add("X-Test-Provider-Subject", "google-subject-unsafe-url");
        callbackRequest.Headers.Add("X-Test-Provider-Email", "invitee@example.com");
        callbackRequest.Headers.Add("X-Test-Provider-Name", "Invitee");

        var callback = await client.SendAsync(callbackRequest);

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal("/app/home", callback.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Two_people_with_the_same_name_can_both_sign_up()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var first = CreateClient(factory);
        using var second = CreateClient(factory);

        Assert.Equal("/app/home", await CallbackAsync(first, "google", "subject-1", "wei1@example.com", "Wei Zhang"));
        Assert.Equal("/app/home", await CallbackAsync(second, "google", "subject-2", "wei2@example.com", "Wei Zhang"));

        var firstFamily = await first.GetFromJsonAsync<CurrentFamilyResponse>("/api/family/current");
        var secondFamily = await second.GetFromJsonAsync<CurrentFamilyResponse>("/api/family/current");
        Assert.Equal(firstFamily!.FamilyName, secondFamily!.FamilyName);
        Assert.NotEqual(firstFamily.FamilyId, secondFamily.FamilyId);
    }

    [Fact]
    public async Task A_second_provider_with_the_same_email_is_explained_then_works_after_linking()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        using var otherBrowser = CreateClient(factory);
        await CallbackAsync(client, "google", "google-alice", "alice@example.com", "Alice");

        Assert.Equal(
            "/login?error=email_in_use",
            await CallbackAsync(otherBrowser, "microsoft", "microsoft-alice", "Alice@Example.com", "Alice"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherBrowser.GetAsync("/api/family/current")).StatusCode);

        Assert.Equal(
            "/app/settings?signInMethod=linked",
            await CallbackAsync(client, "microsoft", "microsoft-alice", "alice@example.com", "Alice", link: true));
        Assert.Equal("/app/home", await CallbackAsync(otherBrowser, "microsoft", "microsoft-alice", "alice@example.com", "Alice"));

        var original = await client.GetFromJsonAsync<CurrentFamilyResponse>("/api/family/current");
        var linked = await otherBrowser.GetFromJsonAsync<CurrentFamilyResponse>("/api/family/current");
        Assert.Equal(original!.MemberId, linked!.MemberId);

        var methods = await client.GetFromJsonAsync<SignInMethodResponse[]>("/api/account/sign-in-methods");
        Assert.Equal(
            [ExternalIdentityProvider.Google, ExternalIdentityProvider.Microsoft],
            methods!.Select(x => x.Provider));
    }

    [Fact]
    public async Task An_identity_of_another_account_cannot_be_linked()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var alice = CreateClient(factory);
        using var bob = CreateClient(factory);
        await CallbackAsync(alice, "google", "google-alice", "alice@example.com", "Alice");
        await CallbackAsync(bob, "microsoft", "microsoft-bob", "bob@example.com", "Bob");

        Assert.Equal(
            "/app/settings?signInMethod=in_use",
            await CallbackAsync(alice, "microsoft", "microsoft-bob", "bob@example.com", "Bob", link: true));
        Assert.Single((await alice.GetFromJsonAsync<SignInMethodResponse[]>("/api/account/sign-in-methods"))!);
    }

    [Theory]
    [InlineData("/auth/google/link")]
    [InlineData("/auth/google/link/callback")]
    [InlineData("/api/account/sign-in-methods")]
    public async Task Linking_requires_a_signed_in_account(string path)
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
    }

    private static HttpClient CreateClient(ApiFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false });

    private static async Task<string> CallbackAsync(
        HttpClient client,
        string provider,
        string subject,
        string email,
        string name,
        bool link = false)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/auth/{provider}/{(link ? "link/" : "")}callback");
        request.Headers.Add("X-Test-Provider-Subject", subject);
        request.Headers.Add("X-Test-Provider-Email", email);
        request.Headers.Add("X-Test-Provider-Name", name);

        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return response.Headers.Location!.ToString();
    }
}
