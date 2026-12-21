category: Notes for hosts
- **`MuninExplorer:Features:ListPicker` can be turned on from this version.** The two faults the previous version named
  are fixed. The phone sheet owes one more rule: inside `munin-explorer-list-picker__panel--sheet`, a flex column with
  `overflow-y: auto`, the `[role="listbox"]` takes the height left (`flex: 1 0 auto; height: 0; max-height: none`) with
  a floor of two or three options (`min-height: 12rem` in the samples), so the list scrolls under the sheet's head and
  search and a short viewport scrolls the sheet. Stiler's rules for the picker are Fhi.Metadata-9huq2.83.
  (Fhi.Metadata-9huq2.89)
