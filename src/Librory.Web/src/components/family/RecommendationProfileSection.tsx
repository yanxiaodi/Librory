import { FormEvent, useEffect, useMemo, useRef, useState, type InputHTMLAttributes } from 'react'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card'
import { useLanguage } from '@/i18n/languageContext'
import { PreferredLanguage, ProfileVisibility } from '@/lib/apiEnums'
import {
  FamilyApiError,
  getMemberRecommendationProfile,
  listMembers,
  updateMemberRecommendationProfile,
  type FamilyMember,
  type RecommendationProfile,
  type RecommendationProfileUpdate,
} from '@/lib/familyApi'

type RecommendationProfileSectionProps = {
  isAdmin: boolean
  currentMemberId?: string
  refreshKey?: number
}

type ProfileFormState = {
  minimumAge: string
  maximumAge: string
  favoriteAuthors: string
  excludedAuthors: string
  favoriteGenres: string
  excludedGenres: string
  favoriteStyles: string
  excludedStyles: string
  preferredBookLanguages: Array<'English' | 'Chinese'>
  preferenceNotes: string
  profileVisibility: 'Family' | 'Private'
  useInFamilyRecommendations: boolean
  usePrivateNotesInFamilyRecommendations: boolean
}

type ProfileError = 'membersFailed' | 'forbidden' | 'loadFailed' | 'invalidAge' | 'saveFailed'
type ProfileAccess = 'loading' | 'ok' | 'missing' | 'forbidden' | 'error'

const emptyForm: ProfileFormState = {
  minimumAge: '',
  maximumAge: '',
  favoriteAuthors: '',
  excludedAuthors: '',
  favoriteGenres: '',
  excludedGenres: '',
  favoriteStyles: '',
  excludedStyles: '',
  preferredBookLanguages: [],
  preferenceNotes: '',
  profileVisibility: 'Family',
  useInFamilyRecommendations: true,
  usePrivateNotesInFamilyRecommendations: false,
}

const inputClassName = 'h-12 w-full min-w-0 rounded-[var(--radius-md)] border border-[var(--border-subtle)] bg-[var(--surface-elevated)] px-3 font-normal text-[var(--text-primary)] outline-none focus:ring-2 focus:ring-[var(--accent-subtle)] disabled:cursor-not-allowed disabled:opacity-60'
const labelClassName = 'grid gap-2 text-sm font-semibold text-[var(--text-secondary)]'

function splitCommaList(value: string): string[] {
  return [...new Set(value.split(/[,，、]/).map(item => item.trim()).filter(Boolean))]
}

function joinList(value: string[]): string {
  return value.join(', ')
}

function isChineseLanguage(value: PreferredLanguage): boolean {
  return value === PreferredLanguage.Chinese
}

function toForm(profile: RecommendationProfile | null): ProfileFormState {
  if (!profile) return emptyForm

  return {
    minimumAge: profile.minimumAge?.toString() ?? '',
    maximumAge: profile.maximumAge?.toString() ?? '',
    favoriteAuthors: joinList(profile.favoriteAuthors),
    excludedAuthors: joinList(profile.excludedAuthors),
    favoriteGenres: joinList(profile.favoriteGenres),
    excludedGenres: joinList(profile.excludedGenres),
    favoriteStyles: joinList(profile.favoriteStyles),
    excludedStyles: joinList(profile.excludedStyles),
    preferredBookLanguages: profile.preferredBookLanguages.filter(isChineseLanguage).length > 0
      ? ['Chinese', ...(profile.preferredBookLanguages.some(value => !isChineseLanguage(value)) ? ['English' as const] : [])]
      : profile.preferredBookLanguages.length > 0 ? ['English'] : [],
    preferenceNotes: profile.preferenceNotes ?? '',
    profileVisibility: profile.profileVisibility === ProfileVisibility.Private ? 'Private' : 'Family',
    useInFamilyRecommendations: profile.useInFamilyRecommendations,
    usePrivateNotesInFamilyRecommendations: profile.usePrivateNotesInFamilyRecommendations ?? false,
  }
}

