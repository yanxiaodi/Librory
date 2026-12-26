import * as React from 'react'
import { AlertCircle, Camera, CheckCircle2, Loader2, ScanSearch } from 'lucide-react'
import { PageFrame } from '@/components/shell/PageFrame'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { BookRecognitionResults } from '@/components/scans/BookRecognitionResults'
import { ShelfCameraCapture } from '@/components/scans/ShelfCameraCapture'
import { useAuthSession } from '@/auth/AuthSessionContext'
import { MemberRole } from '@/lib/apiEnums'
import { listMembers, type FamilyMember } from '@/lib/familyApi'
import {
  createBookRecognitionJob,
  getBookRecognitionJob,
  isRecognitionJobComplete,
  type BookRecognitionJobResponse,
} from '@/lib/bookRecognitionApi'
import { createScanSession, getLatestScanSession, updateScanCandidate, type ScanPurchaseResponse, type ScanSessionResponse } from '@/lib/scansApi'

type ScanState = 'idle' | 'compressing' | 'uploading' | 'polling' | 'ready' | 'error'
type PersistenceState = 'idle' | 'saving' | 'saved' | 'error'

export function mergeScanSessionWithCurrentPurchases(
  current: ScanSessionResponse,
  updated: ScanSessionResponse,
): ScanSessionResponse {
  const currentCandidates = new Map(current.candidates.map(candidate => [candidate.id, candidate]))

  return {
    ...updated,
    candidates: updated.candidates.map(candidate => {
      const previous = currentCandidates.get(candidate.id)
      if (!previous || previous.purchaseStatus !== 1 || candidate.purchaseStatus === 1) {
        return candidate
      }

      return {
        ...candidate,
        purchaseStatus: previous.purchaseStatus,
        purchasedBookCopyId: previous.purchasedBookCopyId,
        purchaseRequestId: previous.purchaseRequestId,
        purchasedAt: previous.purchasedAt,
        purchase: previous.purchase ?? candidate.purchase,
      }
    }),
  }
}

export function mergeScanSessionCandidate(
  current: ScanSessionResponse,
  expectedSessionId: string,
  updated: ScanSessionResponse,
  candidateId: string,
): ScanSessionResponse {
  if (current.scanSessionId !== expectedSessionId) return current

  const updatedCandidate = updated.candidates.find(candidate => candidate.id === candidateId)
  if (!updatedCandidate) return current

  const currentCandidate = current.candidates.find(candidate => candidate.id === candidateId)
  const mergedCandidate = currentCandidate?.purchaseStatus === 1 && updatedCandidate.purchaseStatus !== 1
    ? {
        ...updatedCandidate,
        purchaseStatus: currentCandidate.purchaseStatus,
        purchasedBookCopyId: currentCandidate.purchasedBookCopyId,
        purchaseRequestId: currentCandidate.purchaseRequestId,
        purchasedAt: currentCandidate.purchasedAt,
        purchase: currentCandidate.purchase ?? updatedCandidate.purchase,
      }
    : updatedCandidate

  return {
    ...current,
    candidates: current.candidates.map(candidate => candidate.id === candidateId ? mergedCandidate : candidate),
  }
}

export function mergeScanSessionIfCurrent(
  current: ScanSessionResponse,
  expectedSessionId: string,
  updated: ScanSessionResponse,
): ScanSessionResponse {
  return current.scanSessionId === expectedSessionId
    ? mergeScanSessionWithCurrentPurchases(current, updated)
    : current
}

export function shouldApplyContinuation(
  cancelled: boolean,
  requestGeneration: number,
  currentGeneration: number,
  activeJobId: string | null,
): boolean {
  return !cancelled && requestGeneration === currentGeneration && !activeJobId
}

export function shouldApplyScanGeneration(requestGeneration: number, currentGeneration: number): boolean {
  return requestGeneration === currentGeneration
}

