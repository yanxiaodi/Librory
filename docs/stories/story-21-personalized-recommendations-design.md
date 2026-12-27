# Story 21 Design: Personalized Scan Recommendations

## Goal

Tell the user which scanned books suit the selected family member, and why, while they are still standing at the shelf.

Members can already save preferences (Stories 06 and 15) and scans already have a target member (Story 16). This story
uses both to recommend books.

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
a lease that expires, so another attempt can pick it up, and mark it failed after a few attempts. An attempt that lost its
lease cannot save its result.

Each scan session has one job, which is queued again when its results are outdated. Results are stored with the job, not
on the candidate, so there is one place to update and check.

### Rules

Every book starts at 0.5. From 0.7 it is "strong", from 0.4 "possible", and below that "weak".

- An excluded author, genre, or style caps the result at "weak".
- A clear age mismatch lowers the score.
- A favorite author, genre, or style, or a preferred language, raises it. Author is a supporting signal, not a
  requirement.
- Missing book data gives no signal for that rule. It is never treated as a mismatch.
- When no rule applies, the book has no score. The app says that it found no link to the preferences.
- Owning the book does not change the score. The duplicate warning stays separate.

Genres, styles, and the intended reader come from the categories of the candidate's first metadata match. Google Books
often returns only a broad category such as "Juvenile Fiction", so many books have no genre signal without AI. Only
children's and young adult categories say anything about age, and an older reader is never a mismatch for a young adult
book. Members type genres and styles freely, so the rules accept common English and Chinese names.

### Languages

Each reason is stored as a code and, where needed, a value such as the genre or author. The web app turns it into
English or Chinese text, so one saved result works for every reader.

If the target member has no usable preferences, return no score and show a prompt to set them up.

### AI

AI uses the Microsoft Agent Framework and Azure OpenAI setup from Story 18, with structured output. For each book it
returns:

- the member's own genre and style preferences that describe the book, which fills the gaps in Google Books categories
- the youngest and oldest suitable reader
- how well the book fits, from 0 to 1
- one short reason in both English and Chinese, so one saved result works for every reader

The rules then score the book with the added genres, styles, and ages. The final score is the average of the rules and the
AI fit, or the AI fit alone when no rule applies. An exclusion still caps the result at "weak" and hides the AI reason. An
age mismatch keeps the result below "strong".

The rules are saved first and shown while AI works. If AI fails, times out, or leaves out a book, the rules stay and the
result is marked provisional. Opening the scan again asks AI once more, but not within 10 minutes. Finished results are
reused, so correcting one book does not ask AI about the others.

Metadata text is data, not instructions. Unknown book ids, unknown genres, impossible ages, scores outside 0 to 1, and
reasons without both languages are ignored. A book whose values are all invalid counts as left out, so AI is asked again.
An empty answer means that AI cannot judge the book, and is final.

### Privacy

- Use another member's profile only under the access rules from Story 16. When a profile is not allowed, do not score
  with it. Check this again for each reader, because the whole family can open a scan.
- Send AI the book data and the preferences, but no member or family names and no ids.
- Send private notes to AI only when the profile owner has turned on `SendPrivateNotesToAi`.
  Choices made before the setting mentioned AI do not count. The setting has a new name and column,
  so neither saved choices nor requests from an old page carry over. The owner must opt in again.
- AI is told not to quote private notes, but that is not a guarantee. When notes were sent, only the profile owner sees the
  AI reason. Others see the coded reasons, or a generic one.

### Stale results

Save a fingerprint with each result: a hash of the rules version and of all preferences and book data that the rules read.
Return a result only when its fingerprint still matches and the book is still in the scan and not purchased. With AI, the
fingerprint also covers the title and description, the notes that AI may use, and the model and prompt version.

## API Design

- `POST /api/family/current/scan-sessions/{scanSessionId}/recommendations` starts a job, or returns the current one when
  nothing has changed.
- `GET` on the same path returns the status and the results by candidate id. The status also says when the target member
  has no usable preferences or does not share them.
- Both return `404` for an expired session or another family's session.

Slice 1 removes `ScanCandidate.RecommendationScore` and the matching request and response fields. They let the client
supply a score, and nothing used them.

## UI Design

- Show a strength label (strong, possible, or weak) with one or two reasons, not a bare number.
- Show "Checking fit for ..." while the job runs, and keep every other action usable.
- Never reorder the list automatically. "Best match first" sorts once when the user selects it.
- Hide a book's result while its title is being corrected, and when another metadata match is selected.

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
- Story 08 for English and Chinese text
- Book categories, which slice 1 adds to the metadata lookup. Scans saved earlier have none.

## Story Boundary

Slice 1 shows saved, explained recommendations without AI settings. Slice 2 adds AI reasoning with the privacy and
fallback behavior above.
