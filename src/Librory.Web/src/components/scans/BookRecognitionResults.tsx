import * as React from 'react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { useLanguage } from '@/i18n/languageContext'
import type { Messages } from '@/i18n/en'
import type { BookMetadataCandidateResponse, BookRecognitionJobResponse } from '@/lib/bookRecognitionApi'
import {
  purchaseScanCandidate,
  searchBookMetadata,
  discardScanCandidate,
  updateBookEditionVersion,
  MetadataNotSavedError,
  type DuplicateConfirmationResponse,
  type ScanCandidateResponse,
  type ScanPurchaseResponse,
} from '@/lib/scansApi'
import type { FamilyMember } from '@/lib/familyApi'
import { DuplicateResolution } from '@/lib/apiEnums'
import { localDateTimeValue } from '@/lib/utils'
import { addWishlistItem } from '@/lib/wishlistApi'
import { DuplicateChoice } from '@/components/purchase/DuplicateChoice'
import { CandidateFit } from './CandidateFit'
import { CandidateWish } from './CandidateWish'
import { RecommendationNotice } from './RecommendationNotice'
import type { ScanRecommendations } from './useScanRecommendations'
import type { ScanWishlist } from './useScanWishlist'

interface BookRecognitionResultsProps {
  job: BookRecognitionJobResponse
  candidates: BookRecognitionJobResponse['candidates']
  onCandidatesChange?: React.Dispatch<React.SetStateAction<BookRecognitionJobResponse['candidates']>>
  scanSessionId?: string
  persistedCandidates?: ScanCandidateResponse[]
  members?: FamilyMember[]
  scanTargetMemberId?: string | null
  recommendations?: ScanRecommendations | null
  recommendationMemberName?: string
  wishlist?: ScanWishlist
  persistencePending?: boolean
  onMetadataMatchesChange?: (candidateId: string, matches: BookMetadataCandidateResponse[]) => Promise<void>
  onPurchaseComplete?: (candidateId: string, response: ScanPurchaseResponse) => void
}

// Books without a score sort below possible matches and above weak ones.
const UNSCORED_SORT_VALUE = 0.39

type CandidatePurchaseState = 'idle' | 'searching' | 'purchasing' | 'purchased' | 'error'
type CandidateError = { key: keyof Messages['results']['errors']; cause?: unknown }
type PurchaseDisplayResponse = Omit<ScanPurchaseResponse, 'duplicateStatus' | 'isReplay'> & { isReplay?: boolean }

export function shouldApplyMetadataSearchState(currentRequestId: number | undefined, requestId: number): boolean {
  return currentRequestId === requestId
}

function isSafeMetadataUrl(value: string | null): value is string {
  if (!value) return false

  try {
    const url = new URL(value)
    return url.protocol === 'http:' || url.protocol === 'https:'
  } catch {
    return false
  }
}

