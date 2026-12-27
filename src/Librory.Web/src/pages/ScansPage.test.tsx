import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { AuthSessionProvider } from '@/auth/AuthSessionContext'
import { mergeScanSessionCandidate, mergeScanSessionIfCurrent, mergeScanSessionWithCurrentPurchases, PENDING_JOB_STORAGE_KEY, ScansPage, shouldApplyContinuation, shouldApplyScanGeneration } from './ScansPage'
import type { ScanSessionResponse } from '@/lib/scansApi'

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
  sessionStorage.clear()
  window.history.pushState({}, '', '/')
})

describe('ScansPage', () => {
  it('preserves locally purchased candidates when a metadata response is stale', () => {
    const current: ScanSessionResponse = {
      scanSessionId: 'scan-1', familyId: 'family-1', shelfPhotoPath: 'shelf.jpg', expiresAt: '2026-09-17T00:00:00Z',
      targetMemberId: 'member-1', targetMemberDisplayName: 'Alice', targetProfileAvailable: false, targetProfileUsed: false,
      inferredLanguage: null, hasMixedLanguages: false,
      candidates: [{
        id: 'candidate-1', displayTitle: 'Dune', author: null, isAlreadyOwned: false,
        duplicateMessage: null, confidenceLabel: 'High', detectedLanguage: null, recognitionRank: 940, metadataSnapshot: null,
        purchaseStatus: 1, purchasedBookCopyId: 'copy-1', purchaseRequestId: 'request-1', purchasedAt: '2026-09-16T00:00:00Z', purchase: null,
      }],
    }
    const stale: ScanSessionResponse = {
      ...current,
      candidates: [{ ...current.candidates[0], purchaseStatus: 0, purchasedBookCopyId: null, purchaseRequestId: null, purchasedAt: null }],
    }

    const merged = mergeScanSessionWithCurrentPurchases(current, stale)

    expect(merged.candidates[0]).toMatchObject({
      purchaseStatus: 1,
      purchasedBookCopyId: 'copy-1',
      purchaseRequestId: 'request-1',
      purchasedAt: '2026-09-16T00:00:00Z',
    })
  })

  it('ignores a metadata response from an older scan session', () => {
    const current: ScanSessionResponse = {
      scanSessionId: 'scan-2', familyId: 'family-1', shelfPhotoPath: 'new.jpg', expiresAt: '2026-09-17T00:00:00Z',
      targetMemberId: 'member-1', targetMemberDisplayName: 'Alice', targetProfileAvailable: false, targetProfileUsed: false,
      inferredLanguage: null, hasMixedLanguages: false, candidates: [],
    }
    const oldResponse = { ...current, scanSessionId: 'scan-1', shelfPhotoPath: 'old.jpg' }

    expect(mergeScanSessionIfCurrent(current, 'scan-1', oldResponse)).toBe(current)
  })

  it('merges a metadata response into only the corrected candidate', () => {
    const current: ScanSessionResponse = {
      scanSessionId: 'scan-1', familyId: 'family-1', shelfPhotoPath: 'shelf.jpg', expiresAt: '2026-09-17T00:00:00Z',
      targetMemberId: 'member-1', targetMemberDisplayName: 'Alice', targetProfileAvailable: false, targetProfileUsed: false,
      inferredLanguage: null, hasMixedLanguages: false,
      candidates: [
        {
          id: 'candidate-1', displayTitle: 'Dune', author: 'Frank Herbert', isAlreadyOwned: false,
          duplicateMessage: null, confidenceLabel: 'High', detectedLanguage: null, recognitionRank: 940, metadataSnapshot: { schemaVersion: 1, evidenceText: 'DUNE', matches: [] },
          purchaseStatus: 0, purchasedBookCopyId: null, purchaseRequestId: null, purchasedAt: null, purchase: null,
        },
        {
          id: 'candidate-2', displayTitle: 'Matilda', author: 'Roald Dahl', isAlreadyOwned: false,
          duplicateMessage: null, confidenceLabel: 'High', detectedLanguage: null, recognitionRank: 900, metadataSnapshot: { schemaVersion: 1, evidenceText: 'MATILDA', matches: [] },
          purchaseStatus: 0, purchasedBookCopyId: null, purchaseRequestId: null, purchasedAt: null, purchase: null,
        },
      ],
    }
    const updated = {
      ...current,
      candidates: [
        { ...current.candidates[0], author: 'Updated Author', metadataSnapshot: { schemaVersion: 1, evidenceText: 'DUNE', matches: [] } },
        { ...current.candidates[1], author: 'Stale Author', metadataSnapshot: { schemaVersion: 1, evidenceText: 'MATILDA', matches: [] } },
      ],
    }

    const merged = mergeScanSessionCandidate(current, 'scan-1', updated, 'candidate-1')

    expect(merged.candidates[0].author).toBe('Updated Author')
    expect(merged.candidates[1]).toBe(current.candidates[1])
  })

  it('does not apply an older scan operation after a newer scan starts', () => {
    expect(shouldApplyScanGeneration(1, 2)).toBe(false)
    expect(shouldApplyScanGeneration(2, 2)).toBe(true)
  })

  it('does not apply continuation results after a new scan starts', () => {
    expect(shouldApplyContinuation(false, 1, 2, null)).toBe(false)
    expect(shouldApplyContinuation(false, 2, 2, null)).toBe(true)
    expect(shouldApplyContinuation(false, 2, 2, 'job-2')).toBe(false)
    expect(shouldApplyContinuation(true, 2, 2, null)).toBe(false)
  })

  it('allows an admin to target an active member without recommendation consent', async () => {
    const user = userEvent.setup()
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      if (String(input) === '/api/family/current/members') {
        return new Response(JSON.stringify([
          { memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: false, hasAccount: true, canUseForFamilyRecommendations: false },
          { memberId: 'member-2', displayName: 'Bob', role: 0, preferredLanguage: 0, isActive: true, hasAccount: false, canUseForFamilyRecommendations: false },
          { memberId: 'member-3', displayName: 'Inactive', role: 0, preferredLanguage: 0, isActive: false, hasAccount: false, canUseForFamilyRecommendations: true },
        ]), { status: 200 })
      }

      throw new Error(`Unexpected fetch request: ${String(input)}`)
    })
    vi.stubGlobal('fetch', fetchMock)

    render(
      <AuthSessionProvider initialSession={{
        status: 'authenticated',
        user: { id: 'member-1', displayName: 'Alice', role: 1 },
        family: { id: 'family-1', name: 'The Yans', memberId: 'member-1', memberCount: 2 },
      }}>
        <ScansPage />
      </AuthSessionProvider>,
    )

    const target = await screen.findByLabelText(/scan for member/i)
    expect(target).toHaveValue('member-2')
    expect(screen.queryByRole('option', { name: 'Alice' })).not.toBeInTheDocument()
    expect(screen.getByRole('option', { name: 'Bob' })).toBeVisible()
    expect(screen.queryByRole('option', { name: 'Inactive' })).not.toBeInTheDocument()

    await user.selectOptions(target, 'member-2')
    expect(target).toHaveValue('member-2')
  })

  it('persists the selected target and renders the returned recommendation context', async () => {
    const user = userEvent.setup()
    const longEvidence = 'E'.repeat(4000)
    let sessionPayload: Record<string, unknown> | undefined
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      if (url === '/api/family/current/members') {
        return new Response(JSON.stringify([
          { memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true, canUseForFamilyRecommendations: true },
          { memberId: 'member-2', displayName: 'Bob', role: 0, preferredLanguage: 0, isActive: true, hasAccount: false, canUseForFamilyRecommendations: true },
        ]), { status: 200 })
      }
      if (url === '/api/book-recognition-jobs' && init?.method === 'POST') {
        return new Response(JSON.stringify({
          jobId: 'job-2', familyId: 'family-1', status: 2,
          sourcePhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg', candidates: [{
            candidateId: 'candidate-1', displayTitle: 'Dune', evidenceText: longEvidence, rank: 940,
            metadataMatches: [{ source: 'google-books', sourceId: 'source-1', title: 'Dune', subtitle: null, authors: ['Frank Herbert'], publisher: null, publishedDate: null, language: 'en', description: null, isbn10: null, isbn13: null, thumbnailUrl: null, infoUrl: null }],
          }], warnings: [], failureMessage: null, createdAt: '2026-08-07T00:00:00Z', updatedAt: '2026-08-07T00:00:00Z',
        }), { status: 202 })
      }
      if (url === '/api/family/current/scan-sessions' && init?.method === 'POST') {
        sessionPayload = JSON.parse(init.body as string) as Record<string, unknown>
        return new Response(JSON.stringify({
          scanSessionId: 'scan-2', familyId: 'family-1', shelfPhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg', candidates: [], expiresAt: '2026-08-08T00:00:00Z',
          targetMemberId: 'member-2', targetMemberDisplayName: 'Bob', targetProfileAvailable: true, targetProfileUsed: true, inferredLanguage: 0, hasMixedLanguages: false,
        }), { status: 201 })
      }
      throw new Error(`Unexpected fetch request: ${url}`)
    })
    vi.stubGlobal('fetch', fetchMock)

    render(
      <AuthSessionProvider initialSession={{
        status: 'authenticated', user: { id: 'member-1', displayName: 'Alice', role: 1 }, family: { id: 'family-1', name: 'The Yans', memberId: 'member-1', memberCount: 2 },
      }}>
        <ScansPage />
      </AuthSessionProvider>,
    )

    await user.selectOptions(await screen.findByLabelText(/scan for member/i), 'member-2')
    await user.upload(screen.getByLabelText(/shelf photo/i), new File(['fake image'], 'shelf.jpg', { type: 'image/jpeg' }))

    expect(await screen.findByText(/recommendation context/i)).toBeVisible()
    expect(screen.getByText(/scan prepared for bob/i)).toBeVisible()
    expect(screen.getByText(/profile: used/i)).toBeVisible()
    expect(screen.getByText(/language context: english/i)).toBeVisible()
    expect(sessionPayload).toMatchObject({
      recognitionJobId: 'job-2',
    })
    expect(sessionPayload).toMatchObject({
      targetMemberId: 'member-2',
      candidates: [{ displayTitle: 'Dune', confidenceLabel: 'High', author: 'Frank Herbert', detectedLanguage: 0, recognitionEvidence: longEvidence }],
    })
  })

  it('uploads a shelf photo and renders recognized candidates after polling', async () => {
    const user = userEvent.setup()
    let resolvePoll: ((response: Response) => void) | undefined

    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)

      if (url === '/api/family/current/members') {
        return new Response(JSON.stringify([]), { status: 200 })
      }

      if (url === '/api/book-recognition-jobs' && init?.method === 'POST') {
        return new Response(
          JSON.stringify({
            jobId: 'job-1',
            familyId: 'family-1',
            status: 0,
            sourcePhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg',
            candidates: [],
            warnings: [],
            failureMessage: null,
            createdAt: '2026-08-03T00:00:00Z',
            updatedAt: '2026-08-03T00:00:00Z',
          }),
          {
            status: 202,
            headers: {
              'Content-Type': 'application/json',
            },
          },
        )
      }

      if (url === '/api/book-recognition-jobs/job-1' && init?.credentials === 'include') {
        return new Promise<Response>(resolve => {
          resolvePoll = resolve
        })
      }

      if (url === '/api/family/current/scan-sessions' && init?.method === 'POST') {
        return new Response(JSON.stringify({
          scanSessionId: 'scan-1',
          familyId: 'family-1',
          shelfPhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg',
          candidates: [],
          expiresAt: '2026-08-08T00:00:00Z',
          targetMemberId: null,
          targetMemberDisplayName: 'Current member',
          targetProfileAvailable: false,
          targetProfileUsed: false,
          inferredLanguage: 0,
          hasMixedLanguages: false,
        }), { status: 201 })
      }

      throw new Error(`Unexpected fetch request: ${url}`)
    })

    vi.stubGlobal('fetch', fetchMock)

    render(<ScansPage />)

    expect(screen.getByRole('button', { name: /scan a shelf/i })).toBeVisible()

    const file = new File(['fake image'], 'shelf.jpg', { type: 'image/jpeg' })
    await user.upload(screen.getByLabelText(/shelf photo/i), file)

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/book-recognition-jobs',
      expect.objectContaining({
        method: 'POST',
        credentials: 'include',
        body: expect.any(FormData),
      }),
    )

    const uploadCall = fetchMock.mock.calls.find(([input]) => String(input) === '/api/book-recognition-jobs')
    if (!uploadCall) {
      throw new Error('Expected a book-recognition upload request.')
    }
    const requestInit = uploadCall[1] as RequestInit
    const formData = requestInit.body as FormData
    expect(formData.get('photo')).toBe(file)

    expect(await screen.findByText(/polling recognition job/i)).toBeVisible()

    resolvePoll?.(
      new Response(
        JSON.stringify({
          jobId: 'job-1',
          familyId: 'family-1',
          status: 2,
          sourcePhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg',
          candidates: [
            {
              candidateId: 'candidate-1',
              displayTitle: 'Dune',
              evidenceText: 'DUNE',
              rank: 940,
              metadataMatches: [
                {
                  source: 'google-books',
                  sourceId: 'source-1',
                  title: 'Dune',
                  subtitle: null,
                  authors: ['Frank Herbert'],
                  publisher: 'Ace',
                  publishedDate: '1965',
                  language: 'en',
                  description: null,
                  isbn10: '0441013597',
                  isbn13: '9780441013593',
                  thumbnailUrl: null,
                  infoUrl: null,
                },
              ],
            },
          ],
          warnings: [],
          failureMessage: null,
          createdAt: '2026-08-03T00:00:00Z',
          updatedAt: '2026-08-03T00:00:05Z',
        }),
        {
          status: 200,
          headers: {
            'Content-Type': 'application/json',
          },
        },
      ),
    )

    expect(await screen.findByText(/recognition complete/i)).toBeVisible()
    expect(screen.getByRole('heading', { name: 'Dune' })).toBeVisible()
    expect(screen.getByText(/Author: Frank Herbert/i)).toBeVisible()
  })

  it('lets the user remove a candidate and edit its search text', async () => {
    const user = userEvent.setup()

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = String(input)

        if (url === '/api/family/current/members') {
          return new Response(JSON.stringify([]), { status: 200 })
        }

        if (url === '/api/book-recognition-jobs' && init?.method === 'POST') {
          return new Response(JSON.stringify({
            jobId: 'job-1',
            familyId: 'family-1',
            status: 2,
            sourcePhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg',
            candidates: [
              {
                candidateId: 'candidate-1',
                displayTitle: 'Dune',
                evidenceText: 'DUNE',
                rank: 940,
                metadataMatches: [],
              },
            ],
            warnings: [],
            failureMessage: null,
            createdAt: '2026-08-03T00:00:00Z',
            updatedAt: '2026-08-03T00:00:00Z',
          }), { status: 202 })
        }

        throw new Error(`Unexpected fetch request: ${url}`)
      }),
    )

    render(<ScansPage />)

    await user.upload(screen.getByLabelText(/shelf photo/i), new File(['fake image'], 'shelf.jpg', { type: 'image/jpeg' }))

    expect(await screen.findByRole('heading', { name: 'Dune' })).toBeVisible()

    const searchText = screen.getByLabelText(/search text/i)
    await user.clear(searchText)
    await user.type(searchText, 'Dune Messiah')
    expect(searchText).toHaveValue('Dune Messiah')

    await user.click(screen.getByRole('button', { name: /remove/i }))
    expect(screen.queryByRole('heading', { name: 'Dune' })).not.toBeInTheDocument()
    expect(screen.getByText(/no candidates were found yet/i)).toBeVisible()
  })

  it('renders the persisted scan session context after recognition completes', async () => {
    const user = userEvent.setup()

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = String(input)

        if (url === '/api/family/current/members') {
          return new Response(JSON.stringify([]), { status: 200 })
        }

        if (url === '/api/book-recognition-jobs' && init?.method === 'POST') {
          return new Response(JSON.stringify({
            jobId: 'job-1',
            familyId: 'family-1',
            status: 2,
            sourcePhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg',
            candidates: [
              {
                candidateId: 'candidate-1',
                displayTitle: 'Dune',
                evidenceText: 'DUNE',
                rank: 940,
                metadataMatches: [],
              },
            ],
            warnings: [],
            failureMessage: null,
            createdAt: '2026-08-03T00:00:00Z',
            updatedAt: '2026-08-03T00:00:00Z',
          }), { status: 202 })
        }

        if (url === '/api/family/current/scan-sessions' && init?.method === 'POST') {
          return new Response(JSON.stringify({
            scanSessionId: 'scan-1',
            familyId: 'family-1',
            shelfPhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg',
            candidates: [],
            expiresAt: '2026-08-08T00:00:00Z',
            targetMemberId: null,
            targetMemberDisplayName: 'Current member',
            targetProfileAvailable: false,
            targetProfileUsed: false,
            inferredLanguage: 0,
            hasMixedLanguages: false,
          }), { status: 201 })
        }

        throw new Error(`Unexpected fetch request: ${url}`)
      }),
    )

    render(<ScansPage />)

    await user.upload(screen.getByLabelText(/shelf photo/i), new File(['fake image'], 'shelf.jpg', { type: 'image/jpeg' }))

    expect(await screen.findByText(/recommendation context/i)).toBeVisible()
    expect(screen.getByText(/scan prepared for current member/i)).toBeVisible()
    expect(screen.getByText(/profile: not available/i)).toBeVisible()
    expect(screen.getByText(/language context: english/i)).toBeVisible()
  })

  it('keeps metadata correction failures out of the scan-session retry flow', async () => {
    const user = userEvent.setup()
    const longEvidence = 'E'.repeat(4000)
    let correctionAttempts = 0
    const metadata = {
      source: 'google-books', sourceId: 'source-1', title: 'Dune', subtitle: null, authors: ['Frank Herbert'],
      publisher: null, publishedDate: '1965', language: 'en', description: null, isbn10: null, isbn13: null,
      thumbnailUrl: null, infoUrl: null,
    }
    const session = {
      scanSessionId: 'scan-1', familyId: 'family-1', shelfPhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg',
      candidates: [{
        id: 'candidate-1', displayTitle: 'Dune', author: null, isAlreadyOwned: false,
        duplicateMessage: null, confidenceLabel: 'DUNE', detectedLanguage: null, recognitionRank: 940,
        metadataSnapshot: null, purchaseStatus: 0, purchasedBookCopyId: null, purchaseRequestId: null, purchasedAt: null, purchase: null,
      }],
      expiresAt: '2026-08-08T00:00:00Z', targetMemberId: 'member-1', targetMemberDisplayName: 'Alice',
      targetProfileAvailable: false, targetProfileUsed: false, inferredLanguage: 0, hasMixedLanguages: false,
    }
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      if (url === '/api/family/current/members') {
        return new Response(JSON.stringify([{ memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true, canUseForFamilyRecommendations: true }]), { status: 200 })
      }
      if (url === '/api/book-recognition-jobs' && init?.method === 'POST') {
        return new Response(JSON.stringify({
          jobId: 'job-1', familyId: 'family-1', status: 2, sourcePhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg',
           candidates: [{ candidateId: 'candidate-1', displayTitle: 'Dune', evidenceText: longEvidence, rank: 940, metadataMatches: [] }],
          warnings: [], failureMessage: null, createdAt: '2026-08-03T00:00:00Z', updatedAt: '2026-08-03T00:00:00Z',
        }), { status: 202 })
      }
      if (url === '/api/family/current/scan-sessions' && init?.method === 'POST') {
        return new Response(JSON.stringify(session), { status: 201 })
      }
      if (url === '/api/book-metadata/search?title=Dune') {
        return new Response(JSON.stringify({ candidates: [metadata] }), { status: 200 })
      }
      if (url === '/api/family/current/scan-sessions/scan-1/candidates/candidate-1' && init?.method === 'PUT') {
        correctionAttempts += 1
        if (correctionAttempts === 1) return new Response('save failed', { status: 500 })
        return new Response(JSON.stringify(session), { status: 200 })
      }
      throw new Error(`Unexpected fetch request: ${url}`)
    })
    vi.stubGlobal('fetch', fetchMock)

    render(<ScansPage />)
    await user.upload(screen.getByLabelText(/shelf photo/i), new File(['fake image'], 'shelf.jpg', { type: 'image/jpeg' }))
    expect(await screen.findByRole('heading', { name: 'Dune' })).toBeVisible()

    await user.click(screen.getByRole('button', { name: /re-search metadata/i }))
    expect(await screen.findByText(/could not be saved/i)).toBeVisible()
    expect(screen.queryByRole('button', { name: /retry saving context/i })).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /re-search metadata/i }))
    await waitFor(() => expect(correctionAttempts).toBe(2))
    expect(screen.queryByText(/could not be saved/i)).not.toBeInTheDocument()

    const correctionCall = fetchMock.mock.calls.find(([input, init]) =>
      String(input).includes('/api/family/current/scan-sessions/scan-1/candidates/candidate-1') && init?.method === 'PUT')
    expect(correctionCall).toBeDefined()
    expect(JSON.parse(correctionCall![1]?.body as string)).toMatchObject({
      confidenceLabel: 'High',
      recognitionEvidence: longEvidence,
    })
  })

  it('shows an error when the recognition upload fails', async () => {
    const user = userEvent.setup()

    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input) === '/api/family/current/members') return new Response(JSON.stringify([]), { status: 200 })
        return new Response('nope', { status: 500 })
      }),
    )

    render(<ScansPage />)

    expect(screen.getByRole('button', { name: /scan a shelf/i })).toBeVisible()

    await user.upload(screen.getByLabelText(/shelf photo/i), new File(['fake'], 'shelf.jpg', { type: 'image/jpeg' }))

    expect(await screen.findByText(/^recognition failed$/i)).toBeVisible()
    expect(screen.getByText(/the recognition job did not complete/i)).toBeVisible()
  })

  it('does not reopen the picker while uploading', async () => {
    const user = userEvent.setup()
    let resolvePost: ((response: Response) => void) | undefined

    vi.stubGlobal(
      'fetch',
      vi.fn(
        (input: RequestInfo | URL) => {
          if (String(input) === '/api/family/current/members') return Promise.resolve(new Response(JSON.stringify([]), { status: 200 }))
          return new Promise<Response>(resolve => {
            resolvePost = resolve
          })
        },
      ),
    )

    render(<ScansPage />)

    const file = new File(['fake image'], 'shelf.jpg', { type: 'image/jpeg' })
    await user.upload(screen.getByLabelText(/shelf photo/i), file)

    expect(await screen.findByText(/uploading photo/i)).toBeVisible()

    const button = screen.getByRole('button', { name: /uploading/i })
    button.focus()
    await user.keyboard('{Enter}')

    expect(fetch).toHaveBeenCalledTimes(2)

    resolvePost?.(
      new Response(
        JSON.stringify({
          jobId: 'job-1',
          familyId: 'family-1',
          status: 0,
          sourcePhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg',
          candidates: [],
          warnings: [],
          failureMessage: null,
          createdAt: '2026-08-03T00:00:00Z',
          updatedAt: '2026-08-03T00:00:00Z',
        }),
        {
          status: 202,
          headers: {
            'Content-Type': 'application/json',
          },
        },
      ),
    )
  })

  it('resumes a pending recognition job from sessionStorage and clears it once the job completes', async () => {
    sessionStorage.setItem(PENDING_JOB_STORAGE_KEY, JSON.stringify({ jobId: 'job-resumed', targetMemberId: 'member-1' }))

    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input)

      if (url === '/api/family/current/members') {
        return new Response(JSON.stringify([]), { status: 200 })
      }

      if (url === '/api/book-recognition-jobs/job-resumed') {
        return new Response(JSON.stringify({
          jobId: 'job-resumed',
          familyId: 'family-1',
          status: 3,
          sourcePhotoPath: '/tmp/Librory/scan-uploads/shelf.jpg',
          candidates: [],
          warnings: [],
          failureMessage: 'Recognition failed.',
          createdAt: '2026-08-03T00:00:00Z',
          updatedAt: '2026-08-03T00:00:05Z',
        }), { status: 200 })
      }

      throw new Error(`Unexpected fetch request: ${url}`)
    })

    vi.stubGlobal('fetch', fetchMock)

    render(<ScansPage />)

    expect(await screen.findByText(/the recognition job did not complete/i)).toBeVisible()
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/book-recognition-jobs/job-resumed',
      expect.objectContaining({ credentials: 'include' }),
    )
    expect(sessionStorage.getItem(PENDING_JOB_STORAGE_KEY)).toBeNull()
  })

  function stubPendingJobLookup(lookup: () => Response) {
    vi.useFakeTimers()
    sessionStorage.setItem(PENDING_JOB_STORAGE_KEY, JSON.stringify({ jobId: 'job-resumed', targetMemberId: 'member-1' }))
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) =>
      String(input) === '/api/family/current/members' ? new Response('[]', { status: 200 }) : lookup()))
  }

  it('keeps waiting for a job while the server restarts', async () => {
    const answers = [
      () => { throw new TypeError('Failed to fetch') },
      () => new Response('', { status: 502 }),
      () => new Response(JSON.stringify({
        jobId: 'job-resumed', familyId: 'family-1', status: 3, sourcePhotoPath: 'shelf.jpg', candidates: [], warnings: [],
        failureMessage: 'Recognition failed.', createdAt: '2026-08-03T00:00:00Z', updatedAt: '2026-08-03T00:00:05Z',
      }), { status: 200 }),
    ]
    stubPendingJobLookup(() => answers.shift()!())

    render(<ScansPage />)

    await act(() => vi.advanceTimersByTimeAsync(3000))
    expect(screen.queryByText(/lookup failed/i)).toBeNull()
    expect(sessionStorage.getItem(PENDING_JOB_STORAGE_KEY)).not.toBeNull()

    await act(() => vi.advanceTimersByTimeAsync(3000))
    expect(screen.getByText(/the recognition job did not complete/i)).toBeVisible()
    expect(sessionStorage.getItem(PENDING_JOB_STORAGE_KEY)).toBeNull()
  })

  it('stops waiting when the server stays unavailable, and keeps the job for a reload', async () => {
    stubPendingJobLookup(() => new Response('', { status: 503 }))

    render(<ScansPage />)

    await act(() => vi.advanceTimersByTimeAsync(5 * 60_000))
    expect(screen.getByText(/lookup failed/i)).toBeVisible()
    expect(sessionStorage.getItem(PENDING_JOB_STORAGE_KEY)).not.toBeNull()
  })

  it('stops immediately and forgets a job that does not exist', async () => {
    stubPendingJobLookup(() => new Response('', { status: 404 }))

    render(<ScansPage />)

    await act(() => vi.advanceTimersByTimeAsync(0))
    expect(screen.getByText(/lookup failed/i)).toBeVisible()
    expect(sessionStorage.getItem(PENDING_JOB_STORAGE_KEY)).toBeNull()
  })

  it('surfaces a continuation lookup failure instead of staying idle', async () => {
    window.history.pushState({}, '', '?continue=1')
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      if (String(input) === '/api/family/current/members') {
        return new Response(JSON.stringify([]), { status: 200 })
      }

      if (String(input) === '/api/family/current/scan-sessions/latest') {
        return new Response('nope', { status: 500 })
      }

      throw new Error(`Unexpected fetch request: ${String(input)}`)
    })
    vi.stubGlobal('fetch', fetchMock)

    render(<ScansPage />)

    expect(await screen.findByText(/^recognition failed$/i)).toBeVisible()
    expect(screen.getByText(/latest scan session lookup failed/i)).toBeVisible()
  })

  it('surfaces an expired continuation session instead of staying idle', async () => {
    window.history.pushState({}, '', '?continue=1')
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      if (String(input) === '/api/family/current/members') {
        return new Response(JSON.stringify([]), { status: 200 })
      }

      if (String(input) === '/api/family/current/scan-sessions/latest') {
        return new Response(null, { status: 404 })
      }

      throw new Error(`Unexpected fetch request: ${String(input)}`)
    })
    vi.stubGlobal('fetch', fetchMock)

    render(<ScansPage />)

    expect(await screen.findByText(/^recognition failed$/i)).toBeVisible()
    expect(screen.getByText(/latest scan session has expired or is no longer available/i)).toBeVisible()
  })
})
