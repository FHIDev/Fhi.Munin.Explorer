category: Fixed
- **An own-list link to a list deleted elsewhere says «Fant ikke variabellisten» instead of opening it empty.** When the
  list was deleted in another tab or on another device after the reader's lists were read, the link opened an empty
  list. The view now says the list was not found, drops it from the list picker and goes back to the list it
  showed before, or the reader's first list. A list whose read fails keeps the id and offers the retry, as before.
