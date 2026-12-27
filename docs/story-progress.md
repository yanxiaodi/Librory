# Story Progress Table

## Unfinished First

| Story | Title | Status | Code evidence | What is still missing |
| --- | --- | --- | --- | --- |
| 21 | Personalized Scan Recommendations | In progress | Slice 1 scores scanned books from saved preferences, with reasons in English and Chinese | Slice 2 (AI) is not started. Genre matches are limited by the broad Google Books categories |

## Already Implemented

| Story | Title | Status | Code evidence |
| --- | --- | --- | --- |
| 01 | Identity, Family, and Login | Done | Login/auth flow, family bootstrap, and tests are present |
| 02 | Core Book Domain Model | Done | Work/edition/copy domain and tests are present |
| 03 | Manual Book Intake | Done | `ManualBookIntakeRecorder` and tests are present |
| 04 | Shelf Scan Sessions | Done | `ScanSessionService`, scan endpoints, and tests are present |
| 04b | Candidate Correction | Done | `ScanCandidate.ApplyCorrection` and `ScanSession.CorrectCandidate` are present |
| 05 | Duplicate Detection | Done | Duplicate detection domain, scan review warnings, and tests are present |
| 06 | Recommendation Profiles | Done | Recommendation profile domain, API, and tests are present |
| 13 | Book Recognition Results Web / Job | Outdated | Recognition job docs still exist, but the active recognition workflow moved to Story 18 with Azure OpenAI vision extraction |
| 15 | Member Recommendation Profiles / Web | Done | Recommendation profile web UI and API are present |
| 16 | Scan Recommendation Context / Web | Done | Scan target selection and recommendation context are present |
| 17 | Document Intelligence OCR Migration | Superseded | OCR-based recognition was replaced by the MAF vision workflow in Story 18; OCR services and config were removed |
| 18 | MAF-Driven Book Recognition Workflow | Done | Vision agent extracts structured candidates via Microsoft Agent Framework; Google Books enrichment and title/author re-ranking are wired and tested |
| 09 | Frontend Shell and Theme Switching | Done | App shell, bottom navigation, four themes, and tests are present |
| 10 | API and Persistence Foundation | Done | API, EF Core, migrations, and integration tests are present |
| 11 | PostgreSQL Test Infrastructure | Done | PostgreSQL-backed test infrastructure is present |
| 12 | External Metadata Providers and Canonical Import | Done | External metadata import flow and tests are present |
| 14 | Family Membership and Invitations | Done | Family management, invitations, and acceptance are present |
| 19 | Scan-to-Purchase Flow | Done | JSONB metadata snapshots, provisional editions, atomic/idempotent purchase API, duplicate resolution, owner/purchaser tracking, continuation UI, and PostgreSQL-backed integration tests are present |
| 08 | Bilingual UI | Done | English and Chinese text for every screen, a saved language per member, localized book details, and tests are present |
| 07 | Wishlist | Done | Wishlist page, adding from search and scans, scan matches, removal, purchase into the library, and tests are present |
| 20 | Family Library Browser | Done | Library list, search, owner filter, sorting, detail page, saved covers, home numbers, and tests are present |

## How To Use

- Check the unfinished section first when deciding the next story.
- Use the code evidence column to verify the status against the repository, not just the story docs.
- If a story has code evidence but no delivery note, it is still treated as done here only when the code and tests are present.
- Scan-to-intake is already possible as separate steps: create a scan session, correct or resolve candidates, and record a manual intake.
- Recommendations use saved preferences only. AI recommendations are Story 21, slice 2.
