import { Link } from 'react-router-dom'
import { Button } from '@/components/ui/button'
import { useLanguage } from '@/i18n/languageContext'
import { RecommendationStatus } from '@/lib/apiEnums'
import type { ScanRecommendations } from './useScanRecommendations'

interface RecommendationNoticeProps {
  recommendations: ScanRecommendations
  memberName: string
  onSort: () => void
}

/** Shows how far the recommendations are, and what the person can do next. */
export function RecommendationNotice({ recommendations, memberName, onSort }: RecommendationNoticeProps) {
  const { t } = useLanguage()
  const { status, byCandidateId, retry } = recommendations

  if (status === RecommendationStatus.Ready) {
    const scored = [...byCandidateId.values()].filter(result => result.score !== null)
    return scored.length > 0 && byCandidateId.size > 1
      ? <Button type="button" variant="outline" className="justify-self-start" onClick={onSort}>{t.recommendations.sort}</Button>
      : null
  }

  return (
    <div className="flex flex-wrap items-center gap-x-4 gap-y-2 text-sm leading-6 text-[var(--text-secondary)]" role="status">
      {status === RecommendationStatus.Failed ? (
        <>
          <p>{t.recommendations.failed}</p>
          <Button type="button" variant="outline" onClick={retry}>{t.common.tryAgain}</Button>
        </>
      ) : status === RecommendationStatus.NoPreferences ? (
        <>
          <p>{t.recommendations.noPreferences(memberName)}</p>
          <Link className="font-medium text-[var(--accent)] underline" to="/app/settings">{t.recommendations.setUp}</Link>
        </>
      ) : status === RecommendationStatus.ProfileNotAllowed ? (
        <p>{t.recommendations.notAllowed(memberName)}</p>
      ) : (
        <p>{t.recommendations.running(memberName)}</p>
      )}
    </div>
  )
}