export function BookRecognitionResults({
  job,
  candidates,
  onCandidatesChange,
  scanSessionId,
  persistedCandidates = [],
  members = [],
  scanTargetMemberId,
  recommendations,
  recommendationMemberName = '',
  wishlist,
  persistencePending = false,
  onMetadataMatchesChange,
  onPurchaseComplete,
}: BookRecognitionResultsProps) {
  const { t } = useLanguage()
  const [searchTextByCandidateId, setSearchTextByCandidateId] = React.useState<Record<string, string>>(() =>
    Object.fromEntries(candidates.map(candidate => [candidate.candidateId, candidate.displayTitle])),
  )
  const [metadataSearchRequiredByCandidateId, setMetadataSearchRequiredByCandidateId] = React.useState<Record<string, boolean>>({})
  // Set when the title is edited, and cleared only when metadata for the new title is saved. A failed search keeps it.
  const [hasUnsavedTitleByCandidateId, setHasUnsavedTitleByCandidateId] = React.useState<Record<string, boolean>>({})
  const metadataSearchRequestIdByCandidateId = React.useRef<Record<string, number>>({})
  const [selectedMatchByCandidateId, setSelectedMatchByCandidateId] = React.useState<Record<string, number>>({})
  const [ownerByCandidateId, setOwnerByCandidateId] = React.useState<Record<string, string>>({})
  const [manualAuthorByCandidateId, setManualAuthorByCandidateId] = React.useState<Record<string, string>>({})
  const [purchaseTimeByCandidateId, setPurchaseTimeByCandidateId] = React.useState<Record<string, string>>({})
  const purchaseTimeDefaultByCandidateId = React.useRef<Record<string, string>>({})
  const [storeByCandidateId, setStoreByCandidateId] = React.useState<Record<string, string>>({})
  const [conditionByCandidateId, setConditionByCandidateId] = React.useState<Record<string, string>>({})
  const [priceByCandidateId, setPriceByCandidateId] = React.useState<Record<string, string>>({})
  const [shelfLocationByCandidateId, setShelfLocationByCandidateId] = React.useState<Record<string, string>>({})
  const [intakeNotesByCandidateId, setIntakeNotesByCandidateId] = React.useState<Record<string, string>>({})
  const [purchaseStateByCandidateId, setPurchaseStateByCandidateId] = React.useState<Record<string, CandidatePurchaseState>>({})
  const [purchaseErrorByCandidateId, setPurchaseErrorByCandidateId] = React.useState<Record<string, CandidateError | null>>({})
  const [purchaseRequestIdByCandidateId, setPurchaseRequestIdByCandidateId] = React.useState<Record<string, string>>({})
  const [duplicateByCandidateId, setDuplicateByCandidateId] = React.useState<Record<string, DuplicateConfirmationResponse | undefined>>({})
  const [duplicateChoiceByCandidateId, setDuplicateChoiceByCandidateId] = React.useState<Record<string, DuplicateResolution>>({})
  const [duplicateMatchIndexByCandidateId, setDuplicateMatchIndexByCandidateId] = React.useState<Record<string, number>>({})
  const [purchaseResponseByCandidateId, setPurchaseResponseByCandidateId] = React.useState<Record<string, PurchaseDisplayResponse | undefined>>({})
  const [versionByCandidateId, setVersionByCandidateId] = React.useState<Record<string, { isbn: string; format: string; publicationYear: string }>>({})
  const [versionStateByCandidateId, setVersionStateByCandidateId] = React.useState<Record<string, 'idle' | 'saving' | 'saved' | 'error'>>({})
  const [versionErrorByCandidateId, setVersionErrorByCandidateId] = React.useState<Record<string, CandidateError | null>>({})

  // Books added to the wishlist from this screen. An entry applies only to the metadata match it was added with.
  const [addedWishByCandidateId, setAddedWishByCandidateId] = React.useState<Record<string, { matchIndex: number; wishlistItemId: string; title: string } | undefined>>({})

  React.useEffect(() => {
    setSearchTextByCandidateId(current => {
      const nextState: Record<string, string> = {}
      let changed = false

      for (const candidate of candidates) {
        const existingValue = current[candidate.candidateId]
        if (existingValue === undefined) {
          nextState[candidate.candidateId] = candidate.displayTitle
          changed = true
          continue
        }

        nextState[candidate.candidateId] = existingValue
      }

      if (Object.keys(current).length !== candidates.length) changed = true
      return changed ? nextState : current
    })
  }, [candidates])

  const errorText = (error: CandidateError) => t.common.failure(t.results.errors[error.key], error.cause)
  const isFailed = job.failureMessage !== null

  const removeCandidate = async (candidateId: string) => {
    if (persistencePending) return

    const persisted = persistedCandidates.find(item => item.id === candidateId)
    if (scanSessionId && persisted) {
      try {
        await discardScanCandidate(scanSessionId, persisted.id)
      } catch (error) {
        setPurchaseErrorByCandidateId(current => ({
          ...current,
          [candidateId]: { key: 'discardFailed', cause: error },
        }))
        return
      }
    }

    onCandidatesChange?.(current => current.filter(candidate => candidate.candidateId !== candidateId))
  }

  const isPurchased = (candidateId: string) =>
    purchaseStateByCandidateId[candidateId] === 'purchased'
    || persistedCandidates.some(item => item.id === candidateId && item.purchaseStatus === 1)

  const hasOtherMatchSelected = (candidateId: string) => (selectedMatchByCandidateId[candidateId] ?? 0) > 0

  /** Returns the result only while it describes the book on screen. Results are calculated for the saved first match. */
  const getRecommendation = (candidateId: string) =>
    hasUnsavedTitleByCandidateId[candidateId] || hasOtherMatchSelected(candidateId) || isPurchased(candidateId)
      ? undefined
      : recommendations?.byCandidateId.get(candidateId)

  /** Returns the wishlist item for the book on screen. The server only compares the saved title and the first match. */
  const getWish = (candidateId: string) => {
    const added = addedWishByCandidateId[candidateId]
    if (added && added.matchIndex === (selectedMatchByCandidateId[candidateId] ?? 0)) return added
    return hasUnsavedTitleByCandidateId[candidateId] || hasOtherMatchSelected(candidateId) ? undefined : wishlist?.get(candidateId)
  }

  const addToWishlist = async (candidate: BookRecognitionJobResponse['candidates'][number]) => {
    const { candidateId } = candidate
    const matchIndex = selectedMatchByCandidateId[candidateId] ?? 0
    const metadata = candidate.metadataMatches[matchIndex]
    const { item } = await addWishlistItem(metadata ? { metadata } : {
      title: (searchTextByCandidateId[candidateId] ?? candidate.displayTitle).trim(),
      author: (manualAuthorByCandidateId[candidateId] ?? persistedCandidates.find(saved => saved.id === candidateId)?.author)?.trim() || undefined,
    })
    setAddedWishByCandidateId(current => ({
      ...current,
      [candidateId]: { matchIndex, wishlistItemId: item.wishlistItemId, title: item.title },
    }))
  }

  // Sorts once, so that books do not move while the person is editing or buying.
  const sortByBestMatch = () => {
    const score = (candidateId: string) => getRecommendation(candidateId)?.score ?? UNSCORED_SORT_VALUE
    onCandidatesChange?.(current => [...current].sort((a, b) => score(b.candidateId) - score(a.candidateId)))
  }

  const updateSearchText = (candidateId: string, value: string) => {
    if (persistencePending) return
    metadataSearchRequestIdByCandidateId.current[candidateId] = (metadataSearchRequestIdByCandidateId.current[candidateId] ?? 0) + 1
    setSearchTextByCandidateId(current => ({ ...current, [candidateId]: value }))
    setAddedWishByCandidateId(current => ({ ...current, [candidateId]: undefined }))
    setMetadataSearchRequiredByCandidateId(current => ({ ...current, [candidateId]: true }))
    setHasUnsavedTitleByCandidateId(current => ({ ...current, [candidateId]: true }))
    setPurchaseStateByCandidateId(current => ({ ...current, [candidateId]: 'idle' }))
    setSelectedMatchByCandidateId(current => ({ ...current, [candidateId]: 0 }))
    setDuplicateByCandidateId(current => ({ ...current, [candidateId]: undefined }))
    setDuplicateChoiceByCandidateId(current => {
      const next = { ...current }
      delete next[candidateId]
      return next
    })
    setDuplicateMatchIndexByCandidateId(current => {
      const next = { ...current }
      delete next[candidateId]
      return next
    })
    onCandidatesChange?.(current => current.map(candidate =>
      candidate.candidateId === candidateId
        ? { ...candidate, displayTitle: value, metadataMatches: [] }
        : candidate,
    ))
  }

  const searchMetadata = async (candidateId: string) => {
    if (persistencePending) return
    const title = searchTextByCandidateId[candidateId]?.trim()
    if (!title) return

    const requestId = (metadataSearchRequestIdByCandidateId.current[candidateId] ?? 0) + 1
    metadataSearchRequestIdByCandidateId.current[candidateId] = requestId
    setPurchaseStateByCandidateId(current => ({ ...current, [candidateId]: 'searching' }))
    setPurchaseErrorByCandidateId(current => ({ ...current, [candidateId]: null }))
    setDuplicateByCandidateId(current => ({ ...current, [candidateId]: undefined }))
    setDuplicateChoiceByCandidateId(current => {
      const next = { ...current }
      delete next[candidateId]
      return next
    })
    setDuplicateMatchIndexByCandidateId(current => ({ ...current, [candidateId]: 0 }))
    try {
      const matches = await searchBookMetadata(title)
      if (!shouldApplyMetadataSearchState(metadataSearchRequestIdByCandidateId.current[candidateId], requestId)) return
      await onMetadataMatchesChange?.(candidateId, matches)
      if (!shouldApplyMetadataSearchState(metadataSearchRequestIdByCandidateId.current[candidateId], requestId)) return
      onCandidatesChange?.(current => current.map(candidate =>
        candidate.candidateId === candidateId ? { ...candidate, displayTitle: title, metadataMatches: matches } : candidate,
      ))
      setSelectedMatchByCandidateId(current => ({ ...current, [candidateId]: 0 }))
      setAddedWishByCandidateId(current => ({ ...current, [candidateId]: undefined }))
      setHasUnsavedTitleByCandidateId(current => ({ ...current, [candidateId]: false }))
      setMetadataSearchRequiredByCandidateId(current => ({ ...current, [candidateId]: false }))
      setPurchaseStateByCandidateId(current => ({ ...current, [candidateId]: 'idle' }))
    } catch (error) {
      if (!shouldApplyMetadataSearchState(metadataSearchRequestIdByCandidateId.current[candidateId], requestId)) return
      setMetadataSearchRequiredByCandidateId(current => ({ ...current, [candidateId]: false }))
      setPurchaseStateByCandidateId(current => ({ ...current, [candidateId]: 'error' }))
      setPurchaseErrorByCandidateId(current => ({ ...current, [candidateId]: error instanceof MetadataNotSavedError ? { key: 'matchNotSaved' } : { key: 'searchFailed', cause: error } }))
    }
  }

  const purchaseCandidate = async (candidate: BookRecognitionJobResponse['candidates'][number]) => {
    if (persistencePending) return
    const persisted = persistedCandidates.find(item => item.id === candidate.candidateId)
    if (!scanSessionId || !persisted || persisted.purchaseStatus === 1) return
    if (metadataSearchRequiredByCandidateId[candidate.candidateId]) {
      setPurchaseStateByCandidateId(current => ({ ...current, [candidate.candidateId]: 'error' }))
      setPurchaseErrorByCandidateId(current => ({ ...current, [candidate.candidateId]: { key: 'searchAgain' } }))
      return
    }

    const selectedMatch = candidate.metadataMatches[selectedMatchByCandidateId[candidate.candidateId] ?? 0]
    const ownerMemberId = ownerByCandidateId[candidate.candidateId] || scanTargetMemberId || members[0]?.memberId
    if (!ownerMemberId) {
      setPurchaseStateByCandidateId(current => ({ ...current, [candidate.candidateId]: 'error' }))
      setPurchaseErrorByCandidateId(current => ({ ...current, [candidate.candidateId]: { key: 'memberRequired' } }))
      return
    }

    const duplicateChoice = duplicateChoiceByCandidateId[candidate.candidateId] ?? 3
    const purchaseRequestId = purchaseRequestIdByCandidateId[candidate.candidateId] ?? persisted.purchaseRequestId ?? crypto.randomUUID()
    const duplicate = duplicateByCandidateId[candidate.candidateId]
    const duplicateMatch = duplicate?.matches[duplicateMatchIndexByCandidateId[candidate.candidateId] ?? 0]
    setPurchaseRequestIdByCandidateId(current => ({ ...current, [candidate.candidateId]: purchaseRequestId }))
    setPurchaseStateByCandidateId(current => ({ ...current, [candidate.candidateId]: 'purchasing' }))
    setPurchaseErrorByCandidateId(current => ({ ...current, [candidate.candidateId]: null }))

    try {
      const response = await purchaseScanCandidate(scanSessionId, persisted.id, {
        purchaseRequestId,
        ownerMemberId,
        selectedMetadata: selectedMatch,
        duplicateResolution: duplicateChoice,
        duplicateStatus: duplicateByCandidateId[candidate.candidateId] ? 2 : 0,
        existingBookEditionId: duplicateChoice === 1 ? duplicateMatch?.bookEditionId : undefined,
        existingBookWorkId: duplicateChoice === 2 ? duplicateMatch?.bookWorkId : undefined,
        manualTitle: selectedMatch ? undefined : searchTextByCandidateId[candidate.candidateId],
        manualAuthor: selectedMatch?.authors[0] ?? (manualAuthorByCandidateId[candidate.candidateId]?.trim() || undefined),
        purchaseStore: storeByCandidateId[candidate.candidateId] || undefined,
        condition: conditionByCandidateId[candidate.candidateId] || undefined,
        purchasePrice: priceByCandidateId[candidate.candidateId]?.trim()
          ? Number(priceByCandidateId[candidate.candidateId])
          : undefined,
        shelfLocation: shelfLocationByCandidateId[candidate.candidateId] || undefined,
        purchasedAt: purchaseTimeByCandidateId[candidate.candidateId]
          ? new Date(purchaseTimeByCandidateId[candidate.candidateId]).toISOString()
          : new Date().toISOString(),
        intakeNotes: intakeNotesByCandidateId[candidate.candidateId] || undefined,
        wishlistItemId: getWish(candidate.candidateId)?.wishlistItemId,
      })
      setPurchaseStateByCandidateId(current => ({ ...current, [candidate.candidateId]: 'purchased' }))
      setDuplicateByCandidateId(current => ({ ...current, [candidate.candidateId]: undefined }))
      setPurchaseResponseByCandidateId(current => ({ ...current, [candidate.candidateId]: response }))
      onPurchaseComplete?.(persisted.id, response)
    } catch (error) {
      if (error && typeof error === 'object' && 'duplicate' in error) {
        const duplicate = (error as { duplicate?: DuplicateConfirmationResponse }).duplicate
        if (duplicate) {
          setDuplicateByCandidateId(current => ({ ...current, [candidate.candidateId]: duplicate }))
          setPurchaseStateByCandidateId(current => ({ ...current, [candidate.candidateId]: 'idle' }))
          return
        }
      }
      setPurchaseStateByCandidateId(current => ({ ...current, [candidate.candidateId]: 'error' }))
      setPurchaseErrorByCandidateId(current => ({ ...current, [candidate.candidateId]: { key: 'purchaseFailed', cause: error } }))
    }
  }

  const confirmVersion = async (candidateId: string, purchaseResponse: PurchaseDisplayResponse) => {
    const edition = purchaseResponse.work.editions.find(item => item.bookEditionId === purchaseResponse.bookEditionId)
    const version = versionByCandidateId[candidateId] ?? {
      isbn: edition?.isbn ?? '',
      format: edition?.format ?? '',
      publicationYear: edition?.publicationYear?.toString() ?? '',
    }
    if (!version.isbn.trim() && !version.format.trim() && !version.publicationYear.trim()) {
      setVersionStateByCandidateId(current => ({ ...current, [candidateId]: 'error' }))
      setVersionErrorByCandidateId(current => ({ ...current, [candidateId]: { key: 'versionRequired' } }))
      return
    }

    setVersionStateByCandidateId(current => ({ ...current, [candidateId]: 'saving' }))
    setVersionErrorByCandidateId(current => ({ ...current, [candidateId]: null }))
    try {
      const updatedEdition = await updateBookEditionVersion(purchaseResponse.bookEditionId, {
        isbn: version.isbn.trim() || undefined,
        format: version.format.trim() || undefined,
        publicationYear: version.publicationYear.trim() ? Number(version.publicationYear) : undefined,
      })
      setPurchaseResponseByCandidateId(current => ({
        ...current,
        [candidateId]: {
          ...purchaseResponse,
          isProvisional: updatedEdition.isProvisional,
          work: {
            ...purchaseResponse.work,
            editions: purchaseResponse.work.editions.map(item => item.bookEditionId === updatedEdition.bookEditionId
              ? { ...item, ...updatedEdition }
              : item),
          },
        },
      }))
      setVersionStateByCandidateId(current => ({ ...current, [candidateId]: 'saved' }))
    } catch (error) {
      setVersionStateByCandidateId(current => ({ ...current, [candidateId]: 'error' }))
      setVersionErrorByCandidateId(current => ({ ...current, [candidateId]: { key: 'versionFailed', cause: error } }))
    }
  }

  return (
    <div className="grid gap-4">
      <Card>
        <CardHeader>
          <CardTitle>{t.results.title}</CardTitle>
          <CardDescription className="text-[var(--text-secondary)]">
            {t.results.description}
          </CardDescription>
        </CardHeader>
        <CardContent className="grid gap-3">
          {recommendations && candidates.length > 0 ? (
            <RecommendationNotice recommendations={recommendations} memberName={recommendationMemberName} onSort={sortByBestMatch} />
          ) : null}
          {isFailed ? (
            <div className="rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-sunken)] px-4 py-3">
              <p className="text-sm font-medium text-[var(--text-primary)]">{t.results.failed}</p>
              <p className="mt-1 text-sm text-[var(--text-secondary)]">{job.failureMessage}</p>
            </div>
          ) : candidates.length === 0 ? (
            <p className="text-sm text-[var(--text-secondary)]">{t.results.empty}</p>
          ) : (
            candidates.map(candidate => {
              const persisted = persistedCandidates.find(item => item.id === candidate.candidateId)
              const selectedMatchIndex = selectedMatchByCandidateId[candidate.candidateId] ?? 0
              const purchaseState = purchaseStateByCandidateId[candidate.candidateId] ?? (persisted?.purchaseStatus === 1 ? 'purchased' : 'idle')
              const duplicate = duplicateByCandidateId[candidate.candidateId]
              const selectedMatch = candidate.metadataMatches[selectedMatchIndex] ?? candidate.metadataMatches[0]
              const recommendation = getRecommendation(candidate.candidateId)
              const metadataSearchRequired = metadataSearchRequiredByCandidateId[candidate.candidateId] === true
              const defaultTime = purchaseTimeByCandidateId[candidate.candidateId]
                ?? (purchaseTimeDefaultByCandidateId.current[candidate.candidateId] ??= localDateTimeValue())
              const purchaseResponse = purchaseResponseByCandidateId[candidate.candidateId]
                ?? (persisted?.purchase ? { ...persisted.purchase, isReplay: true } : undefined)
              const purchasedEdition = purchaseResponse?.work.editions.find(item => item.bookEditionId === purchaseResponse.bookEditionId)
              const version = versionByCandidateId[candidate.candidateId] ?? {
                isbn: purchasedEdition?.isbn ?? '',
                format: purchasedEdition?.format ?? '',
                publicationYear: purchasedEdition?.publicationYear?.toString() ?? '',
              }
              const versionError = versionErrorByCandidateId[candidate.candidateId]
              const purchaseError = purchaseErrorByCandidateId[candidate.candidateId]
              const versionState = versionStateByCandidateId[candidate.candidateId] ?? 'idle'

              return (
                <div key={candidate.candidateId} className="rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-sunken)] px-4 py-3">
                  <div className="flex flex-wrap items-center gap-2">
                    <h3 className="text-base font-semibold text-[var(--text-primary)]">{candidate.displayTitle}</h3>
                    <span className="rounded-full border border-[var(--border-subtle)] px-2 py-0.5 text-xs font-medium text-[var(--text-secondary)]">
                      {t.results.rank(candidate.rank)}
                    </span>
                    {purchaseState === 'purchased' ? <span className="text-xs font-semibold text-[var(--accent)]">{t.results.purchased}</span> : null}
                    <Button type="button" variant="outline" size="default" onClick={() => removeCandidate(candidate.candidateId)} disabled={persistencePending || purchaseState === 'purchased'}>
                      {t.results.remove}
                    </Button>
                  </div>
                  {recommendation ? <CandidateFit recommendation={recommendation} /> : null}
                  {recommendations?.byCandidateId.has(candidate.candidateId) && hasOtherMatchSelected(candidate.candidateId) && purchaseState !== 'purchased' ? (
                    <p className="mt-2 text-sm text-[var(--text-secondary)]">{t.recommendations.otherMatch}</p>
                  ) : null}
                  <p className="mt-1 text-sm text-[var(--text-secondary)]">{t.results.evidence(candidate.evidenceText)}</p>
                  {persisted?.duplicateMessage || persisted?.isAlreadyOwned ? (
                    <div className="mt-2 rounded-[var(--radius-md)] border border-[var(--accent)]/40 bg-[var(--accent)]/5 p-3 text-sm text-[var(--text-secondary)]">
                      <p className="font-medium text-[var(--text-primary)]">{t.results.possibleDuplicate}</p>
                      <p>{persisted.isAlreadyOwned ? t.results.duplicateOwned : t.results.duplicateHint}</p>
                    </div>
                  ) : null}
                  {scanSessionId && purchaseState !== 'purchased' ? (
                    <div className="mt-3">
                      <CandidateWish
                        key={`${candidate.displayTitle}-${selectedMatchIndex}`}
                        wishTitle={getWish(candidate.candidateId)?.title}
                        bookTitle={selectedMatch?.title ?? candidate.displayTitle}
                        disabled={persistencePending || purchaseState === 'searching' || purchaseState === 'purchasing' || !(selectedMatch ?? candidate.displayTitle.trim())}
                        onAdd={() => addToWishlist(candidate)}
                      />
                    </div>
                  ) : null}
                  <label className="mt-3 grid gap-2 text-sm text-[var(--text-secondary)]" htmlFor={`search-text-${candidate.candidateId}`}>
                    {t.results.searchText}
                    <input
                      id={`search-text-${candidate.candidateId}`}
                      value={searchTextByCandidateId[candidate.candidateId] ?? candidate.displayTitle}
                      onChange={event => updateSearchText(candidate.candidateId, event.target.value)}
                      disabled={persistencePending || purchaseState === 'purchased' || purchaseState === 'searching'}
                      className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)] outline-none focus:ring-2 focus:ring-[var(--accent-subtle)]"
                    />
                  </label>
                  <Button type="button" variant="outline" className="mt-2" onClick={() => void searchMetadata(candidate.candidateId)} disabled={persistencePending || purchaseState === 'purchased' || purchaseState === 'searching'}>
                    {purchaseState === 'searching' ? t.results.searching : t.results.search}
                  </Button>
                  {candidate.metadataMatches.length > 0 ? (
                    <>
                      <ul className="mt-3 grid gap-2">
                        {candidate.metadataMatches.map(metadata => (
                          <li key={`${candidate.candidateId}-${metadata.source}-${metadata.sourceId}`} className="text-sm text-[var(--text-secondary)]">
                            <div className="flex gap-3">
                              {isSafeMetadataUrl(metadata.thumbnailUrl) ? (
                                <img
                                  src={metadata.thumbnailUrl}
                                  alt={t.results.coverAlt(metadata.title)}
                                  className="h-20 w-14 rounded object-cover"
                                />
                              ) : null}
                              <div className="grid gap-1">
                                <span className="font-medium text-[var(--text-primary)]">{metadata.title}</span>
                                {metadata.subtitle ? <span>{metadata.subtitle}</span> : null}
                                {metadata.authors.length > 0 ? <span>{t.results.author(metadata.authors)}</span> : null}
                                {metadata.publisher ? <span>{t.results.publisher(metadata.publisher)}</span> : null}
                                {metadata.publishedDate ? <span>{t.results.published(metadata.publishedDate)}</span> : null}
                                {metadata.isbn10 ? <span>ISBN-10: {metadata.isbn10}</span> : null}
                                {metadata.isbn13 ? <span>ISBN-13: {metadata.isbn13}</span> : null}
                                {isSafeMetadataUrl(metadata.infoUrl) ? (
                                  <a
                                    href={metadata.infoUrl}
                                    target="_blank"
                                    rel="noreferrer"
                                    className="text-[var(--accent)] underline"
                                  >
                                    {t.results.openSource(metadata.title)}
                                  </a>
                                ) : null}
                              </div>
                            </div>
                          </li>
                        ))}
                      </ul>
                      <label className="mt-3 grid gap-2 text-sm text-[var(--text-secondary)]" htmlFor={`metadata-match-${candidate.candidateId}`}>
                        {t.results.match}
                        <select
                          id={`metadata-match-${candidate.candidateId}`}
                          value={selectedMatchIndex}
                      onChange={event => {
                        setSelectedMatchByCandidateId(current => ({ ...current, [candidate.candidateId]: Number(event.target.value) }))
                        setDuplicateByCandidateId(current => ({ ...current, [candidate.candidateId]: undefined }))
                        setDuplicateChoiceByCandidateId(current => {
                          const next = { ...current }
                          delete next[candidate.candidateId]
                          return next
                        })
                        setDuplicateMatchIndexByCandidateId(current => {
                          const next = { ...current }
                          delete next[candidate.candidateId]
                          return next
                        })
                      }}
                          disabled={persistencePending || purchaseState === 'purchased'}
                          className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]"
                        >
                          {candidate.metadataMatches.map((metadata, metadataIndex) => (
                            <option key={`${candidate.candidateId}-option-${metadata.source}-${metadata.sourceId}`} value={metadataIndex}>
                              {metadata.title}{metadata.authors.length > 0 ? ` · ${metadata.authors.join(', ')}` : ''}
                            </option>
                          ))}
                        </select>
                      </label>
                    </>
                  ) : null}
                  {selectedMatch ? <p className="mt-2 text-sm text-[var(--text-secondary)]">{t.results.selected([selectedMatch.title, selectedMatch.publishedDate].filter(Boolean).join(' · '))}</p> : null}

                  {scanSessionId ? (
                    <div className="mt-4 grid gap-2 border-t border-[var(--border-subtle)] pt-3">
                      {purchaseState !== 'purchased' ? (
                        <>
                      <label className="grid gap-2 text-sm text-[var(--text-secondary)]" htmlFor={`purchase-owner-${candidate.candidateId}`}>
                        {t.results.buyFor}
                        <select
                          id={`purchase-owner-${candidate.candidateId}`}
                          value={ownerByCandidateId[candidate.candidateId] ?? scanTargetMemberId ?? members[0]?.memberId ?? ''}
                          onChange={event => setOwnerByCandidateId(current => ({ ...current, [candidate.candidateId]: event.target.value }))}
                          className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]"
                        >
                          {members.map(member => <option key={member.memberId} value={member.memberId}>{member.isActive ? member.displayName : t.common.inactiveMember(member.displayName)}</option>)}
                        </select>
                      </label>
                      {!selectedMatch ? (
                        <label className="grid gap-2 text-sm text-[var(--text-secondary)]" htmlFor={`purchase-author-${candidate.candidateId}`}>
                          {t.results.authorOptional}
                          <input
                            id={`purchase-author-${candidate.candidateId}`}
                            value={manualAuthorByCandidateId[candidate.candidateId] ?? persisted?.author ?? ''}
                            onChange={event => setManualAuthorByCandidateId(current => ({ ...current, [candidate.candidateId]: event.target.value }))}
                            className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]"
                          />
                        </label>
                      ) : null}
                      <label className="grid gap-2 text-sm text-[var(--text-secondary)]" htmlFor={`purchase-time-${candidate.candidateId}`}>
                        {t.results.purchaseTime}
                        <input
                          id={`purchase-time-${candidate.candidateId}`}
                          type="datetime-local"
                          value={defaultTime}
                          onChange={event => setPurchaseTimeByCandidateId(current => ({ ...current, [candidate.candidateId]: event.target.value }))}
                          className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]"
                        />
                      </label>
                      <label className="grid gap-2 text-sm text-[var(--text-secondary)]" htmlFor={`purchase-store-${candidate.candidateId}`}>
                        {t.results.storeOptional}
                        <input
                          id={`purchase-store-${candidate.candidateId}`}
                          value={storeByCandidateId[candidate.candidateId] ?? ''}
                          onChange={event => setStoreByCandidateId(current => ({ ...current, [candidate.candidateId]: event.target.value }))}
                          className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]"
                        />
                      </label>
                      <label className="grid gap-2 text-sm text-[var(--text-secondary)]" htmlFor={`purchase-condition-${candidate.candidateId}`}>
                        {t.results.conditionOptional}
                        <input
                          id={`purchase-condition-${candidate.candidateId}`}
                          value={conditionByCandidateId[candidate.candidateId] ?? ''}
                          onChange={event => setConditionByCandidateId(current => ({ ...current, [candidate.candidateId]: event.target.value }))}
                          className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]"
                        />
                      </label>
                      <label className="grid gap-2 text-sm text-[var(--text-secondary)]" htmlFor={`purchase-price-${candidate.candidateId}`}>
                        {t.results.priceOptional}
                        <input
                          id={`purchase-price-${candidate.candidateId}`}
                          type="number"
                          min="0"
                          step="0.01"
                          value={priceByCandidateId[candidate.candidateId] ?? ''}
                          onChange={event => setPriceByCandidateId(current => ({ ...current, [candidate.candidateId]: event.target.value }))}
                          className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]"
                        />
                      </label>
                      <label className="grid gap-2 text-sm text-[var(--text-secondary)]" htmlFor={`purchase-shelf-location-${candidate.candidateId}`}>
                        {t.results.shelfOptional}
                        <input
                          id={`purchase-shelf-location-${candidate.candidateId}`}
                          value={shelfLocationByCandidateId[candidate.candidateId] ?? ''}
                          onChange={event => setShelfLocationByCandidateId(current => ({ ...current, [candidate.candidateId]: event.target.value }))}
                          className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]"
                        />
                      </label>
                      <label className="grid gap-2 text-sm text-[var(--text-secondary)]" htmlFor={`purchase-intake-notes-${candidate.candidateId}`}>
                        {t.results.notesOptional}
                        <textarea
                          id={`purchase-intake-notes-${candidate.candidateId}`}
                          value={intakeNotesByCandidateId[candidate.candidateId] ?? ''}
                          onChange={event => setIntakeNotesByCandidateId(current => ({ ...current, [candidate.candidateId]: event.target.value }))}
                          rows={3}
                          className="rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 py-2 text-[var(--text-primary)]"
                        />
                      </label>
                      {duplicate ? (
                        <DuplicateChoice
                          id={candidate.candidateId}
                          title={candidate.displayTitle}
                          duplicate={duplicate}
                          matchIndex={duplicateMatchIndexByCandidateId[candidate.candidateId] ?? 0}
                          onMatchIndexChange={index => setDuplicateMatchIndexByCandidateId(current => ({ ...current, [candidate.candidateId]: index }))}
                          resolution={duplicateChoiceByCandidateId[candidate.candidateId] ?? DuplicateResolution.NewWork}
                          onResolutionChange={resolution => setDuplicateChoiceByCandidateId(current => ({ ...current, [candidate.candidateId]: resolution }))}
                        />
                      ) : null}
                      <Button type="button" onClick={() => void purchaseCandidate(candidate)} disabled={persistencePending || purchaseState === 'purchasing' || metadataSearchRequired}>
                        {purchaseState === 'purchasing' ? t.results.buying : duplicate ? t.results.buyDuplicate : t.results.buy}
                      </Button>
                        </>
                      ) : null}
                      {purchaseResponse ? (
                        <div className="grid gap-2 text-sm text-[var(--text-secondary)]">
                          <p>
                            {t.results.added(
                              purchaseResponse.copy.bookCopyId,
                              members.find(member => member.memberId === purchaseResponse.copy.memberId)?.displayName ?? purchaseResponse.copy.memberId,
                              purchaseResponse.isProvisional,
                            )}
                          </p>
                          {purchaseResponse.isProvisional ? (
                            <div className="grid gap-2 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] p-3">
                              <p className="font-medium text-[var(--text-primary)]">{t.results.versionTitle}</p>
                              <input
                                aria-label={t.results.isbnFor(candidate.displayTitle)}
                                placeholder="ISBN"
                                value={version.isbn}
                                onChange={event => setVersionByCandidateId(current => ({ ...current, [candidate.candidateId]: { ...version, isbn: event.target.value } }))}
                                className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]"
                              />
                              <input
                                aria-label={t.results.formatFor(candidate.displayTitle)}
                                placeholder={t.results.format}
                                value={version.format}
                                onChange={event => setVersionByCandidateId(current => ({ ...current, [candidate.candidateId]: { ...version, format: event.target.value } }))}
                                className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]"
                              />
                              <input
                                aria-label={t.results.publicationYearFor(candidate.displayTitle)}
                                placeholder={t.results.publicationYear}
                                inputMode="numeric"
                                value={version.publicationYear}
                                onChange={event => setVersionByCandidateId(current => ({ ...current, [candidate.candidateId]: { ...version, publicationYear: event.target.value } }))}
                                className="h-11 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 text-[var(--text-primary)]"
                              />
                              <Button type="button" variant="outline" onClick={() => void confirmVersion(candidate.candidateId, purchaseResponse)} disabled={versionState === 'saving'}>
                                {versionState === 'saving' ? t.results.confirmingVersion : t.results.confirmVersion}
                              </Button>
                              {versionError ? <p>{errorText(versionError)}</p> : null}
                            </div>
                          ) : null}
                        </div>
                      ) : null}
                      {purchaseError ? <p className="text-sm text-[var(--text-secondary)]">{errorText(purchaseError)}</p> : null}
                    </div>
                  ) : null}
                </div>
              )
            })
          )}
        </CardContent>
      </Card>

      {job.warnings.length > 0 ? (
        <Card>
          <CardHeader><CardTitle>{t.results.warnings}</CardTitle></CardHeader>
          <CardContent className="grid gap-2 text-sm text-[var(--text-secondary)]">{job.warnings.map(warning => <p key={warning}>{warning}</p>)}</CardContent>
        </Card>
      ) : null}
    </div>
  )
}
