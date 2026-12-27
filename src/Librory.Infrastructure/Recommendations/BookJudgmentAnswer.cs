using System.ComponentModel;
using System.Text.Json.Serialization;

namespace Librory.Infrastructure.Recommendations;

/// <summary>JSON-schema contract requested from the model. Nothing in it is trusted before it is checked.</summary>
[Description("How well each book suits the reader.")]
public sealed class BookJudgmentAnswer
{
    [JsonPropertyName("books")]
    [Description("One entry for every book in the request.")]
    public List<JudgedBook>? Books { get; set; }
}

public sealed class JudgedBook
{
    [JsonPropertyName("id")]
    [Description("The id of the book in the request.")]
    public int Id { get; set; }

    [JsonPropertyName("genres")]
    [Description("Entries copied exactly from the reader's favoriteGenres and excludedGenres that describe this book.")]
    public List<string>? Genres { get; set; }

    [JsonPropertyName("styles")]
    [Description("Entries copied exactly from the reader's favoriteStyles and excludedStyles that describe this book.")]
    public List<string>? Styles { get; set; }

    [JsonPropertyName("youngestReader")]
    [Description("The youngest age the book suits, or null when unknown.")]
    public int? YoungestReader { get; set; }

    [JsonPropertyName("oldestReader")]
    [Description("The oldest age the book suits, or null when unknown or when adults enjoy it too.")]
    public int? OldestReader { get; set; }

    [JsonPropertyName("fit")]
    [Description("From 0 (does not suit the reader) to 1 (suits the reader very well), or null when the book is not known well enough.")]
    public double? Fit { get; set; }

    [JsonPropertyName("reasonEnglish")]
    [Description("One short sentence in English that explains the fit, or null when fit is null.")]
    public string? ReasonEnglish { get; set; }

    [JsonPropertyName("reasonChinese")]
    [Description("The same sentence in Simplified Chinese, or null when fit is null.")]
    public string? ReasonChinese { get; set; }
}
