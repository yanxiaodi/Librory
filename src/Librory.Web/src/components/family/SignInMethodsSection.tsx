import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { authEndpoints } from '@/auth/authEndpoints'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { useLanguage } from '@/i18n/languageContext'
import { listSignInMethods, type SignInMethod } from '@/lib/accountApi'

const providers = [
  { id: 0, label: 'Google', linkHref: authEndpoints.googleLink },
  { id: 1, label: 'Microsoft', linkHref: authEndpoints.microsoftLink },
] as const

export function SignInMethodsSection() {
  const { t } = useLanguage()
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

  const errors = t.signInMethods.errors
  const errorKey = loadFailed ? 'load_failed' : outcome && Object.hasOwn(errors, outcome) ? (outcome as keyof typeof errors) : null
  const error = errorKey ? errors[errorKey] : null

  // Development sign-ins have no linked account, so there is nothing to manage.
  if (methods.length === 0 && !error) return null

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t.signInMethods.title}</CardTitle>
        <p className="text-sm leading-6 text-[var(--text-secondary)]">{t.signInMethods.description}</p>
      </CardHeader>
      <CardContent className="grid gap-2 pt-0">
        {methods.length > 0 ? providers.map(({ id, label, linkHref }) => {
          const linked = methods.filter(method => method.provider === id)
          return (
            <div key={id} className="flex items-center justify-between gap-3 rounded-[var(--radius-md)] border border-[var(--border-subtle)] px-3 py-3">
              <div className="min-w-0">
                <p className="text-sm font-semibold text-[var(--text-primary)]">{label}</p>
                <p className="truncate text-xs text-[var(--text-secondary)]">
                  {linked.length > 0 ? linked.map(method => method.email ?? t.signInMethods.added).join(', ') : t.signInMethods.notAdded}
                </p>
              </div>
              {linked.length === 0 ? <Button asChild variant="outline"><a href={linkHref}>{t.signInMethods.add(label)}</a></Button> : null}
            </div>
          )
        }) : null}
        {outcome === 'linked' ? <p role="status" className="text-sm text-[var(--text-secondary)]">{t.signInMethods.linked}</p> : null}
        {error ? <p role="alert" className="text-sm text-[var(--status-alert)]">{error}</p> : null}
      </CardContent>
    </Card>
  )
}
