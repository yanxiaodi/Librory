import { afterEach, describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { RecommendationProfileSection } from './RecommendationProfileSection'

afterEach(() => {
  vi.unstubAllGlobals()
})

// The fields appear before the profile request finishes, and its result replaces the form.
async function waitForProfile(fetchMock: ReturnType<typeof vi.fn>) {
  await waitFor(() => expect(fetchMock.mock.calls.some(([input]) => String(input).endsWith('/recommendation-profile'))).toBe(true))
  await waitFor(() => expect(screen.queryByText(/loading preferences/i)).toBeNull())
}

describe('RecommendationProfileSection', () => {
  it('loads a selected member profile into the form', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input)
      if (url === '/api/family/current/members') {
        return new Response(JSON.stringify([
          { memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true },
        ]), { status: 200 })
      }
      if (url === '/api/family/current/members/member-1/recommendation-profile') {
        return new Response(JSON.stringify({
          memberId: 'member-1',
          minimumAge: 8,
          maximumAge: 12,
          favoriteAuthors: ['Roald Dahl'],
          excludedAuthors: [],
          favoriteGenres: ['Fantasy'],
          excludedGenres: [],
          favoriteStyles: [],
          excludedStyles: [],
          preferredBookLanguages: [0],
          preferenceNotes: 'Enjoys imaginative stories.',
          profileVisibility: 0,
          useInFamilyRecommendations: true,
        }), { status: 200 })
      }
      throw new Error(`Unexpected fetch request: ${url}`)
    })
    vi.stubGlobal('fetch', fetchMock)

    render(<RecommendationProfileSection isAdmin currentMemberId="member-1" />)

    expect(await screen.findByDisplayValue('8')).toBeVisible()
    expect(screen.getByDisplayValue('12')).toBeVisible()
    expect(screen.getByDisplayValue('Enjoys imaginative stories.')).toBeVisible()
    expect(screen.getByRole('combobox', { name: /profile visibility/i })).toHaveValue('Family')
    expect(screen.getByLabelText(/minimum reading age/i)).toHaveAttribute('type', 'number')
    expect(screen.getByLabelText(/minimum reading age/i)).toHaveAttribute('inputmode', 'numeric')
  })

  it('rejects invalid reading ages instead of silently clearing them', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      if (String(input) === '/api/family/current/members') {
        return new Response(JSON.stringify([{ memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true }]), { status: 200 })
      }
      if (init?.method === 'PUT') return new Response(JSON.stringify({ memberId: 'member-1' }), { status: 200 })
      return new Response(null, { status: 404 })
    })
    vi.stubGlobal('fetch', fetchMock)

    render(<RecommendationProfileSection isAdmin currentMemberId="member-1" />)

    await waitForProfile(fetchMock)
    const minimumAge = screen.getByLabelText(/minimum reading age/i)
    fireEvent.change(minimumAge, { target: { value: '1.5' } })
    fireEvent.submit(screen.getByRole('button', { name: /save preferences/i }).closest('form')!)

    expect(await screen.findByRole('alert')).toHaveTextContent(/whole numbers/i)
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(false)
  })

  it('shows a member loading error instead of an empty-family message', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(null, { status: 500 })))

    render(<RecommendationProfileSection isAdmin currentMemberId="member-1" />)

    expect(await screen.findByRole('alert')).toHaveTextContent(/unable to load recommendation members/i)
    expect(screen.queryByText(/no active family members/i)).not.toBeInTheDocument()
  })

  it('creates an empty profile after a 404 and sends explicit clears', async () => {
    const user = userEvent.setup()
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      if (url === '/api/family/current/members') {
        return new Response(JSON.stringify([{ memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true }]), { status: 200 })
      }
      if (init?.method === 'PUT') {
        return new Response(JSON.stringify({ memberId: 'member-1', minimumAge: null, maximumAge: null, favoriteAuthors: [], excludedAuthors: [], favoriteGenres: [], excludedGenres: [], favoriteStyles: [], excludedStyles: [], preferredBookLanguages: [], preferenceNotes: 'Enjoys stories.', profileVisibility: 0, useInFamilyRecommendations: true }), { status: 200 })
      }
      return new Response(null, { status: 404 })
    })
    vi.stubGlobal('fetch', fetchMock)

    render(<RecommendationProfileSection isAdmin currentMemberId="member-1" />)

    await waitForProfile(fetchMock)
    const notes = screen.getByLabelText(/preference notes/i)
    await user.type(notes, 'Enjoys stories.')
    await user.type(screen.getByLabelText(/favorite genres/i), '奇幻，科幻、Humor')
    await user.click(screen.getByRole('button', { name: /save preferences/i }))

    expect(await screen.findByRole('status')).toHaveTextContent(/saved/i)
    const saveCall = fetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')
    expect(saveCall?.[1]).toEqual(expect.objectContaining({ body: expect.stringContaining('"minimumAge":null') }))
    expect(saveCall?.[1]).toEqual(expect.objectContaining({ body: expect.stringContaining('"favoriteAuthors":[]') }))
    expect(saveCall?.[1]).toEqual(expect.objectContaining({ body: expect.stringContaining('"favoriteGenres":["奇幻","科幻","Humor"]') }))
  })

  it('lets an administrator switch members and load another profile', async () => {
    const user = userEvent.setup()
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input)
      if (url === '/api/family/current/members') {
        return new Response(JSON.stringify([
          { memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true },
          { memberId: 'member-2', displayName: 'Mia', role: 0, preferredLanguage: 1, isActive: true, hasAccount: false },
        ]), { status: 200 })
      }
      return new Response(JSON.stringify({ memberId: url.includes('member-2') ? 'member-2' : 'member-1', minimumAge: null, maximumAge: null, favoriteAuthors: [], excludedAuthors: [], favoriteGenres: [], excludedGenres: [], favoriteStyles: [], excludedStyles: [], preferredBookLanguages: [], preferenceNotes: null, profileVisibility: 0, useInFamilyRecommendations: true }), { status: 200 })
    })
    vi.stubGlobal('fetch', fetchMock)

    render(<RecommendationProfileSection isAdmin currentMemberId="member-1" />)

    await user.selectOptions(await screen.findByLabelText(/^member$/i), 'member-2')

    expect(fetchMock).toHaveBeenCalledWith('/api/family/current/members/member-2/recommendation-profile', { credentials: 'include' })
  })

  it('does not send private fields when an administrator saves another member profile', async () => {
    const user = userEvent.setup()
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = String(input)
      if (url === '/api/family/current/members') {
        return new Response(JSON.stringify([
          { memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true },
          { memberId: 'member-2', displayName: 'Mia', role: 0, preferredLanguage: 1, isActive: true, hasAccount: false },
        ]), { status: 200 })
      }
      if (init?.method === 'PUT') {
        return new Response(JSON.stringify({ memberId: 'member-2', minimumAge: null, maximumAge: null, favoriteAuthors: [], excludedAuthors: [], favoriteGenres: [], excludedGenres: [], favoriteStyles: [], excludedStyles: [], preferredBookLanguages: [], preferenceNotes: null, profileVisibility: 0, useInFamilyRecommendations: true }), { status: 200 })
      }
      return new Response(JSON.stringify({ memberId: 'member-2', minimumAge: null, maximumAge: null, favoriteAuthors: [], excludedAuthors: [], favoriteGenres: [], excludedGenres: [], favoriteStyles: [], excludedStyles: [], preferredBookLanguages: [], preferenceNotes: null, profileVisibility: 0, useInFamilyRecommendations: true }), { status: 200 })
    })
    vi.stubGlobal('fetch', fetchMock)

    render(<RecommendationProfileSection isAdmin currentMemberId="member-1" />)
    await user.selectOptions(await screen.findByLabelText(/^member$/i), 'member-2')
    await user.click(await screen.findByRole('button', { name: /save preferences/i }))

    const saveCall = fetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')
    const payload = JSON.parse((saveCall?.[1] as RequestInit).body as string) as Record<string, unknown>
    expect(payload).not.toHaveProperty('preferenceNotes')
    expect(payload).not.toHaveProperty('usePrivateNotesInFamilyRecommendations')
  })

  it('clears the previous member form while the next profile is loading', async () => {
    const user = userEvent.setup()
    let resolveSecondProfile: (response: Response) => void = () => undefined
    const secondProfile = new Promise<Response>(resolve => { resolveSecondProfile = resolve })
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input)
      if (url === '/api/family/current/members') {
        return new Response(JSON.stringify([
          { memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true },
          { memberId: 'member-2', displayName: 'Mia', role: 0, preferredLanguage: 1, isActive: true, hasAccount: false },
        ]), { status: 200 })
      }
      if (url.includes('member-2')) return secondProfile
      return new Response(JSON.stringify({ memberId: 'member-1', minimumAge: null, maximumAge: null, favoriteAuthors: [], excludedAuthors: [], favoriteGenres: [], excludedGenres: [], favoriteStyles: [], excludedStyles: [], preferredBookLanguages: [], preferenceNotes: 'Alice private note', profileVisibility: 1, useInFamilyRecommendations: true }), { status: 200 })
    })
    vi.stubGlobal('fetch', fetchMock)

    render(<RecommendationProfileSection isAdmin currentMemberId="member-1" />)

    expect(await screen.findByDisplayValue('Alice private note')).toBeVisible()
    await user.selectOptions(screen.getByLabelText(/^member$/i), 'member-2')
    expect(screen.queryByDisplayValue('Alice private note')).not.toBeInTheDocument()

    resolveSecondProfile(new Response(JSON.stringify({ memberId: 'member-2', minimumAge: null, maximumAge: null, favoriteAuthors: [], excludedAuthors: [], favoriteGenres: [], excludedGenres: [], favoriteStyles: [], excludedStyles: [], preferredBookLanguages: [], preferenceNotes: 'Mia note', profileVisibility: 0, useInFamilyRecommendations: true }), { status: 200 }))
    await screen.findByText('Mia')
    expect(screen.queryByDisplayValue('Mia note')).not.toBeInTheDocument()
  })

  it('clears members and profile data while the family member list refreshes', async () => {
    let listCallCount = 0
    let resolveRefresh: (response: Response) => void = () => undefined
    const refreshMembers = new Promise<Response>(resolve => { resolveRefresh = resolve })
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input)
      if (url === '/api/family/current/members') {
        listCallCount += 1
        if (listCallCount > 1) return refreshMembers
        return new Response(JSON.stringify([{ memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true }]), { status: 200 })
      }
      return new Response(JSON.stringify({ memberId: 'member-1', minimumAge: null, maximumAge: null, favoriteAuthors: [], excludedAuthors: [], favoriteGenres: [], excludedGenres: [], favoriteStyles: [], excludedStyles: [], preferredBookLanguages: [], preferenceNotes: 'Old family note', profileVisibility: 0, useInFamilyRecommendations: true }), { status: 200 })
    })
    vi.stubGlobal('fetch', fetchMock)

    const { rerender } = render(<RecommendationProfileSection isAdmin currentMemberId="member-1" refreshKey={0} />)
    expect(await screen.findByDisplayValue('Old family note')).toBeVisible()

    rerender(<RecommendationProfileSection isAdmin currentMemberId="member-1" refreshKey={1} />)

    expect(screen.queryByDisplayValue('Old family note')).not.toBeInTheDocument()
    expect(screen.queryByText('Alice')).not.toBeInTheDocument()

    resolveRefresh(new Response(JSON.stringify([]), { status: 200 }))
    expect(await screen.findByText(/no active family members/i)).toBeVisible()
  })

  it('shows a read-only state for a forbidden profile without rendering private fields', async () => {
    const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
      if (String(input) === '/api/family/current/members') {
        return new Response(JSON.stringify([
          { memberId: 'member-1', displayName: 'Alice', role: 0, preferredLanguage: 0, isActive: true, hasAccount: true },
          { memberId: 'member-2', displayName: 'Mia', role: 0, preferredLanguage: 1, isActive: true, hasAccount: false },
        ]), { status: 200 })
      }
      if (String(input).includes('member-1')) {
        return new Response(JSON.stringify({ memberId: 'member-1', minimumAge: null, maximumAge: null, favoriteAuthors: [], excludedAuthors: [], favoriteGenres: [], excludedGenres: [], favoriteStyles: [], excludedStyles: [], preferredBookLanguages: [], preferenceNotes: null, profileVisibility: 0, useInFamilyRecommendations: true }), { status: 200 })
      }
      return new Response(null, { status: 403 })
    })
    vi.stubGlobal('fetch', fetchMock)

    render(<RecommendationProfileSection isAdmin={false} currentMemberId="member-1" />)

    await userEvent.setup().selectOptions(await screen.findByLabelText(/^member$/i), 'member-2')
    expect(await screen.findByRole('alert')).toHaveTextContent(/not available/i)
    expect(screen.queryByLabelText(/preference notes/i)).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /save preferences/i })).not.toBeInTheDocument()
  })

  it('keeps form values and shows an error when save fails', async () => {
    const user = userEvent.setup()
    const fetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      if (String(input) === '/api/family/current/members') {
        return new Response(JSON.stringify([{ memberId: 'member-1', displayName: 'Alice', role: 1, preferredLanguage: 0, isActive: true, hasAccount: true }]), { status: 200 })
      }
      if (init?.method === 'PUT') return new Response(JSON.stringify({ title: 'Save failed' }), { status: 500 })
      return new Response(null, { status: 404 })
    })
    vi.stubGlobal('fetch', fetchMock)

    render(<RecommendationProfileSection isAdmin currentMemberId="member-1" />)

    await waitForProfile(fetchMock)
    const notes = screen.getByLabelText(/preference notes/i)
    await user.type(notes, 'Keep this value.')
    await user.click(screen.getByLabelText(/use private notes in family recommendations/i))
    await user.click(screen.getByRole('button', { name: /save preferences/i }))

    expect(await screen.findByRole('alert')).toHaveTextContent(/unable to save/i)
    expect(notes).toHaveValue('Keep this value.')
    const saveCall = fetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')
    expect(JSON.parse((saveCall?.[1] as RequestInit).body as string)).toMatchObject({
      usePrivateNotesInFamilyRecommendations: true,
    })
  })
})
