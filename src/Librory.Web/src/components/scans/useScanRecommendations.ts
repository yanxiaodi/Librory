import * as React from 'react'
import { RecommendationStatus } from '@/lib/apiEnums'
import { getScanRecommendations, startScanRecommendations, type CandidateRecommendation } from '@/lib/recommendationsApi'
import type { ScanSessionResponse } from '@/lib/scansApi'

const POLL_INTERVAL_MS = 1500

export type ScanRecommendations = {
  status: RecommendationStatus
  byCandidateId: ReadonlyMap<string, CandidateRecommendation>
  retry: () => void
}

/** Starts recommendations when a scan opens or one of its books changes, and follows them until they are ready. */
export function useScanRecommendations(session: ScanSessionResponse | null): ScanRecommendations | null {
  const scanSessionId = session?.scanSessionId
  const [state, setState] = React.useState<Omit<ScanRecommendations, 'retry'> & { scanSessionId: string } | null>(null)
  const [attempt, setAttempt] = React.useState(0)

  // The book data that recommendations depend on. Buying a book does not change it.
  const books = JSON.stringify(session?.candidates.map(candidate => [
    candidate.id,
    candidate.author,
    candidate.detectedLanguage,
    candidate.metadataSnapshot?.matches[0],
  ]))

  React.useEffect(() => {
    if (!scanSessionId) return

    let cancelled = false
    let timer: number | undefined

    const update = async (load: typeof startScanRecommendations) => {
      try {
        const response = await load(scanSessionId)
        if (cancelled) return

        // A result is outdated when something changed while it was calculated, so start again.
        const outdated = response.status === RecommendationStatus.NotStarted
        const running = outdated || response.status === RecommendationStatus.Running
        setState({
          scanSessionId,
          status: running ? RecommendationStatus.Running : response.status,
          byCandidateId: new Map(response.results.map(result => [result.candidateId, result])),
        })
        if (running) {
          timer = window.setTimeout(
            () => void update(outdated ? startScanRecommendations : getScanRecommendations),
            POLL_INTERVAL_MS,
          )
        }
      } catch {
        if (cancelled) return
        setState(current => ({
          scanSessionId,
          status: RecommendationStatus.Failed,
          byCandidateId: current?.scanSessionId === scanSessionId ? current.byCandidateId : new Map(),
        }))
      }
    }

    void update(startScanRecommendations)

    return () => {
      cancelled = true
      window.clearTimeout(timer)
    }
  }, [scanSessionId, books, attempt])

  const retry = React.useCallback(() => setAttempt(current => current + 1), [])

  return state && state.scanSessionId === scanSessionId ? { ...state, retry } : null
}
