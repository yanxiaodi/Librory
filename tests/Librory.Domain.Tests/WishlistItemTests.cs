using Librory.Domain.Models;
using Xunit;

namespace Librory.Domain.Tests;

public class WishlistItemTests
{
    [Fact]
    public void Family_add_wishlist_item_registers_family_item_and_references_work_and_edition()
    {
        var family = Family.Create("The Yans");
        var work = BookWork.Create("Charlotte's Web", "E. B. White");
        var edition = work.AddEdition(isbn: "978-0-06-112495-2", format: "Hardcover", publicationYear: 2006);

        var item = family.AddWishlistItem(
            "Charlotte's Web",
            "  E. B. White  ",
            work,
            edition);

        Assert.Single(family.WishlistItems);
        Assert.Same(item, family.WishlistItems[0]);
        Assert.Equal(family.Id, item.FamilyId);
        Assert.Same(family, item.Family);
        Assert.Equal(work.Id, item.BookWorkId);
        Assert.Same(work, item.BookWork);
        Assert.Equal(edition.Id, item.BookEditionId);
        Assert.Same(edition, item.BookEdition);
        Assert.Equal("Charlotte's Web", item.Title);
        Assert.Equal("E. B. White", item.Author);
    }

    [Fact]
    public void Family_add_wishlist_item_uses_fuzzy_item_when_no_work_or_edition_is_supplied()
    {
        var family = Family.Create("The Yans");

        var item = family.AddWishlistItem("  The Lion, the Witch and the Wardrobe  ", "  C. S. Lewis  ");

        Assert.Single(family.WishlistItems);
        Assert.Equal("The Lion, the Witch and the Wardrobe", item.Title);
        Assert.Equal("C. S. Lewis", item.Author);
        Assert.Null(item.BookWorkId);
        Assert.Null(item.BookWork);
        Assert.Null(item.BookEditionId);
        Assert.Null(item.BookEdition);
    }

    [Fact]
    public void Family_add_wishlist_item_throws_when_edition_belongs_to_a_different_work()
    {
        var family = Family.Create("The Yans");
        var work = BookWork.Create("Charlotte's Web");
        var otherWork = BookWork.Create("Matilda");
        var edition = otherWork.AddEdition(isbn: "978-0-06-112495-2");

        var exception = Assert.Throws<InvalidOperationException>(() =>
            family.AddWishlistItem("Charlotte's Web", bookWork: work, bookEdition: edition));

        Assert.Equal("Edition must belong to the same work as the wishlist item.", exception.Message);
        Assert.Empty(family.WishlistItems);
    }

    [Fact]
    public void Family_add_wishlist_item_throws_when_edition_is_not_attached_to_a_work()
    {
        var family = Family.Create("The Yans");
        var edition = new BookEdition();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            family.AddWishlistItem("Charlotte's Web", bookEdition: edition));

        Assert.Equal("Edition must belong to a work before it can be added to the wishlist.", exception.Message);
        Assert.Empty(family.WishlistItems);
    }

    [Fact]
    public void Family_add_wishlist_item_throws_when_an_unattached_edition_is_supplied_with_a_work()
    {
        var family = Family.Create("The Yans");
        var work = BookWork.Create("Charlotte's Web");
        var edition = new BookEdition();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            family.AddWishlistItem("Charlotte's Web", bookWork: work, bookEdition: edition));

        Assert.Equal("Edition must belong to a work before it can be added to the wishlist.", exception.Message);
        Assert.Empty(family.WishlistItems);
    }

    [Theory]
    [InlineData("Dune", "Frank Herbert", "DUNE!", "frank herbert", true)]
    [InlineData("Dune", "Frank Herbert", "Dune", "Frank Herbert, Brian Herbert", true)]
    [InlineData("Dune", "Frank Herbert", "Dune", null, true)]
    [InlineData("Dune", null, "Dune", "Frank Herbert", true)]
    [InlineData("Dune", "Frank Herbert", "Dune", "Someone Else", false)]
    [InlineData("Dune", "Frank Herbert", "Dune Messiah", "Frank Herbert", false)]
    [InlineData("《三体》", "刘慈欣", "三体", "刘慈欣", true)]
    [InlineData("三体", "刘慈欣", "三体II", "刘慈欣", false)]
    [InlineData("?!", null, "...", null, false)]
    [InlineData("Matilda", "Dahl", "Matilda", "Roald Dahl", true)]
    [InlineData("Emma", "JK Rowling", "Emma", "J. K. Rowling, Mary GrandPré", true)]
    [InlineData("Emma", "Ann Lee", "Emma", "Joann Lee", false)]
    [InlineData("Emma", "Li", "Emma", "Livingston", false)]
    public void Is_same_book_compares_title_and_author(
        string title,
        string? author,
        string otherTitle,
        string? otherAuthor,
        bool expected)
    {
        var item = Family.Create("Wish Family").AddWishlistItem(title, author);

        Assert.Equal(expected, item.IsSameBook(otherTitle, otherAuthor));
    }

    [Fact]
    public void Save_metadata_keeps_the_typed_author_when_the_match_has_none()
    {
        var item = Family.Create("Wish Family").AddWishlistItem("dune", "Frank Herbert");

        item.SaveMetadata("Dune", null, "{}");

        Assert.Equal("Dune", item.Title);
        Assert.Equal("Frank Herbert", item.Author);
        Assert.Equal("{}", item.MetadataJson);
    }

    [Fact]
    public void Find_same_book_prefers_the_named_author_and_returns_nothing_when_unclear()
    {
        var family = Family.Create("Wish Family");
        var unknown = family.AddWishlistItem("Selected Poems");
        var first = family.AddWishlistItem("Selected Poems", "Author A");
        family.AddWishlistItem("Selected Poems", "Author B");

        Assert.Same(first, WishlistItem.FindSameBook(family.WishlistItems, "Selected Poems", "Author A"));
        Assert.Null(WishlistItem.FindSameBook(family.WishlistItems, "Selected Poems", null));
        Assert.Same(unknown, WishlistItem.FindSameBook([unknown], "Selected Poems", "Author C"));
    }
}
