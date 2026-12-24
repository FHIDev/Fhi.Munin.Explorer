category: Notes for hosts
- **Keep `MuninExplorer:Features:ListPicker` off in this version too: no Stiler version styles the picker yet.** The two
  faults the previous version named are fixed, but without rules for the picker the panel lies unboxed in the page on a
  desktop, and the option the arrow keys are on is not marked. A later version says which Stiler version to use. For a
  host that writes its own rules, the phone sheet owes one more: inside `munin-explorer-list-picker__panel--sheet`, a
  flex column with `overflow-y: auto`, the `[role="listbox"]` takes the height left (`flex: 1 0 auto; height: 0;
  max-height: none`) with a floor of two or three options (`min-height: 12rem` in the samples), so the list scrolls
  under the sheet's head and search and a short viewport scrolls the sheet.
