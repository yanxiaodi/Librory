import * as React from 'react'
import { useAuthSession } from '@/auth/AuthSessionContext'
import type { PreferredLanguage } from '@/lib/apiEnums'
import { updateMyLanguage } from '@/lib/familyApi'
import { languages, readDeviceLanguage, writeDeviceLanguage } from './language'
import { createLanguageValue, LanguageContext } from './languageContext'

export function LanguageRoot({ children }: { children: React.ReactNode }) {
  const { status, user } = useAuthSession()
  const [language, setLanguage] = React.useState(readDeviceLanguage)

  // Follow the member's saved language on sign-in and when the family changes. Doing it while rendering avoids showing
  // the previous language first.
  const savedKey = user ? `${user.id}:${user.preferredLanguage}` : null
  const [appliedKey, setAppliedKey] = React.useState<string | null>(null)
  if (savedKey !== appliedKey) {
    setAppliedKey(savedKey)
    if (user?.preferredLanguage !== undefined) setLanguage(user.preferredLanguage)
  }

  React.useEffect(() => {
    writeDeviceLanguage(language)
    document.documentElement.lang = languages[language].tag
  }, [language])

  const isSignedIn = status === 'authenticated'
  const value = React.useMemo(
    () =>
      createLanguageValue(language, async (next: PreferredLanguage) => {
        setLanguage(next)
        if (isSignedIn) await updateMyLanguage(next)
      }),
    [isSignedIn, language],
  )

  return <LanguageContext.Provider value={value}>{children}</LanguageContext.Provider>
}
