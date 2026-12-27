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
        await db.Database.MigrateAsync();
        var profile = RecommendationProfile.Create(Family.Create("Test").AddMember("Mia"));
        profile.ApplyChanges(new() { PreferenceNotesSpecified = true, PreferenceNotes = "Loves dragons" });
        db.Add(profile);
        await db.SaveChangesAsync();

        // Go back to the schema of the earlier version, where the member had opted in.
        await db.GetService<IMigrator>().MigrateAsync("20261227004230_AddWishlistItemMetadata");
        await db.Database.ExecuteSqlRawAsync("""
            UPDATE librory.recommendation_profiles SET "UsePrivateNotesInFamilyRecommendations" = TRUE;
            """);

        await db.Database.MigrateAsync();

        var migrated = await db.RecommendationProfiles.AsNoTracking().SingleAsync();
        Assert.False(migrated.SendPrivateNotesToAi);
        Assert.Equal("Loves dragons", migrated.PreferenceNotes);
    }
}
