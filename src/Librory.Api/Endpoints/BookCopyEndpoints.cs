using Librory.Api.Contracts;
using Librory.Api.Validation;
using Librory.Application.Families;
using Librory.Application.Intake;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Librory.Api.Endpoints;

internal static class BookCopyEndpoints
{
    private const int MaxSearchLength = 200;
    private const int MaxPage = 1_000_000;
    private const int MaxPageSize = 100;

    public static IEndpointRouteBuilder MapBookCopyEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/family/current/book-copies")
            .RequireAuthorization()
            .WithTags("Books");

        group.MapGet(string.Empty, ListBookCopiesAsync)
            .WithName("ListBookCopies")
            .WithSummary("Browse the current family's books.")
            .WithDescription("Returns a paged list of book copies with optional search, owner filter, and sorting.")
            .Produces<BookCopyPageResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost(string.Empty, CreateBookCopyAsync)
            .WithName("CreateBookCopy")
            .WithSummary("Create a book copy.")
            .WithDescription("Creates a copy for the current family from a resolved edition and returns duplicate detection summary data.")
            .Produces<ManualBookIntakeResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet("{bookCopyId:guid}", GetBookCopyAsync)
            .WithName("GetBookCopy")
            .WithSummary("Get a book copy by id.")
            .WithDescription("Returns a single book copy for the current family with its book, edition, and owner details.")
            .Produces<BookCopyDetailResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> ListBookCopiesAsync(
        LibroryDbContext db,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken,
        string? search = null,
        Guid? memberId = null,
        string sort = "recent",
        int page = 1,
        int pageSize = 20)
    {
        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        var searchText = search?.Trim();
        var errors = ValidateListQuery(searchText, sort, page, pageSize);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        if (memberId.HasValue
            && !await db.Members.AnyAsync(
                x => x.Id == memberId.Value && x.FamilyId == current.FamilyId,
                cancellationToken))
        {
            return Results.NotFound();
        }

        var query = db.BookCopies
            .AsNoTracking()
            .Where(x => x.FamilyId == current.FamilyId);

        if (memberId.HasValue)
        {
            query = query.Where(x => x.MemberId == memberId.Value);
        }

        if (!string.IsNullOrEmpty(searchText))
        {
            var pattern = $"%{EscapeLikePattern(searchText)}%";
            query = query.Where(x =>
                EF.Functions.ILike(x.BookEdition.BookWork.CanonicalTitle, pattern, "\\")
                || EF.Functions.ILike(x.BookEdition.BookWork.CanonicalAuthor!, pattern, "\\")
                || EF.Functions.ILike(x.BookEdition.Isbn!, pattern, "\\")
                || EF.Functions.ILike(x.PurchaseStore!, pattern, "\\")
                || EF.Functions.ILike(x.ShelfLocation!, pattern, "\\"));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var sorted = sort switch
        {
            "title" => query.OrderBy(x => x.BookEdition.BookWork.CanonicalTitle),
            "author" => query
                .OrderBy(x => x.BookEdition.BookWork.CanonicalAuthor == null)
                .ThenBy(x => x.BookEdition.BookWork.CanonicalAuthor)
                .ThenBy(x => x.BookEdition.BookWork.CanonicalTitle),
            _ => query
                .OrderBy(x => x.PurchasedAt == null)
                .ThenByDescending(x => x.PurchasedAt),
        };

        var items = await sorted
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new BookCopySummaryResponse(
                x.Id,
                x.BookEdition.BookWork.CanonicalTitle,
                x.BookEdition.BookWork.CanonicalAuthor,
                x.BookEdition.CoverImageUrl,
                x.BookEdition.Format,
                x.BookEdition.PublicationYear,
                x.MemberId,
                x.Member.DisplayName,
                x.PurchaseStore,
                x.ShelfLocation,
                x.PurchasedAt))
            .ToListAsync(cancellationToken);

        return Results.Ok(new BookCopyPageResponse(items, page, pageSize, totalCount));
    }

    private static Dictionary<string, string[]> ValidateListQuery(string? search, string sort, int page, int pageSize)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (search?.Length > MaxSearchLength)
        {
            errors["search"] = [$"Search must be {MaxSearchLength} characters or fewer."];
        }

