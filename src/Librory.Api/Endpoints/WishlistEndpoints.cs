using Librory.Api.Contracts;
using Librory.Application.Families;
using Librory.Application.Intake;
using Librory.Application.Scanning;
using Librory.Application.Wishlist;
using Librory.Api.Validation;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Librory.Api.Endpoints;

internal static class WishlistEndpoints
{
    private const int MaxTitleLength = 300;
    private const int MaxAuthorLength = 300;

    public static IEndpointRouteBuilder MapWishlistEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/family/current/wishlist")
            .RequireAuthorization()
            .WithTags("Wishlist");

        group.MapGet(string.Empty, GetWishlistAsync)
            .WithName("GetWishlist")
            .WithSummary("Get the current family's wishlist.")
            .WithDescription("Returns a paged newest-first wishlist view for the signed-in family.")
            .Produces<WishlistPageResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);

        group.MapPost(string.Empty, CreateWishlistItemAsync)
            .WithName("CreateWishlistItem")
            .WithSummary("Create a wishlist item.")
            .WithDescription("Adds a book with optional metadata. Returns the existing item when the book is already on the wishlist.")
            .Produces<WishlistItemDto>(StatusCodes.Status201Created)
            .Produces<WishlistItemDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet("{wishlistItemId:guid}", GetWishlistItemAsync)
            .WithName("GetWishlistItem")
            .WithSummary("Get a wishlist item by id.")
            .WithDescription("Returns a single wishlist item for the signed-in family.")
            .Produces<WishlistItemDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapDelete("{wishlistItemId:guid}", DeleteWishlistItemAsync)
            .WithName("DeleteWishlistItem")
            .WithSummary("Remove a wishlist item.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost("{wishlistItemId:guid}/purchase", PurchaseAsync)
            .WithName("PurchaseWishlistItem")
            .WithSummary("Turn a wishlist item into an owned copy.")
            .WithDescription("Creates a copy in the family library and removes the wishlist item.")
            .Produces<BookCopyResponse>(StatusCodes.Status201Created)
            .Produces<DuplicateConfirmationResponse>(StatusCodes.Status409Conflict)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        app.MapGet("/api/family/current/scan-sessions/{scanSessionId:guid}/wishlist-matches", GetScanMatchesAsync)
            .RequireAuthorization()
            .WithTags("Wishlist")
            .WithName("GetScanWishlistMatches")
            .WithSummary("Find the scanned books that are on the wishlist.")
            .Produces<IReadOnlyList<ScanWishlistMatchResponse>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> GetWishlistAsync(
        LibroryDbContext db,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = 20)
    {
        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        if (page < 1 || pageSize < 1 || pageSize > 100)
        {
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

            if (page < 1)
            {
                errors["page"] = ["Page must be at least 1."];
            }

            if (pageSize < 1 || pageSize > 100)
            {
                errors["pageSize"] = ["Page size must be between 1 and 100."];
            }

            return Results.ValidationProblem(errors);
        }

        var query = db.WishlistItems
            .Where(x => x.FamilyId == current.FamilyId)
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return Results.Ok(new WishlistPageResponse(
            items.Select(WishlistItemDtoFactory.Create).ToList(),
            page,
            pageSize,
            totalCount));
    }

    private static async Task<IResult> CreateWishlistItemAsync(
        CreateWishlistItemRequest request,
        LibroryDbContext db,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        var errors = ValidateItem(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var metadata = request.Metadata?.ToCandidate();
        var title = metadata?.Title ?? request.Title!;
        var author = metadata is null ? request.Author : WishlistMetadata.JoinAuthors(metadata) ?? request.Author;

        // Adding a book is serialized per family, so that two requests for the same book cannot both miss the other's item.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM librory.families WHERE \"Id\" = {current.FamilyId} FOR NO KEY UPDATE",
            cancellationToken);
        // Keeps an item from being removed or bought between reading it and saving metadata on it.
        await db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM librory.wishlist_items WHERE \"FamilyId\" = {current.FamilyId} FOR UPDATE",
            cancellationToken);

        var family = await db.Families
            .Include(x => x.WishlistItems)
            .SingleOrDefaultAsync(x => x.Id == current.FamilyId, cancellationToken);
        if (family is null)
        {
            return Results.NotFound();
        }

        var member = await db.Members
            .SingleOrDefaultAsync(
                x => x.Id == current.MemberId && x.FamilyId == current.FamilyId,
                cancellationToken);
        if (member is null)
        {
            return Results.Unauthorized();
        }

        BookWork? bookWork = null;
        if (request.BookWorkId.HasValue)
        {
            bookWork = await db.BookWorks
                .SingleOrDefaultAsync(x => x.Id == request.BookWorkId.Value, cancellationToken);
            if (bookWork is null)
            {
                return Results.NotFound();
            }
        }

        BookEdition? bookEdition = null;
        if (request.BookEditionId.HasValue)
        {
            bookEdition = await db.BookEditions
                .Include(x => x.BookWork)
                .SingleOrDefaultAsync(x => x.Id == request.BookEditionId.Value, cancellationToken);
            if (bookEdition is null)
            {
                return Results.NotFound();
            }
        }

        var sameItem = WishlistItem.FindSameBook(family.WishlistItems, title, author);
        // Several items can fit when the author is missing. The book is listed, but it is unclear which one to complete.
        var existingItem = sameItem
            ?? family.WishlistItems.OrderByDescending(x => x.CreatedAt).FirstOrDefault(x => x.IsSameBook(title, author));
        if (existingItem is not null)
        {
            if (sameItem is not null)
            {
                try
                {
                    sameItem.FillMissingDetails(author, bookWork, bookEdition);
                }
                catch (InvalidOperationException exception)
                {
                    return Results.Problem(detail: exception.Message, statusCode: StatusCodes.Status400BadRequest);
                }

                if (metadata is not null && sameItem.MetadataJson is null)
                {
                    sameItem.SaveMetadata(title, author, WishlistMetadata.Serialize(metadata));
                }

                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            return Results.Ok(WishlistItemDtoFactory.Create(existingItem));
        }

        var recordRequest = new WishlistItemRequest(
            title,
            author,
            bookWork,
            bookEdition);

        WishlistItem wishlistItem;
        try
        {
            wishlistItem = WishlistRecorder.Record(family, recordRequest);
        }
        catch (InvalidOperationException exception)
        {
            return Results.Problem(
                detail: exception.Message,
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (metadata is not null)
        {
            wishlistItem.SaveMetadata(title, author, WishlistMetadata.Serialize(metadata));
        }

        db.WishlistItems.Add(wishlistItem);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Results.Created(
            $"/api/family/current/wishlist/{wishlistItem.Id}",
            WishlistItemDtoFactory.Create(wishlistItem));
    }

    private static async Task<IResult> GetWishlistItemAsync(
        Guid wishlistItemId,
        LibroryDbContext db,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        var wishlistItem = await db.WishlistItems
            .SingleOrDefaultAsync(
                x => x.Id == wishlistItemId && x.FamilyId == current.FamilyId,
                cancellationToken);

        return wishlistItem is null
            ? Results.NotFound()
            : Results.Ok(WishlistItemDtoFactory.Create(wishlistItem));
    }

    private static async Task<IResult> DeleteWishlistItemAsync(
        Guid wishlistItemId,
        LibroryDbContext db,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        var deleted = await db.WishlistItems
            .Where(x => x.Id == wishlistItemId && x.FamilyId == current.FamilyId)
            .ExecuteDeleteAsync(cancellationToken);

        return deleted == 0 ? Results.NotFound() : Results.NoContent();
    }

    private static async Task<IResult> PurchaseAsync(
        Guid wishlistItemId,
        ConfirmWishlistPurchaseRequest request,
        IWishlistPurchaseService purchaseService,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = PurchaseValidation.ValidateCopyFields(
            request.Condition,
            request.PurchaseStore,
            request.PurchasePrice,
            request.ShelfLocation,
            request.PurchasedAt,
            request.IntakeNotes);
        if (request.OwnerMemberId == Guid.Empty)
        {
            errors["ownerMemberId"] = ["Owner member id is required."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        return await PurchaseEndpointResults.HandleAsync(async () =>
        {
            var copy = await purchaseService.PurchaseAsync(
                new WishlistPurchaseRequest(
                    wishlistItemId,
                    request.OwnerMemberId,
                    request.DuplicateResolution,
                    request.DuplicateStatus,
                    request.ExistingBookEditionId,
                    request.ExistingBookWorkId,
                    request.Condition,
                    request.PurchaseStore,
                    request.PurchasePrice,
                    request.ShelfLocation,
                    request.PurchasedAt,
                    request.IntakeNotes),
                cancellationToken);

            return Results.CreatedAtRoute(
                "GetBookCopy",
                new { bookCopyId = copy.Id },
                BookCopyResponseFactory.Create(copy));
        });
    }

    private static async Task<IResult> GetScanMatchesAsync(
        Guid scanSessionId,
        LibroryDbContext db,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        var session = await db.ScanSessions
            .AsNoTracking()
            .Include(x => x.Candidates)
            .SingleOrDefaultAsync(x => x.Id == scanSessionId && x.FamilyId == current.FamilyId, cancellationToken);
        if (session is null || session.IsExpired())
        {
            return Results.NotFound();
        }

        var items = await db.WishlistItems
            .AsNoTracking()
            .Where(x => x.FamilyId == current.FamilyId)
            .ToListAsync(cancellationToken);

        var matches = new List<ScanWishlistMatchResponse>();
        foreach (var candidate in session.Candidates.Where(x => x.PurchaseStatus == PurchaseStatus.Pending))
        {
            var metadata = ScanCandidateMetadataSnapshotSerializer.Deserialize(candidate.MetadataMatchesJson)
                ?.Matches.FirstOrDefault();
            // The first match is what the person buys unless they choose another one, so it decides which wish is met.
            var item = metadata is null
                ? WishlistItem.FindSameBook(items, candidate.DisplayTitle, candidate.Author)
                : WishlistItem.FindSameBook(items, metadata.Title, WishlistMetadata.JoinAuthors(metadata));
            if (item is not null)
            {
                matches.Add(new ScanWishlistMatchResponse(candidate.Id, item.Id, item.Title));
            }
        }

        return Results.Ok(matches);
    }

    private static Dictionary<string, string[]> ValidateItem(CreateWishlistItemRequest request)
    {
        if (request.Metadata is not null)
        {
            return MetadataCandidateValidation.Validate(request.Metadata, "metadata");
        }

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            errors["title"] = ["Title is required."];
        }

        PurchaseValidation.AddMaxLength(errors, "title", request.Title, MaxTitleLength);
        PurchaseValidation.AddMaxLength(errors, "author", request.Author, MaxAuthorLength);
        return errors;
    }
}
