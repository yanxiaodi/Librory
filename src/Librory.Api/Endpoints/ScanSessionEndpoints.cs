using System.Data;
using Librory.Api.Contracts;
using Librory.Api.Validation;
using Librory.Application.Families;
using Librory.Application.Metadata;
using Librory.Application.Recognition;
using Librory.Application.Scanning;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Librory.Api.Endpoints;

internal static class ScanSessionEndpoints
{
    public static IEndpointRouteBuilder MapScanSessionEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var group = app.MapGroup("/api/family/current/scan-sessions")
            .RequireAuthorization()
            .WithTags("Scanning");

        group.MapPost(string.Empty, CreateScanSessionAsync)
            .WithName("CreateScanSession")
            .WithSummary("Create a scan session.")
            .WithDescription("Creates a temporary shelf scan session and stores any initial recognized candidates.")
            .Produces<ScanSessionResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost("uploads", UploadShelfPhotoAsync)
            .WithName("UploadShelfPhoto")
            .WithSummary("Upload a shelf photo.")
            .WithDescription("Stores a temporary shelf photo and creates a scan session for downstream processing.")
            .Produces<ScanSessionResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPut("{scanSessionId:guid}/candidates/{candidateId:guid}", CorrectScanCandidateAsync)
            .WithName("CorrectScanCandidate")
            .WithSummary("Correct a scan candidate.")
            .WithDescription("Updates a single scan candidate in place without disturbing the rest of the session.")
            .Produces<ScanSessionResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        group.MapPost("{scanSessionId:guid}/candidates/{candidateId:guid}/resolve", ResolveScanCandidateAsync)
            .WithName("ResolveScanCandidate")
            .WithSummary("Promote a scan candidate.")
            .WithDescription("Promotes a scan candidate into canonical catalog data and removes it from the temporary session.")
            .Produces<BookWorkResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapDelete("{scanSessionId:guid}/candidates/{candidateId:guid}", DiscardScanCandidateAsync)
            .WithName("DiscardScanCandidate")
            .WithSummary("Discard a scan candidate.")
            .WithDescription("Removes an unwanted scan candidate from the temporary session without promoting it.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet("{scanSessionId:guid}", GetScanSessionAsync)
            .WithName("GetScanSession")
            .WithSummary("Get a scan session by id.")
            .WithDescription("Returns the stored scan session and candidates for the current family.")
            .Produces<ScanSessionResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet("latest", GetLatestScanSessionAsync)
            .WithName("GetLatestScanSession")
            .WithSummary("Get the latest scan session.")
            .WithDescription("Returns the most recent non-expired scan session for the current family.")
            .Produces<ScanSessionResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> UploadShelfPhotoAsync(
        HttpRequest request,
        ICurrentFamilyContextAccessor accessor,
        IScanPhotoStorage photoStorage,
        IScanSessionService scanSessionService,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("Librory.Api.Endpoints.ScanSessionEndpoints");

        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        if (request.ContentLength is null || request.ContentLength == 0 || !request.HasFormContentType)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["photo"] = ["Shelf photo is required."],
            });
        }

        var form = await request.ReadFormAsync(cancellationToken);
        var photo = form.Files.GetFile("photo");
        if (photo is null || photo.Length <= 0)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["photo"] = ["Shelf photo is required."],
            });
        }

        if (!IsSupportedImage(photo))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["photo"] = ["Shelf photo must be a supported image file."],
            });
        }

        if (photo.Length > ScanPhotoUploadPolicy.MaxUploadBytes)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["photo"] = ["Shelf photo is too large."],
            });
        }

        string storedPhotoPath;
        try
        {
            await using var source = photo.OpenReadStream();
            storedPhotoPath = await photoStorage.StoreTemporaryAsync(
                source,
                photo.FileName,
                photo.ContentType ?? string.Empty,
                cancellationToken);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["photo"] = [exception.Message],
            });
        }
        catch (ArgumentException exception)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["photo"] = [exception.Message],
            });
        }

        try
        {
            var dto = await scanSessionService.StartShelfScanAsync(
                new ScanShelfRequest(
                    current.FamilyId,
                    ToLanguageCode(current.PreferredLanguage),
                    storedPhotoPath,
                    null),
                cancellationToken);

            logger.LogInformation(
                "Created scan session {ScanSessionId} for family {FamilyId} ({PhotoLength} bytes).",
                dto.ScanSessionId,
                current.FamilyId,
                photo.Length);

            return Results.Created(
                $"/api/family/current/scan-sessions/{dto.ScanSessionId}",
                ToResponse(dto));
        }
        catch (ArgumentOutOfRangeException exception)
        {
            await photoStorage.DeleteAsync(storedPhotoPath, cancellationToken);
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["photo"] = [exception.Message],
            });
        }
        catch (ArgumentException exception)
        {
            await photoStorage.DeleteAsync(storedPhotoPath, cancellationToken);
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["photo"] = [exception.Message],
            });
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException)
        {
            await photoStorage.DeleteAsync(storedPhotoPath, cancellationToken);
            return exception switch
            {
                UnauthorizedAccessException => Results.Unauthorized(),
                KeyNotFoundException => Results.NotFound(),
                _ => Results.Problem(
                    detail: exception.Message,
                    statusCode: StatusCodes.Status400BadRequest),
            };
        }
        catch
        {
            await photoStorage.DeleteAsync(storedPhotoPath, cancellationToken);
            throw;
        }
    }

    private static async Task<IResult> CreateScanSessionAsync(
        CreateScanSessionRequest request,
        ICurrentFamilyContextAccessor accessor,
        IScanSessionService scanSessionService,
        IBookRecognitionJobService recognitionJobService,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        if (request.RecognitionJobId == Guid.Empty)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["recognitionJobId"] = ["Recognition job id is required."],
            });
        }

        var retentionWindow = TryCreateRetentionWindow(request.RetentionWindowDays, out var retentionProblem);
        if (retentionProblem is not null)
        {
            return retentionProblem;
        }

        if (request.Candidates is not null && request.Candidates.Any(candidate => candidate is null))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["candidates"] = ["Candidate entries cannot be null."],
            });
        }

        var metadataErrors = ValidateMetadataMatches(request.Candidates);
        if (metadataErrors.Count > 0)
        {
            return Results.ValidationProblem(metadataErrors);
        }

        var candidateErrors = ValidateCandidateFields(request.Candidates);
        if (candidateErrors.Count > 0)
        {
            return Results.ValidationProblem(candidateErrors);
        }

        // The photo path is deleted when the session expires, so it always comes from the stored job, never the client.
        var recognitionJob = await recognitionJobService.GetAsync(
            current.FamilyId,
            request.RecognitionJobId,
            cancellationToken);
        if (recognitionJob is null)
        {
            return Results.NotFound();
        }

        try
        {
            var dto = await scanSessionService.StartShelfScanAsync(
                new ScanShelfRequest(
                    current.FamilyId,
                    ToLanguageCode(current.PreferredLanguage),
                    recognitionJob.SourcePhotoPath,
                    retentionWindow,
                    request.Candidates?.Select(candidate => new ScanCandidateInput(
                            candidate.DisplayTitle,
                            candidate.ConfidenceLabel,
                            candidate.Author,
                            candidate.RecommendationScore,
                            candidate.IsAlreadyOwned,
                            candidate.DuplicateMessage,
                            candidate.DetectedLanguage,
                            candidate.RecognitionEvidence,
                            candidate.RecognitionRank,
                            candidate.MetadataMatches?
                                .Select(ToMetadataCandidate)
                                .ToArray()))
                        .ToList(),
                    request.TargetMemberId),
                cancellationToken);

            return Results.Created(
                $"/api/family/current/scan-sessions/{dto.ScanSessionId}",
                ToResponse(dto));
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException or ArgumentOutOfRangeException or ArgumentException)
        {
            return exception switch
            {
                UnauthorizedAccessException => Results.Unauthorized(),
                KeyNotFoundException => Results.NotFound(),
                _ => Results.Problem(
                    detail: exception.Message,
                    statusCode: StatusCodes.Status400BadRequest),
            };
        }
    }

    private static string ToLanguageCode(PreferredLanguage preferredLanguage)
    {
        return preferredLanguage switch
        {
            PreferredLanguage.Chinese => "zh",
            _ => "en",
        };
    }

    private static bool IsSupportedImage(IFormFile photo)
    {
        return photo.ContentType is not null && ScanPhotoUploadPolicy.AllowedImageContentTypes.Contains(photo.ContentType);
    }

    private static bool IsSerializationFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: "40001" or "40P01" })
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<IResult> GetScanSessionAsync(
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

        var family = await LoadFamilyForDuplicateDetectionAsync(db, current.FamilyId, scanSessionId, cancellationToken);
        if (family is null)
        {
            return Results.NotFound();
        }

        var session = await LoadScanSessionAsync(db, current.FamilyId, scanSessionId, cancellationToken);
        if (session is null || session.IsExpired())
        {
            return Results.NotFound();
        }

        return Results.Ok(ToResponse(family, session));
    }

    private static async Task<IResult> GetLatestScanSessionAsync(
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
            .Include(x => x.Candidates)
            .Where(x => x.FamilyId == current.FamilyId && x.ExpiresAt > DateTimeOffset.UtcNow)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (session is null)
        {
            return Results.NotFound();
        }

        var family = await LoadFamilyForDuplicateDetectionAsync(db, current.FamilyId, session.Id, cancellationToken);
        if (family is null)
        {
            return Results.NotFound();
        }

        return Results.Ok(ToResponse(family, session));
    }

    private static async Task<IResult> CorrectScanCandidateAsync(
        Guid scanSessionId,
        Guid candidateId,
        UpdateScanCandidateRequest request,
        LibroryDbContext db,
        IScanSessionService scanSessionService,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (ApiValidation.Required(
                new ValidationField("displayTitle", request.DisplayTitle, "Display title is required."),
                new ValidationField("confidenceLabel", request.ConfidenceLabel, "Confidence label is required."))
            is IResult validationProblem)
        {
            return validationProblem;
        }

        if (request.MetadataMatches is { Count: > MetadataCandidateValidation.MaxMatchCount })
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["metadataMatches"] =
                [
                    $"Metadata matches must contain {MetadataCandidateValidation.MaxMatchCount} entries or fewer.",
                ],
            });
        }

        var candidateErrors = ScanCandidateValidation.Validate(
            request.DisplayTitle,
            request.ConfidenceLabel,
            request.Author,
            request.DuplicateMessage,
            request.RecognitionEvidence);
        if (candidateErrors.Count > 0)
        {
            return Results.ValidationProblem(candidateErrors);
        }

        var metadataErrors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (request.MetadataMatches is not null)
        {
            for (var index = 0; index < request.MetadataMatches.Count; index++)
            {
                if (request.MetadataMatches[index] is null)
                {
                    metadataErrors[$"metadataMatches[{index}]"] = ["Metadata entries cannot be null."];
                    continue;
                }

                MetadataCandidateValidation.Merge(
                    metadataErrors,
                    MetadataCandidateValidation.Validate(request.MetadataMatches[index], $"metadataMatches[{index}]"));
            }
        }

        if (metadataErrors.Count > 0)
        {
            return Results.ValidationProblem(metadataErrors);
        }

        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            var dto = await scanSessionService.ApplyCorrectionAsync(
                scanSessionId,
                candidateId,
                new CorrectionRequest(
                    request.DisplayTitle,
                    request.ConfidenceLabel,
                    request.Author,
                    request.RecommendationScore,
                    request.IsAlreadyOwned,
                    request.DuplicateMessage,
                    request.RecognitionEvidence,
                    request.RecognitionRank,
                    request.MetadataMatches?
                        .Select(ToMetadataCandidate)
                        .ToArray()),
                cancellationToken);

            var family = await LoadFamilyForDuplicateDetectionAsync(db, current.FamilyId, scanSessionId, cancellationToken);
            return family is null
                ? Results.NotFound()
                : Results.Ok(ToResponse(family, dto));
        }
        catch (InvalidOperationException exception) when (IsSerializationFailure(exception))
        {
            return Results.Conflict();
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException or ArgumentOutOfRangeException or ArgumentException)
        {
            return exception switch
            {
                UnauthorizedAccessException => Results.Unauthorized(),
                KeyNotFoundException => Results.NotFound(),
                _ => Results.Problem(
                    detail: exception.Message,
                    statusCode: StatusCodes.Status400BadRequest),
            };
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict();
        }
        catch (DbUpdateException exception) when (IsSerializationFailure(exception))
        {
            return Results.Conflict();
        }
        catch (PostgresException exception) when (exception.SqlState is "40001" or "40P01")
        {
            return Results.Conflict();
        }
    }

    private static async Task<IResult> ResolveScanCandidateAsync(
        Guid scanSessionId,
        Guid candidateId,
        ResolveScanCandidateRequest request,
        IScanSessionService scanSessionService,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (ApiValidation.Required(
                new ValidationField("title", request.Title, "Title is required."))
            is IResult validationProblem)
        {
            return validationProblem;
        }

        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        var title = request.Title.Trim();

        try
        {
            var work = await scanSessionService.ResolveCandidateAsync(
                scanSessionId,
                candidateId,
                title,
                request.Author,
                request.Isbn,
                request.Format,
                request.PublicationYear,
                cancellationToken);

            return Results.Created($"/api/book-works/{work.Id}", BookWorkResponseFactory.Create(work));
        }
        catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException or ArgumentOutOfRangeException or ArgumentException)
        {
            return exception switch
            {
                KeyNotFoundException => Results.NotFound(),
                _ => Results.Problem(
                    detail: exception.Message,
                    statusCode: StatusCodes.Status400BadRequest),
            };
        }
    }

    private static async Task<IResult> DiscardScanCandidateAsync(
        Guid scanSessionId,
        Guid candidateId,
        IScanSessionService scanSessionService,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            await scanSessionService.DiscardCandidateAsync(scanSessionId, candidateId, cancellationToken);
            return Results.NoContent();
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Results.Problem(detail: exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    private static Task<ScanSession?> LoadScanSessionAsync(
        LibroryDbContext db,
        Guid familyId,
        Guid scanSessionId,
        CancellationToken cancellationToken)
    {
        return db.ScanSessions
            .Include(x => x.Candidates)
            .SingleOrDefaultAsync(x => x.FamilyId == familyId && x.Id == scanSessionId, cancellationToken);
    }

    private static async Task<Family?> LoadFamilyForDuplicateDetectionAsync(
        LibroryDbContext db,
        Guid familyId,
        Guid scanSessionId,
        CancellationToken cancellationToken)
    {
        var family = await db.Families
            .AsSplitQuery()
            .Include(x => x.BookCopies)
                .ThenInclude(x => x.BookEdition)
                    .ThenInclude(x => x.BookWork)
            .Include(x => x.Members)
            .SingleOrDefaultAsync(x => x.Id == familyId, cancellationToken);

        if (family is null)
        {
            return null;
        }

        // Duplicate detection needs each copy's edition and work, while the purchase
        // response needs all editions only for works reached through a purchased scan
        // candidate. Avoid expanding every family work on ordinary session reads.
        var purchasedWorkIds = await (
            from candidate in db.ScanCandidates
            join copy in db.BookCopies on candidate.PurchasedBookCopyId equals (Guid?)copy.Id
            join edition in db.BookEditions on copy.BookEditionId equals edition.Id
            where candidate.ScanSession.FamilyId == familyId
                  && candidate.ScanSessionId == scanSessionId
                  && candidate.PurchaseStatus == PurchaseStatus.Purchased
            select edition.BookWorkId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (purchasedWorkIds.Count > 0)
        {
            await db.BookEditions
                .Where(edition => purchasedWorkIds.Contains(edition.BookWorkId))
                .LoadAsync(cancellationToken);
        }

        return family;
    }

    private static TimeSpan? TryCreateRetentionWindow(int? retentionWindowDays, out IResult? validationProblem)
    {
        validationProblem = null;

        if (retentionWindowDays is null)
        {
            return null;
        }

        if (retentionWindowDays <= 0)
        {
            validationProblem = Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["retentionWindowDays"] = ["Retention window days must be positive."],
            });
            return null;
        }

        try
        {
            return TimeSpan.FromDays(retentionWindowDays.Value);
        }
        catch (OverflowException)
        {
            validationProblem = Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["retentionWindowDays"] = ["Retention window days is too large."],
            });
            return null;
        }
    }

    private static ScanSessionResponse ToResponse(Family family, ScanSession session)
    {
        var dto = ScanSessionDtoFactory.Create(family, session);
        return ToResponse(family, dto);
    }

    private static ScanSessionResponse ToResponse(ScanSessionDto dto)
    {
        return ToResponse(null, dto);
    }

    private static ScanSessionResponse ToResponse(Family? family, ScanSessionDto dto)
    {
        var candidates = dto.Candidates
            .Select(candidate => new ScanCandidateResponse(
                candidate.Id,
                candidate.DisplayTitle,
                candidate.Author,
                candidate.RecommendationScore,
                candidate.IsAlreadyOwned,
                candidate.DuplicateMessage,
                candidate.ConfidenceLabel,
                candidate.DetectedLanguage,
                candidate.RecognitionRank,
                ToMetadataSnapshotResponse(candidate.MetadataSnapshot),
                candidate.PurchaseStatus,
                candidate.PurchasedBookCopyId,
                candidate.PurchaseRequestId,
                candidate.PurchasedAt,
                ToPurchaseResponse(family, candidate)))
            .ToList();

        return new ScanSessionResponse(
            dto.ScanSessionId,
            dto.FamilyId,
            dto.ShelfPhotoPath,
            candidates,
            dto.ExpiresAt,
            dto.TargetMemberId,
            dto.TargetMemberDisplayName,
            dto.TargetProfileAvailable,
            dto.TargetProfileUsed,
            dto.InferredLanguage,
            dto.HasMixedLanguages);
    }

    private static Dictionary<string, string[]> ValidateMetadataMatches(
        IReadOnlyList<CreateScanCandidateRequest>? candidates)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (candidates is null)
        {
            return errors;
        }

        for (var candidateIndex = 0; candidateIndex < candidates.Count; candidateIndex++)
        {
            var matches = candidates[candidateIndex].MetadataMatches;
            if (matches is null)
            {
                continue;
            }

            if (matches.Count > MetadataCandidateValidation.MaxMatchCount)
            {
                errors[$"candidates[{candidateIndex}].metadataMatches"] =
                [
                    $"Metadata matches must contain {MetadataCandidateValidation.MaxMatchCount} entries or fewer.",
                ];
            }

            for (var matchIndex = 0; matchIndex < matches.Count; matchIndex++)
            {
                if (matches[matchIndex] is null)
                {
                    errors[$"candidates[{candidateIndex}].metadataMatches[{matchIndex}]"] = ["Metadata entries cannot be null."];
                    continue;
                }

                MetadataCandidateValidation.Merge(
                    errors,
                    MetadataCandidateValidation.Validate(
                        matches[matchIndex],
                        $"candidates[{candidateIndex}].metadataMatches[{matchIndex}]"));
            }
        }

        return errors;
    }

    private static Dictionary<string, string[]> ValidateCandidateFields(
        IReadOnlyList<CreateScanCandidateRequest>? candidates)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (candidates is null)
        {
            return errors;
        }

        for (var index = 0; index < candidates.Count; index++)
        {
            var candidate = candidates[index];
            if (candidate is null)
            {
                continue;
            }

            ScanCandidateValidation.Merge(
                errors,
                ScanCandidateValidation.Validate(
                    candidate.DisplayTitle,
                    candidate.ConfidenceLabel,
                    candidate.Author,
                    candidate.DuplicateMessage,
                    candidate.RecognitionEvidence,
                    $"candidates[{index}]"));
        }

        return errors;
    }

    private static ScanCandidatePurchaseResponse? ToPurchaseResponse(Family? family, ScanCandidateDto candidate)
    {
        if (family is null || !candidate.PurchasedBookCopyId.HasValue)
        {
            return null;
        }

        var copy = family.BookCopies.SingleOrDefault(item => item.Id == candidate.PurchasedBookCopyId.Value);
        if (copy is null)
        {
            return null;
        }

        return new ScanCandidatePurchaseResponse(
            BookCopyResponseFactory.Create(copy),
            BookWorkResponseFactory.Create(copy.BookEdition.BookWork),
            copy.BookEditionId,
            copy.BookEdition.IsProvisional);
    }

    private static BookMetadataCandidate ToMetadataCandidate(BookMetadataImportCandidateRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new BookMetadataCandidate(
            request.Source,
            request.SourceId,
            request.Title,
            request.Subtitle,
            request.Authors ?? [],
            request.Publisher,
            request.PublishedDate,
            request.Language,
            request.Description,
            request.Isbn10,
            request.Isbn13,
            request.ThumbnailUrl,
            request.InfoUrl);
    }

    private static ScanCandidateMetadataSnapshotResponse? ToMetadataSnapshotResponse(
        ScanCandidateMetadataSnapshot? snapshot)
    {
        return snapshot is null
            ? null
            : new ScanCandidateMetadataSnapshotResponse(
                snapshot.SchemaVersion,
                snapshot.EvidenceText,
                snapshot.Matches
                    .Select(candidate => new BookMetadataCandidateResponse(
                        candidate.Source,
                        candidate.SourceId,
                        candidate.Title,
                        candidate.Subtitle,
                        candidate.Authors,
                        candidate.Publisher,
                        candidate.PublishedDate,
                        candidate.Language,
                        candidate.Description,
                        candidate.Isbn10,
                        candidate.Isbn13,
                        candidate.ThumbnailUrl,
                        candidate.InfoUrl))
                    .ToList());
    }
}
