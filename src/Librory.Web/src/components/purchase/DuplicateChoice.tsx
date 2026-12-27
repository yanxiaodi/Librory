import { useLanguage } from '@/i18n/languageContext'
import { DuplicateResolution } from '@/lib/apiEnums'
import type { DuplicateConfirmationResponse } from '@/lib/scansApi'

const fieldClass =
  'h-11 w-full min-w-0 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]'

type DuplicateChoiceProps = {
  id: string
  title: string
  duplicate: DuplicateConfirmationResponse
  matchIndex: number
  onMatchIndexChange: (index: number) => void
  resolution: DuplicateResolution
  onResolutionChange: (resolution: DuplicateResolution) => void
}

/** Asks how a book that the family may already own relates to the copy it has. */
export function DuplicateChoice({ id, title, duplicate, matchIndex, onMatchIndexChange, resolution, onResolutionChange }: DuplicateChoiceProps) {
  const { t } = useLanguage()

  return (
    <div className="grid gap-2 rounded-[var(--radius-md)] border border-[var(--accent)]/40 bg-[var(--accent)]/5 p-3 text-sm text-[var(--text-secondary)]">
      <p className="font-medium text-[var(--text-primary)]">{t.results.possibleDuplicate}</p>
      <p>{t.results.duplicateHint}</p>
      <label className="grid gap-2" htmlFor={`duplicate-match-${id}`}>
        {t.results.matchingCopy}
        <select
          id={`duplicate-match-${id}`}
          value={matchIndex}
          onChange={event => onMatchIndexChange(Number(event.target.value))}
          className={fieldClass}
        >
          {duplicate.matches.map((match, index) => (
            <option key={match.bookCopyId} value={index}>
              {[match.title, match.format, match.publicationYear].filter(Boolean).join(' · ')}
            </option>
          ))}
        </select>
      </label>
      <select
        aria-label={t.results.resolutionFor(title)}
        value={resolution}
        onChange={event => onResolutionChange(Number(event.target.value) as DuplicateResolution)}
        className={fieldClass}
      >
        <option value={DuplicateResolution.ExistingEdition}>{t.results.sameEdition}</option>
        <option value={DuplicateResolution.SameWorkNewEdition}>{t.results.newEdition}</option>
        <option value={DuplicateResolution.NewWork}>{t.results.newWork}</option>
      </select>
    </div>
  )
}
