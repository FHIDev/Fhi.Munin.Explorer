category: Notes for hosts
- **Keep `MuninExplorer:Features:ListPicker` off in this version.** Two faults are known: in Safari the button may not
  close the panel, and at very high zoom on a small window no lists show. A later version says when it is ready to turn
  on. (Fhi.Metadata-9huq2.89)
- **`MuninExplorer:Features:ListPicker` turns on the searchable «Velg liste», and it needs styling.** It writes eleven
  new names: `munin-explorer-list-picker`, `munin-explorer-list-picker__button`, `munin-explorer-list-picker__panel`,
  `munin-explorer-list-picker__heading`, `munin-explorer-list-picker__option`,
  `munin-explorer-list-picker__option--active`, `munin-explorer-list-picker__meta`, `munin-explorer-list-picker__tag`,
  and, for the full-height sheet the package's script makes of the panel below 480px,
  `munin-explorer-list-picker__panel--sheet`, `munin-explorer-list-picker__sheet-head` and
  `munin-explorer-list-picker__close`. Stiler has no rule for them yet (Fhi.Metadata-9huq2.83). Without one, the panel lies unboxed
  in the page and the option the arrow keys are on is not marked, which a keyboard reader cannot see. The README's
  class-name section says what each needs, the list's capped height with `overflow: auto` included. It keeps `munin-explorer.list-sort` and `munin-explorer.recent-lists` in the
  browser's local storage: the sort chosen, and the ids of the last three lists chosen, nothing else; both need the
  package's script module, and without it the picker works without them. Without the module, switching to another window
  or browser tab also closes the panel, and in Safari a press on its button held longer than 100 ms closes the panel
  and opens it again.
  (Fhi.Metadata-9huq2.52)
