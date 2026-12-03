// The saved list the stub marks imported, and its import report, for list-import-notice (Fhi.Metadata-9huq2.42). The
// second captured list, so the notice draws only once a state picks it and every other list state keeps its baseline.
export const IMPORTED_LIST_ID = '6c2a55d0-9e8b-4d77-b1a3-0f5e7c9a2b44';

// No break in it, so only the notice's own wrapping keeps it inside 320px.
export const LONG_IMPORT_CODE = 'V_HELSEDATA_GAMMEL_LISTE.EN_SVAERT_LANG_VARIABELKODE_UTEN_MELLOMROM_SOM_MAA_BRYTES_VED_SMAL_BREDDE';

// The first row of my-list-variables.json, which the notice names from the page since the report sends no code for it.
export const SKIPPED_ITEM = '5d0e2b71-94c3-4a8f-b1e6-7c2f9a3d4e15';
export const SKIPPED_ROW_NAME = 'Alder ved diagnose';
export const SKIPPED_VARIABLE = 'b7c1f4a2-5d38-4e6b-9c02-8a1e3f7d5b90';

/** The list summary fields an imported list carries, as Munin's GET my/lists sends them. */
export const importedSummary = { importedFrom: 'helsedata-legacy', importNotFoundCount: 3, importSkippedCount: 1, importReportDismissed: false };

/** GET my/lists/{id}/import-report: two rows that matched nothing, one duplicate, and one saved row whose note and codes were left off. */
export const importReport = {
  importedFrom: 'helsedata-legacy',
  importedAt: '2026-11-20T09:12:00+00:00',
  dismissed: false,
  notFound: [
    {
      entryId: 'e1a0c3f2-4b5d-4e6f-8a7b-9c0d1e2f3a41',
      index: 0,
      status: 'unknownVariable',
      variableCode: LONG_IMPORT_CODE,
      dataCollectionCode: null,
      notes: 'Trenger denne for oppfølging av kohorten fra 2019, helst med alle årganger.',
      desiredDataFreeText: null,
      skipped: [],
    },
    {
      entryId: 'e1a0c3f2-4b5d-4e6f-8a7b-9c0d1e2f3a42',
      index: 3,
      status: 'unknownDatasamling',
      variableCode: 'V_BDR.F2.ALDER_VED_DIAGNOSE',
      dataCollectionCode: 'K_BDR.OPPFOLGING',
      notes: null,
      desiredDataFreeText: 'Alder i hele år',
      skipped: ['notes'],
    },
    {
      entryId: 'e1a0c3f2-4b5d-4e6f-8a7b-9c0d1e2f3a43',
      index: 5,
      status: 'duplicate',
      variableCode: 'V_BDR.F1.ALDER_VED_DIAGNOSE',
      dataCollectionCode: null,
      notes: 'Bare for pasienter diagnostisert etter 2015.',
      desiredDataFreeText: null,
      skipped: ['desiredData'],
    },
  ],
  skipped: [
    { itemId: SKIPPED_ITEM, variabelId: SKIPPED_VARIABLE, variableCode: null, dataCollectionCode: null, fields: ['notes', 'codes'] },
  ],
};
