category: Notes for hosts
- **`MuninExplorer:Features:AutofitColumns` turns on the autofit result list, and it needs Stiler 0.1.223 or later.**
  With it on, the package writes three new class names: `munin-explorer-data-list__scroll` (the panel that scrolls),
  `munin-explorer-data-list__result--autofit` (the grid, with its column count in `--explorer-list-columns`) and
  `munin-explorer-data-list__panel` (the cell around an opened row's panel). Without rules for them the list keeps its
  old layout, with one more Tab stop once a result is shown; so it does in a browser without subgrid, container query units or `:has()`. With
  the flag on, the list is this grid from 768px up, where it is cards up to 1280px with the flag off, and the column
  header no longer sticks to the top. In the sample stylesheets an opened row is white now, as in Stiler, with the flag
  off too.