const stateCopy: Record<ScanState, { title: string; description: string; tone: string }> = {
  idle: {
    title: 'Ready for a shelf photo',
    description: 'Tap scan, take a photo, and the app will start an async recognition job.',
    tone: 'text-[var(--text-secondary)]',
  },
  compressing: {
    title: 'Preparing photo',
    description: 'Optimizing the image for upload.',
    tone: 'text-[var(--text-secondary)]',
  },
  uploading: {
    title: 'Uploading photo',
    description: 'Sending the image to the server now.',
    tone: 'text-[var(--text-secondary)]',
  },
  polling: {
    title: 'Polling recognition job',
    description: 'The image is stored. The app is checking for recognized book titles.',
    tone: 'text-[var(--text-secondary)]',
  },
  ready: {
    title: 'Recognition complete',
    description: 'Review the recognized titles and their metadata matches.',
    tone: 'text-[var(--text-secondary)]',
  },
  error: {
    title: 'Recognition failed',
    description: 'Try the shelf photo again. The job did not complete successfully.',
    tone: 'text-[var(--text-secondary)]',
  },
}

function toDetectedLanguage(language: string | null) {
  if (language?.toLowerCase() === 'en') return 0
  if (language?.toLowerCase() === 'zh') return 1
  return undefined
}

function recognitionConfidenceLabel(rank: number): string {
  if (rank >= 800) return 'High'
  if (rank >= 600) return 'Medium'
  return 'Low'
}

function languageLabel(language: number | null) {
  if (language === 0) return 'English'
  if (language === 1) return 'Chinese'
  return 'Unknown language'
}

export async function compressImageToJpeg(file: File): Promise<File> {
  if (file.type === 'image/jpeg' && file.size <= 10 * 1024 * 1024) {
    return file
  }

  const imageUrl = URL.createObjectURL(file)

  try {
    const image = await new Promise<HTMLImageElement>((resolve, reject) => {
      const element = new Image()
      element.onload = () => resolve(element)
      element.onerror = () => reject(new Error('Failed to load image for compression.'))
      element.src = imageUrl
    })

    const maxDimension = 1600
    const scale = Math.min(1, maxDimension / Math.max(image.width, image.height))
    const width = Math.max(1, Math.round(image.width * scale))
    const height = Math.max(1, Math.round(image.height * scale))

    const canvas = document.createElement('canvas')
    canvas.width = width
    canvas.height = height

    const context = canvas.getContext('2d')
    if (!context) {
      throw new Error('Image compression is not supported in this browser.')
    }

    // Resize while decoding instead of decoding the full-resolution photo first: a
    // 48-108MP camera shot decoded at full size can use several hundred MB and get
    // the mobile tab killed/reloaded by the OS before the upload even starts.
    let resizedBitmap: ImageBitmap | null = null
    if (typeof createImageBitmap === 'function') {
      try {
        resizedBitmap = await createImageBitmap(file, { resizeWidth: width, resizeHeight: height, resizeQuality: 'medium' })
      } catch {
        // Some browsers implement createImageBitmap but reject the resize options — fall back below.
        resizedBitmap = null
      }
    }

    if (resizedBitmap) {
      context.drawImage(resizedBitmap, 0, 0, width, height)
      resizedBitmap.close()
    } else {
      context.drawImage(image, 0, 0, width, height)
    }

    const blob = await new Promise<Blob>((resolve, reject) => {
      canvas.toBlob(result => {
        if (!result) {
          reject(new Error('Failed to compress image.'))
          return
        }

        resolve(result)
      }, 'image/jpeg', 0.82)
    })

    const baseName = file.name.replace(/\.[^.]+$/, '') || 'photo'
    return new File([blob], `${baseName}.jpg`, { type: 'image/jpeg', lastModified: file.lastModified })
  } catch {
    if (file.size <= 10 * 1024 * 1024) {
      return file
    }

    throw new Error('Failed to compress image.')
  } finally {
    URL.revokeObjectURL(imageUrl)
  }
}

