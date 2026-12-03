category: Fixed
- **A filter or a sort pressed after a search that failed runs that search, not the one before it.** The list, the
  search field and the host's address then say the same search. The same holds when a host changes `Sort` after a
  list's «Vis variabelgruppe» failed, and when a failed «Vis variabelgruppe» is retried with «Prøv igjen»:
  `SearchChanged` is raised once, with null, when the retry succeeds. Pressing the group already in force after a
  failed search for a term now fetches the group's rows and clears the search.
