using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Librory.Application.Families;

public sealed class CurrentFamilyContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        ICurrentFamilyContextAccessor accessor,
        IActiveMembershipReader memberships)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(accessor);
        ArgumentNullException.ThrowIfNull(memberships);

        accessor.Current = null;

        if (CurrentFamilyContextResolver.TryResolve(context.User, out var claimed) && claimed is not null)
        {
            // The cookie can outlive the membership, so the database decides who the member is on every request.
            accessor.Current = await memberships.FindAsync(claimed.FamilyId, claimed.MemberId, context.RequestAborted);

            if (accessor.Current is null)
            {
                // Endpoints that only require a signed-in user must reject a deactivated member too.
                context.User = new ClaimsPrincipal(new ClaimsIdentity());
            }
        }

        await next(context);
    }
}