async function requestWakeLock(): Promise<WakeLockSentinel | null> {
  try {
    return (await navigator.wakeLock?.request('screen')) ?? null
  } catch {
    // Wake Lock is unsupported or denied (e.g. low battery) — upload continues regardless.
    return null
  }
}

// A mobile OS can reload the tab while the native camera app has it backgrounded, well
// before the upload finishes. Track the in-flight job here so a fresh page load can pick
// the recognition job back up instead of stranding the user on a blank idle screen.
export const PENDING_JOB_STORAGE_KEY = 'librory:scan-recognition-pending-job'

type PendingJob = { jobId: string; targetMemberId?: string }

function readPendingJob(): PendingJob | null {
  try {
    const raw = sessionStorage.getItem(PENDING_JOB_STORAGE_KEY)
    return raw ? (JSON.parse(raw) as PendingJob) : null
  } catch {
    return null
  }
}

function writePendingJob(pending: PendingJob | null) {
  try {
    if (pending) {
      sessionStorage.setItem(PENDING_JOB_STORAGE_KEY, JSON.stringify(pending))
    } else {
      sessionStorage.removeItem(PENDING_JOB_STORAGE_KEY)
    }
  } catch {
    // sessionStorage unavailable (private browsing, quota) — resume-after-reload is best-effort only.
  }
}

