category: Fixed
- **Back or Forward to an explorer-written address with an own-list link already used no longer rewrites it at once.** The
  explorer took the used `listeId` out of the address straight after arriving, and a reader who went Back and then
  Forward quickly could have the entry they reached overwritten with the one they left. For an address the explorer
  wrote itself, the id now leaves the address with the explorer's next write, when the reader next changes the view.
  (Fhi.Metadata-9huq2.66)
