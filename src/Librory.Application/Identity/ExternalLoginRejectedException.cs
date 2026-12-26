namespace Librory.Application.Identity;

public enum ExternalLoginRejection
{
    EmailInUse,
    NoActiveFamily,
}

public sealed class ExternalLoginRejectedException(ExternalLoginRejection reason)
    : Exception($"External sign-in was rejected: {reason}.")
{
    public ExternalLoginRejection Reason { get; } = reason;
}
