category: Fixed
- **A source's page shows every data collection the list of sources counts.** Before, a data collection an administrator
  had force-published without a visible variable was counted in the list but missing from the source's page. Now it is in
  the tree there, and says that it has no variables to show. It needs a Munin whose tree route takes
  `includeForcePublished`; an older one answers as before. The filter panel's tree is unchanged. A host with an
  `IMuninExplorerClient` of its own keeps building, and gets the earlier tree until it implements the new
  `GetKildeHierarchyAsync` overload. (Fhi.Metadata-l9l2n.277)
- **A data collection with no variables says so on a sub-source's page too.** Before, it stood in the list there with
  its name alone. (Fhi.Metadata-l9l2n.277)
