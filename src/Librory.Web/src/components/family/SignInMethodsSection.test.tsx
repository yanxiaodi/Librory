import { render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { SignInMethodsSection } from './SignInMethodsSection'

afterEach(() => {
  vi.unstubAllGlobals()
})

function renderSection(methods: unknown[], entry = '/app/settings') {
  vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify(methods), { status: 200 })))
  return render(<MemoryRouter initialEntries={[entry]}><SignInMethodsSection /></MemoryRouter>)
}

describe('SignInMethodsSection', () => {
  it('offers only the provider that is not added yet', async () => {
    renderSection([{ provider: 0, email: 'alice@example.com' }])

    expect(await screen.findByText('alice@example.com')).toBeVisible()
    expect(screen.getByRole('link', { name: /add microsoft/i })).toHaveAttribute('href', '/auth/microsoft/link')
    expect(screen.queryByRole('link', { name: /add google/i })).not.toBeInTheDocument()
  })

  it('explains why a sign-in could not be added', async () => {
    renderSection([{ provider: 0, email: null }], '/app/settings?signInMethod=in_use')

    expect(await screen.findByRole('alert')).toHaveTextContent(/another librory account/i)
  })
})
