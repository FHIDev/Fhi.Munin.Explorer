category: Notes for hosts
- **Send the Munin team your server's outgoing address before going live, and before it changes.** All of a host's
  signed-out readers count as one caller, with 120 calls a minute, unless Munin has the address on its list. The README
  says more under «The host's outgoing address». (Fhi.Metadata-l9l2n.260)
- **A 404 on a read that Munin always answers is written to the log, once per route until the host restarts.** This holds
  for the seven reads named below, not for downloads, sharing or the ids of a hit list, which fail as before. The line is an
  `Error` from `Fhi.Munin.Explorer.Client.MuninExplorerClient`: the route may be closed in that environment,
  Munin may be older than the package, or `ApiBaseUrl` may have a wrong path. The components' own lines about a failed
  load come each time, as before. Code of your own gets an `HttpRequestException` there instead of an empty answer, from
  `SearchVariablesAsync`, `GetFiltersAsync`, `GetKilderAsync`, `GetKildePropertyMetadataAsync`, `SearchMeshTermsAsync` and
  `GetMyListsAsync`; `GetConditionFieldsAsync` is logged too, and still answers empty. (Fhi.Metadata-l9l2n.260)
- **Let `GetTokenAsync` return `null` when there is no token, rather than throw.** On a public call an exception from it
  is now logged as an `Error` from `Fhi.Munin.Explorer.Client.BearerTokenHandler`; on a call for the reader's own lists
  the component logs it, as before. Give it a time limit of its own as well, well below the 30 seconds a call to Munin
  has in all (only a download has longer): a provider that is still waiting then stops the search too.
  The call ends there also when the provider ignores its cancellation token, but not when it blocks the thread instead of
  awaiting. (Fhi.Metadata-l9l2n.260)
