// The API the accessibility scan reads, served from the contract-drift fixtures.
//
// runa.munin.skytest.fhi.no is geo-filtered: Norwegian traffic is admitted and a GitHub runner is
// not (#127). A scan pointed there renders an empty shell, and axe reports no violations in a page
// with nothing on it — which is what this gate did until Fhi.Metadata-wr31i.
//
// The fixtures are reused rather than copied: one set for a human to re-capture when a drift
// report asks for it, instead of a second set here that nothing would ever look at again.
//
// They are not one snapshot: filters.json reports 46037 variables where variables.json holds
// 18289, and its facet counts are that catalogue's. Nothing here reads a captured count back out
// (the save-all states make up their own), and re-capturing the corpus together is its own job.
//
// Usage:  node scripts/axe-stub-api.mjs <port>
import { createServer } from 'node:http';
import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join } from 'node:path';
import {
  TREE_SEARCH, EMPTY_SEARCH, LONG_NAME_SEARCH, LONG_NAME, SAVE_ALL_SEARCH, SAVE_ALL_CONFIRM_SEARCH, SHARED_NAME_SEARCH,
  SHARED_NAME, SHARED_LONG_CODE, treeFilters,
} from './tree-fixture.mjs';
import * as detailTree from './hierarchy-fixture.mjs';
import * as statisticsFixture from './statistics-fixture.mjs';
import { REFUSED_VARIABLE } from './carry-over-fixture.mjs';
import { QUOTA_LIST_NAME } from './list-quota-fixture.mjs';
import { FAILING_SHARE_CODE } from './shared-list-fixture.mjs';
import {
  IMPORTED_LIST_ID, importedSummary, importReport, SKIPPED_ITEM, SKIPPED_ROW_NAME, SKIPPED_VARIABLE,
} from './list-import-fixture.mjs';

const port = Number(process.argv[2]);
const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const fixtures = join(root, 'test', 'Fhi.Munin.Explorer.Tests', 'Testdata');

if (!Number.isInteger(port) || port <= 0) {
  console.error('usage: node axe-stub-api.mjs <port>');
  process.exit(2);
}

// One entry per route the explorer calls, longest first so `variables/{id}` cannot swallow
// `variables/{id}/timeline`. The literal is the one route with no fixture, and it answers with
// what the client would have fallen back to anyway: an empty vocabulary.
const routes = [
  [/^\/api\/explorer\/kilder\/b37d66c3-d2a4-4e58-b13e-12f96d38e9f3$/, 'kilde-med-delkilder.json'],
  [/^\/api\/explorer\/variables\/[^/]+\/kodeverk\/[^/]+\/[^/]+\/codes$/, 'kodeverk-codes.json'],
  [/^\/api\/explorer\/variables\/[^/]+\/timeline$/, 'timeline.json'],
  [/^\/api\/explorer\/variables\/vilkar$/, 'vilkar.json'],
  [/^\/api\/explorer\/variables\/[^/]+$/, 'variable.json'],
  [/^\/api\/explorer\/variables$/, 'variables.json'],
  [/^\/api\/explorer\/filters$/, 'filters.json'],
  [/^\/api\/explorer\/kilder\/egenskaper$/, '[]'],
  [/^\/api\/explorer\/kilder\/[^/]+\/hierarchy$/, 'hierarchy.json'],
  [/^\/api\/explorer\/kilder\/[^/]+$/, 'kilde.json'],
  [/^\/api\/explorer\/kilder$/, 'kilder.json'],
  [/^\/api\/explorer\/datasamling\/[^/]+$/, 'datasamling.json'],
  [/^\/api\/explorer\/my\/lists\/[^/]+\/variables$/, 'my-list-variables.json'],
  [/^\/api\/explorer\/my\/lists$/, 'my-lists.json'],
];

// Read at startup: a renamed fixture should stop the stub here, where the message is about a
// missing file, rather than per request as a 404 the page renders as an empty panel.
const bodies = new Map();
for (const [pattern, source] of routes) {
  bodies.set(pattern, source.startsWith('[') ? source : readFileSync(join(fixtures, source), 'utf8'));
}

// The hierarchy capture belongs to Tromsø, which the short list capture omits. Make that source
// reachable without relabelling another source's hierarchy or changing the captured JSON files.
const study = JSON.parse(readFileSync(join(fixtures, 'kilde-med-delkilder.json'), 'utf8'));
const listRoute = routes.find(([, source]) => source === 'kilder.json')[0];
const countCollections = node => node.datasamlinger.length +
  (node.delkilder ?? node.children ?? []).reduce((count, child) => count + countCollections(child), 0);
// The capture predates the share columns, so every row would draw the dash. The widest a share can
// be and a measured nought go on the first two; the rest keep the dash (Fhi.Metadata-l9l2n.98).
const shares = [{ andelKodeverk: 100, andelStatistikk: 100 }, { andelKodeverk: 0, andelStatistikk: 0 }];
bodies.set(listRoute, JSON.stringify([
  ...JSON.parse(bodies.get(listRoute)).map((kilde, i) => ({ ...shares[i], ...kilde })),
  { ...study, navn: study.preferredTerm, aktiv: true, harVariabelbeskrivelse: study.totalVariables > 0,
    datasamlingCount: countCollections(study), delkildeCount: study.delkilder.length },
]));

