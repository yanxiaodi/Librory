import * as React from 'react'
import { BookCover } from '@/components/library/BookCover'
import { Button } from '@/components/ui/button'
import { useLanguage } from '@/i18n/languageContext'
import type { BookMetadataCandidateResponse } from '@/lib/bookRecognitionApi'
import { searchBookMetadata } from '@/lib/scansApi'
import type { WishlistInput } from '@/lib/wishlistApi'
import { fieldClass } from './fieldClass'

type Message = { key: 'added' | 'alreadyListed'; title: string }

type AddWishFormProps = {
  onAdd: (input: WishlistInput) => Promise<{ title: string; isNew: boolean }>
}

export function AddWishForm({ onAdd }: AddWishFormProps) {
  const { t } = useLanguage()
  const [title, setTitle] = React.useState('')
  const [author, setAuthor] = React.useState('')
  const [matches, setMatches] = React.useState<BookMetadataCandidateResponse[] | null>(null)
  const [busy, setBusy] = React.useState<'searching' | 'adding' | null>(null)
  const [error, setError] = React.useState<'searchFailed' | 'addFailed' | null>(null)
  const [message, setMessage] = React.useState<Message | null>(null)
  const hasTitle = title.trim() !== ''

  const search = async (event: React.FormEvent) => {
    event.preventDefault()
    if (!hasTitle || busy) return
    setBusy('searching')
    setError(null)
    setMessage(null)
    setMatches(null)
    try {
      setMatches(await searchBookMetadata(title.trim()))
    } catch {
      setError('searchFailed')
    } finally {
      setBusy(null)
    }
  }

  const add = async (input: WishlistInput) => {
    setBusy('adding')
    setError(null)
    setMessage(null)
    try {
      const added = await onAdd(input)
      setMessage({ key: added.isNew ? 'added' : 'alreadyListed', title: added.title })
      setTitle('')
      setAuthor('')
      setMatches(null)
    } catch {
      setError('addFailed')
    } finally {
      setBusy(null)
    }
  }

  return (
    <form
      onSubmit={event => void search(event)}
      className="grid gap-3 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-sunken)] p-4"
    >
      <h2 className="font-[family-name:var(--font-display)] text-[1.15rem] italic text-[var(--text-primary)]">{t.wishlist.addTitle}</h2>
      <input
        aria-label={t.wishlist.title}
        placeholder={t.wishlist.title}
        maxLength={300}
        value={title}
        disabled={busy !== null}
        onChange={event => {
          setTitle(event.target.value)
          setMatches(null)
          setError(null)
          setMessage(null)
        }}
        className={fieldClass}
      />
      <input
        aria-label={t.results.authorOptional}
        placeholder={t.results.authorOptional}
        maxLength={300}
        value={author}
        disabled={busy !== null}
        onChange={event => setAuthor(event.target.value)}
        className={fieldClass}
      />
      <Button type="submit" disabled={!hasTitle || busy !== null}>
        {busy === 'searching' ? t.results.searching : t.wishlist.search}
      </Button>
      <Button
        type="button"
        variant="outline"
        disabled={!hasTitle || busy !== null}
        onClick={() => void add({ title: title.trim(), author: author.trim() || undefined })}
      >
        {busy === 'adding' ? t.wishlist.adding : t.wishlist.addWithoutDetails}
      </Button>

      {error ? <p role="alert" className="text-sm text-[var(--text-secondary)]">{t.wishlist.errors[error]}</p> : null}
      <p role="status" className="break-words text-sm text-[var(--text-secondary)] empty:hidden">
        {message ? t.wishlist[message.key](message.title) : matches?.length === 0 ? t.wishlist.noMatches : ''}
      </p>

      {matches && matches.length > 0 ? (
        <ul className="grid gap-3" aria-label={t.wishlist.matches}>
          {matches.map(match => (
            <li key={`${match.source}-${match.sourceId}`} className="flex items-center gap-3">
              <BookCover url={match.thumbnailUrl} className="h-16 w-11" />
              <div className="min-w-0 flex-1">
                <p className="line-clamp-2 break-words text-sm font-semibold text-[var(--text-primary)]">{match.title}</p>
                <p className="truncate text-xs text-[var(--text-secondary)]">
                  {[match.authors.join(', '), match.publishedDate?.slice(0, 4)].filter(Boolean).join(' · ')}
                </p>
              </div>
              <Button
                type="button"
                variant="outline"
                className="shrink-0"
                aria-label={t.wishlist.addToListFor(match.title)}
                disabled={busy !== null}
                onClick={() => void add({ metadata: match })}
              >
                {t.wishlist.add}
              </Button>
            </li>
          ))}
        </ul>
      ) : null}
    </form>
  )
}
