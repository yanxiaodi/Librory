using Librory.Domain.Models;
using Xunit;

namespace Librory.Domain.Tests;

public sealed class BookEditionCoverTests
{
    [Theory]
    [InlineData("https://example.com/cover.jpg", "https://example.com/cover.jpg")]
    [InlineData("http://example.com/cover.jpg", "http://example.com/cover.jpg")]
    [InlineData(" http://books.google.com/books/content?id=1&zoom=1 ", "https://books.google.com/books/content?id=1&zoom=1")]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("/cover.jpg", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void SetCoverImageUrl_keeps_only_web_addresses(string? url, string? expected)
    {
        var edition = new BookEdition();

        edition.SetCoverImageUrl(url);

        Assert.Equal(expected, edition.CoverImageUrl);
    }

    [Fact]
    public void SetCoverImageUrl_ignores_addresses_that_do_not_fit()
    {
        var edition = new BookEdition();

        edition.SetCoverImageUrl("https://example.com/" + new string('a', BookEdition.MaxCoverImageUrlLength));

        Assert.Null(edition.CoverImageUrl);
    }
}
