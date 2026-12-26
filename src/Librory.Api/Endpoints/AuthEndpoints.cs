using System.Security.Claims;
using Librory.Api.Authentication;
using Librory.Api.Contracts;
using Librory.Application.Families;
using Librory.Application.Identity;
using Librory.Domain.Models;
using Librory.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Librory.Api.Endpoints;

internal static class AuthEndpoints
{
    // Stored in the protected OAuth state, and copied by the framework into the protected external cookie.
    private const string ProviderItem = "librory.provider";
    private const string LinkAccountItem = "librory.link_account_id";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var auth = app.MapGroup("/auth");

        auth.MapGet("/google/start", async (HttpContext context) => await StartAsync(context, ExternalIdentityProvider.Google, "/auth/google/callback"))
            .AllowAnonymous()
            .WithTags("Authentication")
            .WithName("AuthGoogleStart");

        auth.MapGet("/google/callback", async (HttpContext context) => await HandleCallbackAsync(context, ExternalIdentityProvider.Google))
            .AllowAnonymous()
            .WithTags("Authentication")
            .WithName("AuthGoogleCallback");

        auth.MapGet("/microsoft/start", async (HttpContext context) => await StartAsync(context, ExternalIdentityProvider.Microsoft, "/auth/microsoft/callback"))
            .AllowAnonymous()
            .WithTags("Authentication")
            .WithName("AuthMicrosoftStart");

        auth.MapGet("/microsoft/callback", async (HttpContext context) => await HandleCallbackAsync(context, ExternalIdentityProvider.Microsoft))
            .AllowAnonymous()
            .WithTags("Authentication")
            .WithName("AuthMicrosoftCallback");

        auth.MapGet("/google/link", async (HttpContext context) => await StartLinkAsync(context, ExternalIdentityProvider.Google, "/auth/google/link/callback"))
            .RequireAuthorization()
            .WithTags("Authentication")
            .WithName("AuthGoogleLink");

        auth.MapGet("/google/link/callback", async (HttpContext context) => await HandleLinkCallbackAsync(context, ExternalIdentityProvider.Google))
            .AllowAnonymous()
            .WithTags("Authentication")
            .WithName("AuthGoogleLinkCallback");

        auth.MapGet("/microsoft/link", async (HttpContext context) => await StartLinkAsync(context, ExternalIdentityProvider.Microsoft, "/auth/microsoft/link/callback"))
            .RequireAuthorization()
            .WithTags("Authentication")
            .WithName("AuthMicrosoftLink");

        auth.MapGet("/microsoft/link/callback", async (HttpContext context) => await HandleLinkCallbackAsync(context, ExternalIdentityProvider.Microsoft))
            .AllowAnonymous()
            .WithTags("Authentication")
            .WithName("AuthMicrosoftLinkCallback");

        app.MapGet("/api/account/sign-in-methods", ListSignInMethodsAsync)
            .RequireAuthorization()
            .WithTags("Authentication")
            .WithName("ListSignInMethods")
            .WithSummary("List the sign-in methods of the current account.")
            .Produces<IReadOnlyList<SignInMethodResponse>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        auth.MapPost("/logout", async (HttpContext context) => await LogoutAsync(context))
            .AllowAnonymous()
            .WithTags("Authentication")
            .WithName("AuthLogout");

