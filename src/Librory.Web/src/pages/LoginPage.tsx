import { Link, useSearchParams } from 'react-router-dom'
import { BookOpen, Landmark } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader } from '@/components/ui/card'
import { LanguageToggle } from '@/components/language/LanguageToggle'
import { authEndpoints } from '@/auth/authEndpoints'
import { useLanguage } from '@/i18n/languageContext'

const providers = [
  {
    label: 'Google',
    icon: BookOpen,
    href: authEndpoints.googleStart,
  },
  {
    label: 'Microsoft',
    icon: Landmark,
    href: authEndpoints.microsoftStart,
  },
] as const

export default function LoginPage() {
  const { t } = useLanguage()
  const [searchParams] = useSearchParams()
  const errorCode = searchParams.get('error')
  const errors = t.login.errors
  const errorMessage = errorCode ? errors[Object.hasOwn(errors, errorCode) ? (errorCode as keyof typeof errors) : 'sign_in_failed'] : null

  return (
    <main className="min-h-screen bg-[var(--page-bg)] px-5 py-6 text-[var(--text-primary)]">
      <div className="mx-auto flex min-h-[calc(100vh-3rem)] max-w-md items-center">
        <Card className="w-full shadow-[0_12px_32px_rgba(58,48,42,0.05)]">
          <CardHeader>
            <div className="flex items-center justify-between gap-3">
              <p className="text-[11px] font-semibold uppercase tracking-[0.24em] text-[var(--text-tertiary)]">Librory</p>
              <LanguageToggle className="text-[var(--text-primary)]" />
            </div>
            <h1 className="mt-2 font-[family-name:var(--font-display)] text-[1.8rem] font-normal italic text-[var(--text-primary)]">
              {t.common.signIn}
            </h1>
            <CardDescription className="text-[var(--text-secondary)]">
              {t.login.description}
            </CardDescription>
          </CardHeader>

          <CardContent className="grid gap-3">
            {errorMessage ? <p role="alert" className="text-sm leading-6 text-[var(--status-alert)]">{errorMessage}</p> : null}
            {providers.map((provider) => {
              const { label, icon: Icon, href } = provider

              return (
                <Button
                  key={label}
                  asChild
                  variant="outline"
                  size="lg"
                  className="justify-start px-4 text-[var(--text-primary)]"
                >
                  <a href={href}>
                    <Icon className="h-4 w-4" />
                    {t.common.continueWith(label)}
                  </a>
                </Button>
              )
            })}

            <p className="pt-2 text-sm leading-6 text-[var(--text-secondary)]">
              {t.login.terms}
            </p>

            <Button asChild variant="outline" className="mt-1 text-[var(--text-primary)]">
              <Link to="/">{t.login.back}</Link>
            </Button>
          </CardContent>
        </Card>
      </div>
    </main>
  )
}
