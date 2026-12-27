// The API serializes enums as numbers. Keep these values in step with Librory.Domain/Models.

export const MemberRole = { Member: 0, Admin: 1 } as const
export type MemberRole = (typeof MemberRole)[keyof typeof MemberRole]

export const PreferredLanguage = { English: 0, Chinese: 1 } as const
export type PreferredLanguage = (typeof PreferredLanguage)[keyof typeof PreferredLanguage]

export const ProfileVisibility = { Family: 0, Private: 1 } as const
export type ProfileVisibility = (typeof ProfileVisibility)[keyof typeof ProfileVisibility]

export const FamilyInvitationStatus = { Pending: 0, Accepted: 1, Expired: 2, Revoked: 3, Superseded: 4 } as const
export type FamilyInvitationStatus = (typeof FamilyInvitationStatus)[keyof typeof FamilyInvitationStatus]

export const DuplicateResolution = { NotSpecified: 0, ExistingEdition: 1, SameWorkNewEdition: 2, NewWork: 3 } as const
export type DuplicateResolution = (typeof DuplicateResolution)[keyof typeof DuplicateResolution]

export const BookCopyDuplicateStatus = { Unchecked: 0, ConfirmedUnique: 1, ConfirmedDuplicate: 2 } as const
export type BookCopyDuplicateStatus = (typeof BookCopyDuplicateStatus)[keyof typeof BookCopyDuplicateStatus]

export const RecommendationStatus = { NotStarted: 0, Running: 1, Ready: 2, Failed: 3, NoPreferences: 4, ProfileNotAllowed: 5 } as const
export type RecommendationStatus = (typeof RecommendationStatus)[keyof typeof RecommendationStatus]

export const RecommendationStrength = { Weak: 0, Possible: 1, Strong: 2 } as const
export type RecommendationStrength = (typeof RecommendationStrength)[keyof typeof RecommendationStrength]

export const RecommendationReasonCode = {
  ExcludedAuthor: 0,
  ExcludedGenre: 1,
  ExcludedStyle: 2,
  ForYoungerReaders: 3,
  ForOlderReaders: 4,
  FavoriteGenre: 5,
  FavoriteStyle: 6,
  FavoriteAuthor: 7,
  PreferredLanguage: 8,
  AgeFits: 9,
  OverallPreferences: 10,
} as const
export type RecommendationReasonCode = (typeof RecommendationReasonCode)[keyof typeof RecommendationReasonCode]
