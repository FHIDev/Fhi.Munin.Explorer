category: Notes for hosts
- **`listeId` in the address is now the explorer's: a host with a parameter of its own by that name must decline it.**
  The own-list link, `?listeId=<list id>`, works with no setting and has no `MuninExplorer:Features` key, so unlike
  what 2.24.0's note says of new features it is on once the package is updated. `VariableExplorer` reads the key. A
  value that is not a GUID is dropped from the address; any GUID is taken as a list id, so signed in the list tab
  opens, and once the reader's lists are read it says the list was not found when it is not one of them, and signed out
  the reader is asked to sign in unless a shared list is open. A host whose page already means something by `listeId`
  passes it in `DeclinedKeys`; the explorer then neither reads nor writes it, and leaves it in the address as it
  arrived. The id is the one `GET api/explorer/my/lists` gives the list; the README, under «What a host mounts», has
  the link format. Once the list is open or found missing the explorer drops `listeId` from the address; signed out it
  keeps it, so make sure the host's sign-in returns the reader to the address they came from.
  `ExplorerUrlState.QueryKeys` and `ScalarQueryKeys` now include `listeId` and `ExplorerUrlState.Parse` reads it, so a
  host that uses `ExplorerUrlState` itself and has a parameter of its own by that name needs to rename it.
