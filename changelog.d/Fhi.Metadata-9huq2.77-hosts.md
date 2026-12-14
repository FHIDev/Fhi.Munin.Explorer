category: Notes for hosts
- **`VariableList` now carries `HasEndedVariables`, `EndedVariableCount` and `KildeCodes` from `GET my/lists`, for a
  host that filters a reader's lists in its own pages.** The package draws the two ended fields only behind
  `MuninExplorer:Features:EndedVariablesSection`, and `KildeCodes` not at all. Read them through
  `IMuninExplorerClient.GetMyListsAsync`: `VariableListState.Lists` keeps them as of its last read, a list made since
  keeps Munin's answer to its creation (false, 0, empty), and an add or a removal there moves only `VariableCount`, except that with `EndedVariablesSection` on a removal from a list with ended variables reads the lists again. Null in the two ended fields means unknown, not
  none. An empty `KildeCodes` on a list with variables is not proof the list draws on no kilde: Munin sends null there
  when it cannot read the kilder, and the package reads that as empty. A host with its own `IMuninExplorerClient` must
  read that null as empty too. They need a Munin with Fhi.Metadata-9huq2.62 (Munin #7740); an older one leaves the
  ended fields null and `KildeCodes` empty.
