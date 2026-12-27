# Librory API Reference

This page documents the HTTP API. In Development, the same endpoints can be browsed and called in Scalar at `/scalar`.

For front-end integration planning, see the [Frontend Integration Guide](./frontend-integration-guide.md).

## Quick Map

- Authentication: Google and Microsoft login plus logout
- Development: login, logout, and bootstrap
- Family: current family summary, family switching, members, and invitations
- Books: book work create and read
- Books: manual intake create, family library list and search, and book details
- Family: home screen numbers
- Recommendations: current member and per-member profile read and update, and scan recommendations
- Wishlist: paged list, create, fetch, remove, purchase, and scan matches
- Recognition: async book recognition job create and fetch
- Scan purchase: candidate metadata review, duplicate confirmation, and family-library copy creation

## Docs And Auth

- Scalar is enabled in development only.
- Protected endpoints use cookie authentication.
- Use `GET /auth/google/start` or `GET /auth/microsoft/start` for the real login flow, then reuse the authenticated cookie in Scalar with persistent auth enabled.
- Use `POST /dev/auth/login` or `POST /dev/bootstrap` in local development when you want to bypass provider sign-in.
- `POST /auth/logout` clears the app auth cookie and the external auth cookie.
- `POST /dev/auth/logout` clears the development auth cookie.

## Authentication

### `GET /auth/google/start`

Starts the Google sign-in flow.

Behavior:

- Redirects to the configured Google auth challenge.
- Returns to `/auth/google/callback` after the provider finishes the sign-in round trip.

### `GET /auth/google/callback`

Completes the Google sign-in flow.

Behavior:

- Exchanges the provider response for an external identity.
- Creates or resolves the linked member.
- Bootstraps the first singleton family and member on first login.
- Issues the app cookie and redirects to `/app/home`.
- Redirects to `/login?error=<code>` when sign-in is rejected; see [Sign-in errors](#sign-in-errors).

### `GET /auth/microsoft/start`

Starts the Microsoft sign-in flow.

Behavior:

- Redirects to the configured Microsoft auth challenge.
- Returns to `/auth/microsoft/callback` after the provider finishes the sign-in round trip.

### `GET /auth/microsoft/callback`

Completes the Microsoft sign-in flow.

Behavior:

- Exchanges the provider response for an external identity.
- Creates or resolves the linked member.
- Bootstraps the first singleton family and member on first login.
- Issues the app cookie and redirects to `/app/home`.
- Redirects to `/login?error=<code>` when sign-in is rejected; see [Sign-in errors](#sign-in-errors).

### Sign-in errors

| `error` | Meaning |
| --- | --- |
| `email_in_use` | Another account already uses this email. Accounts are not merged by email; the person signs in the original way and links the new provider |
| `no_active_family` | The account has no active family membership |
| `sign_in_failed` | Anything else; the API logs the exception |

### `GET /auth/google/link` and `GET /auth/microsoft/link`

Adds a provider as another way to sign in to the current account. Both, and their `/link/callback` endpoints, return
`401 Unauthorized` without a signed-in account.

After the provider round trip, the API redirects to `/app/settings?signInMethod=<outcome>`:

- `linked`: the provider now signs in to this account.
- `in_use`: the provider identity already belongs to another account. Nothing changes.
- `account_changed`: the signed-in account, provider, or purpose does not match the flow that was started. Nothing
  changes and the external cookie is cleared.
- `failed`: anything else; the API logs the exception.

### `GET /api/account/sign-in-methods`

Lists the providers linked to the current account, as an array of `{ "provider": 0, "email": "alice@example.com" }`.
`provider` is `0` for Google and `1` for Microsoft. Development identities have no account and get an empty array.

### `POST /auth/logout`

Clears the current authenticated session.

Behavior:

- Signs out the app cookie.
- Signs out the external auth cookie.
- Returns `204 No Content` on success.

## Development

### `POST /dev/auth/login`

Logs in a developer against a family and member context.

Request body:

```json
{
  "familyName": "Demo Family",
  "memberDisplayName": "Test Admin",
  "preferredLanguage": 0
}
```

Behavior:

- Creates the family if it does not already exist.
- Reuses the existing member when the same family name and member display name are used again.
- Signs the caller in with the current family and member claims.
- `preferredLanguage` uses the current enum mapping: `0 = English`, `1 = Chinese`.

Returns:

- `200 OK` with the created or reused family/member context.
- `400 Bad Request` when `familyName` or `memberDisplayName` is missing.

### `POST /dev/bootstrap`

Bootstraps the default local development identity.

Behavior:

- Uses the built-in `Demo Family` and `Demo Admin` values.
- Is idempotent for repeated local calls.
- Signs the caller in with the default dev identity.

Returns:

- `200 OK` with the default family/member context.
- `400 Bad Request` only if the internal bootstrap payload is invalid, which should not happen in normal use.

### `POST /dev/auth/logout`

Clears the current development auth cookie.

Behavior:

- Returns `204 No Content` on success.
- Makes subsequent protected requests unauthenticated until login runs again.

Returns:

- `204 No Content` on success.

## Family

### `GET /api/family/current`

Returns the current family summary for the signed-in member.

Response shape:

```json
{
  "familyId": "guid",
  "familyName": "Demo Family",
  "memberId": "guid",
  "memberDisplayName": "Test Admin",
  "memberRole": 1,
  "preferredLanguage": 0,
  "memberCount": 1,
  "bookCount": 0,
  "wishlistCount": 0
}
```

Notes:

- `/api/me` is no longer mapped.
- This route is the canonical current-family endpoint.
- `memberRole` uses the current enum mapping: `0 = Member`, `1 = Admin`.

Returns:

- `200 OK` with the family summary when authenticated.
- `401 Unauthorized` when no valid family context is present.

Every request checks the membership in the database. A member who was deactivated, or whose family no longer exists, gets
`401 Unauthorized` from every protected endpoint. Role and language changes apply to the next request, without a new
sign-in.

### `PUT /api/family/current/language`

Saves the signed-in member's own language. It does not need an admin.

- Request field: `preferredLanguage`, `0` for English or `1` for Chinese.
- Returns `204 No Content`.
- Returns a validation problem when the value is missing or unknown.
- Returns `401 Unauthorized` when the caller is not an active member.

### `GET /api/family/current/summary`

Returns the numbers for the home screen.

Returns:

- `200 OK` with `bookCount` and `recentScanCount`. The scan number counts sessions that have not expired.
- `401 Unauthorized` when the caller is not signed in.

### `GET /api/families`

Lists the families in which the signed-in account has an active membership.

Returns `200 OK` with an array of family summaries:

```json
[
  {
    "familyId": "guid",
    "familyName": "Demo Family",
    "memberId": "guid",
    "memberDisplayName": "Test Admin",
    "role": 1,
    "isActive": true
  }
]
```

This endpoint, the two below, and invitation acceptance need a linked user account. They return `401 Unauthorized` for
identities created by `/dev/auth/login` or `/dev/bootstrap`, which have none.

### `POST /api/families`

Creates a family with the signed-in account as its admin. It does not switch the current family.

- Request fields: `familyName`, `memberDisplayName`, and optional `preferredLanguage` (default `0`).
- Returns `201 Created` with the family summary.

### `POST /api/families/{familyId}/select`

Makes a family current by reissuing the auth cookie.

- Returns `200 OK` with the family summary.
- Returns `404 Not Found` when the account has no active membership in that family.

### Members

All paths are under `/api/family/current`. Every endpoint except the list requires an active admin and otherwise returns
`403 Forbidden`.

| Endpoint | Behavior |
| --- | --- |
| `GET /members` | Lists all members, including deactivated ones |
| `POST /members` | Creates a member from `displayName` and optional `preferredLanguage`; returns `201 Created` |
| `PATCH /members/{memberId}` | Updates any of `displayName`, `preferredLanguage`, and `role`; omitted or `null` fields are kept |
| `POST /members/{memberId}/deactivate` | Deactivates the member |
| `POST /members/{memberId}/reactivate` | Reactivates the member |

Member shape:

```json
{
  "memberId": "guid",
  "displayName": "Test Admin",
  "role": 1,
  "preferredLanguage": 0,
  "isActive": true,
  "hasAccount": true,
  "hasRecommendationProfile": false,
  "recommendationProfileVisibility": null,
  "canUseForFamilyRecommendations": false
}
```

A family must keep at least one active admin. Demoting or deactivating the last one returns `409 Conflict` and changes
nothing.

Only `GET /members` fills in the three recommendation fields. The other endpoints return their default values. Unknown
members return `404 Not Found`.

### Family invitations

All paths are under `/api/family/current` and require an active admin.

| Endpoint | Behavior |
| --- | --- |
| `GET /invitations` | Lists invitations, newest first |
| `POST /invitations` | Invites `email`, optionally linked to an existing account-less member through `targetMemberId` |
| `POST /members/{memberId}/invitation` | Same as above, with the target member taken from the path |
| `POST /invitations/{invitationId}/resend` | Replaces a pending invitation with a new link |
| `POST /invitations/{invitationId}/revoke` | Revokes a pending invitation |

- Invitations expire after 7 days. A new invitation supersedes pending ones for the same email in the same family.
- Librory does not send email. Create and resend return a relative `invitationUrl`, which the admin shares. It is `null`
  in every other response because only a hash of the token is stored.
- `status` is `0` Pending, `1` Accepted, `2` Expired, `3` Revoked, `4` Superseded.
- Resending or revoking an invitation that is no longer pending returns `409 Conflict`.

### `GET /api/family-invitations/{token}`

Previews an invitation. This endpoint is anonymous.

- Returns `200 OK` with `id`, `familyName`, `email`, `targetMemberId`, and `expiresAt`.
- Returns `404 Not Found` for an unknown token and `409 Conflict` when the invitation is no longer pending.

### `POST /api/family-invitations/{token}/accept`

Joins the family with the signed-in account. It does not switch the current family.

- Returns `200 OK` with the family summary.
- Returns `403 Forbidden` when the account email differs from the invited email.
- Returns `404 Not Found` for an unknown token.
- Returns `409 Conflict` when the invitation is no longer pending or the target member already has another account.

## Books

### `POST /api/book-works`

Creates a book work.

Behavior:

- Returns a work without editions when no edition details are supplied.
- Creates an edition only when at least one of `isbn`, `format`, or `publicationYear` is present.

Returns:

- `201 Created` with the persisted work and its editions.
- `400 Bad Request` when the title is blank.

### `GET /api/book-works/{bookWorkId}`

Returns a single work with its editions.

Returns:

- `200 OK` with the work payload.
- `404 Not Found` when the work id does not exist.

### `POST /api/family/current/book-copies`

Creates a book copy for the current family using a resolved edition.

Behavior:

- Attaches the copy to the current signed-in member.
- Accepts optional purchase metadata and intake notes.
- Returns the duplicate warning summary alongside the created copy.

Returns:

- `201 Created` with the created copy payload and duplicate summary.
- `400 Bad Request` when the intake data is invalid.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the referenced edition does not exist.

### `GET /api/family/current/book-copies`

Returns a paged list of the current family's book copies.

Query parameters:

- `search` is optional, at most 200 characters, and matches part of the title, author, ISBN, store, or shelf location
- `memberId` is optional and keeps only copies owned by that member
- `sort` is `recent` (default), `title`, or `author`
- `page` defaults to `1` and must stay between `1` and `1000000`
- `pageSize` defaults to `20` and must stay between `1` and `100`

Returns:

- `200 OK` with `items`, `page`, `pageSize`, and `totalCount`.
- `400 Bad Request` when a query parameter is invalid.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when `memberId` is not a member of the current family.

### `GET /api/family/current/book-copies/{bookCopyId}`

Returns a single book copy for the current family, with its title, author, summary, cover, edition, and the names of its
owner and purchaser. `summary` and `subtitle` are in the signed-in member's language when a translation is stored, and in
English otherwise.

Returns:

- `200 OK` with the copy payload.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the copy does not exist for the current family.

## Metadata

### `GET /api/book-metadata/search`

Searches external book metadata by title.

Query parameters:

- `title` is required
- `language` is optional and passes through to the metadata provider
- `maxResults` defaults to `10` and must stay between `1` and `40`

Behavior:

- Searches the configured metadata provider for matching books.
- Returns normalized book metadata instead of raw provider JSON.
- Uses the provider result order as the default relevance order.

Returns:

- `200 OK` with normalized search results.
- `400 Bad Request` when `title` is missing or `maxResults` is invalid.

### `POST /api/book-metadata/import`

Imports one normalized external metadata candidate into the canonical catalog.

Authentication:

- requires sign-in

Request body:

- `candidate.source` is required
- `candidate.sourceId` is required
- `candidate.title` is required
- `candidate.subtitle`, `candidate.authors`, `candidate.publisher`, `candidate.publishedDate`, `candidate.language`, `candidate.description`, `candidate.isbn10`, `candidate.isbn13`, `candidate.thumbnailUrl`, `candidate.infoUrl`, and `candidate.categories` are optional
- `candidate.authors` may be empty, but any blank string entries are rejected

Behavior:

- Accepts a single normalized candidate inside `BookMetadataImportRequest`.
- Reuses an existing canonical edition when the preferred ISBN matches an existing edition exactly.
- Creates a new `BookWork` and an optional first `BookEdition` when no exact ISBN match exists.
- Preserves source and capture provenance on imported metadata fields.
- Stops at canonical catalog creation and does not create import sessions.

Returns:

- `201 Created` when the import created a new canonical work.
- `200 OK` when the import reused an existing canonical work.
- `400 Bad Request` when required candidate fields are missing.
- `401 Unauthorized` when the caller is not signed in.

## Recognition

### `POST /api/book-recognition-jobs`

Creates an async book recognition job from an uploaded image.

Behavior:

- Accepts a single multipart file field named `photo`.
- Stores the uploaded image temporarily.
- Creates a job immediately and returns its id.
- The job runs in the background until candidates are ready.
- A job interrupted by a server restart starts again, at most 3 attempts in total. After a normal shutdown it is queued at once; after a crash it waits until its 3-minute lease expires. When no attempts are left, the job fails.
- An attempt that takes longer than 2.5 minutes fails.

Returns:

- `202 Accepted` with the queued job payload.
- `400 Bad Request` when the upload is missing, unsupported, or too large.
- `401 Unauthorized` when the caller is not signed in.

### `GET /api/book-recognition-jobs/{jobId}`

Returns the current state of a recognition job for the current family.

Behavior:

- Returns the job status and any completed candidates.
- Preserves partial results when metadata lookup fails for some candidates.

Returns:

- `200 OK` with the job payload.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the job does not exist for the current family.

## Recommendations

### `GET /api/family/current/recommendation-profile`

Returns the current member's recommendation profile when one exists.

Returns:

- `200 OK` with the profile payload.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the current member has not created a recommendation profile yet.

### `PUT /api/family/current/recommendation-profile`

Creates or updates the current member's recommendation profile.

Behavior:

- Creates the profile when it does not already exist.
- Preserves existing values when fields are omitted.
- An explicit `null` clears ages, lists, and `preferenceNotes`. For `profileVisibility`, `useInFamilyRecommendations`, and `usePrivateNotesInFamilyRecommendations`, `null` preserves the existing value.
- Lets the domain continue enforcing age-range validation and preference normalization.

Returns:

- `200 OK` with the saved profile payload.
- `400 Bad Request` when the profile data is invalid.
- `401 Unauthorized` when the caller is not signed in.

### `GET /api/family/current/members/{memberId}/recommendation-profile`

Returns the profile of an active family member.

- Private profiles are visible only to their owner and to active admins; other callers get `403 Forbidden`.
- `preferenceNotes` and `usePrivateNotesInFamilyRecommendations` are `null` unless the caller owns the profile.
- Returns `404 Not Found` when the member is inactive or unknown, or has no profile.

### `PUT /api/family/current/members/{memberId}/recommendation-profile`

Creates or updates a member's profile, with the same body and update rules as the current-member endpoint.

- Requires the profile owner or an active admin; other callers get `403 Forbidden`.
- An admin who sends `preferenceNotes` or `usePrivateNotesInFamilyRecommendations` for someone else gets `403 Forbidden`.

## Scan Sessions

### `POST /api/family/current/scan-sessions`

Creates a temporary scan session for the current family.

Behavior:

- Requires `recognitionJobId`, the ID of a recognition job created by the current family. The server takes the shelf photo path from that job; clients cannot supply a path.
- Accepts optional recognized candidates.
- Accepts an optional `targetMemberId`; when omitted, the current family member is selected.
- Candidate entries may include nullable `detectedLanguage` using the enum mapping `0 = English`, `1 = Chinese`.
- Accepts an optional retention window in days.
- Stores the selected target, profile availability/use flags, and temporary language context for later review.
- A different active member requires an administrator caller or a family-visible, enabled recommendation profile. A missing profile does not block the current member's scan.
- Mixed-language scans keep each candidate's detected language and expose no dominant language; unknown language remains nullable.

Returns:

- `201 Created` with the persisted session payload.
- The response includes `targetMemberId`, `targetMemberDisplayName`, `targetProfileAvailable`, `targetProfileUsed`, `inferredLanguage`, and `hasMixedLanguages`. `inferredLanguage` and candidate `detectedLanguage` use the enum mapping `0 = English`, `1 = Chinese`; `null` means unknown or no dominant language.
- Profile notes and other private profile fields are never returned by scan endpoints.
- `400 Bad Request` when required fields are missing, invalid, or the target member is not eligible.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the recognition job does not exist or belongs to another family.

### `POST /api/family/current/scan-sessions/uploads`

Uploads a shelf photo and creates a scan session for it.

- Send `multipart/form-data` with the image in the `photo` field.
- Accepts JPEG, PNG, WebP, HEIC, and HEIF, up to 10 MB.
- Does not start recognition. To recognize books, send the photo to `POST /api/book-recognition-jobs` instead.

Returns:

- `201 Created` with the scan session payload.
- `400 Bad Request` when the photo is missing, too large, or not a supported type.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the current family no longer exists.

### `GET /api/family/current/scan-sessions/latest`

Returns the family's most recent unexpired scan session, or `404 Not Found` when there is none.

### `GET /api/family/current/scan-sessions/{scanSessionId}`

Returns a temporary scan session for the current family.

Behavior:

- Returns the stored scan session and its candidates.
- Treats expired sessions as not found.

Returns:

- `200 OK` with the persisted session payload.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the session does not exist, belongs to another family, or has expired.

### `PUT /api/family/current/scan-sessions/{scanSessionId}/candidates/{candidateId}`

Corrects a single scan candidate in place.

Behavior:

- Updates the matching candidate without resetting the rest of the session.
- Reuses the same correction fields as the candidate creation shape.
- Returns the full updated session after the correction is saved.

Returns:

- `200 OK` with the updated session payload.
- `400 Bad Request` when the correction data is invalid.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the session or candidate does not exist for the current family.

### `POST /api/family/current/scan-sessions/{scanSessionId}/recommendations`

Starts scoring the pending candidates against the target member's saved preferences. Returns the current results instead
when nothing has changed. A failed job starts again.

Returns the same payload and status codes as the `GET` endpoint below.

### `GET /api/family/current/scan-sessions/{scanSessionId}/recommendations`

Returns the recommendation status and results. Poll it while `status` is `1`.

```json
{
  "status": 2,
  "results": [
    {
      "candidateId": "7a3f3a0e-0d5c-4a43-9d0b-0f8c5f0f1a11",
      "score": 0.75,
      "strength": 2,
      "ageFit": 0,
      "reasons": [{ "code": 5, "value": "Fantasy" }],
      "explanation": { "english": "A girl with magic powers.", "chinese": "主角是一个有魔力的女孩。" }
    }
  ]
}
```

- `status`: `0` not started or outdated, `1` running, `2` ready, `3` failed, `4` the target member has no usable
  preferences, `5` the target member does not share their profile with the caller.
- `score` is from 0 to 1. `strength`: `0` weak, `1` possible, `2` strong. Both are `null` when nothing about the book
  relates to the preferences.
- `ageFit`: `0` unknown, `1` fits, `2` for younger readers, `3` for older readers.
- `reasons` has up to two entries. `code`: `0` excluded author, `1` excluded genre, `2` excluded style, `3` for younger
  readers, `4` for older readers, `5` favorite genre, `6` favorite style, `7` favorite author, `8` preferred language,
  `9` age fits, `10` based on all preferences. `value` is the matching author, genre, or style, and is `null` for the other codes.
- `explanation` is a sentence that AI wrote. It is `null` without AI, for excluded books, and for other family members when
  AI used the profile owner's private notes.
- While `status` is `1`, results from the rules can already be present. AI may change them.
- Results whose book or preferences have changed are left out, and so are purchased books.

Returns:

- `200 OK` with the payload.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the session does not exist, belongs to another family, or has expired.

### `POST /api/family/current/scan-sessions/{scanSessionId}/candidates/{candidateId}/purchase`

Purchases one pending candidate into the current family's library.

Request highlights:

- `purchaseRequestId` is a client-generated stable idempotency key.
- `ownerMemberId` may be any member of the current family, including a deactivated member.
- `selectedMetadata` contains the normalized provider/manual match; manual fallback may use `manualTitle` and `manualAuthor`.
- `duplicateResolution` is `1 = existing edition`, `2 = same work/new edition`, or `3 = new work/edition`.
- `duplicateStatus` must be `2 = ConfirmedDuplicate` when the server reports a duplicate. A no-duplicate result is automatically saved as `1 = ConfirmedUnique`.
- Purchase time defaults to the current UTC time and optional store, price, condition, shelf location, and intake notes are accepted. Purchase location is not part of this endpoint.
- `wishlistItemId` is optional. The wishlist item is removed together with the purchase. It is ignored when it no longer exists, belongs to another family, or is a different book from the saved edition.

Behavior:

- The authenticated active member is recorded as `purchasedByMemberId`; the client cannot supply it.
- Metadata import, duplicate evaluation, copy creation, and candidate purchase-state update share one PostgreSQL transaction.
- A candidate moves from `Pending` to `Purchased` once and remains read-only in the session. A different request for an already purchased candidate is rejected; replaying the same request returns the existing copy.
- Missing version information creates an explicit provisional edition rather than an editionless copy.

Returns:

- `201 Created` with the copy, canonical work, edition, duplicate status, provisional flag, and replay flag.
- `409 Conflict` with duplicate matches when an explicit duplicate decision is required.
- `400 Bad Request` for an already purchased candidate, invalid metadata, or invalid resolution data.
- `401 Unauthorized` when the caller is not an active family member.
- `404 Not Found` when the session, candidate, owner, or selected canonical resource is outside the current family scope.

### `PUT /api/family/current/book-editions/{bookEditionId}/version`

Confirms the version metadata for a provisional edition created by a purchase.

Request body:

```json
{
  "isbn": "9780441013593",
  "format": "Paperback",
  "publicationYear": 1965
}
```

Behavior:

- Requires an authenticated active member of the current family.
- The edition must still be provisional and linked to a purchased scan candidate owned by the current family.
- At least one version field is required when the provisional edition has no existing version data.
- `isbn` is limited to 32 characters, `format` to 64 characters, and `publicationYear` must be between 1000 and 9999.
- A serializable transaction protects the one-time provisional-to-confirmed update.

Returns:

- `200 OK` with the updated edition payload and `isProvisional: false`.
- `400 Bad Request` when the request or version fields are invalid.
- `401 Unauthorized` when the caller is not an active family member.
- `404 Not Found` when the edition is missing, already confirmed, outside the current family's purchased scan flow, or shared with another family.
- `409 Conflict` when concurrent version confirmation loses a serialization or concurrency race.

### `POST /api/family/current/scan-sessions/{scanSessionId}/candidates/{candidateId}/resolve`

Promotes a scan candidate into canonical book catalog data.

Behavior:

- Creates a canonical `BookWork` from the candidate data.
- Creates the first edition when edition details are supplied.
- Removes the candidate from the temporary scan session after successful promotion.

Returns:

- `201 Created` with the canonical book work payload.
- `400 Bad Request` when the resolution data is invalid.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the session or candidate does not exist for the current family.

### `DELETE /api/family/current/scan-sessions/{scanSessionId}/candidates/{candidateId}`

Discards a scan candidate from the temporary session without promoting it.

Behavior:

- Removes the candidate from the scan session.
- Leaves the canonical catalog untouched.

Returns:

- `204 No Content` on success.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the session or candidate does not exist for the current family.

## Wishlist

### `GET /api/family/current/wishlist`

Returns a paged wishlist for the current family.

Query parameters:

- `page` defaults to `1`
- `pageSize` defaults to `20`
- `pageSize` must stay between `1` and `100`

Response shape:

```json
{
  "items": [],
  "page": 1,
  "pageSize": 20,
  "totalCount": 0
}
```

Behavior:

- Items are ordered by newest first.
- Each item has `wishlistItemId`, `bookWorkId`, `bookEditionId`, `title`, `author`, `coverImageUrl`, `isbn`, `publicationYear`,
  and `createdAt`. Cover, ISBN, and year come from the saved metadata and can be `null`.
- The response includes the current page, the page size, and the total matching item count.
- Use `page` and `pageSize` to page through large family wishlists without loading the full result set.

Returns:

- `200 OK` with the current page of items.
- `400 Bad Request` when `page` is less than `1` or `pageSize` is outside `1..100`.
- `401 Unauthorized` when the caller is not signed in.

### `POST /api/family/current/wishlist`

Adds a book to the current family's wishlist.

Behavior:

- Accepts `metadata`, a match from the metadata search, or a `title` with an optional `author`. The title and authors in
  `metadata` replace the ones in the request.
- Accepts optional work and edition references.
- A book is already on the list when the titles match, ignoring case, spaces, and punctuation, and the authors do not
  conflict. The existing item is returned, also for simultaneous requests, and an author, metadata, or links that it does not have yet are saved on it.
- Titles and authors can have at most 300 characters.
- Returns `400` when the requested work/edition combination is invalid.

Returns:

- `201 Created` with the new wishlist item.
- `200 OK` with the existing item when the book is already on the wishlist.
- `400 Bad Request` when the title is missing, a field is invalid, or the requested work/edition combination is invalid.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the referenced work or edition does not exist.

### `GET /api/family/current/wishlist/{wishlistItemId}`

Returns a single wishlist item for the current family.

Returns:

- `200 OK` with the wishlist item payload.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the item does not exist for the current family.

### `DELETE /api/family/current/wishlist/{wishlistItemId}`

Removes an item from the wishlist.

Returns:

- `204 No Content` on success.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the item does not exist for the current family.

### `POST /api/family/current/wishlist/{wishlistItemId}/purchase`

Creates a copy in the family library and removes the wishlist item in one transaction.

Behavior:

- `ownerMemberId` is required and must belong to the current family. The signed-in member is saved as the purchaser.
- `condition`, `purchaseStore`, `purchasePrice`, `shelfLocation`, `purchasedAt`, and `intakeNotes` are optional. `purchasedAt`
  defaults to now.
- Duplicates use the same `duplicateResolution`, `duplicateStatus`, `existingBookEditionId`, and `existingBookWorkId` fields as a
  scan purchase.
- Repeating a purchase that succeeded returns `404`, because the item is gone. It does not create a second copy.

Returns:

- `201 Created` with the book copy. `Location` points to the book copy.
- `400 Bad Request` when a field is invalid.
- `401 Unauthorized` when the caller is not signed in or is not active.
- `404 Not Found` when the item or the owner does not exist for the current family.
- `409 Conflict` with the matching copies when the family may already own the book. The item stays on the wishlist.
- `503 Service Unavailable` when the database stayed busy. The request can be repeated.

### `GET /api/family/current/scan-sessions/{scanSessionId}/wishlist-matches`

Returns the scanned books that are on the wishlist and not bought yet, as a list of `candidateId`, `wishlistItemId`, and the
item's `title`. It compares the first metadata match, or the recognized title when there is no match. A book that
fits several items equally well is left out.

Returns:

- `200 OK` with the matches, or an empty list.
- `401 Unauthorized` when the caller is not signed in.
- `404 Not Found` when the scan session does not exist for the current family or has expired.

## Pending API Slices

These backend story slices still need dedicated API work before the frontend can rely on them directly:

- `story-12` External metadata providers and canonical import

Planned capabilities for that slice:

- lookup by ISBN
- canonical import or promotion of confirmed external metadata
- provider selection when multiple metadata sources are enabled