export function ScansPage() {
  const { family, user } = useAuthSession()
  const inputRef = React.useRef<HTMLInputElement>(null)
  const [state, setState] = React.useState<ScanState>('idle')
  const [fileName, setFileName] = React.useState<string | null>(null)
  const [job, setJob] = React.useState<BookRecognitionJobResponse | null>(null)
  const [allMembers, setAllMembers] = React.useState<FamilyMember[]>([])
  const [members, setMembers] = React.useState<FamilyMember[]>([])
  const [selectedMemberId, setSelectedMemberId] = React.useState(family?.memberId ?? '')
  const [memberError, setMemberError] = React.useState<string | null>(null)
  const [scanSession, setScanSession] = React.useState<ScanSessionResponse | null>(null)
  const [persistenceState, setPersistenceState] = React.useState<PersistenceState>('idle')
  const [persistenceError, setPersistenceError] = React.useState<string | null>(null)
  const [reviewedCandidates, setReviewedCandidates] = React.useState<BookRecognitionJobResponse['candidates']>([])
  const [uploadError, setUploadError] = React.useState<string | null>(null)
  const [reviewedCandidatesInitialized, setReviewedCandidatesInitialized] = React.useState(false)
  const [isCameraOpen, setIsCameraOpen] = React.useState(false)
  const pollTimerRef = React.useRef<number | null>(null)
  const activeJobIdRef = React.useRef<string | null>(null)
  const activeTargetMemberIdRef = React.useRef<string | undefined>(undefined)
  const scanGenerationRef = React.useRef(0)

  const currentMemberId = family?.memberId
  const isAdmin = user?.role === MemberRole.Admin

  React.useEffect(() => {
    void listMembers()
      .then(result => {
        setAllMembers(result)
        const eligible = result.filter(member =>
          member.isActive && (member.memberId === currentMemberId || isAdmin || member.canUseForFamilyRecommendations === true),
        )
        setMembers(eligible)
        setSelectedMemberId(previous => {
          if (eligible.some(member => member.memberId === previous)) return previous
          if (currentMemberId && eligible.some(member => member.memberId === currentMemberId)) return currentMemberId
          return eligible[0]?.memberId ?? ''
        })
        setMemberError(null)
      })
      .catch(() => {
        setMemberError('Family members could not be loaded. Scanning will use the current member.')
        setSelectedMemberId('')
      })
  }, [currentMemberId, isAdmin])

  const clearPollTimer = React.useCallback(() => {
    if (pollTimerRef.current !== null) {
      window.clearTimeout(pollTimerRef.current)
      pollTimerRef.current = null
    }
  }, [])

  const persistScanSession = React.useCallback(async (
    completedJob: BookRecognitionJobResponse,
    initialCandidates?: BookRecognitionJobResponse['candidates'],
  ) => {
    if (activeJobIdRef.current !== completedJob.jobId) return

    setPersistenceState('saving')
    setPersistenceError(null)

    try {
      const candidatesToPersist = initialCandidates
        ?? (reviewedCandidatesInitialized ? reviewedCandidates : completedJob.candidates)
      const response = await createScanSession({
        shelfPhotoPath: completedJob.sourcePhotoPath,
        targetMemberId: activeTargetMemberIdRef.current,
        candidates: candidatesToPersist.map(candidate => ({
          displayTitle: candidate.displayTitle,
          confidenceLabel: recognitionConfidenceLabel(candidate.rank),
          author: candidate.metadataMatches[0]?.authors[0],
          detectedLanguage: toDetectedLanguage(candidate.metadataMatches[0]?.language ?? null),
          recognitionEvidence: candidate.evidenceText,
          recognitionRank: candidate.rank,
          metadataMatches: candidate.metadataMatches,
        })),
      })
      if (activeJobIdRef.current !== completedJob.jobId) return
      setScanSession(response)
      setReviewedCandidates(current => current.map((candidate, index) => {
        const persisted = response.candidates[index]
        return persisted ? { ...candidate, candidateId: persisted.id } : candidate
      }))
      setPersistenceState('saved')
    } catch {
      if (activeJobIdRef.current !== completedJob.jobId) return
      setPersistenceState('error')
      setPersistenceError('The scan results are ready, but the member context could not be saved.')
    }
  }, [reviewedCandidates, reviewedCandidatesInitialized])

  const schedulePoll = React.useCallback(async (jobId: string) => {
    try {
      const current = await getBookRecognitionJob(jobId)
      if (activeJobIdRef.current !== jobId) {
        return
      }

      setJob(current)

      if (isRecognitionJobComplete(current.status)) {
        setState(current.status === 3 ? 'error' : 'ready')
        setReviewedCandidates(current.candidates)
        setReviewedCandidatesInitialized(true)
        clearPollTimer()
        writePendingJob(null)
        if (current.status === 2) void persistScanSession(current, current.candidates)
        return
      }

      setState('polling')
      clearPollTimer()
      pollTimerRef.current = window.setTimeout(() => {
        void schedulePoll(jobId)
      }, 1000)
    } catch (error) {
      if (activeJobIdRef.current !== jobId) {
        return
      }

      setUploadError(error instanceof Error ? error.message : 'Book recognition job lookup failed.')
      setState('error')
      clearPollTimer()
      writePendingJob(null)
    }
  }, [clearPollTimer, persistScanSession])

  React.useEffect(() => {
    const pending = readPendingJob()
    if (!pending) return

    activeJobIdRef.current = pending.jobId
    activeTargetMemberIdRef.current = pending.targetMemberId
    setState('polling')
    void schedulePoll(pending.jobId)
    // Resume once on mount only; schedulePoll itself keeps polling after this.
  }, [])

  React.useEffect(() => {
    if (!window.location.search.includes('continue=1')) return

    let cancelled = false
    const continuationGeneration = scanGenerationRef.current

    void getLatestScanSession()
      .then(session => {
        if (!shouldApplyContinuation(cancelled, continuationGeneration, scanGenerationRef.current, activeJobIdRef.current)) return
        if (!session) {
          setUploadError('The latest scan session has expired or is no longer available.')
          setState('error')
          return
        }

        const resumedJob: BookRecognitionJobResponse = {
          jobId: `session-${session.scanSessionId}`,
          familyId: session.familyId,
          status: 2,
          sourcePhotoPath: session.shelfPhotoPath,
          candidates: session.candidates.map(candidate => ({
            candidateId: candidate.id,
            displayTitle: candidate.displayTitle,
            evidenceText: candidate.metadataSnapshot?.evidenceText ?? candidate.confidenceLabel,
            rank: candidate.recognitionRank,
            metadataMatches: candidate.metadataSnapshot?.matches ?? [],
          })),
          warnings: [],
          failureMessage: null,
          createdAt: session.expiresAt,
          updatedAt: session.expiresAt,
        }
        setScanSession(session)
        setJob(resumedJob)
        setReviewedCandidates(resumedJob.candidates)
        setReviewedCandidatesInitialized(true)
        setState('ready')
      })
      .catch(error => {
        if (cancelled) return
        setUploadError(error instanceof Error ? error.message : 'The latest scan could not be loaded.')
        setState('error')
      })

    return () => {
      cancelled = true
    }
  }, [])

  const handleFileChange = async (event: React.ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0]
    event.target.value = ''

    if (!file) {
      return
    }

    await processSelectedFile(file)
  }

  const handleCameraCapture = (file: File) => {
    setIsCameraOpen(false)
    void processSelectedFile(file)
  }

  async function processSelectedFile(file: File) {
    const generation = scanGenerationRef.current + 1
    scanGenerationRef.current = generation
    setFileName(file.name)
    setJob(null)
    setReviewedCandidates([])
    setReviewedCandidatesInitialized(false)
    setScanSession(null)
    setPersistenceState('idle')
    setPersistenceError(null)
    activeJobIdRef.current = null
    activeTargetMemberIdRef.current = selectedMemberId || undefined
    writePendingJob(null)
    clearPollTimer()
    setState('compressing')

    // Best-effort: keep the screen (and tab) awake while compressing/uploading so
    // mobile OSes are less likely to suspend or discard the tab mid-transfer.
    let wakeLock: WakeLockSentinel | null = null

    try {
      wakeLock = await requestWakeLock()
      if (!shouldApplyScanGeneration(generation, scanGenerationRef.current)) return

      const uploadFile = await compressImageToJpeg(file)
      if (!shouldApplyScanGeneration(generation, scanGenerationRef.current)) return

      setState('uploading')
      const response = await createBookRecognitionJob(uploadFile)
      if (!shouldApplyScanGeneration(generation, scanGenerationRef.current)) return

      setJob(response)
      activeJobIdRef.current = response.jobId

      if (isRecognitionJobComplete(response.status)) {
        setState(response.status === 3 ? 'error' : 'ready')
        setReviewedCandidates(response.candidates)
        setReviewedCandidatesInitialized(true)
        if (response.status === 2) void persistScanSession(response, response.candidates)
        return
      }

      if (!shouldApplyScanGeneration(generation, scanGenerationRef.current)) return
      writePendingJob({ jobId: response.jobId, targetMemberId: activeTargetMemberIdRef.current })
      setState('polling')
      clearPollTimer()
      void schedulePoll(response.jobId)
    } catch (error) {
      if (!shouldApplyScanGeneration(generation, scanGenerationRef.current)) return
      setUploadError(error instanceof Error ? error.message : 'Book recognition upload failed.')
      setState('error')
    } finally {
      void wakeLock?.release().catch(() => {})
    }
  }

  const retryPersistence = () => {
    if (job?.status === 2) void persistScanSession(job)
  }

  const handleMetadataMatchesChange = React.useCallback(async (recognitionCandidateId: string, matches: BookRecognitionJobResponse['candidates'][number]['metadataMatches']) => {
    if (!scanSession) throw new Error('The scan session is not ready to save metadata.')
    const sessionId = scanSession.scanSessionId
    const persisted = scanSession.candidates.find(candidate => candidate.id === recognitionCandidateId)
    const currentCandidate = reviewedCandidates.find(candidate => candidate.candidateId === recognitionCandidateId)
    if (!persisted || !currentCandidate) throw new Error('The scan candidate could not be found.')

    try {
      const updated = await updateScanCandidate(scanSession.scanSessionId, persisted.id, {
        displayTitle: currentCandidate.displayTitle,
        confidenceLabel: recognitionConfidenceLabel(currentCandidate.rank),
        author: matches[0]?.authors[0],
        recognitionRank: currentCandidate.rank,
        recognitionEvidence: currentCandidate.evidenceText,
        metadataMatches: matches,
      })
      setScanSession(current => current ? mergeScanSessionCandidate(current, sessionId, updated, persisted.id) : current)
    } catch {
      throw new Error('Metadata matches were found, but the corrected candidate could not be saved.')
    }
  }, [reviewedCandidates, scanSession])

  const handlePurchaseComplete = React.useCallback((candidateId: string, response: ScanPurchaseResponse) => {
    setScanSession(current => current
      ? {
          ...current,
          candidates: current.candidates.map(candidate => candidate.id === candidateId
            ? {
                ...candidate,
                purchaseStatus: 1,
                purchasedBookCopyId: response.copy.bookCopyId,
                purchasedAt: response.copy.purchasedAt,
                purchaseRequestId: candidate.purchaseRequestId,
              }
            : candidate),
        }
      : current)
  }, [])

  React.useEffect(() => {
    return () => {
      activeJobIdRef.current = null
      clearPollTimer()
    }
  }, [clearPollTimer])

  const status = stateCopy[state]

  return (
    <PageFrame
      eyebrow="Scans"
      title="Shelf recognition"
      description="Take a shelf photo from your phone, upload it, and let recognition continue asynchronously."
    >
      <div className="grid gap-4">
        <Card>
          <CardHeader>
            <div className="flex items-center gap-2 text-[var(--accent)]">
              {state === 'uploading' ? <Loader2 className="h-5 w-5 animate-spin" strokeWidth={1.8} /> : <Camera className="h-5 w-5" strokeWidth={1.8} />}
              <CardTitle>{status.title}</CardTitle>
            </div>
            <CardDescription className={status.tone}>
              {status.description}
            </CardDescription>
          </CardHeader>
          <CardContent className="grid gap-4">
            <div className="grid gap-2">
              <label className="text-sm font-semibold text-[var(--text-secondary)]" htmlFor="scan-target-member">
                Scan for member
              </label>
              <select
                id="scan-target-member"
                value={selectedMemberId}
                onChange={event => setSelectedMemberId(event.target.value)}
                disabled={state === 'compressing' || state === 'uploading' || state === 'polling' || persistenceState === 'saving' || persistenceState === 'error' || members.length === 0}
                className="h-12 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)] outline-none focus:ring-2 focus:ring-[var(--accent-subtle)]"
              >
                {members.map(member => <option key={member.memberId} value={member.memberId}>{member.displayName}</option>)}
              </select>
              {memberError ? <p className="text-sm leading-6 text-[var(--text-secondary)]">{memberError}</p> : null}
            </div>

            <input
              id="shelf-photo-input"
              ref={inputRef}
              aria-label="Shelf photo"
              accept="image/*"
              className="sr-only"
              disabled={state === 'compressing' || state === 'uploading' || state === 'polling'}
              onChange={handleFileChange}
              type="file"
            />

            <Button
              type="button"
              size="lg"
              onClick={() => {
                if (state === 'compressing' || state === 'uploading' || state === 'polling') {
                  return
                }

                setIsCameraOpen(true)
              }}
              disabled={state === 'compressing' || state === 'uploading' || state === 'polling'}
            >
              <ScanSearch className="h-[18px] w-[18px]" strokeWidth={1.5} />
              {state === 'compressing' ? 'Preparing...' : state === 'uploading' ? 'Uploading...' : 'Scan a Shelf'}
            </Button>

            <Button
              type="button"
              variant="outline"
              onClick={() => {
                if (state === 'compressing' || state === 'uploading' || state === 'polling') {
                  return
                }

                inputRef.current?.click()
              }}
              disabled={state === 'compressing' || state === 'uploading' || state === 'polling'}
            >
              Choose from Library
            </Button>

            {isCameraOpen ? (
              <ShelfCameraCapture
                onCapture={handleCameraCapture}
                onCancel={() => setIsCameraOpen(false)}
              />
            ) : null}

            <div className="rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-sunken)] px-4 py-3">
              <div className="flex items-center gap-2 text-sm font-medium text-[var(--text-primary)]">
                {state === 'polling' || state === 'ready' ? (
                  <CheckCircle2 className="h-4 w-4 text-[var(--accent)]" strokeWidth={1.8} />
                ) : state === 'error' ? (
                  <AlertCircle className="h-4 w-4 text-[var(--accent)]" strokeWidth={1.8} />
                ) : (
                  <ScanSearch className="h-4 w-4 text-[var(--accent)]" strokeWidth={1.8} />
                )}
                <span>{state === 'idle' ? 'Use the camera on your phone for the fastest capture.' : 'Current recognition status'}</span>
              </div>
              <p className="mt-2 text-sm leading-6 text-[var(--text-secondary)]">
                {fileName ? `Selected file: ${fileName}` : 'Take a single shelf photo with the books facing the camera.'}
              </p>
              {job ? (
                <p className="mt-2 text-sm leading-6 text-[var(--text-secondary)]">
                  Recognition job: <span className="font-medium text-[var(--text-primary)]">{job.jobId}</span>
                </p>
              ) : null}
            </div>

            {state === 'error' ? (
              <p className="text-sm leading-6 text-[var(--text-secondary)]">
                The recognition job did not complete. Tap scan again to retry.
              </p>
            ) : null}
            {uploadError ? (
              <p className="text-sm leading-6 text-[var(--text-secondary)]">
                Error: {uploadError}
              </p>
            ) : null}
          </CardContent>
        </Card>

        {persistenceState === 'saving' ? <Card><CardContent><p className="text-sm text-[var(--text-secondary)]">Saving scan context…</p></CardContent></Card> : null}
        {persistenceState === 'error' ? (
          <Card>
            <CardContent className="grid gap-3">
              <p className="text-sm leading-6 text-[var(--text-secondary)]">{persistenceError}</p>
              <Button type="button" variant="outline" onClick={retryPersistence}>Retry saving context</Button>
            </CardContent>
          </Card>
        ) : null}
        {scanSession ? (
          <Card>
            <CardHeader>
            <CardTitle>Recommendation context</CardTitle>
              <CardDescription>Scan prepared for {scanSession.targetMemberDisplayName || 'the current member'}.</CardDescription>
            </CardHeader>
            <CardContent className="grid gap-2 text-sm leading-6 text-[var(--text-secondary)]">
              <p>Profile: {scanSession.targetProfileUsed ? 'used' : scanSession.targetProfileAvailable ? 'available but not used' : 'not available'}</p>
              <p>Language context: {languageLabel(scanSession.inferredLanguage)}</p>
              {scanSession.hasMixedLanguages ? <p>This shelf contains mixed languages; each book will be considered independently.</p> : null}
            </CardContent>
          </Card>
        ) : null}

        {job && state !== 'compressing' && state !== 'uploading' ? (
          <BookRecognitionResults
            job={job}
            candidates={reviewedCandidates}
            onCandidatesChange={setReviewedCandidates}
            scanSessionId={scanSession?.scanSessionId}
            persistedCandidates={scanSession?.candidates}
            members={allMembers}
            scanTargetMemberId={scanSession?.targetMemberId ?? selectedMemberId}
            persistencePending={persistenceState === 'saving'}
            onMetadataMatchesChange={handleMetadataMatchesChange}
            onPurchaseComplete={handlePurchaseComplete}
          />
        ) : null}
        {job && state === 'polling' ? (
          <Card>
            <CardContent className="grid gap-2">
              <p className="text-sm font-medium text-[var(--text-primary)]">Recognition job is running</p>
              <p className="text-sm leading-6 text-[var(--text-secondary)]">
                Job {job.jobId} is queued or being processed. If it stays here for a long time, check the API logs for OCR or Azure OpenAI errors.
              </p>
            </CardContent>
          </Card>
        ) : null}
      </div>
    </PageFrame>
  )
}
