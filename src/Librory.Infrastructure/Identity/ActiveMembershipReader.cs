using Librory.Application.Families;
using Librory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Librory.Infrastructure.Identity;

public sealed class ActiveMembershipReader(LibroryDbContext db) : IActiveMembershipReader
{
    public Task<CurrentFamilyContext?> FindAsync(Guid familyId, Guid memberId, CancellationToken cancellationToken) =>
        db.Members
            .AsNoTracking()
            .Where(x => x.Id == memberId && x.FamilyId == familyId && x.IsActive)
            .Select(x => new CurrentFamilyContext(
                x.FamilyId,
                x.Id,
                x.Role,
                x.PreferredLanguage,
                x.UserAccountId ?? Guid.Empty))
            .SingleOrDefaultAsync(cancellationToken);
}
