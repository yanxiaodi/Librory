using Librory.Application.Metadata;
using Librory.Application.Recommendations;
using Librory.Application.Scanning;
using Librory.Domain.Models;
using Xunit;

namespace Librory.Application.Tests;

public sealed class CandidateRecommenderTests
{
    [Fact]
    public void A_description_is_shortened_without_splitting_a_character()
    {
        var candidate = CreateCandidate(new string('a', 799) + "📚 and more");

        Assert.Equal(new string('a', 799), BookFacts.From(candidate).Description);
        Assert.NotEmpty(new CandidateRecommender(CreateProfile(), "model/1").CreateFingerprint(candidate));
    }

    [Fact]
    public void The_fingerprint_covers_ai_data_only_when_ai_is_configured()
    {
        var profile = CreateProfile();
        var first = CreateCandidate("One");
        var second = CreateCandidate("Two");

        var rules = new CandidateRecommender(profile, null);
        var ai = new CandidateRecommender(profile, "model/1");
        Assert.Equal(rules.CreateFingerprint(first), rules.CreateFingerprint(second));
        Assert.NotEqual(ai.CreateFingerprint(first), ai.CreateFingerprint(second));
        Assert.NotEqual(ai.CreateFingerprint(first), new CandidateRecommender(profile, "model/2").CreateFingerprint(first));

        var before = ai.CreateFingerprint(first);
        profile.ApplyChanges(new() { PreferenceNotesSpecified = true, PreferenceNotes = "Dragons" });
        Assert.Equal(before, ai.CreateFingerprint(first));
        profile.ApplyChanges(new()
        {
            UsePrivateNotesInFamilyRecommendationsSpecified = true,
            UsePrivateNotesInFamilyRecommendations = true,
        });
        Assert.NotEqual(before, ai.CreateFingerprint(first));
    }

    private static RecommendationProfile CreateProfile() =>
        RecommendationProfile.Create(Family.Create("The Yans").AddMember("Mia"), minimumAge: 6);

    private static ScanCandidate CreateCandidate(string description)
    {
        var candidate = ScanCandidate.Create("Matilda", "High");
        candidate.ReplaceMetadataMatches(ScanCandidateMetadataSnapshotSerializer.Serialize(
            [new BookMetadataCandidate("GoogleBooks", "1", "Matilda", null, [], null, null, null, description, null, null, null, null)],
            null));
        return candidate;
    }
}
