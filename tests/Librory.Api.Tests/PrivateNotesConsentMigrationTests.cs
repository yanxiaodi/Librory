using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Librory.Api.Tests;

public sealed class PrivateNotesConsentMigrationTests
{
    [Fact]
    public async Task Consent_given_before_the_setting_mentioned_ai_is_cleared()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await using var db = new LibroryDbContext(
            new DbContextOptionsBuilder<LibroryDbContext>().UseNpgsql(database.ConnectionString).Options);
        await db.GetService<IMigrator>().MigrateAsync("20261227004230_AddWishlistItemMetadata");
        var profile = RecommendationProfile.Create(Family.Create("Test").AddMember("Mia"));
        profile.ApplyChanges(new()
        {
            PreferenceNotesSpecified = true,
            PreferenceNotes = "Loves dragons",
            UsePrivateNotesInFamilyRecommendationsSpecified = true,
            UsePrivateNotesInFamilyRecommendations = true,
        });
        db.Add(profile);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.NotNull((await db.RecommendationProfiles.AsNoTracking().SingleAsync()).NotesForRecommendations);

        await db.Database.MigrateAsync();

        var migrated = await db.RecommendationProfiles.AsNoTracking().SingleAsync();
        Assert.Null(migrated.NotesForRecommendations);
        Assert.Equal("Loves dragons", migrated.PreferenceNotes);
    }
}
