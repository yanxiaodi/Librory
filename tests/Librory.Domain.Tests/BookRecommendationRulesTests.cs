using Librory.Domain.Models;
using Xunit;
using static Librory.Domain.Models.RecommendationReasonCode;

namespace Librory.Domain.Tests;

public sealed class BookRecommendationRulesTests
{
    [Fact]
    public void A_favorite_genre_makes_a_strong_match()
    {
        var result = Score(
            new() { FavoriteGenresSpecified = true, FavoriteGenres = ["Fantasy"] },
            Book(categories: ["Juvenile Fiction / Fantasy & Magic"]));

        Assert.Equal(RecommendationStrength.Strong, result.Strength);
        Assert.Equal(0.75m, result.Score);
        Assert.Equal([new RecommendationReason(FavoriteGenre, "Fantasy")], result.Reasons);
    }

    [Theory]
    [InlineData("科幻", "Fiction / Science Fiction / General", "Science Fiction")]
    [InlineData("sci-fi", "Science Fiction", "Science Fiction")]
    [InlineData("绘本", "Picture books", "Picture Book")]
    [InlineData("Cooking", "Cooking", "Cooking")]
    [InlineData("nonfiction", "Juvenile Nonfiction", "Nonfiction")]
    public void Genres_match_in_either_language(string preference, string category, string expected)
    {
        var result = Score(new() { FavoriteGenresSpecified = true, FavoriteGenres = [preference] }, Book(categories: [category]));

        Assert.Equal(new RecommendationReason(FavoriteGenre, expected), Assert.Single(result.Reasons));
    }

    [Theory]
    [InlineData("Nonfiction", "Fiction")]
    [InlineData("Family", "Family & Relationships")]
    [InlineData("Fantasy", "Cooking")]
    public void Other_categories_do_not_match(string preference, string category)
    {
        var result = Score(new() { FavoriteGenresSpecified = true, FavoriteGenres = [preference] }, Book(categories: [category]));

        Assert.Null(result.Score);
        Assert.Null(result.Strength);
        Assert.Empty(result.Reasons);
    }

    [Fact]
    public void An_exclusion_caps_the_result_at_weak_and_is_the_first_reason()
    {
        var result = Score(
            new()
            {
                FavoriteGenresSpecified = true,
                FavoriteGenres = ["Fantasy"],
                FavoriteAuthorsSpecified = true,
                FavoriteAuthors = ["Roald Dahl"],
                ExcludedStylesSpecified = true,
                ExcludedStyles = ["Illustrated"],
            },
            Book(["Roald Dahl"], ["Fantasy", "Comics & Graphic Novels"]));

        Assert.Equal(RecommendationStrength.Weak, result.Strength);
        Assert.Equal(0.2m, result.Score);
        Assert.Equal([new(ExcludedStyle, "Illustrated"), new(FavoriteGenre, "Fantasy")], result.Reasons);
    }

    [Fact]
    public void Excluded_authors_and_genres_are_weak()
    {
        var author = Score(new() { ExcludedAuthorsSpecified = true, ExcludedAuthors = ["Roald Dahl"] }, Book(["Roald Dahl"]));
        var genre = Score(new() { ExcludedGenresSpecified = true, ExcludedGenres = ["Mystery"] }, Book(categories: ["Mystery & Detective"]));

        Assert.Equal((RecommendationStrength.Weak, ExcludedAuthor), (author.Strength, author.Reasons.Single().Code));
        Assert.Equal((RecommendationStrength.Weak, ExcludedGenre), (genre.Strength, genre.Reasons.Single().Code));
    }

