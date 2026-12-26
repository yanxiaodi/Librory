import * as React from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { BookCover } from '@/components/library/BookCover'
import { Button } from '@/components/ui/button'
import { useLanguage } from '@/i18n/languageContext'
import { listMembers, type FamilyMember } from '@/lib/familyApi'
import { listBooks, PAGE_SIZE, type BookCopySummary, type BookSort } from '@/lib/libraryApi'

const SEARCH_DELAY_MS = 300
const fieldClass =
  'h-11 w-full min-w-0 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)] outline-none focus:ring-2 focus:ring-[var(--accent-subtle)]'

function readSort(value: string | null): BookSort {
  return value === 'title' || value === 'author' ? value : 'recent'
}

export function LibraryPage() {
  const { t } = useLanguage()
  // Filters live in the URL so returning from a book restores them.
  const [parameters, setParameters] = useSearchParams()
  const search = parameters.get('search') ?? ''
  const memberId = parameters.get('member') ?? ''
  const sort = readSort(parameters.get('sort'))
  const hasFilters = search !== '' || memberId !== ''

  const [searchText, setSearchText] = React.useState(search)
  const typedSearch = React.useRef(search)
  const [members, setMembers] = React.useState<FamilyMember[]>([])
  const [books, setBooks] = React.useState<BookCopySummary[]>([])
  const [totalCount, setTotalCount] = React.useState(0)
  const [page, setPage] = React.useState(1)
  const [status, setStatus] = React.useState<'loading' | 'ready' | 'error'>('loading')
  const [attempt, setAttempt] = React.useState(0)

  const setFilter = React.useCallback((name: string, value: string) => {
    setParameters(current => {
      const next = new URLSearchParams(current)
      if (value) next.set(name, value)
      else next.delete(name)
      return next
    }, { replace: true })
  }, [setParameters])

  // Links and browser history can change the search too. Copy those changes into the input, but not the ones
  // that came from typing, so newer text is never overwritten.
  React.useEffect(() => {
    if (search === typedSearch.current) return
    typedSearch.current = search
    setSearchText(search)
  }, [search])

  React.useEffect(() => {
    const value = searchText.trim()
    if (value === search) return
    const timer = window.setTimeout(() => {
      typedSearch.current = value
      setFilter('search', value)
    }, SEARCH_DELAY_MS)
    return () => window.clearTimeout(timer)
  }, [search, searchText, setFilter])

  React.useEffect(() => {
    // The owner filter is optional, so the list still works without it.
    void listMembers().then(setMembers).catch(() => setMembers([]))
  }, [])

  // Changing a filter starts again from the first page.
  const filterKey = JSON.stringify([search, memberId, sort])
  const [loadedKey, setLoadedKey] = React.useState(filterKey)
  if (loadedKey !== filterKey) {
    setLoadedKey(filterKey)
    setPage(1)
    setStatus('loading')
  }

  React.useEffect(() => {
    const controller = new AbortController()
    setStatus('loading')
    listBooks({ search, memberId, sort, page }, controller.signal)
      .then(result => {
        if (controller.signal.aborted) return
        setBooks(current => {
          if (page === 1) return result.items
          const known = new Set(current.map(book => book.bookCopyId))
          return [...current, ...result.items.filter(book => !known.has(book.bookCopyId))]
        })
        setTotalCount(result.totalCount)
        setStatus('ready')
      })
      .catch(() => {
        if (!controller.signal.aborted) setStatus('error')
      })
    return () => controller.abort()
  }, [search, memberId, sort, page, attempt])

  const clearFilters = () => {
    setSearchText('')
    setParameters(sort === 'recent' ? {} : { sort }, { replace: true })
  }

  const isFirstLoad = status === 'loading' && page === 1
  const hasMore = page * PAGE_SIZE < totalCount

  return (
    <section className="grid gap-4 pb-6" aria-label={t.library.label}>
      <input
        type="search"
        aria-label={t.library.search}
        placeholder={t.library.searchPlaceholder}
        maxLength={200}
        value={searchText}
        onChange={event => setSearchText(event.target.value)}
        className={fieldClass}
      />
      <div className="grid grid-cols-2 gap-3">
        <select aria-label={t.library.owner} value={memberId} onChange={event => setFilter('member', event.target.value)} className={fieldClass}>
          <option value="">{t.library.everyone}</option>
          {members.map(member => (
            <option key={member.memberId} value={member.memberId}>
              {member.isActive ? member.displayName : t.common.inactiveMember(member.displayName)}
            </option>
          ))}
        </select>
        <select
          aria-label={t.library.sortBy}
          value={sort}
          onChange={event => setFilter('sort', event.target.value === 'recent' ? '' : event.target.value)}
          className={fieldClass}
        >
          <option value="recent">{t.library.sortRecent}</option>
          <option value="title">{t.library.sortTitle}</option>
          <option value="author">{t.library.sortAuthor}</option>
        </select>
      </div>

      <p role="status" className="text-sm text-[var(--text-secondary)]">
        {isFirstLoad ? t.library.loading : status === 'error' ? '' : t.library.count(totalCount)}
      </p>

      {!isFirstLoad && !(status === 'error' && page === 1) && books.length > 0 ? (
        <ul className="grid gap-3">
          {books.map(book => (
            <li key={book.bookCopyId}>
              <Link
                to={`/app/library/${book.bookCopyId}`}
                state={{ from: parameters.toString() }}
                className="flex gap-3 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] p-3 outline-none focus-visible:ring-2 focus-visible:ring-[var(--accent-subtle)]"
              >
                <BookCover url={book.coverImageUrl} className="h-20 w-14" />
                <div className="min-w-0 flex-1">
                  <p className="line-clamp-2 break-words font-semibold text-[var(--text-primary)]">{book.title}</p>
                  {book.author ? <p className="truncate text-sm text-[var(--text-secondary)]">{book.author}</p> : null}
                  <p className="mt-1 truncate text-xs text-[var(--text-tertiary)]">
                    {[book.memberDisplayName, book.shelfLocation].filter(Boolean).join(' · ')}
                  </p>
                </div>
              </Link>
            </li>
          ))}
        </ul>
      ) : null}

      {status === 'ready' && totalCount === 0 ? (
        <div className="grid justify-items-center gap-3 py-8 text-center text-sm text-[var(--text-secondary)]">
          <p>{hasFilters ? t.library.noMatches : t.library.empty}</p>
          {hasFilters ? (
            <Button variant="outline" onClick={clearFilters}>{t.library.clearFilters}</Button>
          ) : (
            <Button asChild><Link to="/app/scans">{t.library.scan}</Link></Button>
          )}
        </div>
      ) : null}

      {status === 'error' ? (
        <div role="alert" className="grid justify-items-center gap-3 py-4 text-center text-sm text-[var(--text-secondary)]">
          <p>{t.library.loadFailed}</p>
          <Button variant="outline" onClick={() => setAttempt(value => value + 1)}>{t.common.tryAgain}</Button>
        </div>
      ) : hasMore && !isFirstLoad ? (
        <Button variant="outline" disabled={status === 'loading'} onClick={() => setPage(value => value + 1)}>
          {status === 'loading' ? t.library.loadingMore : t.library.loadMore}
        </Button>
      ) : null}
    </section>
  )
}
