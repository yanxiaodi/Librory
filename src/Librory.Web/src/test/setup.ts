import '@testing-library/jest-dom/vitest'
import { afterEach, vi } from 'vitest'
import { cleanup } from '@testing-library/react'

afterEach(() => {
  cleanup()
  localStorage.clear()
  document.cookie = 'librory_language=; path=/; max-age=0'
  vi.unstubAllGlobals()
})
