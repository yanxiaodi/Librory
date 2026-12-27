import * as React from 'react'
import { DuplicateChoice } from '@/components/purchase/DuplicateChoice'
import { Button } from '@/components/ui/button'
import { useLanguage } from '@/i18n/languageContext'
import { BookCopyDuplicateStatus, DuplicateResolution } from '@/lib/apiEnums'
import type { FamilyMember } from '@/lib/familyApi'
import { PurchaseError, type DuplicateConfirmationResponse } from '@/lib/scansApi'
import { localDateTimeValue } from '@/lib/utils'
import { purchaseWishlistItem, type WishlistItem } from '@/lib/wishlistApi'
import { fieldClass } from './fieldClass'

const labelClass = 'grid gap-2 text-sm text-[var(--text-secondary)]'

type WishPurchaseFormProps = {
  item: WishlistItem
  members: FamilyMember[]
  currentMemberId: string
  onBought: (bookCopyId: string) => void
  onCancel: () => void
}

export function WishPurchaseForm({ item, members, currentMemberId, onBought, onCancel }: WishPurchaseFormProps) {
  const { t } = useLanguage()
  const [ownerId, setOwnerId] = React.useState(currentMemberId)
  const [purchasedAt, setPurchasedAt] = React.useState(() => localDateTimeValue())
  const [store, setStore] = React.useState('')
  const [price, setPrice] = React.useState('')
  const [condition, setCondition] = React.useState('')
  const [shelf, setShelf] = React.useState('')
  const [notes, setNotes] = React.useState('')
  const [duplicate, setDuplicate] = React.useState<DuplicateConfirmationResponse | null>(null)
  const [matchIndex, setMatchIndex] = React.useState(0)
  const [resolution, setResolution] = React.useState<DuplicateResolution>(DuplicateResolution.NewWork)
  const [saving, setSaving] = React.useState(false)
  const [error, setError] = React.useState<{ key: 'gone' | 'buyFailed'; cause?: unknown } | null>(null)

  const buy = async (event: React.FormEvent) => {
    event.preventDefault()
    if (saving) return
    setSaving(true)
    setError(null)
    const match = duplicate?.matches[matchIndex]
    try {
      const copy = await purchaseWishlistItem(item.wishlistItemId, {
        ownerMemberId: ownerId,
        duplicateResolution: duplicate ? resolution : DuplicateResolution.NotSpecified,
        duplicateStatus: duplicate ? BookCopyDuplicateStatus.ConfirmedDuplicate : BookCopyDuplicateStatus.Unchecked,
        existingBookEditionId: resolution === DuplicateResolution.ExistingEdition ? match?.bookEditionId : undefined,
        existingBookWorkId: resolution === DuplicateResolution.SameWorkNewEdition ? match?.bookWorkId : undefined,
        purchasedAt: purchasedAt ? new Date(purchasedAt).toISOString() : undefined,
        purchaseStore: store.trim() || undefined,
        purchasePrice: price.trim() ? Number(price) : undefined,
        condition: condition.trim() || undefined,
        shelfLocation: shelf.trim() || undefined,
        intakeNotes: notes.trim() || undefined,
      })
      onBought(copy.bookCopyId)
    } catch (cause) {
      setSaving(false)
      if (cause instanceof PurchaseError && cause.duplicate) {
        setDuplicate(cause.duplicate)
        setMatchIndex(0)
      } else {
        setError(cause instanceof PurchaseError && cause.status === 404 ? { key: 'gone' } : { key: 'buyFailed', cause })
      }
    }
  }

  return (
    <form
      aria-label={t.wishlist.buyFormFor(item.title)}
      onSubmit={event => void buy(event)}
      className="grid gap-3 border-t border-[var(--border-subtle)] pt-3"
    >
      {members.length > 0 ? (
        <label className={labelClass}>
          {t.results.buyFor}
          <select value={ownerId} onChange={event => setOwnerId(event.target.value)} className={fieldClass}>
            {members.map(member => (
              <option key={member.memberId} value={member.memberId}>
                {member.isActive ? member.displayName : t.common.inactiveMember(member.displayName)}
              </option>
            ))}
          </select>
        </label>
      ) : null}
      <label className={labelClass}>
        {t.results.purchaseTime}
        <input type="datetime-local" value={purchasedAt} onChange={event => setPurchasedAt(event.target.value)} className={fieldClass} />
      </label>
      <label className={labelClass}>
        {t.results.storeOptional}
        <input value={store} maxLength={200} onChange={event => setStore(event.target.value)} className={fieldClass} />
      </label>
      <label className={labelClass}>
        {t.results.priceOptional}
        <input type="number" min="0" step="0.01" value={price} onChange={event => setPrice(event.target.value)} className={fieldClass} />
      </label>
      <label className={labelClass}>
        {t.results.conditionOptional}
        <input value={condition} maxLength={200} onChange={event => setCondition(event.target.value)} className={fieldClass} />
      </label>
      <label className={labelClass}>
        {t.results.shelfOptional}
        <input value={shelf} maxLength={200} onChange={event => setShelf(event.target.value)} className={fieldClass} />
      </label>
      <label className={labelClass}>
        {t.results.notesOptional}
        <textarea value={notes} maxLength={4000} rows={3} onChange={event => setNotes(event.target.value)} className={`${fieldClass} h-auto py-2`} />
      </label>

      {duplicate ? (
        <DuplicateChoice
          id={item.wishlistItemId}
          title={item.title}
          duplicate={duplicate}
          matchIndex={matchIndex}
          onMatchIndexChange={setMatchIndex}
          resolution={resolution}
          onResolutionChange={setResolution}
        />
      ) : null}
      {error ? (
        <p role="alert" className="text-sm text-[var(--text-secondary)]">
          {error.key === 'gone' ? t.wishlist.errors.gone : t.common.failure(t.wishlist.errors.buyFailed, error.cause)}
        </p>
      ) : null}
      <div className="grid grid-cols-2 gap-3">
        <Button type="button" variant="outline" disabled={saving} onClick={onCancel}>{t.common.cancel}</Button>
        <Button type="submit" className="px-2" disabled={saving}>
          {saving ? t.results.buying : duplicate ? t.wishlist.saveDuplicate : t.wishlist.save}
        </Button>
      </div>
    </form>
  )
}