function toPayload(form: ProfileFormState, includePrivateFields: boolean): RecommendationProfileUpdate {
  const numberOrNull = (value: string) => value.trim() ? Number(value) : null

  return {
    minimumAge: numberOrNull(form.minimumAge),
    maximumAge: numberOrNull(form.maximumAge),
    favoriteAuthors: splitCommaList(form.favoriteAuthors),
    excludedAuthors: splitCommaList(form.excludedAuthors),
    favoriteGenres: splitCommaList(form.favoriteGenres),
    excludedGenres: splitCommaList(form.excludedGenres),
    favoriteStyles: splitCommaList(form.favoriteStyles),
    excludedStyles: splitCommaList(form.excludedStyles),
    preferredBookLanguages: form.preferredBookLanguages.map(language => language === 'Chinese' ? PreferredLanguage.Chinese : PreferredLanguage.English),
    profileVisibility: form.profileVisibility === 'Private' ? ProfileVisibility.Private : ProfileVisibility.Family,
    useInFamilyRecommendations: form.useInFamilyRecommendations,
    ...(includePrivateFields ? {
      preferenceNotes: form.preferenceNotes.trim() || null,
      usePrivateNotesInFamilyRecommendations: form.usePrivateNotesInFamilyRecommendations,
    } : {}),
  }
}

function hasValidAge(value: string): boolean {
  return value.trim() === '' || /^\d+$/.test(value.trim())
}

function Field({ label, id, value, onChange, disabled, multiline = false, type = 'text', inputMode, min, step }: {
  label: string
  id: string
  value: string
  onChange: (value: string) => void
  disabled: boolean
  multiline?: boolean
  type?: InputHTMLAttributes<HTMLInputElement>['type']
  inputMode?: InputHTMLAttributes<HTMLInputElement>['inputMode']
  min?: number
  step?: number
}) {
  return (
    <label className={labelClassName} htmlFor={id}>
      {label}
      {multiline ? (
        <textarea id={id} value={value} disabled={disabled} onChange={event => onChange(event.target.value)} rows={3} className={`${inputClassName} h-auto py-3`} />
      ) : (
        <input id={id} type={type} inputMode={inputMode} min={min} step={step} value={value} disabled={disabled} onChange={event => onChange(event.target.value)} className={inputClassName} />
      )}
    </label>
  )
}

