import * as React from 'react'
import { ArrowLeft } from 'lucide-react'
import { Link, useLocation, useParams } from 'react-router-dom'
import { BookCover } from '@/components/library/BookCover'
import { Button } from '@/components/ui/button'
import { getBook, type BookCopyDetail } from '@/lib/libraryApi'

type LoadState = { status: 'loading' | 'missing' | 'error' } | { status: 'ready'; book: BookCopyDetail }

function Facts({ title, facts }: { title: string; facts: Array<[string, string | number | null]> }) {
  const known = facts.filter(([, value]) => value !== null && value !== '')
  if (known.length === 0) return null

  return (
    <section className="border-t border-[var(--border-subtle)] pt-4">
      <h3 className="font-[family-name:var(--font-display)] text-[1.15rem] italic text-[var(--text-primary)]">{title}</h3>
      <dl className="mt-2 grid grid-cols-[7rem_minmax(0,1fr)] gap-x-3 gap-y-2 text-sm">
        {known.map(([label, value]) => (
          <React.Fragment key={label}>
            <dt className="text-[var(--text-tertiary)]">{label}</dt>
            <dd className="whitespace-pre-line break-words text-[var(--text-primary)]">{value}</dd>
          </React.Fragment>
        ))}
      </dl>
    </section>
  )
}

export function BookDetailPage() {
  const { bookCopyId = '' } = useParams()
  const location = useLocation()
  const [state, setState] = React.useState<LoadState>({ status: 'loading' })
  const [attempt, setAttempt] = React.useState(0)
  const filters = (location.state as { from?: string } | null)?.from

  React.useEffect(() => {
    const controller = new AbortController()
    setState({ status: 'loading' })
    getBook(bookCopyId, controller.signal)
      .then(book => {
        if (!controller.signal.aborted) setState(book ? { status: 'ready', book } : { status: 'missing' })
      })
      .catch(() => {
        if (!controller.signal.aborted) setState({ status: 'error' })
      })
    return () => controller.abort()
  }, [bookCopyId, attempt])

  return (
    <div className="grid gap-5 pb-6">
      <Link
        to={{ pathname: '/app/library', search: filters ? `?${filters}` : '' }}
        className="inline-flex items-center gap-2 justify-self-start py-2 text-sm font-medium text-[var(--accent)]"
      >
        <ArrowLeft className="h-4 w-4" strokeWidth={1.5} />
        Back to library
      </Link>

      {state.status === 'loading' ? <p role="status" className="text-sm text-[var(--text-secondary)]">Loading book…</p> : null}
      {state.status === 'missing' ? <p className="text-sm text-[var(--text-secondary)]">This book is not in your family library.</p> : null}
      {state.status === 'error' ? (
        <div role="alert" className="grid justify-items-start gap-3 text-sm text-[var(--text-secondary)]">
          <p>The book could not be loaded.</p>
          <Button variant="outline" onClick={() => setAttempt(value => value + 1)}>Try again</Button>
        </div>
      ) : null}
      {state.status === 'ready' ? <BookDetail book={state.book} /> : null}
    </div>
  )
}

function BookDetail({ book }: { book: BookCopyDetail }) {
  return (
    <article className="grid gap-5">
      <div className="flex gap-4">
        <BookCover url={book.coverImageUrl} className="h-36 w-24" />
        <div className="min-w-0 flex-1">
          <h2 className="break-words font-[family-name:var(--font-display)] text-[1.5rem] italic leading-tight text-[var(--text-primary)]">{book.title}</h2>
          {book.subtitle ? <p className="mt-1 break-words text-sm text-[var(--text-secondary)]">{book.subtitle}</p> : null}
          {book.author ? <p className="mt-2 break-words text-sm text-[var(--text-primary)]">{book.author}</p> : null}
          <p className="mt-2 text-sm text-[var(--text-secondary)]">Belongs to {book.memberDisplayName}</p>
        </div>
      </div>

      {book.summary ? (
        <p className="whitespace-pre-line break-words text-[15px] leading-relaxed text-[var(--text-secondary)]">{book.summary}</p>
      ) : null}

      <Facts
        title="Edition"
        facts={[
          ['ISBN', book.isbn],
          ['Format', book.format],
          ['Published', book.publicationYear],
          ['Status', book.isProvisional ? 'Edition not confirmed' : null],
        ]}
      />
      <Facts
        title="Your copy"
        facts={[
          ['Shelf', book.shelfLocation],
          ['Condition', book.condition],
          ['Bought at', book.purchaseStore],
          ['Bought on', book.purchasedAt ? new Date(book.purchasedAt).toLocaleDateString(undefined, { dateStyle: 'medium' }) : null],
          ['Price', book.purchasePrice?.toFixed(2) ?? null],
          ['Bought by', book.purchasedByMemberDisplayName],
          ['Notes', book.intakeNotes],
        ]}
      />
    </article>
  )
}
