import * as React from 'react'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { BookMetadataCandidateResponse, BookRecognitionJobResponse } from '@/lib/bookRecognitionApi'
import type { FamilyMember } from '@/lib/familyApi'
import type { ScanCandidateResponse, ScanSessionResponse } from '@/lib/scansApi'
import { BookRecognitionResults } from './BookRecognitionResults'
import { useScanWishlist } from './useScanWishlist'

const metadata = (sourceId: string, title: string): BookMetadataCandidateResponse => ({
  source: 'GoogleBooks', sourceId, title, subtitle: null, authors: ['Frank Herbert'], publisher: null, publishedDate: null,
  language: 'en', description: null, isbn10: null, isbn13: null, thumbnailUrl: null, infoUrl: null,
})
const matches = [metadata('dune-1', 'Dune'), metadata('dune-2', 'Dune Messiah')]
const job: BookRecognitionJobResponse = {
  jobId: 'job-1', familyId: 'family-1', status: 2, sourcePhotoPath: 'shelf.jpg', warnings: [], failureMessage: null,
  createdAt: '2026-12-01T00:00:00Z', updatedAt: '2026-12-01T00:00:00Z',
  candidates: [{ candidateId: 'candidate-1', displayTitle: 'Dune', evidenceText: 'DUNE', rank: 900, metadataMatches: matches }],
}
const saved: ScanCandidateResponse = {
  id: 'candidate-1', displayTitle: 'Dune', author: 'Frank Herbert', isAlreadyOwned: false, duplicateMessage: null,
  confidenceLabel: 'High', detectedLanguage: null, recognitionRank: 900, purchaseStatus: 0, purchasedBookCopyId: null,
  metadataSnapshot: { schemaVersion: 1, evidenceText: null, matches }, purchaseRequestId: null, purchasedAt: null, purchase: null,
}
const session: ScanSessionResponse = {
  scanSessionId: 'session-1', familyId: 'family-1', shelfPhotoPath: 'shelf.jpg', candidates: [saved],
  expiresAt: '2027-01-01T00:00:00Z', targetMemberId: 'member-1', targetMemberDisplayName: 'Alice',
  targetProfileAvailable: false, targetProfileUsed: false, inferredLanguage: 0, hasMixedLanguages: false,
}
const members: FamilyMember[] = [
  { memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true },
]

function Harness() {
  const wishlist = useScanWishlist(session)
  const [candidates, setCandidates] = React.useState(job.candidates)
  return (
    <BookRecognitionResults
      job={job}
      candidates={candidates}
      onCandidatesChange={setCandidates}
      scanSessionId="session-1"
      persistedCandidates={session.candidates}
      members={members}
      wishlist={wishlist}
    />
  )
}

function setup(listed: boolean) {
  const sent: Array<{ path: string; body: Record<string, unknown> }> = []
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const path = String(input)
    if (path.endsWith('/wishlist-matches')) {
      return new Response(JSON.stringify(listed ? [{ candidateId: 'candidate-1', wishlistItemId: 'wish-1', title: 'Dune' }] : []))
    }
    const body = JSON.parse(String(init?.body)) as Record<string, unknown>
    sent.push({ path, body })
    if (path.endsWith('/purchase')) return new Response(JSON.stringify({ message: 'stop here' }), { status: 400 })
    const title = (body.metadata as BookMetadataCandidateResponse | undefined)?.title ?? body.title
    return new Response(JSON.stringify({ wishlistItemId: 'wish-2', title }), { status: 201 })
  }))
  render(<Harness />)
  return sent
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('wishlist in scan results', () => {
  it('marks a listed book and removes it with the purchase', async () => {
    const sent = setup(true)

    expect(await screen.findByText(/^On your wishlist: Dune\./)).toBeVisible()
    fireEvent.click(screen.getByRole('button', { name: 'Buy this book' }))

    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0].body.wishlistItemId).toBe('wish-1')
  })

  it('does not apply the mark to another match or an edited title', async () => {
    const sent = setup(true)
    await screen.findByText(/^On your wishlist: Dune\./)

    fireEvent.change(screen.getByLabelText('Metadata match'), { target: { value: '1' } })
    expect(screen.queryByText(/^On your wishlist/)).toBeNull()
    fireEvent.click(screen.getByRole('button', { name: 'Buy this book' }))
    await waitFor(() => expect(sent).toHaveLength(1))
    expect(sent[0].body).not.toHaveProperty('wishlistItemId')

    fireEvent.change(screen.getByLabelText('Metadata match'), { target: { value: '0' } })
    expect(screen.getByText(/^On your wishlist/)).toBeVisible()
    fireEvent.change(screen.getByLabelText('Search text'), { target: { value: 'Holes' } })
    expect(screen.queryByText(/^On your wishlist/)).toBeNull()
  })

  it('adds the selected match, and the typed title after an edit', async () => {
    const sent = setup(false)

    fireEvent.change(screen.getByLabelText('Metadata match'), { target: { value: '1' } })
    fireEvent.click(screen.getByRole('button', { name: 'Add Dune Messiah to wishlist' }))
    expect(await screen.findByText(/^On your wishlist: Dune Messiah\./)).toBeVisible()
    expect(sent[0]).toEqual({ path: '/api/family/current/wishlist', body: { metadata: matches[1] } })

    fireEvent.change(screen.getByLabelText('Search text'), { target: { value: 'Holes' } })
    fireEvent.click(screen.getByRole('button', { name: 'Add Holes to wishlist' }))
    expect(await screen.findByText(/^On your wishlist: Holes\./)).toBeVisible()
  })
})
