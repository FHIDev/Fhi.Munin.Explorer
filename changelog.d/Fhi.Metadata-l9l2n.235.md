category: Fixed
- **The code picker's search field keeps every letter on a slow connection.** On a large code list, typing fast in
  «Søk på kode eller navn» could lose letters on a Blazor Server host: the page wrote an older value back into the
  field while more keys were on the way. The field now takes what the reader typed as its value, and each code list's
  tab still shows its own search. (Fhi.Metadata-l9l2n.235)
