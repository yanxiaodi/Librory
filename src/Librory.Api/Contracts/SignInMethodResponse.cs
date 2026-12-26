using Librory.Domain.Models;

namespace Librory.Api.Contracts;

public sealed record SignInMethodResponse(ExternalIdentityProvider Provider, string? Email);