        return app;
    }

    private static async Task StartLinkAsync(HttpContext context, ExternalIdentityProvider provider, string redirectUri)
    {
        if (GetCurrentAccountId(context) is not Guid accountId)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        await StartAsync(context, provider, redirectUri, accountId);
    }

    private static async Task StartAsync(
        HttpContext context,
        ExternalIdentityProvider provider,
        string redirectUri,
        Guid? linkAccountId = null)
    {
        var returnUrl = GetSafeReturnUrl(context.Request.Query["returnUrl"]);
        var properties = new AuthenticationProperties
        {
            RedirectUri = $"{redirectUri}?returnUrl={Uri.EscapeDataString(returnUrl)}",
        };
        properties.Items[ProviderItem] = provider.ToString();
        if (linkAccountId is not null)
        {
            properties.Items[LinkAccountItem] = linkAccountId.Value.ToString();
        }

        await context.ChallengeAsync(provider.ToString(), properties);
    }

    private static Guid? GetCurrentAccountId(HttpContext context)
    {
        var accountId = context.RequestServices.GetRequiredService<ICurrentFamilyContextAccessor>().Current?.AccountId;
        return accountId == Guid.Empty ? null : accountId;
    }

    private static bool IsExpectedFlow(
        AuthenticationProperties? properties,
        ExternalIdentityProvider provider,
        Guid? linkAccountId)
    {
        if (properties is null
            || !properties.Items.TryGetValue(ProviderItem, out var startedProvider)
            || startedProvider != provider.ToString())
        {
            return false;
        }

        properties.Items.TryGetValue(LinkAccountItem, out var startedAccountId);
        return startedAccountId == linkAccountId?.ToString();
    }

    private static async Task HandleCallbackAsync(HttpContext context, ExternalIdentityProvider provider)
    {
        try
        {
            var loginRequest = await ResolveLoginRequestAsync(context, provider);
            if (loginRequest is null)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var loginService = context.RequestServices.GetRequiredService<IExternalLoginService>();
            var result = await loginService.SignInAsync(loginRequest, context.RequestAborted);

            await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AuthenticationSessionFactory.CreatePrincipal(result));
            await context.SignOutAsync("External");

            context.Response.Redirect(GetSafeReturnUrl(context.Request.Query["returnUrl"]));
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (ExternalLoginRejectedException exception)
        {
            await context.SignOutAsync("External");
            context.Response.Redirect(exception.Reason switch
            {
                ExternalLoginRejection.EmailInUse => "/login?error=email_in_use",
                ExternalLoginRejection.NoActiveFamily => "/login?error=no_active_family",
                _ => "/login?error=sign_in_failed",
            });
        }
        catch (Exception exception)
        {
            GetLogger(context).LogError(exception, "Sign-in with {Provider} failed.", provider);
            await context.SignOutAsync("External");
            context.Response.Redirect("/login?error=sign_in_failed");
        }
    }

    private static async Task HandleLinkCallbackAsync(HttpContext context, ExternalIdentityProvider provider)
    {
        if (GetCurrentAccountId(context) is not Guid accountId)
        {
            await context.SignOutAsync("External");
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        string outcome;
        try
        {
            var loginRequest = await ResolveLoginRequestAsync(context, provider, accountId);
            if (loginRequest is null)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            var loginService = context.RequestServices.GetRequiredService<IExternalLoginService>();
            outcome = await loginService.LinkAsync(accountId, loginRequest, context.RequestAborted) switch
            {
                ExternalIdentityLinkResult.UsedByAnotherAccount => "in_use",
                _ => "linked",
            };
        }
        catch (ExternalLoginRejectedException exception) when (exception.Reason == ExternalLoginRejection.UnexpectedFlow)
        {
            outcome = "account_changed";
        }
        catch (Exception exception) when (!context.RequestAborted.IsCancellationRequested)
        {
            GetLogger(context).LogError(exception, "Linking a {Provider} sign-in failed.", provider);
            outcome = "failed";
        }

        await context.SignOutAsync("External");
        context.Response.Redirect($"/app/settings?signInMethod={outcome}");
    }

    private static async Task<IResult> ListSignInMethodsAsync(
        LibroryDbContext db,
        ICurrentFamilyContextAccessor accessor,
        CancellationToken cancellationToken)
    {
        var current = accessor.Current;
        if (current is null)
        {
            return Results.Unauthorized();
        }

        var identities = await db.UserAccounts
            .Where(x => x.Id == current.AccountId)
            .SelectMany(x => x.ExternalIdentities)
            .OrderBy(x => x.LinkedAt)
            .Select(x => new SignInMethodResponse(x.Provider, x.Email))
            .ToListAsync(cancellationToken);

        return Results.Ok(identities);
    }

    private static ILogger GetLogger(HttpContext context) =>
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Librory.Api.Endpoints.AuthEndpoints");

    private static async Task<ExternalLoginRequest?> ResolveLoginRequestAsync(
        HttpContext context,
        ExternalIdentityProvider provider,
        Guid? linkAccountId = null)
    {
        var external = await context.AuthenticateAsync("External");
        if (external.Succeeded && external.Principal is not null)
        {
            if (!IsExpectedFlow(external.Properties, provider, linkAccountId))
            {
                throw new ExternalLoginRejectedException(ExternalLoginRejection.UnexpectedFlow);
            }

            return BuildLoginRequest(provider, external.Principal, ReadDeviceLanguage(context));
        }

        if (!context.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            return null;
        }

        var subject = context.Request.Headers["X-Test-Provider-Subject"].ToString();
        var email = context.Request.Headers["X-Test-Provider-Email"].ToString();
        var displayName = context.Request.Headers["X-Test-Provider-Name"].ToString();
        var preferredLanguageHeader = context.Request.Headers["X-Test-Preferred-Language"].ToString();

        if (string.IsNullOrWhiteSpace(subject))
        {
            return null;
        }

        var preferredLanguage = Enum.TryParse<PreferredLanguage>(preferredLanguageHeader, ignoreCase: true, out var parsedLanguage)
            ? parsedLanguage
            : ReadDeviceLanguage(context);

        return new ExternalLoginRequest(
            provider,
            subject,
            string.IsNullOrWhiteSpace(email) ? null : email,
            string.IsNullOrWhiteSpace(displayName) ? null : displayName,
            BuildFamilyName(displayName, email),
            BuildMemberDisplayName(displayName, email),
            preferredLanguage);
    }

    private static ExternalLoginRequest? BuildLoginRequest(
        ExternalIdentityProvider provider,
        ClaimsPrincipal principal,
        PreferredLanguage preferredLanguage)
    {
        var subject =
            principal.FindFirstValue(ClaimTypes.NameIdentifier) ??
            principal.FindFirstValue("sub");

        if (string.IsNullOrWhiteSpace(subject))
        {
            return null;
        }

        var email = principal.FindFirstValue(ClaimTypes.Email);
        var displayName = principal.FindFirstValue(ClaimTypes.Name);

        return new ExternalLoginRequest(
            provider,
            subject,
            email,
            displayName,
            BuildFamilyName(displayName, email),
            BuildMemberDisplayName(displayName, email),
            preferredLanguage);
    }

    // The web app writes this cookie. It only decides the language of a member created by a first sign-in.
    private static PreferredLanguage ReadDeviceLanguage(HttpContext context) =>
        context.Request.Cookies["librory_language"] == "zh" ? PreferredLanguage.Chinese : PreferredLanguage.English;

    private static string BuildFamilyName(string? displayName, string? email)
    {
        var baseName = BuildMemberDisplayName(displayName, email);
        return $"{baseName} Family";
    }

    private static string BuildMemberDisplayName(string? displayName, string? email)
    {
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            return displayName.Trim();
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            var localPart = email.Split('@', 2)[0].Trim();
            if (!string.IsNullOrWhiteSpace(localPart))
            {
                return localPart;
            }
        }

        return "Librory Member";
    }

    private static string GetSafeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl) ||
            !returnUrl.StartsWith("/", StringComparison.Ordinal) ||
            returnUrl.StartsWith("//", StringComparison.Ordinal) ||
            returnUrl.Contains('\\', StringComparison.Ordinal))
        {
            return "/app/home";
        }

        return returnUrl;
    }

    private static async Task LogoutAsync(HttpContext context)
    {
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        await context.SignOutAsync("External");
        context.Response.StatusCode = StatusCodes.Status204NoContent;
    }
}
