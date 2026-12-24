category: Fixed
- **«Neste», sorting and page size work while the filter counts are still loading.** Before, a press then did nothing,
  for as long as the counts took. Now it is done when the counts have arrived. A new search or filter pressed meanwhile
  comes first. The page is not turned when a search, a filter, an order or a page size is pressed as well, since each of
  them starts on page 1. Opening or closing a row after the press cancels it, so the row stays. (Fhi.Metadata-l9l2n.258)
- **A source opened from a row while the filter counts are loading stays open when they arrive.** Before, the row was
  fetched again then, and the source closed. (Fhi.Metadata-l9l2n.258)
- **Conditions in «Avansert søk» that are not used yet stay when the form is closed, or when their search fails.** Before,
  opening the form again threw them away. (Fhi.Metadata-l9l2n.258)
