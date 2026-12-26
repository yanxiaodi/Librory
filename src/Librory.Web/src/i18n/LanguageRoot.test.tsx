import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import App from '@/App'
import { AuthSessionProvider } from '@/auth/AuthSessionContext'
import type { AuthSession } from '@/auth/authSessionTypes'
import { LanguageSelect } from '@/components/language/LanguageSelect'
import { PreferredLanguage } from '@/lib/apiEnums'
import { LanguageRoot } from './LanguageRoot'
import { formatDate } from './language'

const anonymous: AuthSession = { status: 'anonymous', user: null, family: null }

function signedIn(preferredLanguage: PreferredLanguage, memberId = 'member-1'): AuthSession {
  return {
    status: 'authenticated',
    user: { id: memberId, displayName: 'Mei', preferredLanguage },
    family: { id: 'family-1', name: 'The Yans', memberId, memberCount: 1 },
  }
}

const tree = (session: AuthSession, content: React.ReactNode) => (
  <MemoryRouter initialEntries={['/login']}>
    <AuthSessionProvider initialSession={session}>
      <LanguageRoot>{content}</LanguageRoot>
    </AuthSessionProvider>
  </MemoryRouter>
)

describe('LanguageRoot', () => {
  afterEach(() => vi.restoreAllMocks())

  it('starts in the browser language and remembers a change made before sign-in', async () => {
    vi.spyOn(navigator, 'language', 'get').mockReturnValue('zh-TW')
    const { unmount } = render(tree(anonymous, <App />))

    expect(screen.getByRole('heading', { name: '登录' })).toBeVisible()
    expect(document.documentElement.lang).toBe('zh-CN')
    expect(document.cookie).toContain('librory_language=zh')

    await userEvent.click(screen.getByRole('button', { name: 'English' }))
    expect(screen.getByRole('heading', { name: 'Sign in' })).toBeVisible()
    unmount()

    render(tree(anonymous, <App />))
    expect(screen.getByRole('heading', { name: 'Sign in' })).toBeVisible()
  })

  it('uses the language saved for the member, also after switching to another family', () => {
    document.cookie = 'librory_language=en; path=/'
    const { rerender } = render(tree(signedIn(PreferredLanguage.Chinese), <LanguageSelect />))
    expect(screen.getByLabelText('语言')).toHaveDisplayValue('中文')

    rerender(tree(signedIn(PreferredLanguage.English, 'member-2'), <LanguageSelect />))
    expect(screen.getByLabelText('Language')).toHaveDisplayValue('English')
  })

  it('saves a change for a signed-in member', async () => {
    const fetchMock = vi.fn(async () => new Response(null, { status: 204 }))
    vi.stubGlobal('fetch', fetchMock)
    render(tree(signedIn(PreferredLanguage.English), <LanguageSelect />))

    await userEvent.selectOptions(screen.getByLabelText('Language'), '中文')

    await waitFor(() => expect(screen.getByLabelText('语言')).toBeEnabled())
    expect(fetchMock).toHaveBeenCalledExactlyOnceWith(
      '/api/family/current/language',
      expect.objectContaining({ method: 'PUT', body: '{"preferredLanguage":1}' }),
    )
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  it('keeps the new language and explains when it could not be saved', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(null, { status: 500 })))
    render(tree(signedIn(PreferredLanguage.English), <LanguageSelect />))

    await userEvent.selectOptions(screen.getByLabelText('Language'), '中文')

    expect(await screen.findByRole('alert')).toHaveTextContent('没能保存到你的账号')
  })

  it('writes dates in the chosen language', () => {
    const date = '2026-12-26T12:00:00Z'
    expect(formatDate(PreferredLanguage.Chinese, date, { dateStyle: 'medium', timeZone: 'UTC' })).toBe('2026年12月26日')
    expect(formatDate(PreferredLanguage.English, date, { dateStyle: 'medium', timeZone: 'UTC' })).toBe('Dec 26, 2026')
  })
})
