# Story 21 Design: Personalized Scan Recommendations

## Goal

Tell the user which scanned books suit the selected family member, and why, while they are still standing at the shelf.

Members can already save preferences (Stories 06 and 15) and scans already have a target member (Story 16), but nothing
calculates a recommendation.

## Scope

In scope:

- A background recommendation job for one scan session and one target member
- A score, a strength label, short reasons, and an age-fit result for each candidate
- Saving results so reopening the session restores them
- Showing recommendations separately from recognition quality and duplicate warnings
- An explicit "best match first" sort

Out of scope:

- Learning preferences automatically
- Combining several members into one recommendation
- Recommending books that are not in the scan
- Changing how recognition or duplicate detection works

## Story Slice

Deliver in two slices:

1. **Rules:** the job, storage, API, and UI, with scores from saved preferences. It works without AI settings.
2. **AI:** a model judges themes, style, age fit, and similar books or authors, and writes the reasons. Rules stay as
   constraints and as the fallback.

## Recommended Approach

Scan results appear first. Recommendations arrive later and are merged by candidate id, using the same job and polling
pattern as book recognition. A failed recommendation never blocks reviewing or buying.

Unlike recognition jobs, a recommendation job must recover when the API restarts while it is running. Give a running job
a lease that expires, so another attempt can pick it up, and mark it failed after a few attempts.

### Rules

- An excluded author, genre, or style caps the result at "weak".
- A clear age mismatch lowers the score.
- A favorite author, genre, or style, or a preferred language, raises it. Author is a supporting signal, not a
  requirement.
- Missing book data gives no signal for that rule. It is never treated as a mismatch.
- Owning the book does not change the score. The duplicate warning stays separate.

If the target member has no usable preferences, return no score and show a prompt to set them up.

### AI

Reuse the Microsoft Agent Framework and Azure OpenAI setup from Story 18, with structured output. Send book metadata and
the preferences needed for the task, without member or family names. Treat metadata text as data, not as instructions.
Check every returned candidate id and score before saving.

### Privacy

- Use another member's profile only under the access rules from Story 16. When a profile is not allowed, do not score
  with it.
- Send private notes to AI only when the profile owner has turned on `UsePrivateNotesInFamilyRecommendations`.
- Reasons must not quote or reveal private notes. If notes influenced a result shown to someone else, use a generic
  reason.

### Stale results

Save the candidate version, profile version, note-consent state, and model and prompt version with each result. Discard a
result when the candidate was changed, removed, or purchased, the profile or consent changed, or the session expired.

## API Design

- `POST /api/family/current/scan-sessions/{scanSessionId}/recommendations` starts a job, or returns the current one when
  nothing has changed.
- `GET` on the same path returns the job status and results by candidate id.
- Both return `404` for an expired session or another family's session.

`ScanCandidate.RecommendationScore` already exists, from 0 to 1. Candidate requests currently accept a score from the
client. This story removes that input so only the server can set it.

## UI Design

- Show a strength label (strong, possible, or weak) with one or two reasons, not a bare number.
- Show "Checking fit for ..." while the job runs, and keep every other action usable.
- Never reorder the list automatically once the user has started editing, removing, or buying. Sorting by best match is
  the user's choice.

## Testing

Add coverage for:

- each rule, missing data, and a member with no preferences
- profile access and private-note consent
- stale results after a correction, purchase, or profile change
- AI failure, invalid AI output, and missing AI settings falling back to rules
- a job interrupted by a restart being retried, then marked failed
- family isolation and expired sessions
- web polling, merging by candidate id, and stable order

## Dependencies

- Stories 06, 15, and 16 for preferences, access rules, and the target member
- Story 18 for the AI setup and job pattern
- Genre and style data for books. The metadata lookup does not request categories yet, so slice 1 must add them.

## Story Boundary

Slice 1 is done when a scan shows saved, explained recommendations without AI settings. The story is done when slice 2
adds AI reasoning with the privacy and fallback behavior above.