    [Theory]
    [InlineData("Roald Dahl", "Dahl, Roald")]
    [InlineData("j.k. rowling", "J. K. Rowling")]
    [InlineData("罗尔德·达尔", "罗尔德 达尔")]
    public void A_favorite_author_alone_is_a_possible_match(string preference, string author)
    {
        var result = Score(new() { FavoriteAuthorsSpecified = true, FavoriteAuthors = [preference] }, Book([author]));

        Assert.Equal(RecommendationStrength.Possible, result.Strength);
        Assert.Equal(new RecommendationReason(FavoriteAuthor, preference), Assert.Single(result.Reasons));
    }

    [Theory]
    [InlineData(6, 9, "Juvenile Fiction", AgeFit.Fits, RecommendationStrength.Possible)]
    [InlineData(6, 9, "Young Adult Fiction", AgeFit.TooOld, RecommendationStrength.Weak)]
    [InlineData(16, null, "Juvenile Fiction", AgeFit.TooYoung, RecommendationStrength.Weak)]
    [InlineData(30, null, "Young Adult Fiction", AgeFit.Fits, RecommendationStrength.Possible)]
    [InlineData(6, 9, "Fiction", AgeFit.Unknown, null)]
    [InlineData(null, null, "Juvenile Fiction", AgeFit.Unknown, null)]
    public void Age_fit_uses_the_audience_in_the_category(
        int? minimum, int? maximum, string category, AgeFit expected, RecommendationStrength? strength)
    {
        var result = Score(
            new() { MinimumAgeSpecified = true, MinimumAge = minimum, MaximumAgeSpecified = true, MaximumAge = maximum },
            Book(categories: [category]));

        Assert.Equal(expected, result.AgeFit);
        Assert.Equal(strength, result.Strength);
    }

    [Fact]
    public void An_age_mismatch_lowers_a_favorite_genre()
    {
        var result = Score(
            new() { MaximumAgeSpecified = true, MaximumAge = 8, FavoriteGenresSpecified = true, FavoriteGenres = ["Fantasy"] },
            Book(categories: ["Young Adult Fiction / Fantasy"]));

        Assert.Equal(RecommendationStrength.Possible, result.Strength);
        Assert.Equal([ForOlderReaders, FavoriteGenre], result.Reasons.Select(reason => reason.Code));
    }

    [Fact]
    public void A_preferred_language_raises_the_score_but_another_language_does_not_lower_it()
    {
        RecommendationProfileChanges changes = new()
        {
            PreferredBookLanguagesSpecified = true,
            PreferredBookLanguages = [Librory.Domain.Models.PreferredLanguage.Chinese],
        };

        Assert.Equal(0.6m, Score(changes, new BookTraits([], [], Librory.Domain.Models.PreferredLanguage.Chinese)).Score);
        Assert.Null(Score(changes, new BookTraits([], [], Librory.Domain.Models.PreferredLanguage.English)).Score);
        Assert.Null(Score(changes, new BookTraits([], [], null)).Score);
    }

    [Fact]
    public void At_most_two_reasons_are_returned()
    {
        var result = Score(
            new()
            {
                FavoriteGenresSpecified = true,
                FavoriteGenres = ["Fantasy"],
                FavoriteAuthorsSpecified = true,
                FavoriteAuthors = ["Roald Dahl"],
                MaximumAgeSpecified = true,
                MaximumAge = 9,
            },
            Book(["Roald Dahl"], ["Juvenile Fiction / Fantasy"]));

        Assert.Equal(1m, result.Score);
        Assert.Equal([FavoriteGenre, FavoriteAuthor], result.Reasons.Select(reason => reason.Code));
    }

    [Fact]
    public void Ai_and_rules_share_the_score()
    {
        var result = Score(
            new() { FavoriteAuthorsSpecified = true, FavoriteAuthors = ["Roald Dahl"] },
            Book(["Roald Dahl"]),
            Judge(fit: 0.95m));

        Assert.Equal((0.8m, RecommendationStrength.Strong), (result.Score, result.Strength));
        Assert.NotNull(result.Explanation);
    }

