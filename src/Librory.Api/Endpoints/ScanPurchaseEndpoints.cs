using Librory.Api.Contracts;
using Librory.Api.Validation;
using Librory.Application.Families;
using Librory.Application.Intake;

namespace Librory.Api.Endpoints;

internal static class ScanPurchaseEndpoints
{
    private const int MaxManualTitleLength = 300;
    private const int MaxManualAuthorLength = 300;
    private const int MaxIsbnLength = 32;
    private const int MaxFormatLength = 64;

    public static IEndpointRouteBuilder MapScanPurchaseEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapPost(
                "/api/family/current/scan-sessions/{scanSessionId:guid}/candidates/{candidateId:guid}/purchase",
                PurchaseAsync)
            .RequireAuthorization()
            .WithTags("Scanning")
            .WithName("PurchaseScanCandidate")
            .WithSummary("Purchase a scan candidate into the family library.")
            .Produces<ScanPurchaseResponse>(StatusCodes.Status201Created)
            .Produces<DuplicateConfirmationResponse>(StatusCodes.Status409Conflict)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> PurchaseAsync(
        Guid scanSessionId,
        Guid candidateId,
        ConfirmScanPurchaseRequest? request,
        ICurrentFamilyContextAccessor accessor,
        IScanPurchaseService purchaseService,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["request"] = ["Purchase request is required."],
            });
        }

        if (ApiValidation.Required(
                new ValidationField("purchaseRequestId", request.PurchaseRequestId.ToString(), "Purchase request id is required."),
                new ValidationField("ownerMemberId", request.OwnerMemberId.ToString(), "Owner member id is required."))
            is IResult validationProblem)
        {
            return validationProblem;
        }

        if (request.SelectedMetadata is not null)
        {
            var metadataErrors = MetadataCandidateValidation.Validate(request.SelectedMetadata, "selectedMetadata");
            if (metadataErrors.Count > 0)
            {
                return Results.ValidationProblem(metadataErrors);
            }
        }

        var purchaseErrors = ValidatePurchaseFields(request);
        if (purchaseErrors.Count > 0)
        {
            return Results.ValidationProblem(purchaseErrors);
        }

        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        return await PurchaseEndpointResults.HandleAsync(async () =>
        {
            var result = await purchaseService.PurchaseAsync(
                new ScanPurchaseRequest(
                    scanSessionId,
                    candidateId,
                    request.PurchaseRequestId,
                    request.OwnerMemberId,
                    request.SelectedMetadata?.ToCandidate(),
                    request.DuplicateResolution,
                    request.DuplicateStatus,
                    request.ExistingBookEditionId,
                    request.ExistingBookWorkId,
                    request.ManualTitle,
                    request.ManualAuthor,
                    request.Isbn,
                    request.Format,
                    request.PublicationYear,
                    request.Condition,
                    request.PurchaseStore,
                    request.PurchasePrice,
                    request.ShelfLocation,
                    request.PurchasedAt,
                    request.IntakeNotes,
                    request.WishlistItemId),
                cancellationToken);

            var response = new ScanPurchaseResponse(
                BookCopyResponseFactory.Create(result.Copy),
                BookWorkResponseFactory.Create(result.Work),
                result.Edition.Id,
                result.Edition.IsProvisional,
                result.Copy.DuplicateStatus,
                result.IsReplay);

            return Results.CreatedAtRoute(
                "GetBookCopy",
                new { bookCopyId = result.Copy.Id },
                response);
        });
    }

    private static Dictionary<string, string[]> ValidatePurchaseFields(ConfirmScanPurchaseRequest request)
    {
        var errors = PurchaseValidation.ValidateCopyFields(
            request.Condition,
            request.PurchaseStore,
            request.PurchasePrice,
            request.ShelfLocation,
            request.PurchasedAt,
            request.IntakeNotes);
        PurchaseValidation.AddMaxLength(errors, "manualTitle", request.ManualTitle, MaxManualTitleLength);
        PurchaseValidation.AddMaxLength(errors, "manualAuthor", request.ManualAuthor, MaxManualAuthorLength);
        PurchaseValidation.AddMaxLength(errors, "isbn", request.Isbn, MaxIsbnLength);
        PurchaseValidation.AddMaxLength(errors, "format", request.Format, MaxFormatLength);

        if (request.PublicationYear is < 1000 or > 9999)
        {
            errors["publicationYear"] = ["Publication year must be between 1000 and 9999."];
        }

        return errors;
    }
}
