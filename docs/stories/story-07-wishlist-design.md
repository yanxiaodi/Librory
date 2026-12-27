# Story 07 Design: Wishlist

## Goal

Let a family keep a list of books it wants, recognize them on a shop shelf, and turn them into owned books once bought.

## Scope

In scope:

- A wishlist page in the web app, in English and Chinese
- Adding a book from a scan, from a metadata search, or by title only
- Showing which scanned books are already on the wishlist
- Removing an item
- Turning an item into an owned copy after buying the book

Out of scope:

- Wishes per member, priorities, and notes. The list is shared by the family
- Editing an item. Remove it and add it again
- Search, filters, and sorting
- Adding missing books from author pages, because there are no author pages yet
- Price tracking and shop links
- Confirming the edition of a book bought from the wishlist page. As before, only books bought from a scan offer that step

## Story Slice

The first slice delivered the domain entity and an API to list, create, and read items. This slice adds everything a
family needs to use the wishlist from the web app.

## Recommended Approach

Wishlist items stay separate from owned copies. An item is a wish, so it exists only until the book is bought or removed.
Buying creates a `BookCopy` and deletes the item in one transaction. There is no "bought" state to keep in step.

### What an item stores

An item keeps its title and author, plus an optional snapshot of the chosen metadata match. The snapshot gives the list a
cover and ISBN, and lets a later purchase create the same edition details as a scan purchase. It is not imported into the
shared `BookWork` and `BookEdition` catalog until the family buys the book.

### Same book rule

Two entries are the same book when their titles match, ignoring case, spaces, and punctuation, and their authors do not
conflict. Authors do not conflict when one is missing, or when all words of one appear in the other. "Dahl" matches "Roald
Dahl", and "Frank Herbert" matches "Frank Herbert, Brian Herbert". When several entries fit, the one that names the author wins.

- Adding a book that is already on the list returns the existing item. Details that the item
  does not have yet, such as its author or metadata, are saved on it.
- A scanned book is marked as "on your wishlist" when its first metadata match is the same book. The recognized title is
  compared only when there is no match, because the match is what gets bought.
  Nothing is marked when several entries fit equally well.
- Adding is serialized per family, so simultaneous requests for one book return the same item.

### Buying

There are two ways to buy, and both use the duplicate checks and the ownership rules of Story 19:

- From the wishlist page, with the owner and optional purchase details.
- From a scan. When the scanned book is shown as on the wishlist, the web app sends that item's id with the purchase, and the
  item is removed with it. The server removes it only when it is the same book as the edition that was
  saved, which can differ from the scanned text after a duplicate choice.

## API Design

All routes are under `/api/family/current` and return `404` for another family's data.

| Route | Behavior |
| --- | --- |
| `GET /wishlist` | Paged list, newest first |
| `POST /wishlist` | Adds a book. `201` for a new item, `200` with the existing item when the book is already listed |
| `GET /wishlist/{id}` | One item |
| `DELETE /wishlist/{id}` | Removes an item. `204` |
| `POST /wishlist/{id}/purchase` | Creates a copy and removes the item. `409` asks for duplicate confirmation |
| `GET /scan-sessions/{id}/wishlist-matches` | Pairs of scan candidate and wishlist item |
| `POST /scan-sessions/{id}/candidates/{id}/purchase` | Accepts an optional `wishlistItemId` to remove with the purchase |

Retrying a wishlist purchase that already succeeded returns `404`, because the item is gone. It never creates a second copy.

## UI Design

- The bottom navigation gets a Wishlist tab.
- `/app/wishlist` shows an add form, the number of items, the list, and a "Load more" button.
- The add form searches book metadata. The person picks a match, or adds the title they typed without details. The second
  option still works when the search fails.
- Each item has "I bought it" and "Remove". Removing asks for confirmation in place.
- "I bought it" opens a form with the owner and optional purchase details. A possible duplicate asks for the same decision as
  in a scan. After saving, a link opens the new book in the library.
- In scan results, each book that is not bought has an "Add to wishlist" button, or a note that it is already there.

## Testing

Add coverage for:

- the same book rule, including Chinese titles and titles without letters
- adding with and without metadata, adding twice, and length limits
- removing, and `404` for another family's item on every route
- buying: copy details, item removed, duplicate confirmation, inactive buyers, and a second attempt
- scan matches, and a scan purchase that removes the item
- web list, add, remove, buy, duplicate, empty, and error states
- the page in a real browser against the real API, in both languages

## Dependencies

- Story 12 provides metadata search and import
- Story 19 provides purchase and duplicate rules
- Story 20 shows the book after it is bought

## Story Boundary

The story is done when a family can add a book, see it marked on a later scan, buy it, and find it in the library.
