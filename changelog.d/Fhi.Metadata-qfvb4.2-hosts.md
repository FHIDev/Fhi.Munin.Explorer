category: Notes for hosts
- **`MuninExplorer:Features:EndedVariablesSection` puts a list's ended variables in a section of their own, marks the
  list in the picker and leaves them out of its count and download.** It needs a Munin with Munin #7908 (an older one
  ignores `?ended` and `excludeEnded`, so the section and the table both show every entry): it reads
  `hasEndedVariables` and `endedVariableCount` from `GET /api/explorer/my/lists`, pages the section with `?ended=true`
  and the table with `?ended=false`, and exports with `excludeEnded: true`. An older Munin, and Munin while it rebuilds
  its catalogue, send no ended fields, and then every list is unmarked and counts every stored item. With the flag on, a
  removal from a list with ended variables reads the lists again, a variable saved from two datasamlinger counts twice,
  and the header leaves out «(N rader)». `IMuninExplorerClient` gains `GetMyListVariablesAsync(id, ended, …)` and
  `ExportMyListAsync(id, explorerPageUrl, excludeEnded, …)`, each with a default body: a host's own client without them
  draws no section, keeps the ended variables in the table and exports them. The section uses the table's own classes,
  so no stylesheet change is needed. (Fhi.Metadata-qfvb4.2)
