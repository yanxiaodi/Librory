# Story Progress Table

## Unfinished First

| Story | Title | Status | Code evidence | What is still missing |
| --- | --- | --- | --- | --- |
| 20 | Family Library Browser | Designed | Purchases are saved as `BookCopy` records | No list, search, or detail screen; covers are not saved; home numbers are fixed at zero |
| 21 | Personalized Scan Recommendations | Designed | Profiles, target member, and a nullable `RecommendationScore` are present | Nothing calculates a score or reasons |
| 07 | Wishlist | API done | Wishlist domain, API, and tests are present | No wishlist screens in the web app |
| 08 | Localization-Aware Shaping | Domain only | `LocalizedText` is used for work summaries and edition subtitles | No localized API output, and the web UI is English only |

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
| 09 | Frontend Shell and Theme Switching | Done | App shell, bottom navigation, four themes, and tests are present; the Library page is still a placeholder |
| 10 | API and Persistence Foundation | Done | API, EF Core, migrations, and integration tests are present |
| 11 | PostgreSQL Test Infrastructure | Done | PostgreSQL-backed test infrastructure is present |
| 12 | External Metadata Providers and Canonical Import | Done | External metadata import flow and tests are present |
| 14 | Family Membership and Invitations | Done | Family management, invitations, and acceptance are present |
| 19 | Scan-to-Purchase Flow | Done | JSONB metadata snapshots, provisional editions, atomic/idempotent purchase API, duplicate resolution, owner/purchaser tracking, continuation UI, and PostgreSQL-backed integration tests are present |

## How To Use

- Check the unfinished section first when deciding the next story.
- Use the code evidence column to verify the status against the repository, not just the story docs.
- If a story has code evidence but no delivery note, it is still treated as done here only when the code and tests are present.
- Scan-to-intake is already possible as separate steps: create a scan session, correct or resolve candidates, and record a manual intake.
- AI recommendation work is represented by stories 06, 13, 15, and 16, but it is not a single end-to-end recommendation engine yet.