export function RecommendationProfileSection({ isAdmin, currentMemberId, refreshKey = 0 }: RecommendationProfileSectionProps) {
  const { t } = useLanguage()
  const [members, setMembers] = useState<FamilyMember[]>([])
  const [selectedMemberId, setSelectedMemberId] = useState(currentMemberId ?? '')
  const [form, setForm] = useState<ProfileFormState>(emptyForm)
  const [loadingMembers, setLoadingMembers] = useState(true)
  const [loadingProfile, setLoadingProfile] = useState(false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<ProfileError | null>(null)
  const [readOnly, setReadOnly] = useState(false)
  const [saved, setSaved] = useState(false)
  const [profileAccess, setProfileAccess] = useState<ProfileAccess>('loading')
  const profileMemberId = useRef<string | null>(null)

  useEffect(() => {
    let cancelled = false
    setLoadingMembers(true)
    setMembers([])
    setSelectedMemberId('')
    setForm(emptyForm)
    setLoadingProfile(false)
    setReadOnly(false)
    setSaved(false)
    setProfileAccess('loading')
    profileMemberId.current = null
    setError(null)
    void listMembers()
      .then(result => {
        if (cancelled) return
        const activeMembers = result.filter(member => member.isActive)
        setMembers(activeMembers)
        setSelectedMemberId(previous => {
          if (activeMembers.some(member => member.memberId === previous)) return previous
          if (currentMemberId && activeMembers.some(member => member.memberId === currentMemberId)) return currentMemberId
          return activeMembers[0]?.memberId ?? ''
        })
        setError(null)
      })
      .catch(() => {
        if (!cancelled) setError('membersFailed')
      })
      .finally(() => {
        if (!cancelled) setLoadingMembers(false)
      })
    return () => { cancelled = true }
  }, [currentMemberId, refreshKey])

  useEffect(() => {
    if (loadingMembers || !selectedMemberId || !members.some(member => member.memberId === selectedMemberId)) return
    let cancelled = false
    setLoadingProfile(true)
    setProfileAccess('loading')
    const memberChanged = profileMemberId.current !== selectedMemberId
    profileMemberId.current = selectedMemberId
    if (memberChanged) setForm(emptyForm)
    setError(null)
    setSaved(false)
    setReadOnly(!isAdmin && selectedMemberId !== currentMemberId)
    void getMemberRecommendationProfile(selectedMemberId)
      .then(profile => {
        if (cancelled) return
        setForm(toForm(profile))
        setProfileAccess('ok')
        setError(null)
      })
      .catch((caught: unknown) => {
        if (cancelled) return
        if (caught instanceof FamilyApiError && caught.status === 404) {
          setForm(emptyForm)
          setProfileAccess('missing')
          setError(null)
          return
        }
        if (caught instanceof FamilyApiError && caught.status === 403) {
          setReadOnly(true)
          setForm(emptyForm)
          setProfileAccess('forbidden')
          setError('forbidden')
          return
        }
        setProfileAccess('error')
        setError('loadFailed')
      })
      .finally(() => {
        if (!cancelled) setLoadingProfile(false)
      })
    return () => { cancelled = true }
  }, [currentMemberId, isAdmin, loadingMembers, members, refreshKey, selectedMemberId])

  const selectedMember = useMemo(
    () => members.find(member => member.memberId === selectedMemberId),
    [members, selectedMemberId],
  )
  const isProfileOwner = selectedMemberId === currentMemberId
  const canEdit = profileAccess !== 'forbidden' && !readOnly && (isAdmin || selectedMemberId === currentMemberId)
  const updateField = <K extends keyof ProfileFormState>(key: K, value: ProfileFormState[K]) => {
    setForm(previous => ({ ...previous, [key]: value }))
    setSaved(false)
  }

  const toggleLanguage = (language: 'English' | 'Chinese') => {
    const next = form.preferredBookLanguages.includes(language)
      ? form.preferredBookLanguages.filter(value => value !== language)
      : [...form.preferredBookLanguages, language]
    updateField('preferredBookLanguages', next)
  }

  const handleSave = async (event: FormEvent) => {
    event.preventDefault()
    if (!selectedMemberId || !canEdit) return
    if (!hasValidAge(form.minimumAge) || !hasValidAge(form.maximumAge)) {
      setError('invalidAge')
      return
    }
    setSaving(true)
    setSaved(false)
    setError(null)
    try {
      const profile = await updateMemberRecommendationProfile(selectedMemberId, toPayload(form, isProfileOwner))
      setForm(toForm(profile))
      setSaved(true)
    } catch {
      setError('saveFailed')
    } finally {
      setSaving(false)
    }
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle>{t.profile.title}</CardTitle>
        <p className="text-sm leading-6 text-[var(--text-secondary)]">{t.profile.description}</p>
      </CardHeader>
      <CardContent className="grid gap-4 pt-0">
        {loadingMembers || loadingProfile ? <p className="text-sm text-[var(--text-tertiary)]">{t.profile.loading}</p> : null}
        {!loadingMembers && members.length === 0 && !error ? <p className="text-sm text-[var(--text-secondary)]">{t.profile.noMembers}</p> : null}
        {!loadingMembers && members.length === 0 && error ? <p role="alert" className="text-sm text-[var(--status-alert)]">{t.profile.errors[error]}</p> : null}
        {members.length > 0 ? (
          <form className="grid gap-4" onSubmit={event => void handleSave(event)}>
            {members.length > 1 ? (
              <label className={labelClassName} htmlFor="recommendation-member">
                {t.profile.member}
                <select id="recommendation-member" value={selectedMemberId} disabled={saving} onChange={event => setSelectedMemberId(event.target.value)} className={inputClassName}>
                  {members.map(member => <option key={member.memberId} value={member.memberId}>{member.displayName}</option>)}
                </select>
              </label>
            ) : <p className="text-sm font-semibold text-[var(--text-primary)]">{selectedMember?.displayName}</p>}

            {error && profileAccess === 'forbidden' ? <p role="alert" className="text-sm text-[var(--status-alert)]">{t.profile.errors[error]}</p> : null}
            {profileAccess !== 'forbidden' ? (
              <>
                <div className="grid grid-cols-2 gap-3">
                  <Field label={t.profile.minimumAge} id="minimum-reading-age" type="number" inputMode="numeric" min={0} step={1} value={form.minimumAge} disabled={!canEdit || loadingProfile} onChange={value => updateField('minimumAge', value)} />
                  <Field label={t.profile.maximumAge} id="maximum-reading-age" type="number" inputMode="numeric" min={0} step={1} value={form.maximumAge} disabled={!canEdit || loadingProfile} onChange={value => updateField('maximumAge', value)} />
                </div>
                <div className="grid gap-3">
                  <Field label={t.profile.favoriteAuthors} id="favorite-authors" value={form.favoriteAuthors} disabled={!canEdit || loadingProfile} onChange={value => updateField('favoriteAuthors', value)} />
                  <Field label={t.profile.excludedAuthors} id="excluded-authors" value={form.excludedAuthors} disabled={!canEdit || loadingProfile} onChange={value => updateField('excludedAuthors', value)} />
                  <Field label={t.profile.favoriteGenres} id="favorite-genres" value={form.favoriteGenres} disabled={!canEdit || loadingProfile} onChange={value => updateField('favoriteGenres', value)} />
                  <Field label={t.profile.excludedGenres} id="excluded-genres" value={form.excludedGenres} disabled={!canEdit || loadingProfile} onChange={value => updateField('excludedGenres', value)} />
                  <Field label={t.profile.favoriteStyles} id="favorite-styles" value={form.favoriteStyles} disabled={!canEdit || loadingProfile} onChange={value => updateField('favoriteStyles', value)} />
                  <Field label={t.profile.excludedStyles} id="excluded-styles" value={form.excludedStyles} disabled={!canEdit || loadingProfile} onChange={value => updateField('excludedStyles', value)} />
                </div>
                <fieldset className="grid gap-2">
                  <legend className={labelClassName}>{t.profile.bookLanguages}</legend>
                  <label className="flex items-center gap-2 text-sm text-[var(--text-primary)]"><input type="checkbox" checked={form.preferredBookLanguages.includes('English')} disabled={!canEdit || loadingProfile} onChange={() => toggleLanguage('English')} /> {t.profile.english}</label>
                  <label className="flex items-center gap-2 text-sm text-[var(--text-primary)]"><input type="checkbox" checked={form.preferredBookLanguages.includes('Chinese')} disabled={!canEdit || loadingProfile} onChange={() => toggleLanguage('Chinese')} /> {t.profile.chinese}</label>
                </fieldset>
                {isProfileOwner ? <Field label={t.profile.notes} id="preference-notes" value={form.preferenceNotes} disabled={!canEdit || loadingProfile} onChange={value => updateField('preferenceNotes', value)} multiline /> : null}
                <label className={labelClassName} htmlFor="profile-visibility">
                  {t.profile.visibility}
                  <select id="profile-visibility" aria-label={t.profile.visibility} value={form.profileVisibility} disabled={!canEdit || loadingProfile} onChange={event => updateField('profileVisibility', event.target.value as ProfileFormState['profileVisibility'])} className={inputClassName}>
                    <option value="Family">{t.profile.visibleToFamily}</option>
                    <option value="Private">{t.profile.visibleToMember}</option>
                  </select>
                </label>
                <label className="flex items-center gap-2 text-sm text-[var(--text-primary)]"><input type="checkbox" checked={form.useInFamilyRecommendations} disabled={!canEdit || loadingProfile} onChange={event => updateField('useInFamilyRecommendations', event.target.checked)} /> {t.profile.useInFamily}</label>
                {isProfileOwner ? <label className="flex items-center gap-2 text-sm text-[var(--text-primary)]"><input type="checkbox" checked={form.usePrivateNotesInFamilyRecommendations} disabled={!canEdit || loadingProfile} onChange={event => updateField('usePrivateNotesInFamilyRecommendations', event.target.checked)} /> {t.profile.useNotesInFamily}</label> : null}
                {canEdit ? <Button type="submit" disabled={saving || loadingProfile}>{saving ? t.profile.saving : t.profile.save}</Button> : <p className="text-sm text-[var(--text-secondary)]">{t.profile.readOnly}</p>}
              </>
            ) : null}
            {saved ? <p role="status" className="text-sm text-[var(--text-secondary)]">{t.profile.saved}</p> : null}
            {error && profileAccess !== 'forbidden' ? <p role="alert" className="text-sm text-[var(--status-alert)]">{t.profile.errors[error]}</p> : null}
          </form>
        ) : null}
      </CardContent>
    </Card>
  )
}
