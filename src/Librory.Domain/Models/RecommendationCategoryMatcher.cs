namespace Librory.Domain.Models;

/// <summary>
/// Matches genre and style preferences with book categories such as "Juvenile Fiction / Fantasy &amp; Magic".
/// Preferences can be typed in English or Chinese.
/// </summary>
internal static class RecommendationCategoryMatcher
{
    private static readonly Dictionary<string, string[]> GenreAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Adventure"] = ["action", "adventure stories", "冒险", "探险"],
        ["Animals"] = ["animal", "动物"],
        ["Biography"] = ["biographies", "autobiography", "memoir", "memoirs", "传记", "自传", "回忆录"],
        ["Coming of Age"] = ["成长"],
        ["Family"] = ["家庭"],
        ["Fantasy"] = ["fantasy fiction", "magic", "奇幻", "魔幻", "玄幻"],
        ["Friendship"] = ["友谊", "友情"],
        ["Graphic Novel"] = ["graphic novels", "comics", "comic books", "manga", "漫画"],
        ["Historical Fiction"] = ["historical", "历史小说"],
        ["Humor"] = ["humour", "humorous", "humorous stories", "comedy", "幽默", "搞笑"],
        ["Mystery"] = ["mysteries", "detective", "detective stories", "crime", "推理", "悬疑", "侦探"],
        ["Nonfiction"] = ["non-fiction", "juvenile nonfiction", "young adult nonfiction", "非虚构", "纪实"],
        ["Poetry"] = ["poems", "诗歌", "诗"],
        ["Picture Book"] = ["picture books", "绘本", "图画书"],
        ["Realistic Fiction"] = ["realistic", "现实小说", "写实小说"],
        ["Science Fiction"] = ["sci-fi", "scifi", "sf", "科幻", "科幻小说"],
    };

    private static readonly Dictionary<string, string[]> StyleAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Character-driven"] = ["人物塑造", "人物驱动"],
        ["Fast-paced"] = ["快节奏", "节奏快"],
        ["Illustrated"] = ["picture books", "picture book", "graphic novels", "comics", "插图", "有插图", "图文"],
        ["Lyric"] = ["lyrical", "抒情"],
        ["Quiet"] = ["安静", "宁静"],
        ["Reflective"] = ["思考", "沉思"],
        ["Series"] = ["系列"],
        ["Standalone"] = ["单本", "独立成篇"],
    };

    public static string? FindGenre(
        IEnumerable<string> preferences,
        IReadOnlyList<string> categories,
        IReadOnlyList<string>? judged) =>
        Find(preferences, categories, judged ?? [], GenreAliases);

    public static string? FindStyle(
        IEnumerable<string> preferences,
        IReadOnlyList<string> categories,
        IReadOnlyList<string>? judged) =>
        Find(preferences, categories, judged ?? [], StyleAliases);

    public static bool IsJuvenile(IReadOnlyList<string> categories) =>
        ContainsAny(categories, "juvenile", "children's", "children’s", "儿童");

    public static bool IsYoungAdult(IReadOnlyList<string> categories) =>
        ContainsAny(categories, "young adult", "青少年");

    /// <summary>Returns the catalog name of the first matching preference, or the member's own words for other values.</summary>
    private static string? Find(
        IEnumerable<string> preferences,
        IReadOnlyList<string> categories,
        IReadOnlyList<string> judged,
        Dictionary<string, string[]> aliases)
    {
        var terms = categories.SelectMany(GetTerms).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var preference in preferences)
        {
            var known = aliases.FirstOrDefault(pair =>
                pair.Key.Equals(preference, StringComparison.OrdinalIgnoreCase)
                || pair.Value.Contains(preference, StringComparer.OrdinalIgnoreCase));
            var matches = judged.Contains(preference, StringComparer.OrdinalIgnoreCase) || (known.Key is null
                ? terms.Contains(preference)
                : terms.Contains(known.Key) || known.Value.Any(terms.Contains));

            if (matches) return known.Key ?? preference;
        }

        return null;
    }

    private static IEnumerable<string> GetTerms(string category)
    {
        foreach (var segment in category.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            // This category holds parenting advice, not stories about families.
            if (segment.Equals("Family & Relationships", StringComparison.OrdinalIgnoreCase)) continue;

            yield return segment;
            foreach (var part in segment.Split(['&', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                yield return part;
            }
        }
    }

    private static bool ContainsAny(IReadOnlyList<string> categories, params string[] values) =>
        categories.Any(category => values.Any(value => category.Contains(value, StringComparison.OrdinalIgnoreCase)));
}
