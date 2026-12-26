namespace Librory.Application.Identity;

public interface IExternalLoginService
{
    Task<ExternalLoginResult> SignInAsync(ExternalLoginRequest request, CancellationToken cancellationToken);

    /// <summary>Adds the external identity as another way to sign in to an existing account.</summary>
    Task<ExternalIdentityLinkResult> LinkAsync(
        Guid accountId,
        ExternalLoginRequest request,
        CancellationToken cancellationToken);
}
