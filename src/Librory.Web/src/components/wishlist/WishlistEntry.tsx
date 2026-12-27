import * as React from 'react'
import { Link } from 'react-router-dom'
import { BookCover } from '@/components/library/BookCover'
import { Button } from '@/components/ui/button'
import { useLanguage } from '@/i18n/languageContext'
import type { FamilyMember } from '@/lib/familyApi'
import { removeWishlistItem, type WishlistItem } from '@/lib/wishlistApi'
import { WishPurchaseForm } from './WishPurchaseForm'

type WishlistEntryProps = {
  item: WishlistItem
  members: FamilyMember[]
  currentMemberId: string
  /** Set after the book was bought from this page. */
  bookCopyId: string | undefined
  onBought: (bookCopyId: string) => void
  onRemoved: () => void
}

export function WishlistEntry({ item, members, currentMemberId, bookCopyId, onBought, onRemoved }: WishlistEntryProps) {
  const { t } = useLanguage()
  const [mode, setMode] = React.useState<'idle' | 'buying' | 'confirmingRemoval' | 'removing'>('idle')
  const [removeFailed, setRemoveFailed] = React.useState(false)

  const remove = async () => {
    setMode('removing')
    setRemoveFailed(false)
    try {
      await removeWishlistItem(item.wishlistItemId)
      onRemoved()
    } catch {
      setMode('idle')
      setRemoveFailed(true)
    }
  }

  return (
    <li className="grid gap-3 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] p-3">
      <div className="flex gap-3">
        <BookCover url={item.coverImageUrl} className="h-20 w-14" />
        <div className="min-w-0 flex-1">
          <h3 className="line-clamp-2 break-words font-semibold text-[var(--text-primary)]">{item.title}</h3>
          {item.author ? <p className="truncate text-sm text-[var(--text-secondary)]">{item.author}</p> : null}
          <p className="mt-1 truncate text-xs text-[var(--text-tertiary)]">
            {[item.publicationYear, item.isbn ? `ISBN ${item.isbn}` : null].filter(Boolean).join(' · ')}
          </p>
        </div>
      </div>

      {bookCopyId ? (
        <p role="status" className="text-sm text-[var(--text-secondary)]">
          {t.wishlist.bought}{' '}
          <Link to={`/app/library/${bookCopyId}`} className="text-[var(--accent)] underline">{t.wishlist.openBook}</Link>
        </p>
      ) : mode === 'buying' ? (
        <WishPurchaseForm
          item={item}
          members={members}
          currentMemberId={currentMemberId}
          onBought={onBought}
          onCancel={() => setMode('idle')}
        />
      ) : mode === 'idle' ? (
        <div className="grid grid-cols-2 gap-3">
          <Button type="button" aria-label={t.wishlist.buyFor(item.title)} onClick={() => setMode('buying')}>{t.wishlist.buy}</Button>
          <Button type="button" variant="outline" aria-label={t.wishlist.removeFor(item.title)} onClick={() => setMode('confirmingRemoval')}>
            {t.wishlist.remove}
          </Button>
        </div>
      ) : (
        <div className="grid gap-3">
          <p className="text-sm text-[var(--text-secondary)]">{t.wishlist.confirmRemoval}</p>
          <div className="grid grid-cols-2 gap-3">
            <Button type="button" variant="outline" disabled={mode === 'removing'} onClick={() => setMode('idle')}>{t.common.cancel}</Button>
            <Button type="button" disabled={mode === 'removing'} onClick={() => void remove()}>
              {mode === 'removing' ? t.wishlist.removing : t.wishlist.remove}
            </Button>
          </div>
        </div>
      )}
      {removeFailed ? <p role="alert" className="text-sm text-[var(--text-secondary)]">{t.wishlist.errors.removeFailed}</p> : null}
    </li>
  )
}
