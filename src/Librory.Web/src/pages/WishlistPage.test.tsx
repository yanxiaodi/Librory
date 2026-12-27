import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { vi } from 'vitest'
import App from '@/App'
import { AuthSessionProvider } from '@/auth/AuthSessionContext'

const matilda = {
  wishlistItemId: 'wish-1', bookWorkId: null, bookEditionId: null, title: 'Matilda', author: 'Roald Dahl',
  coverImageUrl: null, isbn: '9780142410370', publicationYear: 1988, createdAt: '2026-12-01T00:00:00Z',
}
const match = {
  source: 'GoogleBooks', sourceId: 'holes-1', title: 'Holes', subtitle: null, authors: ['Louis Sachar'], publisher: null,
  publishedDate: '1998-08-20', language: 'en', description: null, isbn10: null, isbn13: null, thumbnailUrl: null, infoUrl: null,
}
const members = [
  { memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true },
  { memberId: 'member-2', displayName: 'Mia', role: 0, preferredLanguage: 0, isActive: true, hasAccount: false },
]

function json(body: unknown, status = 200) {
  return new Response(status === 204 ? null : JSON.stringify(body), { status })
}

const pageOf = (...items: Array<typeof matilda>) => json({ items, page: 1, pageSize: 20, totalCount: items.length })

type Handler = (method: string, url: URL, body: unknown) => Response | undefined

