using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Librory.Api.Tests;

public sealed class LibroryDbContextModelTests
{
    [Fact]
    public void Model_uses_expected_schema_and_tables()
    {
        var options = new DbContextOptionsBuilder<LibroryDbContext>()
            .UseInMemoryDatabase(nameof(LibroryDbContextModelTests))
            .Options;

        using var db = new LibroryDbContext(options);

        Assert.Equal("librory", db.Model.GetDefaultSchema());
        Assert.Equal("families", db.Model.FindEntityType(typeof(Family))!.GetTableName());
        Assert.Equal("members", db.Model.FindEntityType(typeof(Member))!.GetTableName());
        Assert.Equal("user_accounts", db.Model.FindEntityType(typeof(UserAccount))!.GetTableName());
        Assert.Equal("family_invitations", db.Model.FindEntityType(typeof(FamilyInvitation))!.GetTableName());
        Assert.Equal("book_works", db.Model.FindEntityType(typeof(BookWork))!.GetTableName());
        Assert.Equal("book_editions", db.Model.FindEntityType(typeof(BookEdition))!.GetTableName());
        Assert.Equal("book_copies", db.Model.FindEntityType(typeof(BookCopy))!.GetTableName());
        Assert.Equal("wishlist_items", db.Model.FindEntityType(typeof(WishlistItem))!.GetTableName());
    }

    [Fact]
    public void Model_enforces_member_names_per_family_but_not_family_names()
    {
        var options = new DbContextOptionsBuilder<LibroryDbContext>()
            .UseInMemoryDatabase(nameof(Model_enforces_member_names_per_family_but_not_family_names))
            .Options;

        using var db = new LibroryDbContext(options);

        var familyType = db.Model.FindEntityType(typeof(Family));
        var memberType = db.Model.FindEntityType(typeof(Member));

        Assert.NotNull(familyType);
        Assert.NotNull(memberType);

        Assert.DoesNotContain(familyType!.GetIndexes(), index =>
            index.IsUnique && index.Properties.Select(property => property.Name).SequenceEqual(["Name"]));

        Assert.Contains(memberType!.GetIndexes(), index =>
            index.IsUnique && index.Properties.Select(property => property.Name).SequenceEqual(["FamilyId", "DisplayName"]));
    }

    [Fact]
    public void Model_persists_member_external_identities()
    {
        var options = new DbContextOptionsBuilder<LibroryDbContext>()
            .UseInMemoryDatabase(nameof(Model_persists_member_external_identities))
            .Options;

        using var db = new LibroryDbContext(options);

        var externalIdentityType = db.Model.GetEntityTypes()
            .Single(entity => entity.GetTableName() == "user_account_external_identities");

        Assert.Contains(externalIdentityType.GetIndexes(), index =>
            index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(["Provider", "ProviderSubject"]));
    }

    [Fact]
    public void Model_indexes_pending_invitations_by_family_email_and_status()
    {
        var options = new DbContextOptionsBuilder<LibroryDbContext>()
            .UseInMemoryDatabase(nameof(Model_indexes_pending_invitations_by_family_email_and_status))
            .Options;

        using var db = new LibroryDbContext(options);

        var invitationType = db.Model.FindEntityType(typeof(FamilyInvitation));

        Assert.NotNull(invitationType);
        Assert.Contains(invitationType!.GetIndexes(), index =>
            index.Properties.Select(property => property.Name).SequenceEqual(["FamilyId", "Email", "Status"]));
        Assert.Contains(invitationType.GetIndexes(), index =>
            index.IsUnique && index.Properties.Select(property => property.Name).SequenceEqual(["TokenHash"]));
    }

    [Fact]
    public void Family_invitation_uses_database_concurrency_control()
    {
        var options = new DbContextOptionsBuilder<LibroryDbContext>()
            .UseInMemoryDatabase(nameof(Family_invitation_uses_database_concurrency_control))
            .Options;

        using var db = new LibroryDbContext(options);

        var invitationType = db.Model.FindEntityType(typeof(FamilyInvitation));
        var concurrencyProperty = invitationType?.FindProperty("xmin");

        Assert.NotNull(concurrencyProperty);
        Assert.True(concurrencyProperty!.IsConcurrencyToken);
        Assert.True(concurrencyProperty.ValueGenerated == Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAddOrUpdate);
    }

    [Fact]
    public void Recommendation_profile_maps_membership_scoped_preferences()
    {
        var options = new DbContextOptionsBuilder<LibroryDbContext>()
            .UseInMemoryDatabase(nameof(Recommendation_profile_maps_membership_scoped_preferences))
            .Options;

        using var db = new LibroryDbContext(options);
        var profileType = db.Model.FindEntityType(typeof(RecommendationProfile));

        Assert.NotNull(profileType);
        Assert.Contains(profileType!.GetIndexes(), index =>
            index.IsUnique && index.Properties.Select(property => property.Name).SequenceEqual(["MemberId"]));
        Assert.Contains(profileType.GetProperties(), property => property.Name == nameof(RecommendationProfile.ExcludedAuthors));
        Assert.Contains(profileType.GetProperties(), property => property.Name == nameof(RecommendationProfile.PreferredBookLanguages));
        Assert.Contains(profileType.GetProperties(), property => property.Name == nameof(RecommendationProfile.PreferenceNotes));
        Assert.Contains(profileType.GetProperties(), property => property.Name == nameof(RecommendationProfile.ProfileVisibility));
        Assert.Contains(profileType.GetProperties(), property => property.Name == nameof(RecommendationProfile.UseInFamilyRecommendations));
    }
}
