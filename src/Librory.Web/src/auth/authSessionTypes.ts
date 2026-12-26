import type { MemberRole, PreferredLanguage } from '@/lib/apiEnums'

export type AuthStatus = 'loading' | 'anonymous' | 'authenticated'

export type FamilySummary = {
  id: string
  name: string
  memberId: string
  memberCount: number
}

export type AuthUser = {
  id: string
  displayName: string
  email?: string | null
  role?: MemberRole
  preferredLanguage?: PreferredLanguage
}

export type AuthSession = {
  status: AuthStatus
  user: AuthUser | null
  family: FamilySummary | null
}