// No captured kilde or datasamling carries a «Variabelreferanse», so no scan would draw its dash
// cell or its sentence. One list row with no variables gets one, and so do the two detail captures;
// the address is long on purpose, for the narrow widths (Fhi.Metadata-ot99a.2).
const VARIABLE_REFERENCE = 'https://eksempel.no/dokumentasjon/variabler/en-lang-adresse-som-maa-brytes-ved-smal-bredde';
const referenced = body => ({ ...body, additionalProperties: { ...body.additionalProperties, Variabelreferanse: VARIABLE_REFERENCE } });
const listed = JSON.parse(bodies.get(listRoute));
bodies.set(listRoute, JSON.stringify([...listed, referenced({
  ...listed[0], id: '8dee8189-0e2d-4e6d-9362-e0bf8ede8d95', navn: 'Variabler beskrevet utenfor', code: 'K_UTENFOR',
  kortNavn: 'UTENFOR', totalVariables: 0, datasamlingCount: 0, delkildeCount: 0, harVariabelbeskrivelse: false,
})]));
for (const source of ['kilde.json', 'datasamling.json']) {
  const route = routes.find(([, one]) => one === source)[0];
  bodies.set(route, JSON.stringify(referenced(JSON.parse(bodies.get(route)))));
}

// Ten databehandlere more, so that facet is long enough to get its search field in the kildeutforsker; set only by the
// gate that types into it (Fhi.Metadata-l9l2n.255).
if (process.env.STUB_LONG_FACET === '1') {
  const places = ['Agder', 'Finnmark', 'Innlandet', 'Møre', 'Nordland', 'Telemark', 'Trøndelag', 'Vestfold', 'Vestland', 'Østfold'];
  bodies.set(listRoute, JSON.stringify([...JSON.parse(bodies.get(listRoute)), ...places.map((place, i) => ({
    ...listed[0], id: `00000000-0000-4000-9000-${String(i + 1).padStart(12, '0')}`, code: `K_EKSEMPEL${i + 1}`,
    kortNavn: `EKS${i + 1}`, navn: `Eksempelregister ${place}`, databehandler: `Eksempelsykehuset ${place} HF`,
  }))]));
}

// No kilde in the captured catalogue carries biobank, the one kildetype the Kilde facet draws a
// badge for, so a verbatim payload renders that markup nowhere and a scan reports no violations in
// what is not there - the finding this whole stub exists for. One row is retyped, its facet with it.
const filtersRoute = routes.find(([, source]) => source === 'filters.json')?.[0];
const filters = filtersRoute === undefined ? undefined : JSON.parse(bodies.get(filtersRoute));
const badged = new Map([['MS', ['biobank', 'Biobank']]]);

// The same re-capture the check below is about can drop the fixture outright or rename the arrays
// in it. Said here, or it arrives as a TypeError out of a stub whose caller only sees axe time out.
if (!Array.isArray(filters?.kilder) || !Array.isArray(filters?.kildeTyper)) {
  console.error('stub: filters.json is missing, or carries neither kilder nor kildeTyper');
  process.exit(2);
}

const retyped = filters.kilder.filter(one => badged.has(one.kortNavn));

// Loud here rather than as a state timing out later: a re-capture that drops or renames one of
// these would leave the badge off every page, which is the silence the note above is about.
if (retyped.length !== badged.size) {
  console.error(`stub: filters.json holds ${retyped.length} of the ${badged.size} kilder the badge states need`);
  process.exit(2);
}

for (const kilde of retyped) {
  const was = filters.kildeTyper.find(type => type.value === kilde.kildeType);
  if (was !== undefined) {
    was.count -= kilde.count;
  }
  const [value, displayName] = badged.get(kilde.kortNavn);
  kilde.kildeType = value;

  // Added to the facet the value already has rather than beside it: a re-capture where the
  // catalogue has grown one would otherwise put two headings for one kildetype in the panel.
  const facet = filters.kildeTyper.find(type => type.value === value);
  if (facet === undefined) {
    filters.kildeTyper.push({ value, displayName, count: kilde.count });
  } else {
    facet.count += kilde.count;
  }
}

// The symmetric case to the merge above: a kildetype whose only kilde was retyped away would stay
// as a heading with no rows under it, a shape the real API never serves and the scan would measure.
filters.kildeTyper = filters.kildeTyper.filter(type => type.count > 0);
filters.kildeTyper.sort((a, b) => a.displayName.localeCompare(b.displayName, 'nb'));
bodies.set(filtersRoute, JSON.stringify(filters));

