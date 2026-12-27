import * as React from 'react'
import type { ScanSessionResponse } from '@/lib/scansApi'
import { getScanWishlistMatches, type ScanWishlistMatch } from '@/lib/wishlistApi'

export type ScanWishlist = ReadonlyMap<string, ScanWishlistMatch>

const noMatches: ScanWishlist = new Map()

/** Finds the scanned books that are on the wishlist, and looks again when one of them changes or is bought. */
export function useScanWishlist(session: ScanSessionResponse | null): ScanWishlist {
  const scanSessionId = session?.scanSessionId
  const books = JSON.stringify(session?.candidates.map(candidate => {
    const match = candidate.metadataSnapshot?.matches[0]
    return [candidate.id, candidate.displayTitle, candidate.author, match?.title, match?.authors, candidate.purchaseStatus]
  }) ?? [])
  const key = `${scanSessionId}:${books}`
  const [state, setState] = React.useState<{ key: string; matches: ScanWishlist } | null>(null)

  React.useEffect(() => {
    if (!scanSessionId) return
    let cancelled = false
    getScanWishlistMatches(scanSessionId)
      .then(matches => {
        if (!cancelled) setState({ key, matches: new Map(matches.map(match => [match.candidateId, match])) })
      })
      .catch(() => {
        // The scan works without this hint, and adding a listed book again is harmless.
      })
    return () => {
      cancelled = true
    }
  }, [scanSessionId, key])

  return state?.key === key ? state.matches : noMatches
}
