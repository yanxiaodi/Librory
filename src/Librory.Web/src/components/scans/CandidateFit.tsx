import { useLanguage } from '@/i18n/languageContext'
import { PreferredLanguage, RecommendationStrength } from '@/lib/apiEnums'
import type { CandidateRecommendation } from '@/lib/recommendationsApi'

/** Shows how well one book suits the member, and why. */
export function CandidateFit({ recommendation }: { recommendation: CandidateRecommendation }) {
  const { language, t } = useLanguage()
  const { strength, reasons, explanation } = recommendation

  if (strength === null) {
    return <p className="mt-2 text-sm text-[var(--text-secondary)]">{t.recommendations.noSignal}</p>
  }

  const color = strength === RecommendationStrength.Strong
    ? 'border-[var(--accent)] text-[var(--accent)]'
    : strength === RecommendationStrength.Possible
      ? 'border-[var(--border-subtle)] text-[var(--text-primary)]'
      : 'border-dashed border-[var(--border-subtle)] text-[var(--text-secondary)]'

  return (
    <div className="mt-2 grid gap-1 text-sm">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <span className={`rounded-full border px-2 py-0.5 text-xs font-semibold ${color}`}>
          {t.recommendations.strengths[strength]}
        </span>
        <span className="text-[var(--text-secondary)]">
          {reasons.map(reason => t.recommendations.reasons[reason.code](reason.value ?? '')).join(' · ')}
        </span>
      </div>
      {explanation ? (
        <p className="text-[var(--text-secondary)]">
          {t.recommendations.explanation(language === PreferredLanguage.Chinese ? explanation.chinese : explanation.english)}
        </p>
      ) : null}
    </div>
  )
}
