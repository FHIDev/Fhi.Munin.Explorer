category: Notes for hosts
- **`MuninExplorer:Features:EndedVariablesSection` marks a list that holds ended variables and leaves them out of its
  count.** It reads `hasEndedVariables` and `endedVariableCount` from `GET /api/explorer/my/lists`; an older Munin, and
  Munin while it rebuilds its catalogue, send neither, and then every list is unmarked and counts every stored item. With
  the flag on, a removal from a list with ended variables reads the lists again, a variable saved from two datasamlinger
  counts twice, and the header leaves out «(N rader)». The mark is text in the picker's option, so no stylesheet change
  is needed. (Fhi.Metadata-qfvb4.2)
