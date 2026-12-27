namespace Librory.Api.Validation;

/// <summary>Limits for the details of a bought copy, whichever screen it was bought from.</summary>
internal static class PurchaseValidation
{
    private const int MaxConditionLength = 200;
    private const int MaxPurchaseStoreLength = 200;
    private const int MaxShelfLocationLength = 200;
    private const int MaxIntakeNotesLength = 4000;
    private static readonly TimeSpan MinimumPurchaseAge = TimeSpan.FromDays(365 * 200);
    private static readonly TimeSpan MaximumFuturePurchaseSkew = TimeSpan.FromMinutes(5);

    public static Dictionary<string, string[]> ValidateCopyFields(
        string? condition,
        string? purchaseStore,
        decimal? purchasePrice,
        string? shelfLocation,
        DateTimeOffset? purchasedAt,
        string? intakeNotes)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        AddMaxLength(errors, "condition", condition, MaxConditionLength);
        AddMaxLength(errors, "purchaseStore", purchaseStore, MaxPurchaseStoreLength);
        AddMaxLength(errors, "shelfLocation", shelfLocation, MaxShelfLocationLength);
        AddMaxLength(errors, "intakeNotes", intakeNotes, MaxIntakeNotesLength);

        if (purchasePrice is < 0m or > 9999999999999999.99m
            || purchasePrice.HasValue && purchasePrice.Value != decimal.Round(purchasePrice.Value, 2))
        {
            errors["purchasePrice"] = ["Purchase price must be non-negative and have at most two decimal places."];
        }

        var now = DateTimeOffset.UtcNow;
        if (purchasedAt is { } time
            && (time < now.Subtract(MinimumPurchaseAge) || time > now.Add(MaximumFuturePurchaseSkew)))
        {
            errors["purchasedAt"] = ["Purchase time must be within the last 200 years and not more than five minutes in the future."];
        }

        return errors;
    }

    public static void AddMaxLength(IDictionary<string, string[]> errors, string key, string? value, int maxLength)
    {
        if (value is not null && value.Trim().Length > maxLength)
        {
            errors[key] = [$"Value must be {maxLength} characters or fewer."];
        }
    }
}
