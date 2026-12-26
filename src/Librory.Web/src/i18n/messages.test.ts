import { en } from './en'
import { zh } from './zh'

function collectText(value: unknown, path = ''): Array<[string, string]> {
  if (typeof value === 'string') return [[path, value]]
  if (typeof value !== 'object' || value === null) return []
  return Object.entries(value).flatMap(([key, child]) => collectText(child, path ? `${path}.${key}` : key))
}

describe('messages', () => {
  // The compiler already rejects missing keys. This catches English text copied into the Chinese file, and the reverse.
  it('has Chinese text for every Chinese message and none in English', () => {
    const hasChinese = (text: string) => /\p{Script=Han}/u.test(text)

    expect(collectText(zh).filter(([, text]) => !hasChinese(text))).toEqual([])
    expect(collectText(en).filter(([, text]) => hasChinese(text))).toEqual([])
    expect(collectText(zh).map(([path]) => path).sort()).toEqual(collectText(en).map(([path]) => path).sort())
  })
})
