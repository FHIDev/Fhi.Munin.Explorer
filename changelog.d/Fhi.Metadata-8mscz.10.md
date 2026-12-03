category: Fixed
- **A filter or a sort pressed after a search that failed runs that search, not the one before it.** The list, the
  search field and the host's address now say the same search. So they do when a host changes `Sort` after a list's
  «Vis variabelgruppe» failed, when a failed «Vis variabelgruppe» is retried with «Prøv igjen» (`SearchChanged` is
  raised once, with null, when the retry succeeds), and when the group already in force is pressed again after a
  failed search.
