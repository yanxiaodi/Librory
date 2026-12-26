namespace Librory.Application.Families;

public interface IActiveMembershipReader
{
    /// <summary>
    /// Returns the stored context for an active member of the family, or <c>null</c> when the member is deactivated,
    /// missing, or belongs to another family.
    /// </summary>
    Task<CurrentFamilyContext?> FindAsync(Guid familyId, Guid memberId, CancellationToken cancellationToken);
}