    [Theory]
    [InlineData("Horror", "Horror", null)]
    [InlineData("科幻", "Science Fiction", "Fiction")]
    [InlineData("Myths/Legends", "Myths/Legends", null)]
    public void Ai_can_find_an_excluded_genre_but_never_outweigh_it(string preference, string expected, string? category)
    {
        var result = Score(
            new() { ExcludedGenresSpecified = true, ExcludedGenres = [preference] },
            Book(categories: category is null ? [] : [category]),
            Judge(genres: [preference], fit: 1m));

        Assert.Equal((0.2m, RecommendationStrength.Weak), (result.Score, result.Strength));
        Assert.Equal([new RecommendationReason(ExcludedGenre, expected)], result.Reasons);
        Assert.Null(result.Explanation);
    }

    [Theory]
    [InlineData(6, 9, 10, 14, AgeFit.TooOld)]
    [InlineData(6, 9, 9, null, AgeFit.Fits)]
    [InlineData(14, 18, 3, 7, AgeFit.TooYoung)]
    [InlineData(30, null, 12, 18, AgeFit.Fits)]
    [InlineData(6, 9, null, 5, AgeFit.TooYoung)]
    [InlineData(null, null, 3, 7, AgeFit.Unknown)]
    public void Ai_reading_ages_replace_the_category(int? minimum, int? maximum, int? youngest, int? oldest, AgeFit expected)
    {
        var result = Score(
            new() { MinimumAgeSpecified = true, MinimumAge = minimum, MaximumAgeSpecified = true, MaximumAge = maximum },
            Book(categories: ["Juvenile Fiction"]),
            Judge(youngest: youngest, oldest: oldest, fit: 1m));

        Assert.Equal(expected, result.AgeFit);
        Assert.Equal(expected is AgeFit.TooOld or AgeFit.TooYoung, result.Strength != RecommendationStrength.Strong);
    }

    [Fact]
    public void A_score_from_ai_alone_always_has_a_reason()
    {
        var result = Score(new() { MinimumAgeSpecified = true, MinimumAge = 6 }, Book(), Judge(fit: 0.9m));

        Assert.Equal(0.9m, result.Score);
        Assert.Empty(result.Reasons);
        Assert.NotNull(result.Explanation);
        Assert.Equal([new RecommendationReason(OverallPreferences)], result.WithoutExplanation().Reasons);
    }

    [Fact]
    public void An_undecided_judgment_leaves_the_book_unscored()
    {
        var result = Score(new() { FavoriteGenresSpecified = true, FavoriteGenres = ["Fantasy"] }, Book(), Judge());

        Assert.Null(result.Score);
        Assert.Empty(result.Reasons);
    }

    private static BookJudgment Judge(string[]? genres = null, int? youngest = null, int? oldest = null, decimal? fit = null) =>
        new(genres ?? [], [], youngest, oldest, fit, fit is null ? null : new RecommendationExplanation("Fits.", "合适。"));

    [Fact]
    public void Notes_alone_are_not_a_scorable_preference()
    {
        var profile = CreateProfile(new() { PreferenceNotesSpecified = true, PreferenceNotes = "Likes dragons" });
        Assert.False(profile.HasScorablePreferences);

        profile.ApplyChanges(new() { MinimumAgeSpecified = true, MinimumAge = 6 });
        Assert.True(profile.HasScorablePreferences);
    }

    private static BookTraits Book(string[]? authors = null, string[]? categories = null) =>
        new(authors ?? [], categories ?? [], null);

    private static BookRecommendation Score(RecommendationProfileChanges changes, BookTraits book, BookJudgment? judgment = null) =>
        BookRecommendationRules.Score(CreateProfile(changes), book, judgment);

    private static RecommendationProfile CreateProfile(RecommendationProfileChanges changes)
    {
        var profile = RecommendationProfile.Create(Family.Create("The Yans").AddMember("Mia"));
        profile.ApplyChanges(changes);
        return profile;
    }
}
