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

public sealed class MemberAccessTests
{
    [Fact]
    public async Task A_deactivated_member_loses_access_until_reactivated()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var adminClient = CreateClient(factory);
        using var memberClient = CreateClient(factory);
        await LoginAsync(adminClient, "Admin");
        var member = await LoginAsync(memberClient, "Reader");

        await PostAsync(adminClient, $"/api/family/current/members/{member.MemberId}/deactivate", HttpStatusCode.OK);

        string[] paths =
        [
            "/api/family/current",
            "/api/family/current/members",
            "/api/family/current/wishlist",
            $"/api/book-works/{Guid.NewGuid()}",
        ];
        foreach (var path in paths)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await memberClient.GetAsync(path)).StatusCode);
        }

        await PostAsync(adminClient, $"/api/family/current/members/{member.MemberId}/reactivate", HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.OK, (await memberClient.GetAsync("/api/family/current")).StatusCode);
    }

    [Fact]
    public async Task The_last_active_admin_cannot_step_down()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var admin = await LoginAsync(client, "Admin");

        var demote = await client.PatchAsJsonAsync(
            $"/api/family/current/members/{admin.MemberId}",
            new { displayName = "Renamed", role = MemberRole.Member });

        Assert.Equal(HttpStatusCode.Conflict, demote.StatusCode);
        await PostAsync(client, $"/api/family/current/members/{admin.MemberId}/deactivate", HttpStatusCode.Conflict);

        var members = await client.GetFromJsonAsync<FamilyMemberResponse[]>("/api/family/current/members");
        var stored = Assert.Single(members!);
        Assert.Equal("Admin", stored.DisplayName);
        Assert.Equal(MemberRole.Admin, stored.Role);
        Assert.True(stored.IsActive);
    }

    [Fact]
    public async Task Two_admins_removing_each_other_at_once_leave_one_admin()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var firstClient = CreateClient(factory);
        using var secondClient = CreateClient(factory);
        var first = await LoginAsync(firstClient, "First");
        var second = await LoginAsync(secondClient, "Second");

        await Task.WhenAll(
            firstClient.PostAsync($"/api/family/current/members/{second.MemberId}/deactivate", null),
            secondClient.PostAsync($"/api/family/current/members/{first.MemberId}/deactivate", null));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
        Assert.Equal(1, await db.Members.CountAsync(x => x.IsActive && x.Role == MemberRole.Admin));
    }

    private static HttpClient CreateClient(ApiFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    private static async Task<DevLoginResponse> LoginAsync(HttpClient client, string memberName)
    {
        var response = await client.PostAsJsonAsync(
            "/dev/auth/login",
            new DevLoginRequest("Access Family", memberName, PreferredLanguage.English));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DevLoginResponse>())!;
    }

    private static async Task PostAsync(HttpClient client, string path, HttpStatusCode expected) =>
        Assert.Equal(expected, (await client.PostAsync(path, content: null)).StatusCode);
}
