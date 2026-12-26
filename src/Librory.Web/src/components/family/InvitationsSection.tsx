import { FormEvent, useEffect, useState } from 'react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { useLanguage } from '@/i18n/languageContext'
import { createInvitation, listInvitations, resendInvitation, revokeInvitation, type FamilyInvitation } from '@/lib/familyApi'
import { FamilyInvitationStatus } from '@/lib/apiEnums'

type InvitationsSectionProps = { isAdmin: boolean }
type InvitationsError = 'loadFailed' | 'sendFailed' | 'resendFailed' | 'revokeFailed'

export function InvitationsSection({ isAdmin }: InvitationsSectionProps) {
  const { t, formatDate } = useLanguage()
  const [invitations, setInvitations] = useState<FamilyInvitation[]>([])
  const [email, setEmail] = useState('')
  const [oneTimeUrl, setOneTimeUrl] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [copied, setCopied] = useState(false)
  const [error, setError] = useState<InvitationsError | null>(null)

  const refresh = async (clearOneTimeUrl = true) => {
    setLoading(true)
    try {
      setInvitations(await listInvitations())
      if (clearOneTimeUrl) {
        setOneTimeUrl(null)
        setCopied(false)
      }
      setError(null)
    } catch {
      setError('loadFailed')
    } finally {
      setLoading(false)
    }
  }

  useEffect(() => { void refresh() }, [])

  const handleCreate = async (event: FormEvent) => {
    event.preventDefault()
    if (!email.trim()) return
    setSaving(true)
    try {
      const invitation = await createInvitation({ email: email.trim() })
      setEmail('')
      setOneTimeUrl(invitation.invitationUrl ?? null)
      setCopied(false)
      await refresh(false)
    } catch {
      setError('sendFailed')
    } finally {
      setSaving(false)
    }
  }

  const handleResend = async (invitationId: string) => {
    setSaving(true)
    try {
      const invitation = await resendInvitation(invitationId)
      setOneTimeUrl(invitation.invitationUrl ?? null)
      setCopied(false)
      await refresh(false)
    } catch {
      setError('resendFailed')
    } finally {
      setSaving(false)
    }
  }

  const handleRevoke = async (invitationId: string) => {
    setSaving(true)
    try {
      await revokeInvitation(invitationId)
      await refresh()
    } catch {
      setError('revokeFailed')
    } finally {
      setSaving(false)
    }
  }

  const copyUrl = async () => {
    if (!oneTimeUrl) return
    await navigator.clipboard.writeText(oneTimeUrl)
    setCopied(true)
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t.invitations.title}</CardTitle>
        <p className="text-sm leading-6 text-[var(--text-secondary)]">{t.invitations.description}</p>
      </CardHeader>
      <CardContent className="grid gap-4 pt-0">
        {loading ? <p className="text-sm text-[var(--text-tertiary)]">{t.invitations.loading}</p> : null}
        <div className="grid gap-2">
          {invitations.map(invitation => (
            <div key={invitation.invitationId} className="flex items-center justify-between gap-3 rounded-[var(--radius-md)] border border-[var(--border-subtle)] px-3 py-3">
              <div className="min-w-0">
                <p className="truncate text-sm font-semibold text-[var(--text-primary)]">{invitation.email}</p>
                <p className="text-xs text-[var(--text-secondary)]">{t.invitations.statuses[invitation.status]} · {t.invitations.expires(formatDate(invitation.expiresAt))}</p>
              </div>
              {isAdmin && invitation.status === FamilyInvitationStatus.Pending ? (
                <div className="flex shrink-0 gap-2">
                  <Button type="button" variant="outline" disabled={saving} onClick={() => void handleResend(invitation.invitationId)}>{t.invitations.resend}</Button>
                  <Button type="button" variant="outline" disabled={saving} onClick={() => void handleRevoke(invitation.invitationId)}>{t.invitations.revoke}</Button>
                </div>
              ) : null}
            </div>
          ))}
        </div>
        {isAdmin ? (
          <form className="grid gap-2 border-t border-[var(--border-subtle)] pt-4" onSubmit={event => void handleCreate(event)}>
            <label className="grid gap-2 text-sm font-semibold text-[var(--text-secondary)]" htmlFor="invitee-email">
              {t.invitations.email}
              <input id="invitee-email" type="email" value={email} onChange={event => setEmail(event.target.value)} placeholder="name@example.com" className="h-12 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 font-normal text-[var(--text-primary)] outline-none focus:ring-2 focus:ring-[var(--accent-subtle)]" />
            </label>
            <Button type="submit" disabled={saving || !email.trim()}>{t.invitations.send}</Button>
          </form>
        ) : null}
        {oneTimeUrl ? (
          <div className="grid gap-2 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--accent-muted)] p-3">
            <p className="text-xs font-semibold uppercase tracking-[0.14em] text-[var(--text-tertiary)]">{t.invitations.linkTitle}</p>
            <p className="break-all text-sm text-[var(--text-secondary)]">{oneTimeUrl}</p>
            <Button type="button" variant="outline" onClick={() => void copyUrl()}>{copied ? t.invitations.copied : t.invitations.copy}</Button>
          </div>
        ) : null}
        {error ? <p role="alert" className="text-sm text-[var(--status-alert)]">{t.invitations.errors[error]}</p> : null}
      </CardContent>
    </Card>
  )
}
