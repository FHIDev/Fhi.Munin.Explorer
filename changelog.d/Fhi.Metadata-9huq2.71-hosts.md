category: Notes for hosts
- **`MuninExplorer:Features:DelkildePage` turns on the delkilde page, and it needs a Munin with `GET /api/explorer/delkilder/{id}`.**
  It is off by default, and off there is no link and no request. On, opening a kilde that has delkilder costs one extra
  read of the first one in its tree, until Munin has answered one in that circuit, because an older Munin answers 404 for
  every id. A 404 leaves that kilde without links. `?delkilde=` becomes the kildeutforsker's own key only with the flag on.
  The page uses the class names the datasamling and kilde pages already have, so no stylesheet needs a new rule.