// A code is one unbroken word, so it decides the reflow width — and no captured code is
// longer than 23 characters, where the catalogue's longest is 41. Lengthened in the detail payload and in the row
// the list serves first, which is the panel, the whole-variable page and the count. (ofg1h)
const longCode = 'V_LMR.VARE_ADMINISTRASJONSVEI_BESKRIVELSE';
const detailRoute = routes.find(([, source]) => source === 'variable.json')[0];
const detail = JSON.parse(bodies.get(detailRoute));

// The field and not only the payload: a re-capture that renames `code` would otherwise have this
// add a property nothing reads, and every state would measure a short code and pass.
if (typeof detail.code !== 'string') {
  console.error('stub: variable.json carries no code to lengthen');
  process.exit(2);
}

detail.code = longCode;
// And its kilde, so the drill-in opens hierarchy-fixture.mjs's tree and not a captured kilde's.
detail.kildeId = detailTree.VARIABLE_KILDE;
bodies.set(detailRoute, JSON.stringify(detail));

const variablesRoute = routes.find(([, source]) => source === 'variables.json')[0];
const variables = JSON.parse(bodies.get(variablesRoute));

// Loud rather than a state that measures a short code and passes: a re-capture that renames the
// array leaves nothing lengthened and nothing to see.
if (!Array.isArray(variables.items) || typeof variables.items[0]?.code !== 'string') {
  console.error('stub: variables.json carries no first row with a code to lengthen');
  process.exit(2);
}
// The shared-name story gives the second row its long code (Fhi.Metadata-l9l2n.161).
if (typeof variables.items[1]?.code !== 'string') {
  console.error('stub: variables.json carries no second row for the shared-name story to give a code');
  process.exit(2);
}

variables.items[0].code = longCode;
bodies.set(variablesRoute, JSON.stringify(variables));

const myListsRoute = routes.find(([, source]) => source === 'my-lists.json')[0];
const capturedLists = JSON.parse(bodies.get(myListsRoute));
if (!capturedLists.some(list => list.id === IMPORTED_LIST_ID)) {
  console.error(`stub: my-lists.json has no list ${IMPORTED_LIST_ID} to mark imported; update list-import-fixture.mjs`);
  process.exit(2);
}
// Enough lists for «Velg liste» to be the searchable picker (8 and up), set only by the gate's own stub for the
// list-picker states (Fhi.Metadata-9huq2.52). Fixed ids and dates, so each run scans the same page.
//   STUB_MY_LISTS_PAD=12 node scripts/axe-stub-api.mjs 5100
const padTo = Math.max(0, Number(process.env.STUB_MY_LISTS_PAD ?? '') || 0);
const PAD_NAMES = ['Astma, barn', 'Diabetes type 2, legemidler', 'Fødsler og svangerskap', 'Hjerteinfarkt, oppfølging',
  'Kreft hos unge voksne', 'Antibiotikabruk i sykehjem, nasjonal oversikt 2019–2025', 'Øyesykdommer', 'Åreknuter',
  'Søvnvansker', 'Kreftregisteret_uttrekk_alle_variabler_2019_2025_endelig', 'Psykisk helse, unge', 'Vaksinasjon'];
function paddedLists(have) {
  return PAD_NAMES.slice(0, Math.max(0, padTo - have)).map((name, i) => ({
    id: `00000000-0000-4000-8000-${String(i + 1).padStart(12, '0')}`,
    name,
    createdAt: new Date(Date.UTC(2026, 10, 1 + i)).toISOString(),
    updatedAt: new Date(Date.UTC(2026, 10, 1 + i)).toISOString(),
    variableCount: 3 + i,
    importedFrom: i === 5 ? 'helsedata-legacy' : null,
  }));
}
bodies.set(myListsRoute, JSON.stringify([...capturedLists
  .map(list => list.id === IMPORTED_LIST_ID ? { ...list, ...importedSummary } : list), ...paddedLists(capturedLists.length)]));
const listVariablesRoute = routes.find(([, source]) => source === 'my-list-variables.json')[0];
if (!(JSON.parse(bodies.get(listVariablesRoute)).items ?? []).some(i =>
  i.itemId === SKIPPED_ITEM && i.variabelId === SKIPPED_VARIABLE && i.variabelName === SKIPPED_ROW_NAME)) {
  console.error(`stub: my-list-variables.json has no row ${SKIPPED_ITEM} named «${SKIPPED_ROW_NAME}» for the import report to skip; update list-import-fixture.mjs`);
  process.exit(2);
}
const importReportBase = `/api/explorer/my/lists/${IMPORTED_LIST_ID}/import-report`;
const importReportWrite = new RegExp(`^${importReportBase}/entries/[^/]+$`);

// Another route whose fixture cannot be served verbatim. my-list-variables.json is a real capture:
// 247 entries reported, two of them kept. Served as-is for every page, it says "page 1 of 3" every
// time, and VariableListState walks every page of the active list — so the walk never advances and
// the circuit asks forever (measured at ~7000 requests a second). The counts are made to agree with
// the entries actually being served instead.
const listVariables = /^\/api\/explorer\/my\/lists\/[^/]+\/variables$/;
const codesRoute = routes.find(([, source]) => source === 'kodeverk-codes.json')[0];
// Every code list reported as longer than 200, so the code picker draws its search field, set only by the gate that types
// into it; and the last query that search got, which GET /__stub/last-code-search answers once (Fhi.Metadata-l9l2n.237).
const LARGE_CODES = process.env.STUB_LARGE_CODES === '1';
let lastCodeSearch = null;
const LIST_PANEL_VARIABLE = 'b7c1f4a2-5d38-4e6b-9c02-8a1e3f7d5b90';

