category: Fixed
- **Two quick saves no longer make two lists.** A signed-in reader with no list who saved a second variable, or pressed
  «Lagre disse variablene», before the first save was answered got two lists with the same name, and the variables were
  split between them. The second save now waits and goes to the same list. A save pressed while the reader's lists were
  still being fetched made a new list for a reader who already had one; it now waits for them and goes to the reader's
  own list. If they can't be fetched, that save fails and says so. (Fhi.Metadata-l9l2n.257)
