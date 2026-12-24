category: Fixed
- **A route that Munin answers 404 on is shown as a failure, not as «nothing found».** This holds for the search, the
  filters, the list of kilder, MeSH terms and a reader's own lists. When the names of coded values can't be read, the
  codes are shown, as before. A single kilde, datasamling or variable that isn't there is still said not to be found.
  (Fhi.Metadata-l9l2n.260)
- **A token provider that throws no longer stops the public search.** The call goes on without a token. Calls for the
  reader's own lists fail, as before, and so does the search when the provider never answers.
  (Fhi.Metadata-l9l2n.260)
