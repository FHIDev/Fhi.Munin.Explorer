category: Notes for hosts
- **`MuninExplorer:Features:ListPicker` turns on the searchable «Velg liste», and it needs styling.** It writes eight
  new names: `munin-explorer-list-picker`, with `__button`, `__panel`, `__heading`, `__option`, `__option--active`,
  `__meta` and `__tag`. Stiler has no rule for them yet (Fhi.Metadata-9huq2.83). Without one, the panel lies unboxed
  in the page and the option the arrow keys are on is not marked, which a keyboard reader cannot see. The README's
  class-name section says what each needs. It keeps `munin-explorer.list-sort` and `munin-explorer.recent-lists` in the
  browser's local storage: the sort chosen, and the ids of the last three lists chosen, nothing else.
  (Fhi.Metadata-9huq2.52)
