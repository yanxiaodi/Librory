using System.Net;
using System.Net.Http.Json;
using Librory.Api.Contracts;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Librory.Api.Tests;

public sealed class FamilyLibraryEndpointsTests
{
    private const string BooksPath = "/api/family/current/book-copies";

    [Fact]
    public async Task List_searches_filters_sorts_and_pages_only_the_current_family()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);

        var other = await LoginAsync(client, "Other Family", "Outsider");
        await SeedAsync(factory, other, new SeedBook("Dune", "Frank Herbert"));
        var bob = await LoginAsync(client, "Reading Family", "Bob");
        await SeedAsync(factory, bob, new SeedBook("Zebra 100% Fun", null, Shelf: "Bedroom"));
        var alice = await LoginAsync(client, "Reading Family", "Alice");
        await SeedAsync(
            factory,
            alice,
            new SeedBook("Matilda", "Roald Dahl", "9780142410370", "Hospice Shop", PurchasedAt: At(2)),
            new SeedBook("Dune", "Frank Herbert", PurchasedAt: At(5)));

        var recent = await ListAsync(client, "");
        Assert.Equal(3, recent.TotalCount);
        Assert.Equal(["Dune", "Matilda", "Zebra 100% Fun"], Titles(recent));
        Assert.Equal("Alice", recent.Items[0].MemberDisplayName);

        Assert.Equal(["Dune", "Matilda", "Zebra 100% Fun"], Titles(await ListAsync(client, "?sort=title")));
        Assert.Equal(["Dune", "Matilda", "Zebra 100% Fun"], Titles(await ListAsync(client, "?sort=author")));
        Assert.Equal(["Zebra 100% Fun"], Titles(await ListAsync(client, $"?memberId={bob.MemberId}")));

        Assert.Equal(["Matilda"], Titles(await ListAsync(client, "?search=mATil")));
        Assert.Equal(["Matilda"], Titles(await ListAsync(client, "?search=dahl")));
        Assert.Equal(["Matilda"], Titles(await ListAsync(client, "?search=9780142410370")));
        Assert.Equal(["Matilda"], Titles(await ListAsync(client, "?search=hospice")));
        Assert.Equal(["Zebra 100% Fun"], Titles(await ListAsync(client, "?search=bedroom")));
        Assert.Equal(["Zebra 100% Fun"], Titles(await ListAsync(client, "?search=%25")));
        Assert.Empty(Titles(await ListAsync(client, "?search=_")));

        var secondPage = await ListAsync(client, "?pageSize=2&page=2");
        Assert.Equal(3, secondPage.TotalCount);
        Assert.Equal(["Zebra 100% Fun"], Titles(secondPage));

        var foreignMember = await client.GetAsync($"{BooksPath}?memberId={other.MemberId}");
        Assert.Equal(HttpStatusCode.NotFound, foreignMember.StatusCode);
    }

    [Fact]
    public async Task List_rejects_invalid_queries_and_anonymous_callers()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(BooksPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/family/current/summary")).StatusCode);

        await LoginAsync(client, "Validation Family", "Alice");
        string[] queries = ["page=0", "page=2147483647", "pageSize=0", "pageSize=101", "sort=price", "search=" + new string('a', 201)];
        foreach (var query in queries)
        {
            var response = await client.GetAsync($"{BooksPath}?{query}");
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, query);
        }
    }

    [Fact]
    public async Task Detail_returns_book_and_owner_fields_only_to_the_owning_family()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var alice = await LoginAsync(client, "Detail Family", "Alice");
        await SeedAsync(factory, alice, new SeedBook("Matilda", "Roald Dahl", "9780142410370", "Hospice Shop"));
        var id = Assert.Single((await ListAsync(client, "")).Items).BookCopyId;

        var detail = await client.GetFromJsonAsync<BookCopyDetailResponse>($"{BooksPath}/{id}");

        Assert.NotNull(detail);
        Assert.Equal("Matilda", detail!.Title);
        Assert.Equal("Roald Dahl", detail.Author);
        Assert.Equal("A clever girl.", detail.Summary);
        Assert.Equal("9780142410370", detail.Isbn);
        Assert.Equal("https://books.google.com/cover.jpg", detail.CoverImageUrl);
        Assert.Equal("Hospice Shop", detail.PurchaseStore);
        Assert.Equal("Alice", detail.MemberDisplayName);
        Assert.Equal("Alice", detail.PurchasedByMemberDisplayName);

        await LoginAsync(client, "Nosy Family", "Eve");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{BooksPath}/{id}")).StatusCode);
    }

    [Fact]
    public async Task Summary_counts_books_and_unexpired_scans_of_the_current_family()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var other = await LoginAsync(client, "Other Family", "Outsider");
        await SeedAsync(factory, other, new SeedBook("Dune", null));
        var alice = await LoginAsync(client, "Summary Family", "Alice");
        await SeedAsync(factory, alice, new SeedBook("Matilda", null), new SeedBook("The BFG", null));
        var sessionIds = new List<Guid>();
        for (var index = 0; index < 2; index++)
        {
            var created = await client.PostAsJsonAsync(
                "/api/family/current/scan-sessions",
                new CreateScanSessionRequest(await client.UploadRecognitionPhotoAsync(), Candidates: [new CreateScanCandidateRequest("Matilda", "High")]));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            sessionIds.Add((await created.Content.ReadFromJsonAsync<ScanSessionResponse>())!.ScanSessionId);
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
            await db.ScanSessions
                .Where(x => x.Id == sessionIds[0])
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        }

        var summary = await client.GetFromJsonAsync<LibrarySummaryResponse>("/api/family/current/summary");

        Assert.Equal(new LibrarySummaryResponse(2, 1), summary);
    }

    [Fact]
    public async Task Buying_a_scanned_book_saves_its_cover()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var alice = await LoginAsync(client, "Cover Family", "Alice");
        var metadata = new BookMetadataImportCandidateRequest(
            "GoogleBooks", "volume-1", "Matilda", null, ["Roald Dahl"], null, "1988", "en", null, null,
            "9780142410370", "http://books.google.com/books/content?id=1", null);
        var sessionResponse = await client.PostAsJsonAsync(
            "/api/family/current/scan-sessions",
            new CreateScanSessionRequest(
                await client.UploadRecognitionPhotoAsync(),
                Candidates: [new CreateScanCandidateRequest("Matilda", "High", MetadataMatches: [metadata])]));
        var session = await sessionResponse.Content.ReadFromJsonAsync<ScanSessionResponse>();
        var candidate = Assert.Single(session!.Candidates);

        var purchase = await client.PostAsJsonAsync(
            $"/api/family/current/scan-sessions/{session.ScanSessionId}/candidates/{candidate.Id}/purchase",
            new ConfirmScanPurchaseRequest(
                Guid.NewGuid(),
                alice.MemberId,
                SelectedMetadata: metadata,
                DuplicateResolution: Librory.Application.Intake.DuplicateResolution.NewWork));

        Assert.Equal(HttpStatusCode.Created, purchase.StatusCode);
        var item = Assert.Single((await ListAsync(client, "")).Items);
        Assert.Equal("https://books.google.com/books/content?id=1", item.CoverImageUrl);
    }

    [Fact]
    public async Task Importing_a_shared_edition_does_not_change_its_cover()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var alice = await LoginAsync(client, "Shared Cover Family", "Alice");
        await SeedAsync(factory, alice, new SeedBook("Matilda", "Roald Dahl", "9780142410370"));
        await LoginAsync(client, "Another Family", "Eve");

        var imported = await client.PostAsJsonAsync(
            "/api/book-metadata/import",
            new BookMetadataImportRequest(new BookMetadataImportCandidateRequest(
                "GoogleBooks", "volume-1", "Matilda", null, ["Roald Dahl"], null, "1988", "en", null, null,
                "9780142410370", "https://books.google.com/other.jpg", null)));
        Assert.Equal(HttpStatusCode.OK, imported.StatusCode);

        await LoginAsync(client, "Shared Cover Family", "Alice");
        Assert.Equal(
            "https://books.google.com/cover.jpg",
            Assert.Single((await ListAsync(client, "")).Items).CoverImageUrl);
    }

    private static DateTimeOffset At(int day) => new(2026, 9, day, 0, 0, 0, TimeSpan.Zero);

    private static IEnumerable<string> Titles(BookCopyPageResponse page) => page.Items.Select(item => item.Title);

    private static HttpClient CreateClient(ApiFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    private static async Task<DevLoginResponse> LoginAsync(HttpClient client, string family, string member)
    {
        var response = await client.PostAsJsonAsync("/dev/auth/login", new DevLoginRequest(family, member));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DevLoginResponse>())!;
    }

    private static async Task<BookCopyPageResponse> ListAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync(BooksPath + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BookCopyPageResponse>())!;
    }

    private static async Task SeedAsync(ApiFactory factory, DevLoginResponse login, params SeedBook[] books)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LibroryDbContext>();
        var family = await db.Families.Include(x => x.Members).SingleAsync(x => x.Id == login.FamilyId);
        var member = family.Members.Single(x => x.Id == login.MemberId);
        foreach (var book in books)
        {
            var work = BookWork.Create(book.Title, book.Author);
            work.Summary = new LocalizedText("A clever girl.");
            var edition = work.AddEdition(book.Isbn, "Paperback", 1988);
            edition.SetCoverImageUrl("https://books.google.com/cover.jpg");
            db.BookWorks.Add(work);
            db.BookCopies.Add(BookCopy.Create(
                edition,
                family,
                member,
                purchaseStore: book.Store,
                shelfLocation: book.Shelf,
                purchasedAt: book.PurchasedAt));
        }

        await db.SaveChangesAsync();
    }

    private sealed record SeedBook(
        string Title,
        string? Author,
        string? Isbn = null,
        string? Store = null,
        string? Shelf = null,
        DateTimeOffset? PurchasedAt = null);
}
