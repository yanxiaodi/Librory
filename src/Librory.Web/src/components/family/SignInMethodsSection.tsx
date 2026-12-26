import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { authEndpoints } from '@/auth/authEndpoints'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { listSignInMethods, type SignInMethod } from '@/lib/accountApi'

const providers = [
  { id: 0, label: 'Google', linkHref: authEndpoints.googleLink },
  { id: 1, label: 'Microsoft', linkHref: authEndpoints.microsoftLink },
] as const

const linkErrors: Record<string, string> = {
  in_use: 'That sign-in already belongs to another Librory account.',
  account_changed: 'You switched accounts before finishing, so nothing was added. Please start again.',
  failed: 'The sign-in method could not be added. Please try again.',
}

export function SignInMethodsSection() {
  const [searchParams] = useSearchParams()
  const [methods, setMethods] = useState<SignInMethod[]>([])
  const [loadFailed, setLoadFailed] = useState(false)
  const outcome = searchParams.get('signInMethod')

  useEffect(() => {
    let cancelled = false
    void listSignInMethods()
      .then(result => { if (!cancelled) setMethods(result) })
      .catch(() => { if (!cancelled) setLoadFailed(true) })
    return () => { cancelled = true }
  }, [])

  const error = loadFailed ? 'Unable to load your sign-in methods.' : outcome ? linkErrors[outcome] : undefined

  // Development sign-ins have no linked account, so there is nothing to manage.
  if (methods.length === 0 && !error) return null

  return (
    <Card>
      <CardHeader>
        <CardTitle>Sign-in methods</CardTitle>
        <p className="text-sm leading-6 text-[var(--text-secondary)]">Use any of these to reach the same account.</p>
      </CardHeader>
      <CardContent className="grid gap-2 pt-0">
        {methods.length > 0 ? providers.map(({ id, label, linkHref }) => {
          const linked = methods.filter(method => method.provider === id)
          return (
            <div key={id} className="flex items-center justify-between gap-3 rounded-[var(--radius-md)] border border-[var(--border-subtle)] px-3 py-3">
              <div className="min-w-0">
                <p className="text-sm font-semibold text-[var(--text-primary)]">{label}</p>
                <p className="truncate text-xs text-[var(--text-secondary)]">
                  {linked.length > 0 ? linked.map(method => method.email ?? 'Added').join(', ') : 'Not added'}
                </p>
              </div>
              {linked.length === 0 ? <Button asChild variant="outline"><a href={linkHref}>Add {label}</a></Button> : null}
            </div>
          )
        }) : null}
        {outcome === 'linked' ? <p role="status" className="text-sm text-[var(--text-secondary)]">Sign-in method added.</p> : null}
        {error ? <p role="alert" className="text-sm text-[var(--status-alert)]">{error}</p> : null}
      </CardContent>
    </Card>
  )
}
