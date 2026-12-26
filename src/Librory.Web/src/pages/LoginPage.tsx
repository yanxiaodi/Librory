import { Link, useSearchParams } from 'react-router-dom'
import { BookOpen, Landmark } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader } from '@/components/ui/card'
import { authEndpoints } from '@/auth/authEndpoints'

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

const signInErrors: Record<string, string> = {
  email_in_use:
    'You already have a Librory account with this email. Sign in the way you did before, then add this sign-in method in Settings.',
  no_active_family: 'Your account has no active family. Ask your family admin to reactivate you.',
  sign_in_failed: 'Sign-in did not work. Please try again.',
}

export default function LoginPage() {
  const [searchParams] = useSearchParams()
  const errorCode = searchParams.get('error')
  const errorMessage = errorCode ? (signInErrors[errorCode] ?? signInErrors.sign_in_failed) : null

  return (
    <main className="min-h-screen bg-[var(--page-bg)] px-5 py-6 text-[var(--text-primary)]">
      <div className="mx-auto flex min-h-[calc(100vh-3rem)] max-w-md items-center">
        <Card className="w-full shadow-[0_12px_32px_rgba(58,48,42,0.05)]">
          <CardHeader>
            <p className="text-[11px] font-semibold uppercase tracking-[0.24em] text-[var(--text-tertiary)]">Librory</p>
            <h1 className="mt-2 font-[family-name:var(--font-display)] text-[1.8rem] font-normal italic text-[var(--text-primary)]">
              Sign in
            </h1>
            <CardDescription className="text-[var(--text-secondary)]">
              Use Google or Microsoft to enter your family space. If you have not created one yet, the app will treat
              you as a family of one.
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
                    Continue with {label}
                  </a>
                </Button>
              )
            })}

            <p className="pt-2 text-sm leading-6 text-[var(--text-secondary)]">
              By continuing, you agree to use Librory as a private app for your own books or family library.
            </p>

            <Button asChild variant="outline" className="mt-1 text-[var(--text-primary)]">
              <Link to="/">Back to landing</Link>
            </Button>
          </CardContent>
        </Card>
      </div>
    </main>
  )
}
