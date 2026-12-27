import * as React from 'react'
import { useAuthSession } from '@/auth/AuthSessionContext'
import { AddWishForm } from '@/components/wishlist/AddWishForm'
import { WishlistEntry } from '@/components/wishlist/WishlistEntry'
import { Button } from '@/components/ui/button'
import { useLanguage } from '@/i18n/languageContext'
import { listMembers, type FamilyMember } from '@/lib/familyApi'
import { addWishlistItem, listWishlist, WISHLIST_PAGE_SIZE, type WishlistInput, type WishlistItem } from '@/lib/wishlistApi'

export function WishlistPage() {
  const { family } = useAuthSession()
  const { t } = useLanguage()
  const [members, setMembers] = React.useState<FamilyMember[]>([])
  const [items, setItems] = React.useState<WishlistItem[]>([])
  const [totalCount, setTotalCount] = React.useState(0)
  // Bought books stay on screen with a link to the library until the page is opened again.
  const [copyIdByItemId, setCopyIdByItemId] = React.useState<Record<string, string>>({})
  const [status, setStatus] = React.useState<'loading' | 'ready' | 'error'>('loading')
  const removedIds = React.useRef(new Set<string>())
  const request = React.useRef<AbortController | null>(null)

  const load = React.useCallback(async (page: number) => {
    request.current?.abort()
    const controller = new AbortController()
    request.current = controller
    setStatus('loading')
    try {
      const result = await listWishlist(page, controller.signal)
      if (controller.signal.aborted) return
      setItems(current => {
        const known = new Set([...removedIds.current, ...current.map(item => item.wishlistItemId)])
        return [...current, ...result.items.filter(item => !known.has(item.wishlistItemId))]
      })
      setTotalCount(result.totalCount)
      setStatus('ready')
    } catch {
      if (!controller.signal.aborted) setStatus('error')
    }
  }, [])

  React.useEffect(() => {
    void load(1)
    // The owner can still be the current member when the list of members does not load.
    void listMembers().then(setMembers).catch(() => setMembers([]))
    return () => request.current?.abort()
  }, [load])

  const listedCount = items.filter(item => !(item.wishlistItemId in copyIdByItemId)).length
  const hasMore = listedCount < totalCount
  // Removing or buying items moves later ones forward, so the next page follows from what is still listed.
  const nextPage = Math.floor(listedCount / WISHLIST_PAGE_SIZE) + 1

  const add = async (input: WishlistInput) => {
    const { item, isNew } = await addWishlistItem(input)
    setItems(current => [item, ...current.filter(other => other.wishlistItemId !== item.wishlistItemId)])
    if (isNew) setTotalCount(count => count + 1)
    return { title: item.title, isNew }
  }

  const remove = (item: WishlistItem) => {
    removedIds.current.add(item.wishlistItemId)
    setItems(current => current.filter(other => other.wishlistItemId !== item.wishlistItemId))
    setTotalCount(count => Math.max(0, count - 1))
  }

  const markBought = (item: WishlistItem, bookCopyId: string) => {
    setCopyIdByItemId(current => ({ ...current, [item.wishlistItemId]: bookCopyId }))
    setTotalCount(count => Math.max(0, count - 1))
  }

  const isFirstLoad = status === 'loading' && items.length === 0

  return (
    <section className="grid gap-4 pb-6" aria-label={t.wishlist.label}>
      <AddWishForm onAdd={add} />

      <p role="status" className="text-sm text-[var(--text-secondary)]">
        {isFirstLoad ? t.wishlist.loading : status === 'error' ? '' : t.library.count(totalCount)}
      </p>

      {items.length > 0 ? (
        <ul className="grid gap-3" aria-label={t.wishlist.label}>
          {items.map(item => (
            <WishlistEntry
              key={item.wishlistItemId}
              item={item}
              members={members}
              currentMemberId={family?.memberId ?? ''}
              bookCopyId={copyIdByItemId[item.wishlistItemId]}
              onBought={bookCopyId => markBought(item, bookCopyId)}
              onRemoved={() => remove(item)}
            />
          ))}
        </ul>
      ) : null}

      {status === 'ready' && items.length === 0 && !hasMore ? (
        <p className="py-4 text-center text-sm text-[var(--text-secondary)]">{t.wishlist.empty}</p>
      ) : null}

      {status === 'error' ? (
        <div role="alert" className="grid justify-items-center gap-3 py-4 text-center text-sm text-[var(--text-secondary)]">
          <p>{t.wishlist.errors.loadFailed}</p>
          <Button variant="outline" onClick={() => void load(nextPage)}>{t.common.tryAgain}</Button>
        </div>
      ) : hasMore && !isFirstLoad ? (
        <Button variant="outline" disabled={status === 'loading'} onClick={() => void load(nextPage)}>
          {status === 'loading' ? t.library.loadingMore : t.library.loadMore}
        </Button>
      ) : null}
    </section>
  )
}
