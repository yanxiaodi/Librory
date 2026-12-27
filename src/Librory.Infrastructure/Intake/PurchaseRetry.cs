using Librory.Application.Intake;
using Npgsql;

namespace Librory.Infrastructure.Intake;

internal static class PurchaseRetry
{
    private const int MaxRetryCount = 2;

    /// <summary>
    /// Runs a purchase again after a serialization failure or deadlock. Every attempt must use a new scope and transaction.
    /// </summary>
    public static async Task<T> RunAsync<T>(Func<Task<T>> attempt, Func<Exception, bool>? isAlsoRetryable = null)
    {
        Exception? lastFailure = null;
        for (var retry = 0; retry <= MaxRetryCount; retry++)
        {
            try
            {
                return await attempt();
            }
            catch (Exception exception) when (
                IsRetryablePostgresFailure(exception)
                || isAlsoRetryable?.Invoke(exception) == true)
            {
                lastFailure = exception;
            }
        }

        throw new PurchaseRetryableException(
            "The purchase could not be completed because the database transaction was repeatedly contended. Retry the purchase.",
            lastFailure!);
    }

    private static bool IsRetryablePostgresFailure(Exception exception)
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
}
