category: Notes for hosts
- **A host handler that never completes now holds every later search, filter press and list group.** After a search or
  the first load, `VariableSearch` waits for the task of each handler it calls (`SearchChanged`, `PageChanged`,
  `FilterChanged`, and the two selection handlers when an open row is no longer in the list) before it runs the next
  search, filter press or «Vis variabelgruppe». It already waited so after a filter press. Make sure those handlers
  complete. `SearchChanged` now carries the text that was searched for, not what the search field holds by then.
