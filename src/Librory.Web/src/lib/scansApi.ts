import { ApiRequestError } from './apiError'
import type { DuplicateResolution } from './apiEnums'
import type { BookMetadataCandidateResponse } from './bookRecognitionApi'

export type PurchaseStatus = 0 | 1

export type ScanCandidateMetadataSnapshot = {
  schemaVersion: number
  evidenceText: string | null
  matches: BookMetadataCandidateResponse[]
}

export type ScanCandidateResponse = {
  id: string
  displayTitle: string
  author: string | null
  isAlreadyOwned: boolean
  duplicateMessage: string | null
  confidenceLabel: string
  detectedLanguage: number | null
  recognitionRank: number
  metadataSnapshot: ScanCandidateMetadataSnapshot | null
  purchaseStatus: PurchaseStatus
  purchasedBookCopyId: string | null
  purchaseRequestId: string | null
  purchasedAt: string | null
  purchase: Omit<ScanPurchaseResponse, 'isReplay' | 'duplicateStatus'> | null
}

export interface ScanSessionResponse {
  scanSessionId: string
  familyId: string
  shelfPhotoPath: string
  candidates: ScanCandidateResponse[]
  expiresAt: string
  targetMemberId: string | null
  targetMemberDisplayName: string
  targetProfileAvailable: boolean
  targetProfileUsed: boolean
  inferredLanguage: number | null
  hasMixedLanguages: boolean
}

export interface CreateScanCandidateRequest {
  displayTitle: string
  confidenceLabel: string
  author?: string
  isAlreadyOwned?: boolean
  duplicateMessage?: string
  detectedLanguage?: number
  recognitionEvidence?: string
  recognitionRank?: number
  metadataMatches?: BookMetadataCandidateResponse[]
}

/** What a purchase needs, whichever screen the book was bought from. */
export type ConfirmPurchaseRequest = {
  ownerMemberId: string
  duplicateResolution?: DuplicateResolution
  duplicateStatus?: 0 | 1 | 2
  existingBookEditionId?: string
  existingBookWorkId?: string
  condition?: string
  purchaseStore?: string
  purchasePrice?: number
  shelfLocation?: string
  purchasedAt?: string
  intakeNotes?: string
}

export type ConfirmScanPurchaseRequest = ConfirmPurchaseRequest & {
  purchaseRequestId: string
  selectedMetadata?: BookMetadataCandidateResponse
  manualTitle?: string
  manualAuthor?: string
  isbn?: string
  format?: string
  publicationYear?: number
  /** The wishlist item that this purchase fulfils. It is removed with the purchase. */
  wishlistItemId?: string
}

export type ScanPurchaseResponse = {
  copy: {
    bookCopyId: string
    familyId: string
    memberId: string
    bookEditionId: string
    duplicateStatus: 0 | 1 | 2
    condition: string | null
    purchaseStore: string | null
    purchasePrice: number | null
    shelfLocation: string | null
    purchasedAt: string | null
    intakeNotes: string | null
    purchasedByMemberId: string | null
  }
  work: { bookWorkId: string; title: string; author: string | null; editions: Array<{ bookEditionId: string; isbn: string | null; format: string | null; publicationYear: number | null; isProvisional: boolean }> }
  bookEditionId: string
  isProvisional: boolean
  duplicateStatus: 0 | 1 | 2
  isReplay: boolean
}

export type BookEditionVersionResponse = {
  bookEditionId: string
  isbn: string | null
  format: string | null
  publicationYear: number | null
  isProvisional: boolean
}

export type DuplicateConfirmationResponse = {
  message: string
  followUpHint: string | null
  matches: Array<{ bookCopyId: string; bookEditionId: string; bookWorkId: string; title: string; isbn: string | null; format: string | null; publicationYear: number | null }>
}

export class PurchaseError extends ApiRequestError {
  constructor(status: number, detail: string | undefined, public readonly duplicate?: DuplicateConfirmationResponse) {
    super(`Purchase failed (${status}).`, status, detail)
    this.name = 'PurchaseError'
  }
}

/** Metadata matches were found, but they could not be saved to the scan. */
export class MetadataNotSavedError extends Error {
  constructor() {
    super('Metadata matches were found, but the corrected candidate could not be saved.')
    this.name = 'MetadataNotSavedError'
  }
}

export interface CreateScanSessionRequest {
  recognitionJobId: string
  retentionWindowDays?: number
  candidates?: CreateScanCandidateRequest[]
  targetMemberId?: string
}

