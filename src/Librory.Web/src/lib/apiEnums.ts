// The API serializes enums as numbers. Keep these values in step with Librory.Domain/Models.

export const MemberRole = { Member: 0, Admin: 1 } as const
export type MemberRole = (typeof MemberRole)[keyof typeof MemberRole]

export const PreferredLanguage = { English: 0, Chinese: 1 } as const
export type PreferredLanguage = (typeof PreferredLanguage)[keyof typeof PreferredLanguage]

export const ProfileVisibility = { Family: 0, Private: 1 } as const
export type ProfileVisibility = (typeof ProfileVisibility)[keyof typeof ProfileVisibility]

export const FamilyInvitationStatus = { Pending: 0, Accepted: 1, Expired: 2, Revoked: 3, Superseded: 4 } as const
export type FamilyInvitationStatus = (typeof FamilyInvitationStatus)[keyof typeof FamilyInvitationStatus]

export const memberRoleLabels: Record<MemberRole, string> = {
  [MemberRole.Member]: 'Member',
  [MemberRole.Admin]: 'Admin',
}

export const invitationStatusLabels: Record<FamilyInvitationStatus, string> = {
  [FamilyInvitationStatus.Pending]: 'Pending',
  [FamilyInvitationStatus.Accepted]: 'Accepted',
  [FamilyInvitationStatus.Expired]: 'Expired',
  [FamilyInvitationStatus.Revoked]: 'Revoked',
  [FamilyInvitationStatus.Superseded]: 'Replaced',
}
