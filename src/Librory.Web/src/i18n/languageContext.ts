import { createContext, useContext } from 'react'
import { PreferredLanguage } from '@/lib/apiEnums'
import type { Messages } from './en'
import { formatDate, languages } from './language'

export type LanguageContextValue = {
  language: PreferredLanguage
  /** The interface text in the current language. */
  t: Messages
  formatDate: (value: string, options?: Intl.DateTimeFormatOptions) => string
  /** Changes the language at once. Rejects when a signed-in member's choice could not be saved. */
  changeLanguage: (language: PreferredLanguage) => Promise<void>
}

export function createLanguageValue(
  language: PreferredLanguage,
  changeLanguage: LanguageContextValue['changeLanguage'],
): LanguageContextValue {
  return {
    language,
    t: languages[language].messages,
    formatDate: (value, options) => formatDate(language, value, options),
    changeLanguage,
  }
}

// Components outside LanguageRoot, such as in unit tests, show English.
export const LanguageContext = createContext(createLanguageValue(PreferredLanguage.English, async () => {}))

export const useLanguage = () => useContext(LanguageContext)
