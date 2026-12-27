import { ApiRequestError } from './apiError'
import type { BookMetadataCandidateResponse } from './bookRecognitionApi'
import { toPurchaseError, type ConfirmPurchaseRequest, type ScanPurchaseResponse } from './scansApi'

const WISHLIST_PATH = '/api/family/current/wishlist'
export const WISHLIST_PAGE_SIZE = 20

export type WishlistItem = {
  wishlistItemId: string
  bookWorkId: string | null
  bookEditionId: string | null
  title: string
  author: string | null
  coverImageUrl: string | null
  isbn: string | null
  publicationYear: number | null
  createdAt: string
}

export type WishlistPage = {
  items: WishlistItem[]
  page: number
  pageSize: number
  totalCount: number
}

/** A metadata match, or a title that the person typed. */
export type WishlistInput = { metadata: BookMetadataCandidateResponse } | { title: string; author?: string }

export type ScanWishlistMatch = { candidateId: string; wishlistItemId: string; title: string }

export async function listWishlist(page: number, signal?: AbortSignal): Promise<WishlistPage> {
  const response = await fetch(`${WISHLIST_PATH}?page=${page}&pageSize=${WISHLIST_PAGE_SIZE}`, { credentials: 'include', signal })
  if (!response.ok) throw new ApiRequestError(`Wishlist lookup failed (${response.status}).`, response.status)
  return response.json() as Promise<WishlistPage>
}

/** Adds a book. `isNew` is false when the family already had it on the list. */
export async function addWishlistItem(input: WishlistInput): Promise<{ item: WishlistItem; isNew: boolean }> {
  const response = await fetch(WISHLIST_PATH, {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(input),
  })
  if (!response.ok) throw new ApiRequestError(`Wishlist item creation failed (${response.status}).`, response.status)
  return { item: await response.json() as WishlistItem, isNew: response.status === 201 }
}

/** Removes an item. An item that someone else already removed counts as removed. */
export async function removeWishlistItem(wishlistItemId: string): Promise<void> {
  const response = await fetch(`${WISHLIST_PATH}/${wishlistItemId}`, { method: 'DELETE', credentials: 'include' })
  if (!response.ok && response.status !== 404) {
    throw new ApiRequestError(`Wishlist item removal failed (${response.status}).`, response.status)
  }
}

export async function purchaseWishlistItem(
  wishlistItemId: string,
  input: ConfirmPurchaseRequest,
): Promise<ScanPurchaseResponse['copy']> {
  const response = await fetch(`${WISHLIST_PATH}/${wishlistItemId}/purchase`, {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(input),
  })
  if (!response.ok) throw await toPurchaseError(response)
  return response.json() as Promise<ScanPurchaseResponse['copy']>
}

export async function getScanWishlistMatches(scanSessionId: string): Promise<ScanWishlistMatch[]> {
  const response = await fetch(`/api/family/current/scan-sessions/${scanSessionId}/wishlist-matches`, { credentials: 'include' })
  if (!response.ok) throw new ApiRequestError(`Wishlist match lookup failed (${response.status}).`, response.status)
  return response.json() as Promise<ScanWishlistMatch[]>
}