function pagedListVariables(body, query) {
  const page = Math.max(1, Number(query.get('page') ?? 1) || 1);
  const size = Math.max(1, Number(query.get('pageSize') ?? 100) || 100);
  const template = (JSON.parse(body).items ?? [])[0];
  const captured = (JSON.parse(body).items ?? [])
    .filter(i => !removedVariables.has(i.variabelId) && !removedKeys.has(itemKey(i.variabelId, i.datasamlingId)));
  const items = [...captured, ...[...added.values()]
    .filter(a => !captured.some(i => itemKey(i.variabelId, i.datasamlingId) === itemKey(a.variabelId, a.datasamlingId)
      || (a.datasamlingId === null && i.variabelId === a.variabelId)))
    .map(a => ({ ...template, variabelId: a.variabelId, datasamlingId: a.datasamlingId, itemId: null }))];
  // As Munin splits a list on ?ended (Fhi.Metadata-qfvb4.3): unsplit, every row would be drawn twice with the flag on.
  const ended = query.get('ended');
  const historical = i => /^(historical|historisk)$/i.test(i.versjonStatus ?? '');
  const kept = ended === 'true' ? items.filter(historical) : ended === 'false' ? items.filter(i => !historical(i)) : items;
  const slice = kept.slice((page - 1) * size, page * size);

  return JSON.stringify({
    items: slice,
    totalCount: kept.length,
    page,
    size,
    totalPages: Math.max(1, Math.ceil(kept.length / size)),
  });
}

// Opened by id only, from ?kilde= or the variable explorer's "Vis datakilde", so no list, facet or
// count elsewhere changes. The failing one answers its detail and refuses its hierarchy.
const syntheticKilder = new Set([detailTree.HIERARCHY_KILDE, detailTree.EMPTY_KILDE,
  detailTree.FAILING_KILDE, detailTree.VARIABLE_KILDE]);

// A fetch held open for a while, one request per hold asked for and none unless asked. It is how
// scripts/state-scan.mjs stages a press the component DROPS - `if (_loading) return` - which no
// browser can stage on its own: the request is the HOST's, made over the circuit, so Playwright's
// route interception never sees it and cannot slow it down.
//   POST /__stub/hold-next?path=/api/explorer/variables&ms=6000
//   GET  /__stub/hold-next  ->  {"held":[{"path":...,"ms":...}],"holding":[...]}
//   DELETE /__stub/hold-next  ->  drops every unspent hold AND answers every one already spending
// Read back rather than assumed spent: a hold nothing ever asked for would leave a press that was
// never in flight looking exactly like one that was. `held` stays unspent-only for that reason;
// one already in flight has left it, and is in `inFlight` until its timer fires or DELETE takes it.
const held = [];
const inFlight = new Set();

// A staging that armed a 6000ms hold, triggered it and threw would otherwise leave its client
// waiting out the remainder with nothing able to recall it, and the timer alive across teardown.
function answerNow(one) {
  clearTimeout(one.timer);
  inFlight.delete(one);
  one.spend();
}

function control(url, request, response) {
  if (request.method === 'POST') {
    const path = url.searchParams.get('path');
    const ms = Number(url.searchParams.get('ms'));
    if (path === null || !path.startsWith('/') || !Number.isInteger(ms) || ms <= 0) {
      response.writeHead(400, { 'content-type': 'application/json' }).end('{"error":"path,ms"}');
      return;
    }
    held.push({ path, ms });
  }

  if (request.method === 'DELETE') {
    held.length = 0;
    for (const one of [...inFlight]) {
      answerNow(one);
    }
  }

  const holding = [...inFlight].map(({ path, ms }) => ({ path, ms }));
  response.writeHead(200, { 'content-type': 'application/json' })
    .end(JSON.stringify({ held, holding }));
}

// MeshSearch is on in the samples: the field is listed when asked for, and a term search answers three terms, the last
// with no Norwegian name so its English one is drawn with lang="en" (Fhi.Metadata-ipok2.16).
const MESH_FIELD = { felt: 'mesh', type: 'emneord', operators: ['erEnAv', 'erIkkeEnAv'], options: null };
const MESH_TERMS = [
  { deskriptorId: 'D003920', navn: 'Diabetes mellitus', navnEngelsk: 'Diabetes Mellitus', harNorskNavn: true },
  { deskriptorId: 'D003924', navn: 'Diabetes mellitus type 2', navnEngelsk: 'Diabetes Mellitus, Type 2', harNorskNavn: true },
  { deskriptorId: 'D048909', navn: 'Diabetes Complications', navnEngelsk: 'Diabetes Complications', harNorskNavn: false },
];

