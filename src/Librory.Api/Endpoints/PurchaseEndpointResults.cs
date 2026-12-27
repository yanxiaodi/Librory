using Librory.Api.Contracts;
using Librory.Application.Intake;

namespace Librory.Api.Endpoints;

internal static class PurchaseEndpointResults
{
    /// <summary>Runs a purchase and maps its failures to HTTP results.</summary>
    public static async Task<IResult> HandleAsync(Func<Task<IResult>> purchase)
    {
        try
        {
            return await purchase();
        }
        catch (DuplicateConfirmationRequiredException exception)
        {
            return Results.Conflict(new DuplicateConfirmationResponse(
                exception.Message,
                exception.DuplicateDetection.FollowUpHint,
                exception.DuplicateDetection.Matches
                    .Select(match => new DuplicateMatchResponse(
                        match.BookCopyId,
                        match.BookEditionId,
                        match.BookWorkId,
                        match.Title,
                        match.Isbn,
                        match.Format,
                        match.PublicationYear))
                    .ToList()));
        }
        catch (UnauthorizedAccessException)
        {
            return Results.Unauthorized();
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
        catch (ArgumentException exception)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                [exception.ParamName ?? "request"] = [exception.Message],
            });
        }
        catch (InvalidOperationException exception)
        {
            return Results.Problem(detail: exception.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (PurchaseRetryableException exception)
        {
            return Results.Problem(
                detail: exception.Message,
                statusCode: StatusCodes.Status503ServiceUnavailable,
                extensions: new Dictionary<string, object?>
                {
                    ["retryable"] = true,
                });
        }
    }
}
