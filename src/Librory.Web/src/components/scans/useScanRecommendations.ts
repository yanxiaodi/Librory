import * as React from 'react'
import { RecommendationStatus } from '@/lib/apiEnums'
import { getScanRecommendations, startScanRecommendations, type CandidateRecommendation } from '@/lib/recommendationsApi'
import type { ScanCandidateResponse, ScanSessionResponse } from '@/lib/scansApi'

const POLL_INTERVAL_MS = 1500

export type ScanRecommendations = {
  status: RecommendationStatus
  byCandidateId: ReadonlyMap<string, CandidateRecommendation>
  retry: () => void
}

/** The book data that recommendations depend on. Buying a book does not change it. */
const bookVersion = (candidate: ScanCandidateResponse) =>
  JSON.stringify([candidate.author, candidate.detectedLanguage, candidate.metadataSnapshot?.matches[0] ?? candidate.displayTitle])

type VersionedResult = { version: string | undefined; result: CandidateRecommendation }

type RecommendationState = {
  scanSessionId: string
  status: RecommendationStatus
  results: VersionedResult[]
}

/** Starts recommendations when a scan opens or one of its books changes, and follows them until they are ready. */
export function useScanRecommendations(session: ScanSessionResponse | null): ScanRecommendations | null {
  const scanSessionId = session?.scanSessionId
  const [state, setState] = React.useState<RecommendationState | null>(null)
  const [attempt, setAttempt] = React.useState(0)

  const books = JSON.stringify(session?.candidates.map(candidate => [candidate.id, bookVersion(candidate)]) ?? [])

  React.useEffect(() => {
    if (!scanSessionId) return

    const versions = new Map(JSON.parse(books) as Array<[string, string]>)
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
          results: response.results.map(result => ({ version: versions.get(result.candidateId), result })),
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
          results: current?.scanSessionId === scanSessionId ? current.results : [],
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

  const byCandidateId = React.useMemo(() => {
    // Leave out results for a book that has changed since, even when the refresh is still running or has failed.
    const versions = new Map(JSON.parse(books) as Array<[string, string]>)
    return new Map((state?.results ?? [])
      .filter(({ version, result }) => version !== undefined && version === versions.get(result.candidateId))
      .map(({ result }) => [result.candidateId, result]))
  }, [state, books])

  return state && state.scanSessionId === scanSessionId ? { status: state.status, byCandidateId, retry } : null
}