// A delkilde has no seeded placements, so each field keeps its definition's own group, keyed as seed revision 0012 does.
const datasamlingOnly = new Set(['TelleEnhet', 'StatistikkType', 'Frekvens', 'healthCategory']);
const delkildeFields = JSON.parse(readFileSync(join(fixtures, 'datasamling-unplaced.json'), 'utf8')).propertyMetadata
  .filter(field => !datasamlingOnly.has(field.key))
  .map(field => ({ ...field, groupKey: field.groupTranslations?.no?.toLowerCase().replaceAll(' ', '-') ?? null, groupSortOrder: null }));
const delkildeSections = [...new Map(delkildeFields.filter(field => field.groupKey !== null).map(field => [field.groupKey, {
  groupKey: field.groupKey, groupTranslations: field.groupTranslations, groupSortOrder: null, isBuiltIn: false,
}])).values()];
function delkildeDetail(id) {
  const { name, nameEn, displayOrder, presentationOrder, ...own } =
    study.delkilder.find(delkilde => delkilde.id === id) ?? study.delkilder[0];
  const source = { sourceLevel: 'kilde', sourceId: study.id, sourceName: study.preferredTerm, sourceNameEn: study.preferredTermEn ?? null };
  const responsible = study.dataansvarlig ?? 'Universitetet i Tromsø';
  return {
    ...own, preferredTerm: name, preferredTermEn: nameEn ?? null,
    opprettet: study.opprettet, sistOppdatert: study.sistOppdatert,
    lovverk: null, effectiveLovverk: 'Helseregisterloven', lovverkSource: source,
    dataansvarlig: null, effectiveDataansvarlig: responsible, dataansvarligSource: source,
    databehandler: null, effectiveDatabehandler: responsible, databehandlerSource: source,
    gyldigFraSource: null, gyldigTilSource: null, gradAvPersonidentifikasjonSource: null,
    variableCount: own.datasamlinger.reduce((sum, datasamling) => sum + datasamling.variableCount, 0),
    inheritedProperties: {}, ownKildeProperties: {},
    propertyMetadata: delkildeFields, sections: delkildeSections, path: [],
    parentKildeId: study.id, parentKildeNavn: study.preferredTerm, parentKildeNavnEn: study.preferredTermEn ?? null,
    kilde: {
      id: study.id, code: study.code, kortNavn: study.kortNavn, preferredTerm: study.preferredTerm,
      preferredTermEn: study.preferredTermEn ?? null, kildetype: study.kildetype, dataansvarlig: study.dataansvarlig ?? null,
      accessProperties: { TilgangsnivaaHelsedata: 'tilgang-krever-soknad', SoknadOmTilgangUrl: 'https://eksempel.no/soknad' },
    },
  };
}

