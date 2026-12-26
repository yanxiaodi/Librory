import { Languages } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { languages } from '@/i18n/language'
import { useLanguage } from '@/i18n/languageContext'
import { PreferredLanguage } from '@/lib/apiEnums'

export function LanguageToggle({ className }: { className?: string }) {
  const { language, changeLanguage } = useLanguage()
  const other = language === PreferredLanguage.Chinese ? PreferredLanguage.English : PreferredLanguage.Chinese

  return (
    <Button
      type="button"
      variant="outline"
      className={className}
      lang={languages[other].tag}
      // A failed save only matters in Settings, which reports it.
      onClick={() => void changeLanguage(other).catch(() => {})}
    >
      <Languages className="h-4 w-4" strokeWidth={1.5} />
      {languages[other].name}
    </Button>
  )
}
