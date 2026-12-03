category: Added
- **`DatasamlingDetail.MeshTags` carries the MeSH terms tagged on a datasamling**, as `MeshTerm` records, which
  `GET api/explorer/datasamling/{id}` has sent as `meshTags` since Munin #7646. It is empty when the datasamling has
  none, and against an API that predates the field. Contract only: no view draws it.
