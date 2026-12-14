category: Added
- **`VariableList` reads what Munin now says about each saved list's variables.** `HasEndedVariables` and
  `EndedVariableCount` say whether any of the list's variables has ended, and how many items have. Both are null when
  Munin does not say: an older Munin, or one rebuilding its catalogue. `KildeCodes` holds the codes of the kilder the
  variables come from, leaving out a kilde the explorer does not show. It is empty for an empty list, from an older
  Munin, while Munin rebuilds its catalogue and when it could not read the kilder, so an empty value on a list with
  variables does not mean the list draws on no kilde. The three are as of the last read of the lists, or for a list
  made since, as Munin answered its creation (false, 0, empty): an add or a removal in the package moves only
  `VariableCount`. The components show the two ended fields only behind `MuninExplorer:Features:EndedVariablesSection`,
  which also reads the lists again after a removal from a list with ended variables.
