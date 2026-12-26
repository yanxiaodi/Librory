import { useState } from 'react'
import { languageOrder, languages } from '@/i18n/language'
import { useLanguage } from '@/i18n/languageContext'
import type { PreferredLanguage } from '@/lib/apiEnums'

export function LanguageSelect() {
  const { language, t, changeLanguage } = useLanguage()
  const [saving, setSaving] = useState(false)
  const [failed, setFailed] = useState(false)

  const handleChange = async (next: PreferredLanguage) => {
    setSaving(true)
    setFailed(false)
    try {
      await changeLanguage(next)
    } catch {
      setFailed(true)
    } finally {
      setSaving(false)
    }
  }

  return (
    <label className="grid gap-2 text-sm font-semibold tracking-[0.02em] text-[var(--text-secondary)]">
      {t.settings.language}
      <select
        value={language}
        disabled={saving}
        onChange={event => void handleChange(Number(event.target.value) as PreferredLanguage)}
        className="h-12 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 font-normal text-[var(--text-primary)] outline-none focus:ring-2 focus:ring-[var(--accent-subtle)]"
      >
        {languageOrder.map(option => (
          <option key={option} value={option} lang={languages[option].tag}>{languages[option].name}</option>
        ))}
      </select>
      {failed ? <span role="alert" className="font-normal text-[var(--status-alert)]">{t.settings.languageNotSaved}</span> : null}
    </label>
  )
}
