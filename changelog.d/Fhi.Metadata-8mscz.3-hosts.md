category: Notes for hosts
- **`MuninExplorer:Features:AutofitColumns` turns on the autofit result list, and it needs a Stiler that styles it.**
  With it on, the package writes three new class names: `munin-explorer-data-list__scroll` (the panel that scrolls),
  `munin-explorer-data-list__result--autofit` (the grid, with its column count in `--explorer-list-columns`) and
  `munin-explorer-data-list__panel` (the cell around an opened row's panel). Without rules for them the list keeps its
  old layout, with one more Tab stop.