        if (sort is not ("recent" or "title" or "author"))
        {
            errors["sort"] = ["Sort must be recent, title, or author."];
        }

        if (page is < 1 or > MaxPage)
        {
            errors["page"] = [$"Page must be between 1 and {MaxPage}."];
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = [$"Page size must be between 1 and {MaxPageSize}."];
        }

        return errors;
    }

    private static string EscapeLikePattern(string value)
    {
        return value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
    }

    private static async Task<IResult> CreateBookCopyAsync(
        CreateBookCopyRequest request,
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

        if (ApiValidation.Required(
                new ValidationField("bookEditionId", request.BookEditionId?.ToString(), "Book edition id is required."))
            is IResult validationProblem)
        {
            return validationProblem;
        }

        if (request.BookEditionId == Guid.Empty)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["bookEditionId"] = ["Book edition id must not be empty."],
            });
        }

        var bookEditionId = request.BookEditionId.GetValueOrDefault();

        var family = await LoadFamilyForDuplicateDetectionAsync(db, current.FamilyId, cancellationToken);
        if (family is null)
        {
            return Results.NotFound();
        }

        var member = family.Members.SingleOrDefault(x => x.Id == current.MemberId);
        if (member is null || !member.IsActive)
        {
            return Results.Unauthorized();
        }

        var edition = await LoadBookEditionAsync(db, bookEditionId, cancellationToken);
        if (edition is null)
        {
            return Results.NotFound();
        }

        ManualBookIntakeResult intakeResult;
        try
        {
            intakeResult = ManualBookIntakeRecorder.RecordWithDuplicateDetection(
                family,
                new ManualBookIntakeRequest(
                    edition,
                    member,
                    request.DuplicateStatus,
                    request.Condition,
                    request.PurchaseStore,
                    request.PurchasePrice,
                    request.ShelfLocation,
                    request.PurchasedAt,
                    request.IntakeNotes));
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentOutOfRangeException or ArgumentException)
        {
            return Results.Problem(
                detail: exception.Message,
                statusCode: StatusCodes.Status400BadRequest);
        }

        await db.SaveChangesAsync(cancellationToken);

        var response = ManualBookIntakeResponseFactory.Create(intakeResult);
        return Results.CreatedAtRoute(
            "GetBookCopy",
            new { bookCopyId = response.Copy.BookCopyId },
            response);
    }

    private static async Task<IResult> GetBookCopyAsync(
        Guid bookCopyId,
        LibroryDbContext db,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        var copy = await db.BookCopies
            .AsNoTracking()
            .Include(x => x.BookEdition)
                .ThenInclude(x => x.BookWork)
            .Include(x => x.Member)
            .Include(x => x.PurchasedByMember)
            .SingleOrDefaultAsync(x => x.Id == bookCopyId && x.FamilyId == current.FamilyId, cancellationToken);

        if (copy is null)
        {
            return Results.NotFound();
        }

        // The auth cookie keeps the language from sign-in, so read the saved one.
        var preferredLanguage = await db.Members
            .Where(x => x.Id == current.MemberId && x.FamilyId == current.FamilyId)
            .Select(x => x.PreferredLanguage)
            .SingleOrDefaultAsync(cancellationToken);

        return Results.Ok(BookCopyResponseFactory.CreateDetail(copy, preferredLanguage));
    }

    private static Task<Family?> LoadFamilyForDuplicateDetectionAsync(
        LibroryDbContext db,
        Guid familyId,
        CancellationToken cancellationToken)
    {
        return db.Families
            .Include(x => x.Members)
            .Include(x => x.BookCopies)
                .ThenInclude(x => x.BookEdition)
                    .ThenInclude(x => x.BookWork)
            .SingleOrDefaultAsync(x => x.Id == familyId, cancellationToken);
    }

    private static Task<BookEdition?> LoadBookEditionAsync(
        LibroryDbContext db,
        Guid bookEditionId,
        CancellationToken cancellationToken)
    {
        return db.BookEditions
            .Include(x => x.BookWork)
            .SingleOrDefaultAsync(x => x.Id == bookEditionId, cancellationToken);
    }
}