function setup(handler: Handler) {
  const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = new URL(String(input), 'http://localhost')
    if (url.pathname === '/api/family/current/members') return json(members)
    const response = handler(init?.method ?? 'GET', url, init?.body ? JSON.parse(String(init.body)) : undefined)
    return response ?? pageOf(matilda)
  })
  vi.stubGlobal('fetch', fetchMock)
  render(
    <MemoryRouter initialEntries={['/app/wishlist']}>
      <AuthSessionProvider
        initialSession={{
          status: 'authenticated',
          user: { id: 'user-1', displayName: 'Alice', email: 'alice@example.com' },
          family: { id: 'family-1', name: 'The Yans', memberId: 'member-1', memberCount: 2 },
        }}
      >
        <App />
      </AuthSessionProvider>
    </MemoryRouter>,
  )
  return fetchMock
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('WishlistPage', () => {
  it('adds a book from a metadata search', async () => {
    const posted: unknown[] = []
    setup((method, url, body) => {
      if (url.pathname === '/api/book-metadata/search') return json({ candidates: [match] })
      if (method !== 'POST') return pageOf()
      posted.push(body)
      return json({ ...matilda, wishlistItemId: 'wish-2', title: 'Holes', author: 'Louis Sachar' }, 201)
    })
    expect(await screen.findByText(/Books you want to find will appear here/)).toBeVisible()

    fireEvent.change(screen.getByLabelText('Title'), { target: { value: 'holes' } })
    fireEvent.click(screen.getByRole('button', { name: 'Find book details' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Add Holes to wishlist' }))

    expect(await screen.findByText('Holes was added to the wishlist.')).toBeVisible()
    expect(screen.getByRole('heading', { name: 'Holes' })).toBeVisible()
    expect(screen.getByText('1 book')).toBeVisible()
    expect(posted).toEqual([{ metadata: match }])
  })

  it('still adds a typed title when the search fails, and says when the book is already listed', async () => {
    const posted: unknown[] = []
    setup((method, url, body) => {
      if (url.pathname === '/api/book-metadata/search') return json({}, 502)
      if (method !== 'POST') return undefined
      posted.push(body)
      return json(matilda, 200)
    })
    await screen.findByRole('heading', { name: 'Matilda' })

    fireEvent.change(screen.getByLabelText('Title'), { target: { value: ' matilda ' } })
    fireEvent.click(screen.getByRole('button', { name: 'Find book details' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('You can still add the title without details.')
    fireEvent.click(screen.getByRole('button', { name: 'Add without details' }))

    expect(await screen.findByText('Matilda is already on the wishlist.')).toBeVisible()
    expect(screen.getAllByRole('heading', { name: 'Matilda' })).toHaveLength(1)
    expect(screen.getByText('1 book')).toBeVisible()
    expect(posted).toEqual([{ title: 'matilda' }])
  })

  it('removes a book only after confirmation', async () => {
    const fetchMock = setup(method => method === 'DELETE' ? json(null, 204) : undefined)

    fireEvent.click(await screen.findByRole('button', { name: 'Remove Matilda' }))
    expect(fetchMock).not.toHaveBeenCalledWith(expect.anything(), expect.objectContaining({ method: 'DELETE' }))
    fireEvent.click(screen.getByRole('button', { name: 'Remove' }))

    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Matilda' })).toBeNull())
    expect(screen.getByText('0 books')).toBeVisible()
  })

  it('keeps the book when removing fails', async () => {
    setup(method => method === 'DELETE' ? json({}, 500) : undefined)

    fireEvent.click(await screen.findByRole('button', { name: 'Remove Matilda' }))
    fireEvent.click(screen.getByRole('button', { name: 'Remove' }))

    expect(await screen.findByText('The book could not be removed.')).toBeVisible()
    expect(screen.getByRole('heading', { name: 'Matilda' })).toBeVisible()
  })

  it('buys a book after a duplicate is confirmed and links to the library', async () => {
    const purchases: Array<Record<string, unknown>> = []
    setup((method, url, body) => {
      if (method !== 'POST' || !url.pathname.endsWith('/wish-1/purchase')) return undefined
      purchases.push(body as Record<string, unknown>)
      return purchases.length === 1
        ? json({
            message: 'Confirm', followUpHint: null,
            matches: [{ bookCopyId: 'copy-1', bookEditionId: 'edition-1', bookWorkId: 'work-1', title: 'Matilda', isbn: null, format: 'Paperback', publicationYear: 1988 }],
          }, 409)
        : json({ bookCopyId: 'copy-2' }, 201)
    })

    fireEvent.click(await screen.findByRole('button', { name: 'I bought Matilda' }))
    const form = within(screen.getByRole('form', { name: 'Purchase details for Matilda' }))
    await form.findByRole('option', { name: 'Mia' })
    fireEvent.change(form.getByLabelText('Buy for'), { target: { value: 'member-2' } })
    fireEvent.change(form.getByLabelText('Price (optional)'), { target: { value: '2.5' } })
    fireEvent.click(form.getByRole('button', { name: 'Add to library' }))

    fireEvent.change(await form.findByLabelText('Duplicate resolution for Matilda'), { target: { value: '1' } })
    fireEvent.click(form.getByRole('button', { name: 'Add anyway' }))

    expect(await screen.findByRole('link', { name: 'Open book' })).toHaveAttribute('href', '/app/library/copy-2')
    expect(screen.getByText('0 books')).toBeVisible()
    expect(purchases[0]).toMatchObject({ ownerMemberId: 'member-2', purchasePrice: 2.5, duplicateResolution: 0, duplicateStatus: 0 })
    expect(purchases[1]).toMatchObject({ duplicateResolution: 1, duplicateStatus: 2, existingBookEditionId: 'edition-1' })
  })

  it('explains when someone else already bought the book', async () => {
    setup((method, url) => method === 'POST' && url.pathname.endsWith('/purchase') ? json({}, 404) : undefined)

    fireEvent.click(await screen.findByRole('button', { name: 'I bought Matilda' }))
    fireEvent.click(screen.getByRole('button', { name: 'Add to library' }))

    expect(await screen.findByText(/no longer on the wishlist/)).toBeVisible()
  })

  it('does not skip a book when loading more after a removal', async () => {
    let stored = Array.from({ length: 21 }, (_, index) => ({ ...matilda, wishlistItemId: `wish-${index}`, title: `Book ${index}` }))
    setup((method, url) => {
      if (method === 'DELETE') {
        stored = stored.filter(item => !url.pathname.endsWith(`/${item.wishlistItemId}`))
        return json(null, 204)
      }
      const page = Number(url.searchParams.get('page'))
      return json({ items: stored.slice((page - 1) * 20, page * 20), page, pageSize: 20, totalCount: stored.length })
    })

    fireEvent.click(await screen.findByRole('button', { name: 'Remove Book 0' }))
    fireEvent.click(screen.getByRole('button', { name: 'Remove' }))
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Book 0' })).toBeNull())
    fireEvent.click(screen.getByRole('button', { name: 'Load more' }))

    expect(await screen.findByRole('heading', { name: 'Book 20' })).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Load more' })).toBeNull()
  })

  it('can retry after an error', async () => {
    let failed = false
    setup(() => {
      if (failed) return undefined
      failed = true
      return json({}, 500)
    })

    fireEvent.click(await screen.findByRole('button', { name: 'Try again' }))
    expect(await screen.findByRole('heading', { name: 'Matilda' })).toBeVisible()
  })
})
