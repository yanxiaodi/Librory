export const PAGE_SIZE = 20

export type BookSort = 'recent' | 'title' | 'author'

export type BookCopySummary = {
  bookCopyId: string
  title: string
  author: string | null
  coverImageUrl: string | null
  format: string | null
  publicationYear: number | null
  memberId: string
  memberDisplayName: string
  purchaseStore: string | null
  shelfLocation: string | null
  purchasedAt: string | null
}

export type BookCopyPage = {
  items: BookCopySummary[]
  page: number
  pageSize: number
  totalCount: number
}

export type BookCopyDetail = BookCopySummary & {
  subtitle: string | null
  summary: string | null
  isbn: string | null
  isProvisional: boolean
  condition: string | null
  purchasePrice: number | null
  intakeNotes: string | null
  purchasedByMemberDisplayName: string | null
}

export type LibrarySummary = {
  bookCount: number
  recentScanCount: number
}

export type BookQuery = {
  search?: string
  memberId?: string
  sort?: BookSort
  page?: number
}

export async function listBooks(query: BookQuery, signal?: AbortSignal): Promise<BookCopyPage> {
  const parameters = new URLSearchParams()
  if (query.search) parameters.set('search', query.search)
  if (query.memberId) parameters.set('memberId', query.memberId)
  parameters.set('sort', query.sort ?? 'recent')
  parameters.set('page', String(query.page ?? 1))
  parameters.set('pageSize', String(PAGE_SIZE))

  const response = await fetch(`/api/family/current/book-copies?${parameters}`, { credentials: 'include', signal })
  if (!response.ok) throw new Error(`Library lookup failed (${response.status}).`)
  return response.json() as Promise<BookCopyPage>
}

export async function getBook(bookCopyId: string, signal?: AbortSignal): Promise<BookCopyDetail | null> {
  const response = await fetch(`/api/family/current/book-copies/${encodeURIComponent(bookCopyId)}`, {
    credentials: 'include',
    signal,
  })
  if (response.status === 404) return null
  if (!response.ok) throw new Error(`Book lookup failed (${response.status}).`)
  return response.json() as Promise<BookCopyDetail>
}

export async function getLibrarySummary(): Promise<LibrarySummary> {
  const response = await fetch('/api/family/current/summary', { credentials: 'include' })
  if (!response.ok) throw new Error(`Library summary lookup failed (${response.status}).`)
  return response.json() as Promise<LibrarySummary>
}
