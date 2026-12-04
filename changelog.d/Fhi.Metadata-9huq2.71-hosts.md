category: Notes for hosts
- **`MuninExplorer:Features:DelkildePage` turns on the delkilde page, and it needs a Munin with `GET /api/explorer/delkilder/{id}`.**
  Off, the default, the explorers draw no link to it and make no request; a `DelkildeView` you mount yourself is not behind
  the flag. On, opening a kilde that has delkilder in the kildeutforsker reads the first one in its tree before its links are drawn, until Munin
  has served one in that circuit, because an older Munin answers 404 for every id. A 404 leaves that kilde without links,
  and that kilde is not asked again in the circuit. `?delkilde=` (an id) is the kildeutforsker's own key only with the flag
  on. The page uses the class names the datasamling and kilde pages already have, so no stylesheet needs a new rule. A host
  that mounts `KildeSearch`, `KildeView` or `KildeHierarchyView` itself passes `DelkildeHref`, and `KildeSearch` also takes
  `SelectedDelkildeId` and `DelkildeVariablesHref`.
