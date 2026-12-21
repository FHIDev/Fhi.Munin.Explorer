// Median CI seconds per axe state, all widths, from the shard logs of five runs on 2026-10-22/23. scan-shard.mjs packs
// the shards by them (Fhi.Metadata-w6v38); a state missing here costs DEFAULT_SECONDS, and shard 1 is charged
// REFLOW_SECONDS for the 320px reflow, PICKER_OFF_SECONDS for the code-picker-off pass, BROWSER_LIST_SECONDS for the
// browser-list pass and LIST_PICKER_SECONDS for the list-picker pass it alone runs. Remeasure when one moves.
// 29 s was measured with six reflow states; list-import-notice made seven, so one state's share more until remeasured.
export const REFLOW_SECONDS = 34;
// The host restart and list-row-picker-off at three widths: 10.5 s in #747's shard 1 (Fhi.Metadata-l9l2n.174), and
// variables-autofit-off at the default per state, not yet measured in CI (Fhi.Metadata-8mscz.3).
export const PICKER_OFF_SECONDS = 19;
// The same restart, list-browser-list and list-browser-list-share at three widths: not yet measured in CI, so the picker
// pass's figure for each state and the share's 3 s hold and 1 s settle (Fhi.Metadata-emsc0.3.12, Fhi.Metadata-emsc0.3.19).
export const BROWSER_LIST_SECONDS = 26;
// A padded stub, a host restart, list-picker-open at three widths and one 320px geometry run: not yet measured in CI, so
// the browser-list pass's figure for one state and a geometry run (Fhi.Metadata-9huq2.52).
export const LIST_PICKER_SECONDS = 20;
export const DEFAULT_SECONDS = 8;

export const stateSeconds = {
  'filters-node-icons-off': 138,
  'filters-level-lines': 112,
  'tree-populated': 12,
  'kilde-hierarchy-expanded': 10,
  'tree-empty-results': 10,
  'kilde-hierarchy-metadata': 10,
  'facet-cap': 10,
  'kilde-hierarchy-deep': 10,
  'kilde-hierarchy-collapsed': 9,
  'kilde-hierarchy-open': 9,
  'variable-statistics': 9,
  'variable-statistics-suppressed': 9,
  'kilde-stuckbar': 9,
  'variables-list': 9,
  'variable-stuckbar': 9,
  'tree-no-match': 8,
  'variable-detail': 8,
  'explorer-save-all-confirm': 8,
  'explorer-save-all-too-many': 8,
  'kilde-drilldown': 8,
  'kilder-list': 8,
  'tree-collapsed': 8,
  'explorer-tabs': 8,
  'kilder-expanded': 8,
  'kilde-hierarchy-error': 8,
  'list-row-notes': 8,
  'list-row-picker': 8,
  'variable-kilde-hierarchy': 8,
  'variable-kilde-hierarchy-icons-off': 8,
  'variables-facets': 8,
  'list-row-panel': 8,
  'variable-detail-about': 8,
  'kilde-facets': 8,
  'kilde-hierarchy-empty': 8,
  'explorer-saved-all': 8,
  'explorer-list-tab': 8,
  'kilde-facet-ticked': 8,
  'search-download-open': 7,
  'kilde-datasamling': 7,
  'kilde-delkilde': 7,
  'list-actions-and-columns': 7,
  'list-actions-menu': 7,
  'kilder-columns': 7,
  'list-download-and-columns': 7,
  'variables-filters-collapsed': 6,
  'kilder-filters-collapsed': 5,
};
