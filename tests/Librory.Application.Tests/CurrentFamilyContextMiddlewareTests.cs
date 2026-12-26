using System.Security.Claims;
using Librory.Application.Families;
using Librory.Domain.Models;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Librory.Application.Tests;

public class CurrentFamilyContextMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_uses_the_stored_role_and_language_instead_of_the_claims()
    {
        var familyId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var memberships = new StubMembershipReader(
            new CurrentFamilyContext(familyId, memberId, MemberRole.Member, PreferredLanguage.Chinese));
        var accessor = new CurrentFamilyContextAccessor();
        var middleware = new CurrentFamilyContextMiddleware(_ => Task.CompletedTask);
        var context = new DefaultHttpContext
        {
            User = BuildPrincipal(familyId, memberId, MemberRole.Admin, PreferredLanguage.English),
        };

        await middleware.InvokeAsync(context, accessor, memberships);

        Assert.NotNull(accessor.Current);
        Assert.Equal(familyId, accessor.Current!.FamilyId);
        Assert.Equal(memberId, accessor.Current.MemberId);
        Assert.Equal(MemberRole.Member, accessor.Current.MemberRole);
        Assert.Equal(PreferredLanguage.Chinese, accessor.Current.PreferredLanguage);
    }

    [Fact]
    public async Task InvokeAsync_signs_out_a_member_without_an_active_membership()
    {
        var memberships = new StubMembershipReader(null);
        var accessor = new CurrentFamilyContextAccessor();
        var middleware = new CurrentFamilyContextMiddleware(_ => Task.CompletedTask);
        var context = new DefaultHttpContext
        {
            User = BuildPrincipal(Guid.NewGuid(), Guid.NewGuid(), MemberRole.Admin, PreferredLanguage.English),
        };

        await middleware.InvokeAsync(context, accessor, memberships);

        Assert.Null(accessor.Current);
        Assert.False(context.User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task InvokeAsync_clears_accessor_when_user_cannot_be_resolved()
    {
        var memberships = new StubMembershipReader(null);
        var accessor = new CurrentFamilyContextAccessor
        {
            Current = new CurrentFamilyContext(
                Guid.NewGuid(),
                Guid.NewGuid(),
                MemberRole.Admin,
                PreferredLanguage.Chinese),
        };

        var middleware = new CurrentFamilyContextMiddleware(_ => Task.CompletedTask);
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity()),
        };

        await middleware.InvokeAsync(context, accessor, memberships);

        Assert.Null(accessor.Current);
    }

    private static ClaimsPrincipal BuildPrincipal(
        Guid familyId,
        Guid memberId,
        MemberRole memberRole,
        PreferredLanguage preferredLanguage)
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(CurrentFamilyContextClaimTypes.FamilyId, familyId.ToString()),
            new Claim(CurrentFamilyContextClaimTypes.MemberId, memberId.ToString()),
            new Claim(CurrentFamilyContextClaimTypes.MemberRole, memberRole.ToString()),
            new Claim(CurrentFamilyContextClaimTypes.PreferredLanguage, preferredLanguage.ToString()),
        }, authenticationType: "test");

        return new ClaimsPrincipal(identity);
    }

    private sealed class StubMembershipReader(CurrentFamilyContext? membership) : IActiveMembershipReader
    {
        public Task<CurrentFamilyContext?> FindAsync(Guid familyId, Guid memberId, CancellationToken cancellationToken) =>
            Task.FromResult(membership);
    }
}
