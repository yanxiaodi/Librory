import { Link } from 'react-router-dom'
import { ArrowRight, BookOpen, ScanSearch, Sparkles } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { LanguageToggle } from '@/components/language/LanguageToggle'
import { useLanguage } from '@/i18n/languageContext'
import { cn } from '@/lib/utils'

const highlights = [
  {
    icon: ScanSearch,
    key: 'scan',
  },
  {
    icon: BookOpen,
    key: 'family',
  },
  {
    icon: Sparkles,
    key: 'signals',
  },
] as const

function ScreenshotCard({
  title,
  subtitle,
  body,
  accentClassName,
}: {
  title: string
  subtitle: string
  body: string
  accentClassName: string
}) {
  return (
    <div className="overflow-hidden rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] shadow-[0_12px_32px_rgba(58,48,42,0.05)]">
      <div className={cn('h-3', accentClassName)} />
      <div className="p-4">
        <p className="text-[10px] font-semibold uppercase tracking-[0.24em] text-[var(--text-tertiary)]">{subtitle}</p>
        <h3 className="mt-2 font-[family-name:var(--font-display)] text-[1.15rem] font-normal italic text-[var(--text-primary)]">
          {title}
        </h3>
        <p className="mt-2 text-sm leading-6 text-[var(--text-secondary)]">{body}</p>
      </div>
    </div>
  )
}

export function LandingPage() {
  const { t } = useLanguage()

  return (
    <main className="min-h-screen bg-[var(--page-bg)] px-5 py-6 text-[var(--text-primary)]">
      <div className="mx-auto flex max-w-6xl flex-col gap-8">
        <header className="flex items-center justify-between gap-3">
          <div>
            <h1 className="text-[11px] font-semibold uppercase tracking-[0.24em] text-[var(--text-tertiary)]">Librory</h1>
            <p className="mt-1 text-sm text-[var(--text-secondary)]">{t.landing.tagline}</p>
          </div>
          <div className="flex shrink-0 gap-2">
            <LanguageToggle />
            <Button asChild variant="outline">
              <Link to="/login">{t.common.signIn}</Link>
            </Button>
          </div>
        </header>

        <section className="grid gap-8 lg:grid-cols-[1.15fr_0.85fr] lg:items-center">
          <div className="max-w-2xl">
            <p className="text-[11px] font-semibold uppercase tracking-[0.3em] text-[var(--accent)]">{t.landing.eyebrow}</p>
            <h2 className="mt-3 max-w-xl font-[family-name:var(--font-display)] text-[clamp(2.8rem,5.6vw,4.8rem)] font-normal italic tracking-[-0.03em] text-[var(--text-primary)]">
              {t.landing.title}
            </h2>
            <p className="mt-5 max-w-2xl text-[1rem] leading-7 text-[var(--text-secondary)] sm:text-[1.05rem]">
              {t.landing.description}
            </p>

            <div className="mt-8 flex flex-col gap-3 sm:flex-row">
              <Button asChild size="lg">
                <Link to="/login">
                  {t.landing.signIn}
                  <ArrowRight className="h-4 w-4" />
                </Link>
              </Button>
              <Button asChild size="lg" variant="outline">
                <a href="#screenshots">{t.landing.seeFlow}</a>
              </Button>
            </div>
          </div>

          <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-1">
            <ScreenshotCard
              subtitle={t.landing.homePreview.eyebrow}
              title={t.landing.homePreview.title}
              body={t.landing.homePreview.body}
              accentClassName="bg-[linear-gradient(90deg,_var(--accent),_rgba(181,120,115,0.35))]"
            />
            <ScreenshotCard
              subtitle={t.landing.scanPreview.eyebrow}
              title={t.landing.scanPreview.title}
              body={t.landing.scanPreview.body}
              accentClassName="bg-[linear-gradient(90deg,_var(--status-recommend),_rgba(143,166,140,0.35))]"
            />
          </div>
        </section>

        <section id="screenshots" className="grid gap-4 md:grid-cols-3">
          {highlights.map(({ icon: Icon, key }) => (
            <Card
              key={key}
              className="border-[var(--border-subtle)] bg-[var(--surface-elevated)] shadow-[0_12px_32px_rgba(58,48,42,0.05)]"
            >
              <CardHeader>
                <div className="flex h-10 w-10 items-center justify-center rounded-[var(--radius-md)] bg-[var(--accent-subtle)] text-[var(--accent)]">
                  <Icon className="h-5 w-5" />
                </div>
                <CardTitle className="mt-3 text-[1.1rem]">
                  {t.landing.highlights[key].title}
                </CardTitle>
                <CardDescription className="text-[var(--text-secondary)]">{t.landing.highlights[key].description}</CardDescription>
              </CardHeader>
            </Card>
          ))}
        </section>

        <section className="rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-5 py-6 shadow-[0_12px_32px_rgba(58,48,42,0.05)] sm:px-6">
          <p className="text-[11px] font-semibold uppercase tracking-[0.24em] text-[var(--text-tertiary)]">{t.landing.whyTitle}</p>
          <p className="mt-3 max-w-3xl text-base leading-7 text-[var(--text-secondary)]">
            {t.landing.why}
          </p>
        </section>
      </div>
    </main>
  )
}
