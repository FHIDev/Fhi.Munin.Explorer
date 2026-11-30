category: Fixed
- **A `?listeId=` link opens a list the reader made after the explorer first read their lists.** The lists are read
  once per circuit, so a list made since, in another tab or on the host's form, was not among them, and the link said
  «Fant ikke variabellisten» for the reader's own list. When the id is not among the lists they are now read again,
  once per id. If that read fails, the view says the lists could not be fetched and offers «Prøv igjen», and the id
  stays in the address until the retry opens the list. An id that is still not among them says it was not found.
  (Fhi.Metadata-9huq2.65)
