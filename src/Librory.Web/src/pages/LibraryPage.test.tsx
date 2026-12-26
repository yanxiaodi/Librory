import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter, useNavigate } from 'react-router-dom'
import { vi } from 'vitest'
import App from '@/App'
import { AuthSessionProvider } from '@/auth/AuthSessionContext'

const matilda = {
  bookCopyId: 'copy-1', title: 'Matilda', author: 'Roald Dahl', coverImageUrl: 'https://example.com/cover.jpg',
  format: 'Paperback', publicationYear: 1988, memberId: 'member-1', memberDisplayName: 'Alice',
  purchaseStore: 'Hospice Shop', shelfLocation: 'Bedroom', purchasedAt: '2026-09-02T12:00:00Z',
}
const dune = { ...matilda, bookCopyId: 'copy-2', title: 'Dune', author: 'Frank Herbert', coverImageUrl: null }

function json(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), { status })
}

function BackButton() {
  const navigate = useNavigate()
  return <button type="button" onClick={() => navigate(-1)}>Test back</button>
}

function setup(path: string | string[], books: (parameters: URLSearchParams, pathname: string) => Response) {
  const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
    const url = new URL(String(input), 'http://localhost')
    if (url.pathname === '/api/family/current/members') {
      return json([{ memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true }])
    }
    return books(url.searchParams, url.pathname)
  })
  vi.stubGlobal('fetch', fetchMock)
  render(
    <MemoryRouter initialEntries={[path].flat()}>
      <AuthSessionProvider
        initialSession={{
          status: 'authenticated',
          user: { id: 'user-1', displayName: 'Alice', email: 'alice@example.com' },
          family: { id: 'family-1', name: 'The Yans', memberId: 'member-1', memberCount: 1 },
        }}
      >
        <App />
        <BackButton />
      </AuthSessionProvider>
    </MemoryRouter>,
  )
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('LibraryPage', () => {
  it('searches and filters the list, then clears the filters', async () => {
    setup('/app/library', parameters => {
      const matches = !parameters.has('search') && !parameters.has('memberId')
      return json({ items: matches ? [matilda] : [], page: 1, pageSize: 20, totalCount: matches ? 1 : 0 })
    })

    expect(await screen.findByText('Matilda')).toBeVisible()
    expect(screen.getByText('1 book')).toBeVisible()

    await screen.findByRole('option', { name: 'Alice' })
    fireEvent.change(screen.getByLabelText('Owner'), { target: { value: 'member-1' } })
    fireEvent.change(screen.getByLabelText('Search books'), { target: { value: 'nothing' } })
    expect(await screen.findByText('No books match these filters.')).toBeVisible()
    await waitFor(() => expect(fetch).toHaveBeenCalledWith(
      expect.stringMatching(/search=nothing&memberId=member-1/), expect.anything()))

    fireEvent.click(await screen.findByRole('button', { name: 'Clear filters' }))
    expect(await screen.findByText('Matilda')).toBeVisible()
    expect(screen.getByLabelText('Search books')).toHaveValue('')
  })

  it('loads the next page and starts again when the sort changes', async () => {
    setup('/app/library', parameters => {
      const first = parameters.get('page') === '1'
      return json({ items: [first ? matilda : dune], page: first ? 1 : 2, pageSize: 20, totalCount: 21 })
    })

    fireEvent.click(await screen.findByRole('button', { name: 'Load more' }))
    expect(await screen.findByText('Dune')).toBeVisible()
    expect(screen.getByText('Matilda')).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Load more' })).toBeNull()

    fireEvent.change(screen.getByLabelText('Sort by'), { target: { value: 'title' } })
    expect(await screen.findByRole('button', { name: 'Load more' })).toBeVisible()
    expect(screen.queryByText('Dune')).toBeNull()
    expect(fetch).toHaveBeenLastCalledWith(expect.stringMatching(/sort=title&page=1/), expect.anything())
    expect(fetch).not.toHaveBeenCalledWith(expect.stringMatching(/sort=title&page=2/), expect.anything())
  })

  it('follows navigation that clears the search instead of restoring it', async () => {
    setup('/app/library?search=Matilda', () => json({ items: [matilda], page: 1, pageSize: 20, totalCount: 1 }))
    expect(await screen.findByLabelText('Search books')).toHaveValue('Matilda')
    await screen.findByText('1 book')
    vi.mocked(fetch).mockClear()

    fireEvent.click(screen.getByRole('link', { name: 'Library' }))
    await waitFor(() => expect(screen.getByLabelText('Search books')).toHaveValue(''))
    // Wait longer than the typing delay to prove the old search is not written back.
    await new Promise(resolve => setTimeout(resolve, 400))

    expect(screen.getByLabelText('Search books')).toHaveValue('')
    expect(fetch).toHaveBeenCalledTimes(1)
    expect(fetch).not.toHaveBeenCalledWith(expect.stringContaining('search='), expect.anything())
  })

  it('follows browser history between searches', async () => {
    setup(['/app/library?search=Matilda', '/app/library?search=Dune'], () => json({ items: [], page: 1, pageSize: 20, totalCount: 0 }))
    expect(await screen.findByLabelText('Search books')).toHaveValue('Dune')

    fireEvent.click(screen.getByRole('button', { name: 'Test back' }))
    await waitFor(() => expect(screen.getByLabelText('Search books')).toHaveValue('Matilda'))
    await waitFor(() => expect(fetch).toHaveBeenLastCalledWith(expect.stringContaining('search=Matilda'), expect.anything()))
  })

  it('points an empty library to scanning', async () => {
    setup('/app/library', () => json({ items: [], page: 1, pageSize: 20, totalCount: 0 }))
    expect(await screen.findByRole('link', { name: 'Scan a shelf' })).toHaveAttribute('href', '/app/scans')
  })

  it('can retry after an error', async () => {
    let failed = false
    setup('/app/library', () => {
      if (!failed) {
        failed = true
        return json({}, 500)
      }
      return json({ items: [matilda], page: 1, pageSize: 20, totalCount: 1 })
    })
    fireEvent.click(await screen.findByRole('button', { name: 'Try again' }))
    expect(await screen.findByText('Matilda')).toBeVisible()
  })

  it('opens a book and returns to the same filters', async () => {
    setup('/app/library?sort=title', (_, pathname) => pathname.endsWith('/copy-1')
      ? json({
          ...matilda, subtitle: null, summary: 'A clever girl.', isbn: '9780142410370', isProvisional: true,
          condition: 'Good', purchasePrice: 2.5, intakeNotes: null, purchasedByMemberDisplayName: 'Bob',
        })
      : json({ items: [matilda], page: 1, pageSize: 20, totalCount: 1 }))

    fireEvent.click(await screen.findByRole('link', { name: /matilda/i }))
    expect(await screen.findByRole('heading', { name: 'Matilda' })).toBeVisible()
    expect(screen.getByText('A clever girl.')).toBeVisible()
    expect(screen.getByText('2.50')).toBeVisible()
    expect(screen.getByText('Edition not confirmed')).toBeVisible()
    expect(screen.queryByText('Notes')).toBeNull()

    fireEvent.click(screen.getByRole('link', { name: 'Back to library' }))
    expect(await screen.findByLabelText('Sort by')).toHaveValue('title')
  })

  it('explains when a book is not in the family library', async () => {
    setup('/app/library/missing', () => json({}, 404))
    expect(await screen.findByText('This book is not in your family library.')).toBeVisible()
  })
})
