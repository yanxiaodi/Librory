using Librory.Domain.Models;
using Xunit;

namespace Librory.Domain.Tests;

public sealed class FamilyAdminRuleTests
{
    [Fact]
    public void The_last_active_admin_cannot_be_demoted_or_deactivated()
    {
        var family = Family.CreateSharedFamily("The Yans", "Parent");
        var admin = Assert.Single(family.Members);
        family.AddMember("Child");
        family.AddMember("Former admin", MemberRole.Admin).Deactivate();

        Assert.Throws<LastActiveAdminException>(() => family.ChangeMemberRole(admin, MemberRole.Member));
        Assert.Throws<LastActiveAdminException>(() => family.DeactivateMember(admin));

        Assert.Equal(MemberRole.Admin, admin.Role);
        Assert.True(admin.IsActive);
    }

    [Fact]
    public void An_admin_can_step_down_when_another_active_admin_remains()
    {
        var family = Family.CreateSharedFamily("The Yans", "Parent");
        var admin = Assert.Single(family.Members);
        var other = family.AddMember("Other parent");

        family.ChangeMemberRole(other, MemberRole.Admin);
        family.ChangeMemberRole(admin, MemberRole.Member);

        Assert.Equal(MemberRole.Member, admin.Role);
        Assert.Throws<LastActiveAdminException>(() => family.DeactivateMember(other));
    }

    [Fact]
    public void Members_of_another_family_cannot_be_changed()
    {
        var family = Family.CreateSharedFamily("The Yans", "Parent");
        var stranger = Family.Create("The Lees").AddMember("Stranger");

        Assert.Throws<InvalidOperationException>(() => family.ChangeMemberRole(stranger, MemberRole.Admin));
        Assert.Throws<InvalidOperationException>(() => family.DeactivateMember(stranger));
    }
}
