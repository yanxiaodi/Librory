# Story 20 Design: Family Library Browser

## Goal

Let any family member see, search, and open the books the family already owns. Purchases are saved today, but no screen
shows them again.

## Scope

In scope:

- A paged list of the family's book copies
- Search by title, author, ISBN, store, and shelf location
- Filter by owning member, and sort by purchase date, title, or author
- A book detail page with edition, purchase, and ownership information
- Keeping the cover image address when metadata is imported
- Real numbers on the home screen instead of the fixed zeros

Out of scope:

- Editing or removing a saved copy
- Adding a book by hand from the web app
- Search by genre or style, because works do not store them yet
- Hosting cover images ourselves
- Wishlist (Story 07) and recommendations (Story 21)

## Story Slice

This is the first story of the "after purchase" journey. It reads the copies that Stories 03 and 19 create and does not
change how they are created, apart from saving the cover address.

## Recommended Approach

Show one row per `BookCopy`, not per work. A family can own two copies of the same book with different owners and
locations, and both must be visible.

Filter, sort, and page in the database so the list stays fast as the library grows.

### Cover images

`BookEdition` gains an optional `CoverImageUrl`. Metadata import fills it from the provider thumbnail and stores it as
`https` so browsers do not block it.

Editions are shared between families and the address comes from the client, so two rules protect other families: only
Google Books image hosts are accepted, and reusing an existing edition leaves its cover unchanged.

Books saved before this story have no cover. The web app shows a placeholder for them.

## API Design

### `GET /api/family/current/book-copies`

| Query | Default | Meaning |
| --- | --- | --- |
| `search` | none | Case-insensitive partial match, at most 200 characters |
| `memberId` | none | Only copies owned by this member, including deactivated members |
| `sort` | `recent` | `recent`, `title`, or `author` |
| `page` | `1` | 1 to 1,000,000 |
| `pageSize` | `20` | 1 to 100 |

Returns `items`, `page`, `pageSize`, and `totalCount`. Invalid values return a validation problem. A `memberId` outside
the current family returns `404`.

`recent` orders by purchase date, newest first, with undated copies last. Every sort ends with the copy id so pages do
not overlap.

### `GET /api/family/current/book-copies/{bookCopyId}`

Keeps its current fields and adds title, subtitle, author, summary, cover, ISBN, format, publication year, provisional
state, and the names of the owner and purchaser. A copy from another family returns `404`.

### `GET /api/family/current/summary`

Returns `bookCount` and `recentScanCount`. Scan sessions are temporary, so the scan number counts only sessions that have
not expired.

## UI Design

- `/app/library` shows the search box, owner filter, sort, result count, list, and a "Load more" button.
- `/app/library/:bookCopyId` shows the detail page with a link back to the list.
- An empty library points to scanning a shelf. A search with no result says so and offers to clear the filters.
- Loading and error states are visible, and errors can be retried.
- Styles use theme variables so all four themes work.

## Testing

Add coverage for:

- list results limited to the current family
- search fields, including `%` and `_` treated as plain text
- member filter, sorting, paging, and validation
- detail fields and `404` for another family's copy
- summary counts, excluding expired scans
- cover saved on import and purchase, addresses on other hosts ignored, and shared editions left unchanged
- web list, search, filters, load more, detail, empty, and error states

## Dependencies

- Story 03 and Story 19 create the copies
- Story 12 provides the metadata, including the thumbnail address
- Story 14 provides the member list for the owner filter

## Story Boundary

The story is done when a purchased book can be found and opened from the Library tab. Editing a copy is a follow-up story.
