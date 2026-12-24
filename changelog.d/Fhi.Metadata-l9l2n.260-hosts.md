category: Notes for hosts
- **Send the Munin team your server's outgoing address before going live, and before it changes.** All of a host's
  signed-out readers count as one caller, with 120 calls a minute, unless Munin has the address on its list. The README
  says more under «The host's outgoing address». (Fhi.Metadata-l9l2n.260)
- **The log names a route that Munin answers 404 on, once per route until the host restarts.** It is an `Error` from
  `Fhi.Munin.Explorer.Client.MuninExplorerClient`: the route may be closed in that environment, Munin may be older than
  the package, or `ApiBaseUrl` may have a wrong path. The components' own lines about a failed load come each time, as before. Code of your own that calls `IMuninExplorerClient` now gets an
  `HttpRequestException` there instead of an empty answer; the fields for avansert søk are still answered empty.
  (Fhi.Metadata-l9l2n.260)
- **Let `GetTokenAsync` return `null` when there is no token, rather than throw.** An exception from it is now logged as
  an `Error` from `Fhi.Munin.Explorer.Client.BearerTokenHandler`. (Fhi.Metadata-l9l2n.260)
