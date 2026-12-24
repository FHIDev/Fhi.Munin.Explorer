category: Fixed
- **«Neste», sorting and page size work while the filter counts are still loading.** Before, a press then did nothing,
  for as long as the counts took. Now it is done when the counts have arrived. A new search or filter pressed meanwhile
  comes first, and the page is then not turned. (Fhi.Metadata-l9l2n.258)
- **Conditions in «Avansert søk» that are not used yet stay when the form is closed.** Before, opening it again threw them
  away. (Fhi.Metadata-l9l2n.258)
