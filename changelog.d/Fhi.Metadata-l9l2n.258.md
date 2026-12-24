category: Fixed
- **A list of sources that could not be loaded can be tried again.** Before, only loading the whole page again helped.
  The button stands under the sentence, as in the variable search, and rows the address names as open are opened when
  the list arrives. (Fhi.Metadata-l9l2n.258)
- **After «too many requests», the button to try again comes back.** For the list of sources and for a source's tree of
  data collections, the button is off for as long as the API asks for (from one second to one hour), or 30 seconds when
  it doesn't say, and can then be pressed. Before, the tree could not be fetched again without loading the page. Nothing
  is asked for by itself. (Fhi.Metadata-l9l2n.258)
