category: Notes for hosts
- **After a search or the first load, a host handler that never completes now holds every later search, filter press
  and list group.** `VariableSearch` waits for the task of each handler it calls there (`SearchChanged`, `PageChanged`,
  `FilterChanged`, and the selection handlers when the open row is gone or its datasamling is settled) before it runs
  the next search, filter press or «Vis variabelgruppe». It already waited so after a filter press. Make sure those
  handlers complete. `SearchChanged` now carries the text that was searched for, not what the search field holds by then.
