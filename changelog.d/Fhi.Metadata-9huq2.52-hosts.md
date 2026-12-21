category: Notes for hosts
- **`MuninExplorer:Features:ListPicker` turns on the searchable «Velg liste», and it needs styling.** It writes eight
  new names: `munin-explorer-list-picker`, `munin-explorer-list-picker__button`, `munin-explorer-list-picker__panel`,
  `munin-explorer-list-picker__heading`, `munin-explorer-list-picker__option`,
  `munin-explorer-list-picker__option--active`, `munin-explorer-list-picker__meta` and `munin-explorer-list-picker__tag`. Stiler has no rule for them yet (Fhi.Metadata-9huq2.83). Without one, the panel lies unboxed
  in the page and the option the arrow keys are on is not marked, which a keyboard reader cannot see. The README's
  class-name section says what each needs, the list's capped height with `overflow: auto` included. It keeps `munin-explorer.list-sort` and `munin-explorer.recent-lists` in the
  browser's local storage: the sort chosen, and the ids of the last three lists chosen, nothing else; both need the
  package's script module, and without it the picker works without them. Without the module, switching to another window
  or browser tab also closes the panel, and in Safari or Firefox on macOS a press on its button held longer than
  100 ms closes the panel and opens it again.
  (Fhi.Metadata-9huq2.52)
