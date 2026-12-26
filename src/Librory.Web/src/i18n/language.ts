import { PreferredLanguage } from '@/lib/apiEnums'
import { en, type Messages } from './en'
import { zh } from './zh'

// The API reads this cookie when a first sign-in creates a member. Keep the name and values in step with AuthEndpoints.
const languageCookie = 'librory_language'
const oneYearInSeconds = 31_536_000

export const languageOrder: PreferredLanguage[] = [PreferredLanguage.English, PreferredLanguage.Chinese]

export const languages: Record<PreferredLanguage, { code: string; tag: string; name: string; messages: Messages }> = {
  [PreferredLanguage.English]: { code: 'en', tag: 'en', name: 'English', messages: en },
  [PreferredLanguage.Chinese]: { code: 'zh', tag: 'zh-CN', name: '中文', messages: zh },
}

export function readDeviceLanguage(): PreferredLanguage {
  const saved = document.cookie
    .split('; ')
    .find(cookie => cookie.startsWith(`${languageCookie}=`))
    ?.slice(languageCookie.length + 1)
  const match = languageOrder.find(language => languages[language].code === saved)
  if (match !== undefined) return match

  return /^zh\b/i.test(navigator.language) ? PreferredLanguage.Chinese : PreferredLanguage.English
}

export function writeDeviceLanguage(language: PreferredLanguage) {
  document.cookie = `${languageCookie}=${languages[language].code}; path=/; max-age=${oneYearInSeconds}; samesite=lax`
}

export function formatDate(language: PreferredLanguage, value: string, options?: Intl.DateTimeFormatOptions): string {
  const { code, tag } = languages[language]
  // Prefer the browser's own variant, so that English dates keep the order used in the reader's country.
  const locale = navigator.languages.find(candidate => candidate.toLowerCase().startsWith(code)) ?? tag
  return new Date(value).toLocaleDateString(locale, options)
}
