import { useLanguage } from '@/i18n/languageContext'

export function AuthLoading() {
  const { t } = useLanguage()

  return (
    <div aria-live="polite" role="status" className="p-4 text-sm text-[var(--text-secondary)]">
      {t.common.loading}
    </div>
  )
}