function serve(url, request, response) {
  const path = url.pathname;
  if (path === '/api/explorer/variables/vilkar' && url.searchParams.getAll('felter').includes('mesh')) {
    response.writeHead(200, { 'content-type': 'application/json' })
      .end(JSON.stringify([...JSON.parse(bodies.get(routes.find(([, one]) => one === 'vilkar.json')[0])), MESH_FIELD]));
    return;
  }
  if (path === '/api/explorer/mesh/search') {
    const q = (url.searchParams.get('q') ?? '').toLowerCase();
    const hits = q.length < 2 ? [] : MESH_TERMS.filter(t => t.deskriptorId.toLowerCase() === q || t.navn.toLowerCase().startsWith(q));
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(hits));
    return;
  }
  // A share answered with a code, so the browser list's share lands (list-browser-list-share, Fhi.Metadata-emsc0.3.19).
  if (path === '/api/explorer/lists/share' && request.method === 'POST') {
    request.resume();
    request.on('end', () => response.writeHead(200, { 'content-type': 'application/json' }).end('{"code":"STUBSHARE"}'));
    return;
  }
  // A shared list that cannot be read, every time it is asked for (list-shared-failed, Fhi.Metadata-l9l2n.270).
  if (path === `/api/explorer/lists/share/${FAILING_SHARE_CODE}`) {
    response.writeHead(500, { 'content-type': 'application/json' }).end('null');
    return;
  }
  // No capture exists until an environment serves the route, so this is ExplorerDelkildeDetailDto's shape over captured parts.
  const [, delkildeId] = path.match(/^\/api\/explorer\/delkilder\/([^/]+)$/) ?? [];
  if (delkildeId) {
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(delkildeDetail(delkildeId)));
    return;
  }
  const [, kildeId, hierarchyAsked] = path.match(/^\/api\/explorer\/kilder\/([^/]+)(\/hierarchy)?$/) ?? [];
  if (syntheticKilder.has(kildeId)) {
    if (hierarchyAsked && kildeId === detailTree.FAILING_KILDE) {
      response.writeHead(500, { 'content-type': 'application/json' }).end('null');
      return;
    }
    const body = hierarchyAsked
      ? detailTree.hierarchy(kildeId, kildeId === detailTree.EMPTY_KILDE)
      : detailTree.detail(study, kildeId);
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(body));
    return;
  }
  const search = url.searchParams.get('search');
  if (search === TREE_SEARCH || search === EMPTY_SEARCH) {
    const empty = search === EMPTY_SEARCH;
    if (path === '/api/explorer/filters') {
      response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(treeFilters(empty)));
      return;
    }
    if (path === '/api/explorer/variables' && empty) {
      response.writeHead(200, { 'content-type': 'application/json' })
        .end(JSON.stringify({ items: [], totalCount: 0, page: 1, size: 25, totalPages: 0 }));
      return;
    }
  }
  const withStatistics = statisticsFixture.variables.get(search);
  if (withStatistics !== undefined && path === '/api/explorer/variables') {
    const page = JSON.parse(bodies.get(variablesRoute));
    page.items[0].id = withStatistics.id;
    page.items[0].preferredTerm = withStatistics.name;
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(page));
    return;
  }
  // The code picker's tree and its union count (Fhi.Metadata-9huq2.14): the captured list as one level, whose first
  // code on the list panel's variable has two codes under it, so a branch can be opened and half-ticked.
  const picker = path.match(/^\/api\/explorer\/variables\/[^/]+\/kodeverk\/[^/]+\/[^/]+\/codes\/(children|search|count-union)$/);
  if (picker !== null) {
    const codes = JSON.parse(bodies.get(codesRoute));
    const nested = path.includes(LIST_PANEL_VARIABLE);
    const all = picker[1] === 'search' || !nested
      ? codes.koder
      : Array.from({ length: 12 }, (_, i) => ({ ...codes.koder[i % codes.koder.length], verdi: String(i) }));
    const node = url.searchParams.get('node');
    if (picker[1] === 'search') lastCodeSearch = url.searchParams.get('q');
    const plain = { harUnderkoder: false, antall: null, foreldre: [], gruppe: false, utgatt: false };
    const koder = picker[1] === 'search'
      ? all.slice(0, 3).map(code => ({ ...code, ...plain }))
      : node === '0' && nested
        ? ['0.1', '0.2'].map(verdi => ({ ...all[1], ...plain, verdi, foreldre: ['0'] }))
        : node
          ? []
          : all.map((code, i) => ({ ...code, ...plain, ...(i === 0 && nested ? { harUnderkoder: true, antall: 2 } : {}) }));
    const skip = Number(url.searchParams.get('skip') ?? 0) || 0;
    const take = Number(url.searchParams.get('take') ?? 50) || 50;
    const body = picker[1] === 'count-union'
      ? { antall: [...url.searchParams.keys()].length }
      : { kodeverkType: codes.kodeverkType, kodeverkReference: codes.kodeverkReference, totalt: koder.length,
          antallKoder: LARGE_CODES ? 500 : koder.length, skip, take, koder: koder.slice(skip, skip + take) };
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(body));
    return;
  }
  // The first saved-list entry's kodeverk gets a dozen codes, so its panel draws a code table (Fhi.Metadata-dfy9u.9).
  if (path.startsWith(`/api/explorer/variables/${LIST_PANEL_VARIABLE}/kodeverk/`)) {
    const codes = JSON.parse(bodies.get(codesRoute));
    codes.koder = Array.from({ length: 12 }, (_, i) => ({ ...codes.koder[i % codes.koder.length], verdi: String(i) }));
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(codes));
    return;
  }
  const [, variableId] = path.match(/^\/api\/explorer\/variables\/([^/]+)$/) ?? [];
  const statistikker = statisticsFixture.statistics(variableId);
  if (statistikker !== null) {
    const body = JSON.parse(bodies.get(detailRoute));
    body.id = variableId;
    body.datasamlingStatistikkType = 'accumulated';
    body.statistikker = statistikker;
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(body));
    return;
  }
  // Before the route table too: every (variable, datasamling) row, for «Lagre disse variablene».
  if (path === '/api/explorer/variables/rows') {
    response.writeHead(200, { 'content-type': 'application/json' })
      .end(JSON.stringify({
        rader: variables.items.map(v => ({ variabelId: v.id, datasamlingId: v.datasamlingId ?? null })),
        tooMany: false,
        maxRader: 2000,
      }));
    return;
  }
  // Before the route table too: «Last ned utvalg» downloads a file, not a variable's detail.
  if (path === '/api/explorer/variables/export') {
    response.writeHead(200, {
      'content-type': 'text/csv; charset=utf-8',
      'content-disposition': 'attachment; filename=Variabler_2026-01-01.csv',
    }).end('Url,Variabel Id\n');
    return;
  }
  // Before the route table, whose variables/{id} would answer it with a variable's detail.
  if (path === '/api/explorer/variables/ids') {
    response.writeHead(200, { 'content-type': 'application/json' })
      .end(JSON.stringify({ ids: variables.items.map(v => v.id), tooMany: false, maxIds: 2000 }));
    return;
  }
  if (search === SAVE_ALL_CONFIRM_SEARCH && path === '/api/explorer/variables') {
    response.writeHead(200, { 'content-type': 'application/json' })
      .end(JSON.stringify({ ...variables, totalCount: 250, totalPages: Math.ceil(250 / variables.size) }));
    return;
  }
  if (search === SAVE_ALL_SEARCH && path === '/api/explorer/variables') {
    response.writeHead(200, { 'content-type': 'application/json' })
      .end(JSON.stringify({ ...variables, totalCount: variables.items.length, totalPages: 1 }));
    return;
  }
  if (search === LONG_NAME_SEARCH && path === '/api/explorer/variables') {
    const page = JSON.parse(bodies.get(variablesRoute));
    page.items[0].preferredTerm = LONG_NAME;
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(page));
    return;
  }
  if (search === SHARED_NAME_SEARCH && path === '/api/explorer/variables') {
    const page = JSON.parse(bodies.get(variablesRoute));
    page.items.forEach(item => { item.preferredTerm = SHARED_NAME; });
    page.items[1].code = SHARED_LONG_CODE;
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(page));
    return;
  }
  const route = routes.find(([pattern]) => pattern.test(path));

  if (route === undefined) {
    // Loud, because a route nobody serves renders as an empty panel that axe is happy with.
    console.error(`stub: no fixture for ${request.method} ${path}`);
    response.writeHead(404, { 'content-type': 'application/json' }).end('null');
    return;
  }

  const body = listVariables.test(path)
    ? pagedListVariables(bodies.get(route[0]), url.searchParams)
    : bodies.get(route[0]);

  response.writeHead(200, { 'content-type': 'application/json' }).end(body);
}

