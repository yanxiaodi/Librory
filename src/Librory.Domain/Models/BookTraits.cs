namespace Librory.Domain.Models;

/// <summary>The book data that recommendation rules use. Empty or null values mean that the data is unknown.</summary>
public sealed record BookTraits(
    IReadOnlyList<string> Authors,
    IReadOnlyList<string> Categories,
    PreferredLanguage? Language);
