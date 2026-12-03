category: Fixed
- **An imported list's notice no longer says that a variable already on the list was not found.** This is for a Munin
  with Fhi.Metadata-9huq2.39, which gives a repeated row the status `duplicate` when its note or desired data differs
  from the first such row's, or a field of it was left off. `ListImportStatuses.Duplicate` is new. The notice says that
  the variable is already on the list, shows the note and the desired-data text Munin kept, and says when some of the
  desired data may be missing. Such rows are left out of the heading's count, and the advice to search by name is not
  given for them. `VariableList.ImportNotFoundCount` and `ListImportReport.NotFound` include the `duplicate` rows, so a
  host that shows either as «not found» reads the report and filters on `Status`.
