category: Fixed
- **A search pressed while the filters are still loading is run instead of dropped.** It waits for the request that is
  out, then runs; of several presses the last one wins. `SearchChanged` now carries the text that was searched for, so
  text typed but not submitted during the first load no longer reaches the host's address.
