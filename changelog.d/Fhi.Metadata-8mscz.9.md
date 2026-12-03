category: Fixed
- **An imported list's notice no longer says that a variable already on the list was not found.** Munin reports a
  repeated row whose note or desired data differs with the status `duplicate`, new as `ListImportStatuses.Duplicate`.
  The notice now says that the variable is already on the list and shows what the row held. Such rows are left out of
  the heading's count, and the advice to search by name is not given for them.
