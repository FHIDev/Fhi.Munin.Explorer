category: Notes for hosts
- **A host with an `IMuninExplorerClient` of its own implements a new `GetKildeHierarchyAsync` overload to get every data
  collection in a source's tree.** It takes `includeForcePublished`, and sends it to Munin's tree route. It has a default
  body that answers as the method without it, so the host keeps building, and its readers get the earlier tree until it is
  implemented. A host that uses the package's own client has nothing to do. (Fhi.Metadata-l9l2n.277)
