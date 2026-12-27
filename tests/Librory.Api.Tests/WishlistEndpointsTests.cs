using System.Net;
using System.Net.Http.Json;
using Librory.Api.Contracts;
using Librory.Application.Intake;
using Librory.Application.Wishlist;
using Librory.Domain.Models;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Librory.Api.Tests;

public sealed class WishlistEndpointsTests
{
    private const string WishlistPath = "/api/family/current/wishlist";

    private static readonly BookMetadataImportCandidateRequest Matilda = new(
        "GoogleBooks",
        "matilda-1",
        "Matilda",
        "A novel",
        ["Roald Dahl"],
        "Puffin",
        "1988-10-01",
        "en",
        "A clever girl.",
        null,
        "9780142410370",
        "http://books.google.com/books/content?id=matilda-1",
        null);

    [Fact]
    public async Task Adding_with_metadata_returns_cover_isbn_and_year()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        await LoginAsync(client, "Alice");

        var item = await AddAsync(client, new CreateWishlistItemRequest(Metadata: Matilda));

        Assert.Equal("Matilda", item.Title);
        Assert.Equal("Roald Dahl", item.Author);
        Assert.Equal("https://books.google.com/books/content?id=matilda-1", item.CoverImageUrl);
        Assert.Equal("9780142410370", item.Isbn);
        Assert.Equal(1988, item.PublicationYear);
    }

    [Fact]
    public async Task Adding_the_same_book_again_returns_the_existing_item_and_fills_in_metadata()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        await LoginAsync(client, "Alice");
        var typed = await AddAsync(client, new CreateWishlistItemRequest("matilda"));

        var item = await AddAsync(client, new CreateWishlistItemRequest(Metadata: Matilda), HttpStatusCode.OK);

        Assert.Equal(typed.WishlistItemId, item.WishlistItemId);
        Assert.Equal("Matilda", item.Title);
        Assert.Equal("9780142410370", item.Isbn);
        Assert.Equal(1, (await ListAsync(client)).TotalCount);
    }

    [Fact]
    public async Task Invalid_items_are_rejected()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        await LoginAsync(client, "Alice");

        CreateWishlistItemRequest[] requests =
        [
            new(),
            new("  "),
            new(new string('a', 301)),
            new("Matilda", new string('a', 301)),
            new(Metadata: Matilda with { ThumbnailUrl = "javascript:alert(1)" }),
        ];
        foreach (var request in requests)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(WishlistPath, request)).StatusCode);
        }
    }

    [Fact]
    public async Task An_item_can_be_removed_once()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        await LoginAsync(client, "Alice");
        var item = await AddAsync(client, new CreateWishlistItemRequest("Matilda"));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{WishlistPath}/{item.WishlistItemId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{WishlistPath}/{item.WishlistItemId}")).StatusCode);
        Assert.Empty((await ListAsync(client)).Items);
    }

    [Fact]
    public async Task Another_familys_items_are_hidden()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var owner = CreateClient(factory);
        using var outsider = CreateClient(factory);
        await LoginAsync(owner, "Alice");
        var outsiderLogin = await LoginAsync(outsider, "Eve", "Other Family");
        var item = await AddAsync(owner, new CreateWishlistItemRequest("Matilda"));
        var session = await CreateSessionAsync(owner, new CreateScanCandidateRequest("Matilda", "High"));
        var itemPath = $"{WishlistPath}/{item.WishlistItemId}";

        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(itemPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.DeleteAsync(itemPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync(MatchesPath(session))).StatusCode);
        var purchase = await outsider.PostAsJsonAsync(
            $"{itemPath}/purchase",
            new ConfirmWishlistPurchaseRequest(outsiderLogin.MemberId));
        Assert.Equal(HttpStatusCode.NotFound, purchase.StatusCode);

        // A scan purchase must not remove another family's wish either.
        var outsiderSession = await CreateSessionAsync(outsider, new CreateScanCandidateRequest("Matilda", "High"));
        await PurchaseScanAsync(outsider, outsiderSession, outsiderLogin.MemberId, item.WishlistItemId);
        Assert.Equal(1, (await ListAsync(owner)).TotalCount);
    }

    [Fact]
    public async Task Buying_an_item_creates_a_copy_and_removes_the_item()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var owner = await LoginAsync(client, "Mia");
        var buyer = await LoginAsync(client, "Alice");
        var item = await AddAsync(client, new CreateWishlistItemRequest(Metadata: Matilda));

        var response = await PurchaseAsync(client, item, new ConfirmWishlistPurchaseRequest(
            owner.MemberId,
            Condition: "Good",
            PurchaseStore: "Hospice Shop",
            PurchasePrice: 2.5m,
            ShelfLocation: "Bedroom",
            IntakeNotes: "Gift"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var book = await client.GetFromJsonAsync<BookCopyDetailResponse>(response.Headers.Location);
        Assert.Equal("Matilda", book!.Title);
        Assert.Equal("Roald Dahl", book.Author);
        Assert.Equal("A clever girl.", book.Summary);
        Assert.Equal("9780142410370", book.Isbn);
        Assert.Equal(1988, book.PublicationYear);
        Assert.Equal("https://books.google.com/books/content?id=matilda-1", book.CoverImageUrl);
        Assert.Equal(owner.MemberId, book.MemberId);
        Assert.Equal(buyer.MemberId, book.PurchasedByMemberId);
        Assert.Equal("Hospice Shop", book.PurchaseStore);
        Assert.Equal(2.5m, book.PurchasePrice);
        Assert.Equal("Good", book.Condition);
        Assert.Equal("Bedroom", book.ShelfLocation);
        Assert.Equal("Gift", book.IntakeNotes);
        Assert.NotNull(book.PurchasedAt);
        Assert.Equal(BookCopyDuplicateStatus.ConfirmedUnique, book.DuplicateStatus);
        Assert.Empty((await ListAsync(client)).Items);

        var secondAttempt = await PurchaseAsync(client, item, new ConfirmWishlistPurchaseRequest(owner.MemberId));
        Assert.Equal(HttpStatusCode.NotFound, secondAttempt.StatusCode);
        Assert.Equal(1, await CountBooksAsync(client));
    }

    [Fact]
    public async Task Two_people_buying_the_same_item_create_one_copy()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var login = await LoginAsync(client, "Alice");
        var item = await AddAsync(client, new CreateWishlistItemRequest("Matilda"));

        var responses = await Task.WhenAll(
            PurchaseAsync(client, item, new ConfirmWishlistPurchaseRequest(login.MemberId)),
            PurchaseAsync(client, item, new ConfirmWishlistPurchaseRequest(login.MemberId)));

        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.NotFound],
            responses.Select(response => response.StatusCode).Order());
        Assert.Equal(1, await CountBooksAsync(client));
    }

    [Fact]
    public async Task Buying_an_owned_title_asks_for_confirmation_and_keeps_the_item_until_then()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var login = await LoginAsync(client, "Alice");
        var first = await AddAsync(client, new CreateWishlistItemRequest("Matilda", "Roald Dahl"));
        Assert.Equal(
            HttpStatusCode.Created,
            (await PurchaseAsync(client, first, new ConfirmWishlistPurchaseRequest(login.MemberId))).StatusCode);
        var second = await AddAsync(client, new CreateWishlistItemRequest("Matilda", "Roald Dahl"));

        var conflict = await PurchaseAsync(client, second, new ConfirmWishlistPurchaseRequest(login.MemberId));

        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var duplicate = await conflict.Content.ReadFromJsonAsync<DuplicateConfirmationResponse>();
        var match = Assert.Single(duplicate!.Matches);
        Assert.Equal(1, (await ListAsync(client)).TotalCount);

        var confirmed = await PurchaseAsync(client, second, new ConfirmWishlistPurchaseRequest(
            login.MemberId,
            DuplicateResolution.ExistingEdition,
            BookCopyDuplicateStatus.ConfirmedDuplicate,
            ExistingBookEditionId: match.BookEditionId));

        Assert.Equal(HttpStatusCode.Created, confirmed.StatusCode);
        var copy = await confirmed.Content.ReadFromJsonAsync<BookCopyResponse>();
        Assert.Equal(match.BookEditionId, copy!.BookEditionId);
        Assert.Equal(BookCopyDuplicateStatus.ConfirmedDuplicate, copy.DuplicateStatus);
        Assert.Empty((await ListAsync(client)).Items);
    }

    [Fact]
    public async Task Buying_an_item_linked_to_an_edition_uses_that_edition()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var login = await LoginAsync(client, "Alice");
        var import = await client.PostAsJsonAsync("/api/book-metadata/import", new BookMetadataImportRequest(Matilda));
        Assert.True(import.IsSuccessStatusCode, await import.Content.ReadAsStringAsync());
        var edition = Assert.Single((await import.Content.ReadFromJsonAsync<BookWorkResponse>())!.Editions);
        var item = await AddAsync(client, new CreateWishlistItemRequest("Matilda", BookEditionId: edition.BookEditionId));

        var response = await PurchaseAsync(client, item, new ConfirmWishlistPurchaseRequest(login.MemberId));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(edition.BookEditionId, (await response.Content.ReadFromJsonAsync<BookCopyResponse>())!.BookEditionId);
    }

    [Fact]
    public async Task Buying_rejects_invalid_details_and_owners_outside_the_family()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var outsider = await LoginAsync(client, "Eve", "Other Family");
        var login = await LoginAsync(client, "Alice");
        var item = await AddAsync(client, new CreateWishlistItemRequest("Matilda"));

        ConfirmWishlistPurchaseRequest[] invalid =
        [
            new(Guid.Empty),
            new(login.MemberId, PurchasePrice: -1),
            new(login.MemberId, PurchaseStore: new string('a', 201)),
            new(login.MemberId, PurchasedAt: DateTimeOffset.UtcNow.AddDays(1)),
        ];
        foreach (var request in invalid)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await PurchaseAsync(client, item, request)).StatusCode);
        }

        var foreignOwner = await PurchaseAsync(client, item, new ConfirmWishlistPurchaseRequest(outsider.MemberId));
        Assert.Equal(HttpStatusCode.NotFound, foreignOwner.StatusCode);
        Assert.Equal(1, (await ListAsync(client)).TotalCount);
    }

    [Fact]
    public async Task Scanned_books_on_the_wishlist_are_found_and_removed_when_bought()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var login = await LoginAsync(client, "Alice");
        var matilda = await AddAsync(client, new CreateWishlistItemRequest(Metadata: Matilda));
        var dune = await AddAsync(client, new CreateWishlistItemRequest("Dune", "Frank Herbert"));
        var session = await CreateSessionAsync(
            client,
            new CreateScanCandidateRequest("DUNE", "High"),
            new CreateScanCandidateRequest("Matllda", "Low", MetadataMatches: [Matilda]),
            new CreateScanCandidateRequest("Holes", "High"));
        Guid CandidateId(string title) => session.Candidates.Single(x => x.DisplayTitle == title).Id;

        var matches = await client.GetFromJsonAsync<ScanWishlistMatchResponse[]>(MatchesPath(session));

        Assert.Equal(2, matches!.Length);
        Assert.Contains(new ScanWishlistMatchResponse(CandidateId("DUNE"), dune.WishlistItemId, "Dune"), matches);
        Assert.Contains(new ScanWishlistMatchResponse(CandidateId("Matllda"), matilda.WishlistItemId, "Matilda"), matches);

        await PurchaseScanAsync(client, session, login.MemberId, dune.WishlistItemId, CandidateId("DUNE"));

        Assert.Equal(["Matilda"], (await ListAsync(client)).Items.Select(x => x.Title));
        matches = await client.GetFromJsonAsync<ScanWishlistMatchResponse[]>(MatchesPath(session));
        Assert.Equal(matilda.WishlistItemId, Assert.Single(matches!).WishlistItemId);
    }

    [Fact]
    public async Task A_scan_purchase_keeps_the_wish_for_a_different_book()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var login = await LoginAsync(client, "Alice");
        var dune = await AddAsync(client, new CreateWishlistItemRequest("Dune", "Frank Herbert"));
        var messiah = Matilda with { SourceId = "dune-2", Title = "Dune Messiah", Authors = ["Frank Herbert"], Isbn13 = null };
        var session = await CreateSessionAsync(
            client,
            new CreateScanCandidateRequest("Dune", "High", MetadataMatches: [messiah]));

        Assert.Empty((await client.GetFromJsonAsync<ScanWishlistMatchResponse[]>(MatchesPath(session)))!);

        var response = await client.PostAsJsonAsync(
            $"/api/family/current/scan-sessions/{session.ScanSessionId}/candidates/{session.Candidates[0].Id}/purchase",
            new ConfirmScanPurchaseRequest(
                Guid.NewGuid(),
                login.MemberId,
                SelectedMetadata: messiah,
                WishlistItemId: dune.WishlistItemId));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(["Dune"], (await ListAsync(client)).Items.Select(x => x.Title));
    }

    [Theory]
    [InlineData("Author A", null, DuplicateResolution.ExistingEdition)]
    [InlineData("Author A", null, DuplicateResolution.SameWorkNewEdition)]
    [InlineData("Author A", "Author B", DuplicateResolution.ExistingEdition)]
    [InlineData(null, "Author A", DuplicateResolution.ExistingEdition)]
    public async Task A_scan_purchase_of_an_owned_book_keeps_the_wish_for_another_author(
        string? ownedAuthor,
        string? scannedAuthor,
        DuplicateResolution resolution)
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var login = await LoginAsync(client, "Alice");
        var owned = await AddAsync(client, new CreateWishlistItemRequest("Selected Poems", ownedAuthor));
        await PurchaseAsync(client, owned, new ConfirmWishlistPurchaseRequest(login.MemberId));
        var wish = await AddAsync(client, new CreateWishlistItemRequest("Selected Poems", "Author B"));
        var session = await CreateSessionAsync(client, new CreateScanCandidateRequest("Selected Poems", "High"));
        var path = $"/api/family/current/scan-sessions/{session.ScanSessionId}/candidates/{session.Candidates[0].Id}/purchase";
        var request = new ConfirmScanPurchaseRequest(
            Guid.NewGuid(),
            login.MemberId,
            ManualTitle: "Selected Poems",
            ManualAuthor: scannedAuthor,
            WishlistItemId: wish.WishlistItemId);
        var conflict = await client.PostAsJsonAsync(path, request);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var match = Assert.Single((await conflict.Content.ReadFromJsonAsync<DuplicateConfirmationResponse>())!.Matches);
        var isExistingEdition = resolution == DuplicateResolution.ExistingEdition;

        var response = await client.PostAsJsonAsync(path, request with
        {
            DuplicateResolution = resolution,
            DuplicateStatus = BookCopyDuplicateStatus.ConfirmedDuplicate,
            ExistingBookEditionId = isExistingEdition ? match.BookEditionId : null,
            ExistingBookWorkId = isExistingEdition ? null : match.BookWorkId,
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(["Author B"], (await ListAsync(client)).Items.Select(x => x.Author));
    }

    [Fact]
    public async Task An_unclear_scan_match_is_not_shown_and_adding_completes_the_right_item()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        await LoginAsync(client, "Alice");
        await AddAsync(client, new CreateWishlistItemRequest("Matilda", "Someone Else"));
        var typed = await AddAsync(client, new CreateWishlistItemRequest("Matilda", "Dahl"));
        var session = await CreateSessionAsync(client, new CreateScanCandidateRequest("Matilda", "High"));

        Assert.Empty((await client.GetFromJsonAsync<ScanWishlistMatchResponse[]>(MatchesPath(session)))!);
        await AddAsync(client, new CreateWishlistItemRequest("Matilda"), HttpStatusCode.OK);
        var completed = await AddAsync(client, new CreateWishlistItemRequest(Metadata: Matilda), HttpStatusCode.OK);

        Assert.Equal(typed.WishlistItemId, completed.WishlistItemId);
        Assert.Equal("Roald Dahl", completed.Author);
        Assert.Equal(["Roald Dahl", "Someone Else"], (await ListAsync(client)).Items.Select(x => x.Author));
    }

    [Fact]
    public async Task Adding_a_listed_book_saves_a_missing_author_and_link_and_checks_the_link()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        await LoginAsync(client, "Alice");
        await AddAsync(client, new CreateWishlistItemRequest("Matilda"));
        var import = await client.PostAsJsonAsync("/api/book-metadata/import", new BookMetadataImportRequest(Matilda));
        var editionId = (await import.Content.ReadFromJsonAsync<BookWorkResponse>())!.Editions[0].BookEditionId;

        await AddAsync(client, new CreateWishlistItemRequest("Matilda", BookEditionId: Guid.NewGuid()), HttpStatusCode.NotFound);
        var item = await AddAsync(
            client,
            new CreateWishlistItemRequest("Matilda", "Roald Dahl", BookEditionId: editionId),
            HttpStatusCode.OK);

        Assert.Equal("Roald Dahl", item.Author);
        Assert.Equal(editionId, item.BookEditionId);
    }

    [Fact]
    public async Task A_title_without_letters_can_be_added_and_bought()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var login = await LoginAsync(client, "Alice");
        var item = await AddAsync(client, new CreateWishlistItemRequest("?!"));

        var response = await PurchaseAsync(client, item, new ConfirmWishlistPurchaseRequest(login.MemberId));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Choosing_a_new_work_ignores_the_linked_book(bool linkEdition)
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var login = await LoginAsync(client, "Alice");
        var import = await client.PostAsJsonAsync("/api/book-metadata/import", new BookMetadataImportRequest(Matilda));
        var work = (await import.Content.ReadFromJsonAsync<BookWorkResponse>())!;
        var linked = linkEdition
            ? new CreateWishlistItemRequest("Matilda", BookEditionId: work.Editions[0].BookEditionId)
            : new CreateWishlistItemRequest("Matilda", BookWorkId: work.BookWorkId);
        var first = await AddAsync(client, linked);
        await PurchaseAsync(client, first, new ConfirmWishlistPurchaseRequest(login.MemberId));
        var second = await AddAsync(client, linked);

        var response = await PurchaseAsync(client, second, new ConfirmWishlistPurchaseRequest(
            login.MemberId,
            DuplicateResolution.NewWork,
            BookCopyDuplicateStatus.ConfirmedDuplicate));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var copy = await response.Content.ReadFromJsonAsync<BookCopyResponse>();
        var unchangedWork = await client.GetFromJsonAsync<BookWorkResponse>($"/api/book-works/{work.BookWorkId}");
        Assert.DoesNotContain(unchangedWork!.Editions, edition => edition.BookEditionId == copy!.BookEditionId);
    }

    [Fact]
    public async Task Simultaneous_requests_for_one_book_return_the_same_item()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        await LoginAsync(client, "Alice");

        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ =>
            client.PostAsJsonAsync(WishlistPath, new CreateWishlistItemRequest("Dune", "Frank Herbert"))));

        Assert.All(responses, response => Assert.True(response.IsSuccessStatusCode));
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        var items = await Task.WhenAll(responses.Select(x => x.Content.ReadFromJsonAsync<WishlistItemDto>()));
        Assert.Single(items.Select(x => x!.WishlistItemId).Distinct());
        Assert.Equal(1, (await ListAsync(client)).TotalCount);
    }

    [Fact]
    public async Task Adding_metadata_while_the_item_is_removed_or_bought_does_not_fail()
    {
        await using var factory = await ApiFactory.CreateAsync();
        using var client = CreateClient(factory);
        var login = await LoginAsync(client, "Alice");

        for (var round = 0; round < 10; round++)
        {
            var title = $"Book {round}";
            var item = await AddAsync(client, new CreateWishlistItemRequest(title));
            var responses = await Task.WhenAll(
                client.PostAsJsonAsync(WishlistPath, new CreateWishlistItemRequest(Metadata: Matilda with { Title = title })),
                round % 2 == 0
                    ? client.DeleteAsync($"{WishlistPath}/{item.WishlistItemId}")
                    : PurchaseAsync(client, item, new ConfirmWishlistPurchaseRequest(login.MemberId)));

            Assert.All(responses, response => Assert.True(response.IsSuccessStatusCode, response.StatusCode.ToString()));
        }
    }

    private static string MatchesPath(ScanSessionResponse session) =>
        $"/api/family/current/scan-sessions/{session.ScanSessionId}/wishlist-matches";

    private static HttpClient CreateClient(ApiFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    private static async Task<DevLoginResponse> LoginAsync(HttpClient client, string member, string family = "Wish Family")
    {
        var response = await client.PostAsJsonAsync("/dev/auth/login", new DevLoginRequest(family, member, PreferredLanguage.English));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DevLoginResponse>())!;
    }

    private static async Task<WishlistItemDto> AddAsync(
        HttpClient client,
        CreateWishlistItemRequest request,
        HttpStatusCode expected = HttpStatusCode.Created)
    {
        var response = await client.PostAsJsonAsync(WishlistPath, request);
        Assert.True(response.StatusCode == expected, await response.Content.ReadAsStringAsync());
        return response.IsSuccessStatusCode ? (await response.Content.ReadFromJsonAsync<WishlistItemDto>())! : null!;
    }

    private static async Task<WishlistPageResponse> ListAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<WishlistPageResponse>(WishlistPath))!;

    private static async Task<int> CountBooksAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<BookCopyPageResponse>("/api/family/current/book-copies"))!.TotalCount;

    private static Task<HttpResponseMessage> PurchaseAsync(
        HttpClient client,
        WishlistItemDto item,
        ConfirmWishlistPurchaseRequest request) =>
        client.PostAsJsonAsync($"{WishlistPath}/{item.WishlistItemId}/purchase", request);

    private static async Task<ScanSessionResponse> CreateSessionAsync(
        HttpClient client,
        params CreateScanCandidateRequest[] candidates)
    {
        var response = await client.PostAsJsonAsync(
            "/api/family/current/scan-sessions",
            new CreateScanSessionRequest(await client.UploadRecognitionPhotoAsync(), Candidates: candidates));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ScanSessionResponse>())!;
    }

    private static async Task PurchaseScanAsync(
        HttpClient client,
        ScanSessionResponse session,
        Guid ownerId,
        Guid wishlistItemId,
        Guid? candidateId = null)
    {
        var candidate = session.Candidates.Single(x => candidateId is null || x.Id == candidateId);
        var response = await client.PostAsJsonAsync(
            $"/api/family/current/scan-sessions/{session.ScanSessionId}/candidates/{candidate.Id}/purchase",
            new ConfirmScanPurchaseRequest(
                Guid.NewGuid(),
                ownerId,
                ManualTitle: candidate.DisplayTitle,
                WishlistItemId: wishlistItemId));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }
}
