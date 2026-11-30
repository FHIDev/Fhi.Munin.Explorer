category: Fixed
- **A `?listeId=` link opens a list the reader made after the explorer first read their lists.** The lists are read
  once per circuit, so a list made since, in another tab or on the host's form, was not among them, and the link said
  «Fant ikke variabellisten» for the reader's own list. When the id is not among the lists, the lists alone are now
  read once more for that link before it is said to be not found. If that read fails, the view says «Kunne ikke hente
  listen nå» and offers «Prøv igjen», which reads them again, and the id stays in the address until the list opens or is
  found missing.
  (Fhi.Metadata-9huq2.65)
