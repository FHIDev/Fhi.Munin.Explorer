category: Fixed
- **The tree on a source's page shows every data collection the list of sources counts.** Before, a data collection an
  administrator had force-published without a visible variable was in the list's count and in the page's own, but
  missing from the page's tree. Now it is in the tree, and says that it has no variables to show. It needs a Munin whose
  tree route takes `includeForcePublished`; an older one answers as before. The filter panel's tree is unchanged.
  (Fhi.Metadata-l9l2n.277)
- **A data collection with no variables says so on a sub-source's page too.** Before, it stood in the list there with
  its name alone. (Fhi.Metadata-l9l2n.277)
