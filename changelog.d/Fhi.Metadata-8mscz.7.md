category: Fixed
- **A search pressed while the filters are still loading is run instead of dropped.** It waits for the request that is
  out, then runs; of several presses the last one wins. `SearchChanged` now carries the text that was searched for, so
  text typed but not submitted during the first load no longer reaches the host's address. A search
  also waits for the host's handlers for the search, filter or first load before it, so a handler that never completes
  holds every later search.
