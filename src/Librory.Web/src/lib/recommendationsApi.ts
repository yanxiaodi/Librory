import { ApiRequestError } from './apiError'
import type { RecommendationReasonCode, RecommendationStatus, RecommendationStrength } from './apiEnums'

export type CandidateRecommendation = {
  candidateId: string
  /** From 0 to 1, or null when nothing about the book relates to the preferences. */
  score: number | null
  strength: RecommendationStrength | null
  ageFit: number
  reasons: Array<{ code: RecommendationReasonCode; value: string | null }>
  /** One sentence that AI wrote, or null when there is none or the reader may not see it. */
  explanation: { english: string; chinese: string } | null
}

export type ScanRecommendationsResponse = {
  status: RecommendationStatus
  results: CandidateRecommendation[]
}

export const startScanRecommendations = (scanSessionId: string) => request(scanSessionId, 'POST')

export const getScanRecommendations = (scanSessionId: string) => request(scanSessionId, 'GET')

async function request(scanSessionId: string, method: 'GET' | 'POST'): Promise<ScanRecommendationsResponse> {
  const response = await fetch(`/api/family/current/scan-sessions/${scanSessionId}/recommendations`, {
    method,
    credentials: 'include',
  })
  if (!response.ok) throw new ApiRequestError(`Scan recommendations request failed (${response.status}).`, response.status)
  return response.json() as Promise<ScanRecommendationsResponse>
}
