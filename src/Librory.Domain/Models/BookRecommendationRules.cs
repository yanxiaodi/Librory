namespace Librory.Domain.Models;

/// <summary>Scores a book against a member's saved preferences. AI can add to the result, but cannot override an exclusion.</summary>
public static class BookRecommendationRules
{
    /// <summary>Increase this when the rules change, so that saved results are calculated again.</summary>
    public const int Version = 2;

    private const int MaxReasons = 2;
    private const decimal NeutralScore = 0.5m;
    private const decimal ExcludedScoreCap = 0.2m;
    private const decimal PossibleThreshold = 0.4m;
    private const decimal StrongThreshold = 0.7m;
    private const decimal AgeMismatchScoreCap = 0.6m;

    // Book data only separates children's and young adult books from the rest, so only those give an age signal.
    private const int OldestJuvenileReader = 12;
    private const int YoungestYoungAdultReader = 12;

    // AI often gives young adult books an upper age, but adults read them too.
    private const int AdultReader = 16;

    public static BookRecommendation Score(RecommendationProfile profile, BookTraits book, BookJudgment? judgment = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(book);

        var score = NeutralScore;
        var excluded = false;
        // Added in order of importance, because only the first reasons are kept.
        var reasons = new List<RecommendationReason>();

        void Exclude(RecommendationReasonCode code, string? match)
        {
            if (match is null) return;
            excluded = true;
            reasons.Add(new RecommendationReason(code, match));
        }

        void Adjust(RecommendationReasonCode code, decimal change, bool applies, string? value = null)
        {
            if (!applies) return;
            score += change;
            reasons.Add(new RecommendationReason(code, value));
        }

        Exclude(RecommendationReasonCode.ExcludedAuthor, FindAuthor(profile.ExcludedAuthors, book.Authors));
        Exclude(RecommendationReasonCode.ExcludedGenre, RecommendationCategoryMatcher.FindGenre(profile.ExcludedGenres, book.Categories, judgment?.Genres));
        Exclude(RecommendationReasonCode.ExcludedStyle, RecommendationCategoryMatcher.FindStyle(profile.ExcludedStyles, book.Categories, judgment?.Styles));

        var ageFit = GetAgeFit(profile, book.Categories, judgment);
        Adjust(RecommendationReasonCode.ForYoungerReaders, -0.3m, ageFit == AgeFit.TooYoung);
        Adjust(RecommendationReasonCode.ForOlderReaders, -0.3m, ageFit == AgeFit.TooOld);

        var genre = RecommendationCategoryMatcher.FindGenre(profile.FavoriteGenres, book.Categories, judgment?.Genres);
        Adjust(RecommendationReasonCode.FavoriteGenre, 0.25m, genre is not null, genre);
        var style = RecommendationCategoryMatcher.FindStyle(profile.FavoriteStyles, book.Categories, judgment?.Styles);
        Adjust(RecommendationReasonCode.FavoriteStyle, 0.15m, style is not null, style);
        var author = FindAuthor(profile.FavoriteAuthors, book.Authors);
        Adjust(RecommendationReasonCode.FavoriteAuthor, 0.15m, author is not null, author);
        Adjust(
            RecommendationReasonCode.PreferredLanguage,
            0.1m,
            book.Language is { } language && profile.PreferredBookLanguages.Contains(language));
        Adjust(RecommendationReasonCode.AgeFits, 0.1m, ageFit == AgeFit.Fits);

        if (reasons.Count == 0 && judgment?.Fit is null)
        {
            return new BookRecommendation(null, null, ageFit, []);
        }

        score = Math.Clamp(score, 0m, 1m);
        if (judgment?.Fit is { } fit)
        {
            score = reasons.Count == 0 ? fit : (score + fit) / 2;
        }

        if (ageFit is AgeFit.TooYoung or AgeFit.TooOld)
        {
            score = Math.Min(score, AgeMismatchScoreCap);
        }

        if (excluded)
        {
            score = Math.Min(score, ExcludedScoreCap);
        }

        score = Math.Round(score, 4);
        var strength = score >= StrongThreshold
            ? RecommendationStrength.Strong
            : score >= PossibleThreshold ? RecommendationStrength.Possible : RecommendationStrength.Weak;

        // The AI text explains the book's fit, so it would contradict an exclusion.
        var result = new BookRecommendation(
            score,
            strength,
            ageFit,
            reasons.Take(MaxReasons).ToList(),
            excluded ? null : judgment?.Explanation);
        return result.Explanation is null ? result.WithoutExplanation() : result;
    }

    private static AgeFit GetAgeFit(RecommendationProfile profile, IReadOnlyList<string> categories, BookJudgment? judgment)
    {
        if (profile.MinimumAge is null && profile.MaximumAge is null) return AgeFit.Unknown;

        if (judgment is { YoungestReader: not null } or { OldestReader: not null })
        {
            if (judgment.YoungestReader > profile.MaximumAge) return AgeFit.TooOld;
            return judgment.OldestReader < AdultReader && judgment.OldestReader < profile.MinimumAge ? AgeFit.TooYoung : AgeFit.Fits;
        }

        if (RecommendationCategoryMatcher.IsYoungAdult(categories))
        {
            // Adults read young adult books too, so an older reader is not a mismatch.
            return profile.MaximumAge < YoungestYoungAdultReader ? AgeFit.TooOld : AgeFit.Fits;
        }

        if (RecommendationCategoryMatcher.IsJuvenile(categories))
        {
            return profile.MinimumAge > OldestJuvenileReader ? AgeFit.TooYoung : AgeFit.Fits;
        }

        return AgeFit.Unknown;
    }

    private static string? FindAuthor(IEnumerable<string> preferred, IReadOnlyList<string> authors)
    {
        var known = authors.Select(NormalizeAuthor).Where(name => name.Length > 0).ToHashSet(StringComparer.Ordinal);
        return preferred.FirstOrDefault(name => known.Contains(NormalizeAuthor(name)));
    }

    /// <summary>Ignores case, punctuation, and name order, so "Dahl, Roald" matches "Roald Dahl".</summary>
    private static string NormalizeAuthor(string name)
    {
        var letters = name.Select(character => char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : ' ').ToArray();
        return string.Join(
            ' ',
            new string(letters).Split(' ', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
    }
}
