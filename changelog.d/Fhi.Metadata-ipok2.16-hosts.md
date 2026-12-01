category: Notes for hosts
- **`MuninExplorer:Features:MeshSearch` turns on the MeSH condition in avansert søk**, and only with
  `MuninExplorer:Features:AdvancedSearch` on as well. It needs a Munin that serves `GET api/explorer/mesh/search` and
  lists `mesh` under `GET api/explorer/variables/vilkar?felter=mesh` (FHIDev/Munin#7650); against an older Munin no
  `mesh` field is offered. It adds no class name. A host's own `IMuninExplorerClient` gets two new members with
  defaults that offer no MeSH field and no terms: `GetConditionFieldsAsync(optInFields, …)` and
  `SearchMeshTermsAsync`.
