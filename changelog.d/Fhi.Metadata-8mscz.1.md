category: Fixed
- **An own-list link no longer opens a list deleted elsewhere as an empty list.** When the list was deleted in another
  tab or on another device after the reader's lists were read, the link opened it empty. When its page read now finds
  it gone, the view says «Fant ikke variabellisten», drops it from the list picker and goes back to the list it showed
  before, or the reader's first list. A list already on screen with its rows keeps them until its page is read again,
  as before. A list whose read fails keeps the id and offers the retry, as before.
