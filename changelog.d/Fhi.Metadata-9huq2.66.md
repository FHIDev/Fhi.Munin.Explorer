category: Fixed
- **Back or Forward to an explorer-written address with an own-list link already used no longer rewrites it at once.** The
  explorer took the used `listeId` out of the address straight after arriving, and a reader who went Back and then
  Forward quickly could have the entry they reached overwritten with the one they left. For an address the explorer
  wrote itself, the id now stays in that history entry until the explorer next rewrites it, with a search, a filter, a
  sort or a page change; opening a variable adds a new entry and leaves that one as it is.
  (Fhi.Metadata-9huq2.66)
