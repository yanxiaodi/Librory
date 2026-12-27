import * as React from 'react'
import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createLanguageValue, LanguageContext } from '@/i18n/languageContext'
import { PreferredLanguage, RecommendationReasonCode, RecommendationStatus, RecommendationStrength } from '@/lib/apiEnums'
import type { BookRecognitionJobResponse } from '@/lib/bookRecognitionApi'
import type { CandidateRecommendation, ScanRecommendationsResponse } from '@/lib/recommendationsApi'
import type { ScanCandidateResponse, ScanSessionResponse } from '@/lib/scansApi'
import { BookRecognitionResults } from './BookRecognitionResults'
import { useScanRecommendations } from './useScanRecommendations'

const books = [['weak', 'Weak book'], ['unknown', 'Unknown book'], ['strong', 'Strong book']]

const job: BookRecognitionJobResponse = {
  jobId: 'job-1',
  familyId: 'family-1',
  status: 2,
  sourcePhotoPath: 'shelf.jpg',
  candidates: books.map(([candidateId, displayTitle]) => ({ candidateId, displayTitle, evidenceText: displayTitle, rank: 900, metadataMatches: [] })),
  warnings: [],
  failureMessage: null,
  createdAt: '2026-12-27T00:00:00Z',
  updatedAt: '2026-12-27T00:00:00Z',
}

const session: ScanSessionResponse = {
  scanSessionId: 'scan-1',
  familyId: 'family-1',
  shelfPhotoPath: 'shelf.jpg',
  candidates: books.map(([id, displayTitle]): ScanCandidateResponse => ({
    id, displayTitle, author: null, isAlreadyOwned: false, duplicateMessage: null, confidenceLabel: 'High', detectedLanguage: null,
    recognitionRank: 900, metadataSnapshot: null, purchaseStatus: 0, purchasedBookCopyId: null, purchaseRequestId: null, purchasedAt: null, purchase: null,
  })),
  expiresAt: '2027-01-02T00:00:00Z',
  targetMemberId: 'member-1',
  targetMemberDisplayName: 'Mia',
  targetProfileAvailable: true,
  targetProfileUsed: true,
  inferredLanguage: null,
  hasMixedLanguages: false,
}

const results: CandidateRecommendation[] = [
  { candidateId: 'strong', score: 0.75, strength: RecommendationStrength.Strong, ageFit: 0, reasons: [{ code: RecommendationReasonCode.FavoriteGenre, value: 'Fantasy' }], explanation: { english: 'A quest full of magic.', chinese: '一场充满魔法的冒险。' } },
  { candidateId: 'weak', score: 0.2, strength: RecommendationStrength.Weak, ageFit: 0, reasons: [{ code: RecommendationReasonCode.ExcludedAuthor, value: 'Someone' }], explanation: null },
  { candidateId: 'unknown', score: null, strength: null, ageFit: 0, reasons: [], explanation: null },
]

const ready: ScanRecommendationsResponse = { status: RecommendationStatus.Ready, results }
const respond = (status: RecommendationStatus): ScanRecommendationsResponse => ({ status, results: [] })

/** Answers each request with the next response. The last one repeats. */
function stubResponses(...responses: Array<ScanRecommendationsResponse | Error>) {
  const requests: string[] = []
  vi.stubGlobal('fetch', vi.fn(async (_url: string, init: RequestInit) => {
    const response = responses[Math.min(requests.length, responses.length - 1)]
    requests.push(init.method!)
    if (response instanceof Error) throw response
    return new Response(JSON.stringify(response), { status: 200 })
  }))
  return requests
}

function Page({ scan = session, initialCandidates = job.candidates }: { scan?: ScanSessionResponse; initialCandidates?: BookRecognitionJobResponse['candidates'] }) {
  const recommendations = useScanRecommendations(scan)
  const [candidates, setCandidates] = React.useState(initialCandidates)
  return (
    <BookRecognitionResults
      job={job}
      candidates={candidates}
      onCandidatesChange={setCandidates}
      scanSessionId={scan.scanSessionId}
      persistedCandidates={scan.candidates}
      recommendations={recommendations}
      recommendationMemberName={scan.targetMemberDisplayName}
    />
  )
}

