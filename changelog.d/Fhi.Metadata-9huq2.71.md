category: Added
- **A delkilde has a page of its own in the kildeutforsker, behind `MuninExplorer:Features:DelkildePage`.** «Åpne» beside
  a delkilde in the kilde page's tree opens it, and `?delkilde=<id>` beside `?kilde=` links to it. It shows the delkilde's
  name and description, the same two in the other language under Metadata, its own fields, access and responsibility, «Søk
  om tilgang» from the kilde, and the delkilder and datasamlinger under it. «Arvet fra …» stands on lovverk, dataansvarlig,
  databehandler, grad av personidentifikasjon, validity and the public kilde fields that come from the kilde or a delkilde
  above. `DelkildeView`, `DelkildeDetail`, `KildeExplorer.DelkildeQueryKey` and `IMuninExplorerClient.GetDelkildeAsync` are
  new; the method has a default, so a client of your own still compiles.
