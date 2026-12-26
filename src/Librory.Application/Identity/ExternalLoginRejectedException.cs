namespace Librory.Application.Identity;

public enum ExternalLoginRejection
{
    EmailInUse,
    NoActiveFamily,

    /// <summary>The flow was started for another provider, another account, or another purpose.</summary>
    UnexpectedFlow,
}

public sealed class ExternalLoginRejectedException(ExternalLoginRejection reason)
    : Exception($"External sign-in was rejected: {reason}.")
{
    public ExternalLoginRejection Reason { get; } = reason;
}
