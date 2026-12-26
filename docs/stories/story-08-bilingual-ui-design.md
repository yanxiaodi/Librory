# Story 08 Design: Bilingual UI

## Goal

Let each family member use Librory in English or Chinese, on every screen, without affecting the rest of the family.

## Scope

In scope:

- English and Simplified Chinese text for every screen, including errors, empty states, and accessibility labels
- A language choice in Settings that is saved to the member
- A language choice before sign-in, on the landing, login, and invitation pages
- Dates written the way the chosen language writes them
- Book summaries and subtitles returned in the member's language, with English as the fallback

Out of scope:

- Translating book titles, summaries, or anything a family member typed
- Traditional Chinese or a third language
- Which languages a member likes to read, which stays in the recommendation profile (Story 06)
- Technical details that the server adds to an error or a recognition warning

## Story Slice

This story covers the screens that exist today, including the library pages from Story 20. Later stories add their text in
both languages as part of their own work.

It replaces the first version of this design, which covered only API output. `LocalizedText` already chooses a value with an
English fallback, so this story connects it to the API.

## Recommended Approach

### Which language is shown

1. Signed in: the member's `preferredLanguage`.
2. Signed out: the language last used on this device.
3. First visit: the browser's language. Any Chinese variant gives Chinese, and everything else gives English.

The web app keeps the device language in a `librory_language` cookie (`en` or `zh`). It is a cookie rather than local
storage so that the API can read it when a first sign-in creates a member. The new member then starts in the language of
the login page.

Members who joined before this story are all saved as English, because nothing let them choose. They switch once in
Settings.

### Text in the web app

Each language is one typed object in `src/Librory.Web/src/i18n`. Chinese must have the same shape as English, so a missing
translation fails the build. Text with values in it is a function, which leaves plurals and word order to each language. Two
languages do not need a translation library.

Components keep an error's key in state, not its text, so a visible message changes when the language does.

## API Design

### `PUT /api/family/current/language`

Saves the signed-in member's own language. Unlike `PATCH /members/{memberId}`, it does not need an admin.

- Request: `preferredLanguage`, `0` for English or `1` for Chinese.
- Returns `204 No Content`, or a validation problem for a missing or unknown value.
- Returns `401 Unauthorized` when the caller is not an active member.

### Changed behavior

- `GET /api/family/current/book-copies/{bookCopyId}` returns `summary` and `subtitle` in the member's language, or in English
  when there is no Chinese value. Google Books supplies one value per book, so most books have no Chinese value yet.
- A first sign-in uses the `librory_language` cookie for the new member.
- Accepting an invitation that creates a member copies the language the account is using.

## UI Design

- Settings has a language list next to the style list. It applies at once and reports when it could not be saved.
- Signed-out pages show one button that names the other language in that language.
- Adding a placeholder member saves them with the admin's current language.
- Chinese headings are upright, because browsers can only slant Chinese characters artificially.
- The page's `lang` attribute follows the language, for screen readers and font choice.

## Testing

Add coverage for:

- saving a language as a non-admin, rejected values, and anonymous callers
- book details in Chinese and the English fallback
- the language of a member created by a first sign-in
- choosing a language from the member, the cookie, and the browser
- switching in Settings, and a failed save
- no missing or untranslated text between the two languages
- the signed-in pages in Chinese, in a real browser

## Dependencies

- Story 01 and Story 14 provide members and their `preferredLanguage`
- Story 09 provides the web shell and Settings

## Story Boundary

The story is done when a member can switch to Chinese, use every screen without meeting English interface text, and find
Chinese again after signing in on another device.
