import * as React from 'react'
import { Heart } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { useLanguage } from '@/i18n/languageContext'

type CandidateWishProps = {
  /** The title of the wishlist item for this book, when there is one. */
  wishTitle: string | undefined
  bookTitle: string
  disabled: boolean
  onAdd: () => Promise<void>
}

/** Says that a scanned book is on the wishlist, or offers to add it. */
export function CandidateWish({ wishTitle, bookTitle, disabled, onAdd }: CandidateWishProps) {
  const { t } = useLanguage()
  const [status, setStatus] = React.useState<'idle' | 'adding' | 'error'>('idle')

  if (wishTitle !== undefined) {
    return (
      <p className="flex items-start gap-2 text-sm text-[var(--text-secondary)]">
        <Heart aria-hidden="true" className="mt-0.5 h-4 w-4 shrink-0 fill-[var(--accent)] text-[var(--accent)]" strokeWidth={1.5} />
        <span className="min-w-0 break-words">{t.wishlist.onList(wishTitle)}</span>
      </p>
    )
  }

  const add = async () => {
    setStatus('adding')
    try {
      await onAdd()
      setStatus('idle')
    } catch {
      setStatus('error')
    }
  }

  return (
    <div className="grid gap-2">
      <Button
        type="button"
        variant="outline"
        aria-label={t.wishlist.addToListFor(bookTitle)}
        disabled={disabled || status === 'adding'}
        onClick={() => void add()}
      >
        <Heart aria-hidden="true" className="h-4 w-4" strokeWidth={1.5} />
        {status === 'adding' ? t.wishlist.adding : t.wishlist.addToList}
      </Button>
      {status === 'error' ? <p role="alert" className="text-sm text-[var(--text-secondary)]">{t.wishlist.errors.addFailed}</p> : null}
    </div>
  )
}
