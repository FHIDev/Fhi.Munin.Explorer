category: Notes for hosts
- **`MuninExplorer:Features:EndedVariablesSection` marks a list's ended variables and leaves them out of its count.**
  It reads `hasEndedVariables` and `endedVariableCount` from `GET /api/explorer/my/lists`; a Munin that sends neither,
  and Munin while it rebuilds its catalogue, leaves every list unmarked and fully counted. With the flag on, a variable
  saved from two datasamlinger counts twice and the header leaves out «(N rader)». The mark is text in the picker's
  option, so no stylesheet change is needed. (Fhi.Metadata-qfvb4.2)
