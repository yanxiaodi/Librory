# Data Model

## Core Concept

Use a `Work -> Edition -> Copy` model.

## Implementation Status

This document describes the target model. These entities are not implemented yet: `PlatformAdmin`, `Author`, `Store`,
`ShelfLocation`, `PurchaseRecord`, and `Review`. Authors, stores, shelf locations, and purchase details are plain fields
on works and copies for now. The code also has entities for sign-in, invitations, and recognition
jobs that are not described here. See `src/Librory.Domain/Models` for the current model.

## Entities

### Family

Represents a household or shared library group.

In individual-user mode, a family can act as a singleton library owned by one user.

### Member

Represents a person in the family.

Each member can have a role such as `admin` or `member`.

### PlatformAdmin

Represents a system-level administrator for Librory.

This role is separate from family membership and supports platform operations rather than shopping flows.

### BookWork

The abstract literary work, such as a title and author combination.

### BookEdition

A specific edition of a work.

### BookCopy

The physical copy owned by the family.

### Author

Author identity and related works.

### Store

Purchase location such as a thrift store or charity shop.

### ShelfLocation

Physical storage location inside the home.

### PurchaseRecord

Purchase metadata such as price, date, store, and condition.

### Review

A review, note, or reading journal entry attached to a book.

### WishlistItem

A book the family wants to find later. It can keep a snapshot of the chosen metadata match, and it is deleted when the book is
bought.

### ScanSession

A temporary shelf scan result.

### RecommendationProfile

Rules and preferences for a child or family member, stored per member with age range and curated reading preferences.

Updates preserve existing values unless a new value is supplied, so partial edits do not wipe unrelated preferences.

### LocalizedText

Localized display text for a field such as title, summary, or genre labels.

## Relationship Summary

- A `Family` has many `Member` records.
- A `Family` owns many `BookCopy` records.
- A `Family` can also represent an individual-user singleton library.
- A `BookWork` can have many `BookEdition` records.
- A `BookEdition` can have many `BookCopy` records.
- A `BookCopy` belongs to one `Family` and one owning `Member`.
- A `BookCopy` can have many `Review` entries.
- A `BookCopy` can have one or more `PurchaseRecord` entries over time if needed for corrections.
- A `WishlistItem` can reference a `BookWork`, `BookEdition`, or fuzzy search result.
- A `ScanSession` stores temporary scan results and expires after a short retention window.
- A `ScanCandidate` can be corrected in place inside its session so manual review does not need to rebuild the whole session.
- A `ScanSession` has at most one `RecommendationJob`, which stores how well each candidate suits the target member and is
  deleted with the session.
- A localized book field may store English and Chinese variants side by side.
- A `Member` role controls invitation permissions and admin transfer.
- A `PlatformAdmin` role is separate from family membership and controls system-level operations.

## Localization Notes

- English is the primary content language.
- Chinese is a supported second language.
- Book metadata may need a language-aware display value for title, summary, and labels.
- `preferredLanguage` helps the UI choose which localized content to emphasize for a user or family member.

## Notes

- Keep the model flexible for uncertain matches.
- Store confidence and source metadata where data may be inferred.
- Separate factual book data from user-generated data.
