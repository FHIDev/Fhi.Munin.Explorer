category: Added
- **`VariableList` reads what Munin now says about each saved list's variables.** `HasEndedVariables` and
  `EndedVariableCount` say whether any of the list's variables has ended, and how many items have. Both are null when
  Munin does not say: an older Munin, or one rebuilding its catalogue. `KildeCodes` holds the codes of the kilder the
  variables come from. It is empty for an empty list and from an older Munin, and also when Munin could not read the
  kilder, so an empty value on a list with variables does not mean the list draws on no kilde. Nothing in the
  components shows them yet.