// The list remembers what was written to it, so the read-back after «Lagre disse variablene»
// finds the save rather than undoing it on screen (Fhi.Metadata-dfy9u.10).
// Keyed by (variable, datasamling), as the API keys items; the older variabelIds body is by variable.
const itemKey = (variabelId, datasamlingId) => `${variabelId}|${datasamlingId ?? ''}`;
const added = new Map();
const removedKeys = new Set();
const removedVariables = new Set();

// Looking-at-it mode, set by a person and never by a check: every my-lists call waits this long, so
// the waiting states can be seen, and «Opprett liste» makes a list that the next read still has.
//   STUB_MY_LISTS_DELAY_MS=3000 node scripts/axe-stub-api.mjs 5099
const rigDelay = (process.env.STUB_MY_LISTS_DELAY_MS ?? '') === ''
  ? null
  : Math.max(0, Number(process.env.STUB_MY_LISTS_DELAY_MS) || 0);
const rigLists = [];

function rig(url, request, response) {
  const json = (status, body) => response.writeHead(status, { 'content-type': 'application/json' }).end(JSON.stringify(body));
  const [, listId, variablesAsked] = url.pathname.match(/^\/api\/explorer\/my\/lists\/([^/]+)(\/variables)?$/) ?? [];
  const made = rigLists.findIndex(list => list.id === listId);

  if (url.pathname === '/api/explorer/my/lists' && request.method === 'POST') {
    let sent = '';
    request.on('data', chunk => { sent += chunk; });
    request.on('end', () => {
      const now = new Date().toISOString();
      let name = '';
      try { name = String(JSON.parse(sent || '{}').name ?? '').trim(); } catch { name = ''; }
      if (name.length === 0) { json(400, { error: 'Navn er påkrevd.' }); return; }
      const list = { id: randomUUID(), name, createdAt: now, updatedAt: now, variableCount: 0 };
      rigLists.push(list);
      json(201, list);
    });
    return;
  }
  if (url.pathname === '/api/explorer/my/lists' && request.method === 'GET') {
    const kept = JSON.parse(bodies.get(routes.find(([, source]) => source === 'my-lists.json')[0]))
      .slice(0, (process.env.STUB_MY_LISTS_KEEP ?? '') === '' ? undefined : Math.max(0, Number(process.env.STUB_MY_LISTS_KEEP) || 0));
    json(200, [...kept, ...rigLists]);
    return;
  }
  if (made >= 0 && variablesAsked && request.method === 'GET') {
    json(200, { items: [], totalCount: 0, page: 1, size: 100, totalPages: 1 });
    return;
  }
  if (made >= 0 && !variablesAsked && request.method === 'DELETE') {
    rigLists.splice(made, 1);
    response.writeHead(204).end();
    return;
  }
  handle(request, response);
}

const server = createServer((request, response) => {
  const url = new URL(request.url, 'http://localhost');
  if (rigDelay !== null && url.pathname.startsWith('/api/explorer/my/')) {
    setTimeout(() => rig(url, request, response), rigDelay);
    return;
  }
  handle(request, response);
});