export async function createScanSession(input: CreateScanSessionRequest): Promise<ScanSessionResponse> {
  const response = await fetch('/api/family/current/scan-sessions', {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(input),
  })

  if (!response.ok) {
    throw new ApiRequestError(`Scan session creation failed (${response.status}).`, response.status)
  }

  return response.json() as Promise<ScanSessionResponse>
}

export async function uploadShelfPhoto(file: File): Promise<ScanSessionResponse> {
  const formData = new FormData()
  formData.append('photo', file)

  const response = await fetch('/api/family/current/scan-sessions/uploads', {
    method: 'POST',
    credentials: 'include',
    body: formData,
  })

  if (!response.ok) {
    throw new ApiRequestError(`Shelf photo upload failed (${response.status}).`, response.status)
  }

  return response.json() as Promise<ScanSessionResponse>
}

export async function getLatestScanSession(): Promise<ScanSessionResponse | null> {
  const response = await fetch('/api/family/current/scan-sessions/latest', {
    credentials: 'include',
  })

  if (response.status === 404) {
    return null
  }

  if (!response.ok) {
    throw new ApiRequestError(`Latest scan session lookup failed (${response.status}).`, response.status)
  }

  return response.json() as Promise<ScanSessionResponse>
}

export async function getScanSession(scanSessionId: string): Promise<ScanSessionResponse> {
  const response = await fetch(`/api/family/current/scan-sessions/${scanSessionId}`, { credentials: 'include' })
  if (!response.ok) throw new ApiRequestError(`Scan session lookup failed (${response.status}).`, response.status)
  return response.json() as Promise<ScanSessionResponse>
}

export async function searchBookMetadata(title: string): Promise<BookMetadataCandidateResponse[]> {
  const response = await fetch(`/api/book-metadata/search?title=${encodeURIComponent(title)}`, { credentials: 'include' })
  if (!response.ok) throw new ApiRequestError(`Book metadata search failed (${response.status}).`, response.status)
  const payload = await response.json() as { candidates: BookMetadataCandidateResponse[] }
  return payload.candidates
}

export async function updateScanCandidate(
  scanSessionId: string,
  candidateId: string,
  input: { displayTitle: string; confidenceLabel: string; author?: string; recognitionRank?: number; recognitionEvidence?: string; metadataMatches?: BookMetadataCandidateResponse[] },
): Promise<ScanSessionResponse> {
  const response = await fetch(`/api/family/current/scan-sessions/${scanSessionId}/candidates/${candidateId}`, {
    method: 'PUT',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(input),
  })
  if (!response.ok) throw new ApiRequestError(`Scan candidate update failed (${response.status}).`, response.status)
  return response.json() as Promise<ScanSessionResponse>
}

export async function discardScanCandidate(scanSessionId: string, candidateId: string): Promise<void> {
  const response = await fetch(`/api/family/current/scan-sessions/${scanSessionId}/candidates/${candidateId}`, {
    method: 'DELETE',
    credentials: 'include',
  })
  if (!response.ok) throw new ApiRequestError(`Scan candidate discard failed (${response.status}).`, response.status)
}

export async function updateBookEditionVersion(
  bookEditionId: string,
  input: { isbn?: string; format?: string; publicationYear?: number },
): Promise<BookEditionVersionResponse> {
  const response = await fetch(`/api/family/current/book-editions/${bookEditionId}/version`, {
    method: 'PUT',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(input),
  })
  if (!response.ok) throw new ApiRequestError(`Book edition version update failed (${response.status}).`, response.status)
  return response.json() as Promise<BookEditionVersionResponse>
}

export async function purchaseScanCandidate(
  scanSessionId: string,
  candidateId: string,
  input: ConfirmScanPurchaseRequest,
): Promise<ScanPurchaseResponse> {
  const response = await fetch(`/api/family/current/scan-sessions/${scanSessionId}/candidates/${candidateId}/purchase`, {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(input),
  })

  if (!response.ok) throw await toPurchaseError(response)
  return response.json() as Promise<ScanPurchaseResponse>
}

/** Reads why a purchase failed, including the copies that may be duplicates. */
export async function toPurchaseError(response: Response): Promise<PurchaseError> {
  let duplicate: DuplicateConfirmationResponse | undefined
  let detail: string | undefined
  try {
    const payload = await response.json() as DuplicateConfirmationResponse & { detail?: string }
    if (response.status === 409 && Array.isArray(payload.matches)) duplicate = payload
    detail = payload.detail ?? payload.message
  } catch {
    // Keep the status-based fallback.
  }
  return new PurchaseError(response.status, detail, duplicate)
}