const renderPage = () => render(<Page />, { wrapper: MemoryRouter })
const titles = () => screen.getAllByRole('heading', { level: 3 }).filter(heading => heading.textContent?.endsWith('book')).map(heading => heading.textContent)
const wait = () => act(() => vi.advanceTimersByTimeAsync(1500))

beforeEach(() => {
  vi.useFakeTimers({ shouldAdvanceTime: true })
})

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('scan recommendations', () => {
  it('follows a running job, then shows reasons and sorts only when asked', async () => {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    const requests = stubResponses(respond(RecommendationStatus.Running), respond(RecommendationStatus.Running), ready)
    renderPage()

    expect(await screen.findByText('Checking fit for Mia…')).toBeVisible()
    expect(screen.getAllByRole('button', { name: 'Remove' })[0]).toBeEnabled()
    await wait()
    await wait()

    expect(await screen.findByText('Strong match')).toBeVisible()
    expect(screen.getByText('Favorite genre: Fantasy')).toBeVisible()
    expect(screen.getByText('AI: A quest full of magic.')).toBeVisible()
    expect(screen.getByText('Excluded author: Someone')).toBeVisible()
    expect(screen.getByText('No link to the reading preferences found.')).toBeVisible()
    expect(requests).toEqual(['POST', 'GET', 'GET'])
    expect(titles()).toEqual(['Weak book', 'Unknown book', 'Strong book'])

    await user.click(screen.getByRole('button', { name: 'Best match first' }))
    expect(titles()).toEqual(['Strong book', 'Unknown book', 'Weak book'])
  })

  it('shows results from the rules while AI is still working', async () => {
    stubResponses({ status: RecommendationStatus.Running, results })
    renderPage()

    expect(await screen.findByText('Strong match')).toBeVisible()
    expect(screen.getByText('Checking fit for Mia…')).toBeVisible()
  })

  it('starts again when results became outdated while they were calculated', async () => {
    const requests = stubResponses(respond(RecommendationStatus.Running), respond(RecommendationStatus.NotStarted), ready)
    renderPage()

    await screen.findByText('Checking fit for Mia…')
    await wait()
    await wait()

    expect(await screen.findByText('Strong match')).toBeVisible()
    expect(requests).toEqual(['POST', 'GET', 'POST'])
  })

  it('starts again when a book changes, but not when one is bought', async () => {
    const requests = stubResponses(ready)
    const { rerender } = renderPage()
    await screen.findByText('Strong match')

    const change = (candidate: Partial<ScanCandidateResponse>) =>
      rerender(<Page scan={{ ...session, candidates: [{ ...session.candidates[0], ...candidate }, ...session.candidates.slice(1)] }} />)

    change({ purchaseStatus: 1 })
    await wait()
    expect(requests).toEqual(['POST'])

    change({ author: 'Roald Dahl' })
    await waitFor(() => expect(requests).toEqual(['POST', 'POST']))

    // Without a metadata match, AI judges the title.
    change({ author: 'Roald Dahl', displayTitle: 'Matilda' })
    await waitFor(() => expect(requests).toEqual(['POST', 'POST', 'POST']))
  })

  it('hides the result of a book while its title is being corrected', async () => {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    stubResponses(ready)
    renderPage()
    await screen.findByText('Strong match')

    await user.type(screen.getAllByLabelText('Search text')[2], '!')

    expect(screen.queryByText('Strong match')).not.toBeInTheDocument()
    expect(screen.getByText('Weak match')).toBeVisible()
  })

  it('keeps the result hidden after a failed search until metadata for the new title is saved', async () => {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    let searchFails = true
    vi.stubGlobal('fetch', vi.fn(async (url: string) => {
      if (!url.startsWith('/api/book-metadata/search')) return new Response(JSON.stringify(ready), { status: 200 })
      if (searchFails) throw new Error('offline')
      return new Response(JSON.stringify({ candidates: [] }), { status: 200 })
    }))
    renderPage()
    await screen.findByText('Strong match')

    await user.type(screen.getAllByLabelText('Search text')[2], '!')
    const search = screen.getAllByRole('button', { name: 'Re-search metadata' })[2]
    await user.click(search)
    expect(await screen.findByText('offline')).toBeVisible()
    expect(screen.queryByText('Strong match')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Best match first' }))
    expect(screen.getAllByRole('heading', { level: 3 }).map(heading => heading.textContent)).toEqual(['Unknown book', 'Strong book!', 'Weak book'])

    searchFails = false
    await user.click(screen.getAllByRole('button', { name: 'Re-search metadata' })[1])
    expect(await screen.findByText('Strong match')).toBeVisible()
  })

  it('hides the result when another metadata match is selected', async () => {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    stubResponses(ready)
    const match = (title: string) => ({
      source: 'GoogleBooks', sourceId: title, title, subtitle: null, authors: [], publisher: null, publishedDate: null, language: null,
      description: null, isbn10: null, isbn13: null, thumbnailUrl: null, infoUrl: null,
    })
    const candidates = job.candidates.map(candidate =>
      candidate.candidateId === 'strong' ? { ...candidate, metadataMatches: [match('First'), match('Second')] } : candidate)
    render(<Page initialCandidates={candidates} />, { wrapper: MemoryRouter })
    await screen.findByText('Strong match')

    await user.selectOptions(screen.getByLabelText('Metadata match'), '1')
    expect(screen.queryByText('Strong match')).not.toBeInTheDocument()
    expect(screen.getByText('Fit is only checked for the first metadata match.')).toBeVisible()

    await user.click(screen.getByRole('button', { name: 'Best match first' }))
    expect(titles()).toEqual(['Unknown book', 'Strong book', 'Weak book'])

    await user.selectOptions(screen.getByLabelText('Metadata match'), '0')
    expect(screen.getByText('Strong match')).toBeVisible()
  })

  it('ignores the result of a purchased book', async () => {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    stubResponses(ready)
    const { rerender } = renderPage()
    await screen.findByText('Strong match')

    rerender(<Page scan={{ ...session, candidates: session.candidates.map(candidate => candidate.id === 'strong' ? { ...candidate, purchaseStatus: 1 } : candidate) }} />)
    expect(screen.queryByText('Strong match')).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Best match first' }))
    expect(titles()).toEqual(['Unknown book', 'Strong book', 'Weak book'])
  })

  it('drops the result of a changed book when the refresh fails', async () => {
    stubResponses(ready, new Error('offline'))
    const { rerender } = renderPage()
    await screen.findByText('Strong match')

    rerender(<Page scan={{ ...session, candidates: session.candidates.map(candidate => candidate.id === 'strong' ? { ...candidate, author: 'Someone new' } : candidate) }} />)

    expect(screen.queryByText('Strong match')).not.toBeInTheDocument()
    expect(await screen.findByRole('button', { name: 'Try again' })).toBeVisible()
    expect(screen.queryByText('Strong match')).not.toBeInTheDocument()
    expect(screen.getByText('Weak match')).toBeVisible()
  })

  it('lets the person try again after a failure', async () => {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime })
    stubResponses(new Error('offline'), ready)
    renderPage()

    await user.click(await screen.findByRole('button', { name: 'Try again' }))

    expect(await screen.findByText('Strong match')).toBeVisible()
  })

  it('asks for preferences when there are none', async () => {
    stubResponses(respond(RecommendationStatus.NoPreferences))
    renderPage()

    expect(await screen.findByText('Add reading preferences for Mia to see which books fit.')).toBeVisible()
    expect(screen.getByRole('link', { name: 'Set up preferences' })).toHaveAttribute('href', '/app/settings')
  })

  it('explains that a profile is not shared', async () => {
    stubResponses(respond(RecommendationStatus.ProfileNotAllowed))
    renderPage()

    expect(await screen.findByText('Mia does not share reading preferences, so fit is not shown.')).toBeVisible()
  })

  it('shows reasons in Chinese', async () => {
    stubResponses(ready)
    render(
      <LanguageContext.Provider value={createLanguageValue(PreferredLanguage.Chinese, async () => {})}>
        <Page />
      </LanguageContext.Provider>,
      { wrapper: MemoryRouter },
    )

    expect(await screen.findByText('很合适')).toBeVisible()
    expect(screen.getByText('喜欢的类型：奇幻')).toBeVisible()
    expect(screen.getByText('不想看的作者：Someone')).toBeVisible()
    expect(screen.getByText('AI 判断：一场充满魔法的冒险。')).toBeVisible()
    expect(screen.queryByText(/A quest/)).not.toBeInTheDocument()
  })
})