function handle(request, response) {
  const url = new URL(request.url, 'http://localhost');

  // A list made by the signed-in carry-over, which deletes it again when the add is refused (Fhi.Metadata-emsc0.3.16).
  // Answered, not kept: no other state makes one, and the next read has the captured lists.
  if (url.pathname === '/api/explorer/my/lists' && request.method === 'POST') {
    let sent = '';
    request.on('data', chunk => { sent += chunk; });
    request.on('end', () => {
      let name = '';
      try { name = String(JSON.parse(sent || '{}').name ?? '').trim(); } catch { name = ''; }
      // Munin's 409 at the person's list quota, for list-create-refused's reserved name (Fhi.Metadata-oiips.61). English
      // text, so the Norwegian sentence the state waits for can only be the package's own.
      if (name === QUOTA_LIST_NAME) {
        response.writeHead(409, { 'content-type': 'application/json' }).end(JSON.stringify(
          { error: 'You can have at most 50 lists. Delete a list before you make a new one.', code: 'list-limit', limit: 50 }));
        return;
      }
      const now = new Date().toISOString();
      response.writeHead(201, { 'content-type': 'application/json' })
        .end(JSON.stringify({ id: randomUUID(), name, createdAt: now, updatedAt: now, variableCount: 0 }));
    });
    return;
  }
  // Hiding the report and removing a row are answered and not kept, as a rename is; any other list has no report.
  if (/^\/api\/explorer\/my\/lists\/[^/]+\/import-report/.test(url.pathname)) {
    request.resume();
    request.on('end', () => {
      const path = url.pathname;
      if (request.method === 'GET' && path === importReportBase) {
        response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify(importReport));
      } else if ((request.method === 'PUT' && path === `${importReportBase}/dismissed`)
        || (request.method === 'DELETE' && importReportWrite.test(path))) {
        response.writeHead(204).end();
      } else {
        response.writeHead(404, { 'content-type': 'application/json' }).end('null');
      }
    });
    return;
  }
  if (request.method === 'DELETE' && /^\/api\/explorer\/my\/lists\/[^/]+$/.test(url.pathname)) {
    response.writeHead(204).end();
    return;
  }

  if ((request.method === 'POST' || request.method === 'DELETE') && listVariables.test(url.pathname)) {
    let raw = '';
    request.on('data', chunk => { raw += chunk; });
    request.on('end', () => {
      let sent = {};
      try { sent = JSON.parse(raw || '{}'); } catch { console.error(`stub: unreadable body for ${request.method} ${url.pathname}`); }
      const items = sent.items ?? (sent.variabelIds ?? []).map(variabelId => ({ variabelId, datasamlingId: null }));
      // Munin's 400 for a row whose datasamling is not the variable's own, naming the variable; nothing is saved.
      if (request.method === 'POST' && items.some(item => item.variabelId === REFUSED_VARIABLE)) {
        response.writeHead(400, { 'content-type': 'application/json' }).end(JSON.stringify({ variabelIds: [REFUSED_VARIABLE] }));
        return;
      }
      for (const { variabelId, datasamlingId } of items) {
        const key = itemKey(variabelId, datasamlingId);
        if (request.method === 'POST') { added.set(key, { variabelId, datasamlingId: datasamlingId ?? null }); removedKeys.delete(key); removedVariables.delete(variabelId); }
        else if (sent.items) { added.delete(key); removedKeys.add(key); }
        else { for (const [k, a] of added) { if (a.variabelId === variabelId) { added.delete(k); } } removedVariables.add(variabelId); }
      }
      response.writeHead(200, { 'content-type': 'application/json' }).end('{}');
    });
    return;
  }

  if (url.pathname === '/__stub/last-code-search') {
    response.writeHead(200, { 'content-type': 'application/json' }).end(JSON.stringify({ q: lastCodeSearch }));
    lastCodeSearch = null;
    return;
  }
  if (url.pathname === '/__stub/hold-next') {
    control(url, request, response);
    return;
  }

  // The saved list back as captured, for a staging that removes rows (state-assertions.mjs, Fhi.Metadata-mhqx0.15).
  if (url.pathname === '/__stub/reset-lists' && request.method === 'POST') {
    added.clear(); removedKeys.clear(); removedVariables.clear();
    response.writeHead(204).end();
    return;
  }

  // A rename is answered and not kept: the view shows the name it sent, and the next load has the captured one.
  if (request.method === 'PUT' && /^\/api\/explorer\/my\/lists\/[^/]+$/.test(url.pathname)) {
    request.resume();
    request.on('end', () => response.writeHead(204).end());
    return;
  }

  const holding = held.findIndex(one => one.path === url.pathname);
  if (holding < 0) {
    serve(url, request, response);
    return;
  }

  const [{ path, ms }] = held.splice(holding, 1);
  console.error(`stub: holding ${request.method} ${url.pathname} for ${ms}ms, as asked`);
  const one = { path, ms, spend: () => serve(url, request, response) };
  inFlight.add(one);
  // unref'd, so a hold still counting down cannot hold this process open past its teardown. The
  // listening server is what keeps it alive meanwhile, and DELETE is what answers the client.
  one.timer = setTimeout(() => answerNow(one), ms);
  one.timer.unref();
}

server.listen(port, '127.0.0.1', () => console.log(`stub: serving the Testdata fixtures on ${port}`));
