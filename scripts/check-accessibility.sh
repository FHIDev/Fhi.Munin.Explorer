#!/usr/bin/env bash
#
# Runs axe against the ModernHost sample and fails on any violation, then measures one page at
# 320px - the width WCAG 1.4.10 Reflow names, which check-hostile-host.sh measures too. A green
# run means no DETECTED regression and nothing more; what this gate is blind to is in AGENTS.md under
# "Accessibility is a requirement, not a preference". Read it before quoting a pass.
#
# Some of what it scans is behind a press. TARGETS below says which states, and which it leaves
# alone on purpose — read that before adding a state, and before quoting this one either.
#
# Usage:  ./scripts/check-accessibility.sh   (SCAN_SHARD=k/n runs the k-th of n slices of the axe states, as
#         CI does with 4, and the 320px reflow and the off pass (code picker, AutofitColumns) in slice 1 only; unset runs everything)
#         AXE_RESULTS_FILE=<path> also appends one JSON line per axe scan, with its Varde page key, and the completion
#         lines a caller needs before trusting them (DevInfra-og3.42).
# Needs:  dotnet, node (for npx), and a Chrome/Chromium on PATH.

set -euo pipefail

# Pinned. An unpinned npx resolves to whatever is newest on the day, which turns an
# unrelated PR red for a reason nobody changed.
PLAYWRIGHT_VERSION="1.62.1"
AXE_PLAYWRIGHT_VERSION="4.10.1"

PORT="${ACCESSIBILITY_PORT:-5099}"
BASE="http://localhost:${PORT}"
STUB_PORT="${ACCESSIBILITY_STUB_PORT:-5098}"
STUB_BASE="http://127.0.0.1:${STUB_PORT}"
PICKER_STUB_PORT="${ACCESSIBILITY_PICKER_STUB_PORT:-5092}"
PICKER_STUB_BASE="http://127.0.0.1:${PICKER_STUB_PORT}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
. "$ROOT/scripts/browser-path-guard.sh"
refuse_shared_browser_path
HOST_PROJECT="$ROOT/samples/ModernHost/ModernHost.csproj"

# What the scan visits, each as `path::state` naming a state in scripts/axe-states.mjs. Every
# state waits for content first, the list pages included: axe reports no violations in a page whose
# data never arrived. Why states at all: AGENTS.md, "It scans states, not only pages".
#
# DELIBERATELY NOT COVERED, so nobody reads a green run as more than it is:
#   - the owner panel inside a row, two more presses. The whole-variable drill-in is scanned only
#     stuck, in variable-stuckbar, never at the top of the page;
#   - 375 and 320 as a fresh load: those are the state reached at 1280 and resized in place, the
#     filter panel opened again as a phone reader would, and an open control the resize shut is a
#     TOOLING failure rather than a clean scan (Fhi.Metadata-mhqx0.1);
#   - the pager past page one, and anything reached by searching other than the reserved terms
#     statistics-fixture.mjs answers, which open the Data tab's bars (Fhi.Metadata-9mxmw); the kildeutforsker's own list
#     narrowed by a facet IS covered, in kilde-facets, and the variable explorer's chip row and
#     hierarchy trail are too, in variables-facets, since oj286 made the trail a landmark and the
#     chip the only removal control (Fhi.Metadata-oj286, Fhi.Metadata-ifzlo);
#   - error states other than kilde-hierarchy-error and, signed in and signed out, list-shared-failed
#     (Fhi.Metadata-l9l2n.270); empty results and a facet search matching
#     nothing are covered by tree-*, and an empty hierarchy by kilde-hierarchy-empty;
#   - hierarchy shapes neither the captured kilde nor kilde-hierarchy-deep's synthetic one holds;
#   - the English texts, and samples/LegacyHost, the same component in the other host;
#   - the list tab's own create, rename and delete forms, and the annotation field in a row; a create refused at
#     Munin's list quota IS covered, in list-create-refused (Fhi.Metadata-oiips.61);
#   - an imported list's notice after «Fjern» or «Skjul», its failure sentence, a skipped row only counted, and rows
#     whose codes read alike; the notice itself IS covered, in list-import-notice (Fhi.Metadata-9huq2.42);
#   - the signed-in carry-over's other ends: its busy «Lagrer …», a press that succeeds, the sentences after
#     «Fjern disse radene» removes the rows or fails to, a failure that names nothing, and «Listen lagres allerede …»
#     when another tab or view holds the claim (Fhi.Metadata-emsc0.3.22). The carry-over's offer and its named
#     refusal ARE covered, in list-carry-over-refused (Fhi.Metadata-emsc0.3.16).
# Each is another page load and settle, about ten seconds, and none carries the risk the
# targets below do. Add one here and in axe-states.mjs when that stops being true.
#
# The code picker and AutofitColumns are on for every state above (the sample turns them on in Development), and
# off, the shape a host ships by default, in two more: list-row-picker-off and variables-autofit-off, scanned after
# them on the host restarted with both overridden, in shard 1 only (Fhi.Metadata-l9l2n.172, Fhi.Metadata-8mscz.3). A signed-out reader's list in the
# browser is scanned the same way, in list-browser-list, on a host started with MuninExplorer__Features__CodePicker
# and the sample's Sample__SignedOut (Fhi.Metadata-emsc0.3.12), and its share in list-browser-list-share, which also
# fails when the share's answer takes focus from a reader who pressed Tab meanwhile (Fhi.Metadata-emsc0.3.19).
#
# /utforsker is the only page in either sample that mounts the composed VariableExplorer, so it is
# the only place the page-level tablist and the reader's list panel are scanned at all.
#
# One of them is visited twice: REFLOW_TARGET is scanned by axe with the rest, and measured again
# at 320px at the end of this script. Named once, so a rename in axe-states.mjs lands in one place.
REFLOW_TARGET="/kilder::kilder-list"

# Measured at 320px but NOT scanned by axe: the ribbon's widest state is a geometry question, and
# the boxes are what a nowrap handover breaks. Its own variable so the run below reads as two
# states of one page rather than a list. (Fhi.Metadata-kvgu7)
REFLOW_TICKED_TARGET="/kilder::kilder-ticked"

# And the variable explorer, measured at 320px and scanned by axe as well — it is first in TARGETS
# below rather than repeated here. At rest, with the filter panel folded behind Vis avgrensning.
REFLOW_EXPLORER_TARGET="/::variables-list"

# And the panel unfolded, the only 320px state here that draws its toolbar (the fourth control put
# 291px of it in a 226px mount, Fhi.Metadata-kd9ts) and its facet values, whose unbroken
# variabelgruppe name only the label rule wraps (Fhi.Metadata-7484a).
REFLOW_FACETS_TARGET="/::filters-level-lines"

# And the kilder table with every optional column on, the widest it can be drawn: the table has to
# scroll inside its own box at 320px rather than widen the page (Fhi.Metadata-l9l2n.98).
REFLOW_WIDEST_TARGET="/kilder::kilder-every-column"

# And the signed-in carry-over refused: its offer, the sentence naming the refused rows and «Fjern disse radene» beside
# the list's own controls, scanned by axe in TARGETS as well (Fhi.Metadata-emsc0.3.16).
REFLOW_CARRY_OVER_TARGET="/utforsker::list-carry-over-refused"

# And an imported list's notice of what did not come over, whose first row's code has no break in it, scanned by axe in
# TARGETS as well (Fhi.Metadata-9huq2.42).
REFLOW_IMPORT_TARGET="/utforsker::list-import-notice"
TARGETS=(
  "$REFLOW_EXPLORER_TARGET"
  "$REFLOW_TARGET"
  "/::facet-cap"
  "/::filters-level-lines"
  "/::filters-node-icons-off"
  "/::tree-collapsed"
  "/::tree-populated"
  "/::tree-empty-results"
  "/::tree-no-match"
  "/::variables-facets"
  "/::variables-advanced-form"
  "/::variables-advanced-chips"
  "/::variables-advanced-mesh"
  "/::variable-detail"
  "/::variable-detail-about"
  "/::variables-shared-name"
  "/utforsker::variables-autofit-panel"
  "/::variable-statistics"
  "/::variable-statistics-suppressed"
  "/kilder::kilde-drilldown"
  "/kilder::kilde-stuckbar"
  "/kilder::kilde-hierarchy-collapsed"
  "/kilder::kilde-hierarchy-expanded"
  "/kilder::kilde-hierarchy-open"
  "/kilder::kilde-datasamling"
  # The page that mounts KildeExplorer: /kilder is a KildeSearch wrapper that links no delkilde page.
  "/kildeutforsker::kilde-delkilde"
  "/kilder::kilde-hierarchy-metadata"
  "/kilder?kilde=dddddddd-0000-4000-8000-000000000001::kilde-hierarchy-deep"
  "/kilder?kilde=dddddddd-0000-4000-8000-000000000002::kilde-hierarchy-empty"
  "/kilder?kilde=dddddddd-0000-4000-8000-000000000003::kilde-hierarchy-error"
  "/::variable-kilde-hierarchy"
  "/::variable-kilde-hierarchy-icons-off"
  "/kilder::kilder-expanded"
  "/kilder::kilder-columns"
  "/kilder::kilde-facets"
  "/utforsker::explorer-tabs"
  "/utforsker::explorer-list-tab"
  "/utforsker::list-row-panel"
  "/utforsker::list-row-notes"
  "/utforsker::list-row-picker"
  "/utforsker::list-actions-menu"
  "/utforsker::list-actions-and-columns"
  "/utforsker::list-download-and-columns"
  "$REFLOW_CARRY_OVER_TARGET"
  "/utforsker::list-create-refused"
  "/utforsker?delekode=FA1LED::list-shared-failed"
  "$REFLOW_IMPORT_TARGET"
  "/::search-download-open"
  "/utforsker::explorer-save-all-confirm"
  "/utforsker::explorer-save-all-too-many"
  "/utforsker::explorer-saved-all"
  "/utforsker::variable-stuckbar"
  "/utforsker::variable-detail"
  "/utforsker::variable-whole"
  "/::variables-filters-collapsed"
  "/kilder::kilder-filters-collapsed"
  "/kilder::kilde-facet-ticked"
)

host_pid=""
stub_pid=""
picker_stub_pid=""
cleanup() {
  for pid in "$host_pid" "$stub_pid" "$picker_stub_pid"; do
    if [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null; then
      kill "$pid" 2>/dev/null || true
      wait "$pid" 2>/dev/null || true
    fi
  done
}
trap cleanup EXIT

# Anything already answering on these ports is scanned in place of what this run starts,
# stylesheet and all — an orphan from a previous run is the usual case, and a green run that
# belongs to someone else's page is the result. Both checked before either is started.
for occupied in "$BASE/" "${STUB_BASE}/api/explorer/kilder" "${PICKER_STUB_BASE}/api/explorer/kilder"; do
  if curl -fsS -o /dev/null --max-time 2 "$occupied" 2>/dev/null; then
    echo "something is already listening on ${occupied} - TOOLING failure." >&2
    echo "stop it, or set ACCESSIBILITY_PORT / ACCESSIBILITY_STUB_PORT / ACCESSIBILITY_PICKER_STUB_PORT to free ports." >&2
    exit 2
  fi
done

# The fixtures, not the network. The live API is unreachable from a GitHub runner, and a scan
# pointed at it renders an empty shell that axe passes — see the stub's header.
echo "==> starting the stub API on ${STUB_BASE}"
node "$ROOT/scripts/axe-stub-api.mjs" "$STUB_PORT" >/tmp/accessibility-stub.log 2>&1 &
stub_pid=$!

for _ in $(seq 1 20); do
  if curl -fsS -o /dev/null --max-time 2 "${STUB_BASE}/api/explorer/kilder" 2>/dev/null; then
    break
  fi
  if ! kill -0 "$stub_pid" 2>/dev/null; then
    break
  fi
  sleep 1
done

if ! kill -0 "$stub_pid" 2>/dev/null; then
  echo "the stub API exited before it answered - TOOLING failure." >&2
  tail -10 /tmp/accessibility-stub.log >&2
  exit 2
fi

if ! curl -fsS -o /dev/null --max-time 5 "${STUB_BASE}/api/explorer/kilder" 2>/dev/null; then
  echo "the stub API never answered on ${STUB_BASE} - TOOLING failure." >&2
  tail -10 /tmp/accessibility-stub.log >&2
  exit 2
fi

# Built here and started below, rather than `dotnet run`: that is a launcher which starts the app
# as a SEPARATE child, so nothing $! can name is the server, and the trap killed a shell while
# ModernHost kept 5099. Started this way the host is one process, as the stub already was.
echo "==> building ModernHost"
if ! dotnet build "$HOST_PROJECT" --nologo -v quiet >/tmp/accessibility-build.log 2>&1; then
  echo "ModernHost would not build - TOOLING failure." >&2
  tail -20 /tmp/accessibility-build.log >&2
  exit 2
fi

# set +e, because a plain assignment carries the substitution's status: `set -e` would abort here
# on an msbuild that failed, before the message below - and with its stderr on the build log rather
# than the screen, that abort says nothing at all.
set +e
HOST_DLL="$(dotnet msbuild "$HOST_PROJECT" -getProperty:TargetPath -nologo 2>>/tmp/accessibility-build.log | tr -d '\r')"
located=$?
set -e
if [ "$located" -ne 0 ] || [ -z "$HOST_DLL" ] || [ ! -f "$HOST_DLL" ]; then
  echo "could not find what the ModernHost build produced - TOOLING failure." >&2
  tail -20 /tmp/accessibility-build.log >&2
  exit 2
fi

echo "==> starting ModernHost on ${BASE}"
# The environment and the content root `dotnet run` would have supplied, from launchSettings.json
# and the project directory. Nothing reads either when the build output is started directly, and
# the sample's stylesheet and the RCL's interop are Development-only assets.
MuninExplorer__ApiBaseUrl="$STUB_BASE" ASPNETCORE_ENVIRONMENT=Development \
  dotnet "$HOST_DLL" --urls "$BASE" --contentRoot "$ROOT/samples/ModernHost" \
  >/tmp/accessibility-host.log 2>&1 &
host_pid=$!

echo "==> waiting for the host"
for _ in $(seq 1 60); do
  if curl -fsS -o /dev/null --max-time 2 "$BASE/" 2>/dev/null; then
    break
  fi
  if ! kill -0 "$host_pid" 2>/dev/null; then
    echo "the host exited before it answered:" >&2
    tail -30 /tmp/accessibility-host.log >&2
    exit 1
  fi
  sleep 2
done

if ! curl -fsS -o /dev/null --max-time 5 "$BASE/" 2>/dev/null; then
  echo "the host never answered on ${BASE}" >&2
  tail -30 /tmp/accessibility-host.log >&2
  exit 1
fi

# Blazor Server renders over a circuit, so the first paint is not the finished page.
# Without a settle the scan reads an empty shell and passes for the wrong reason.
SETTLE_MS="${ACCESSIBILITY_SETTLE_MS:-4000}"

# Playwright brings its own browser, so nothing here depends on what the runner has.
echo "==> installing the scanner"
npm install --prefix "$ROOT" --no-save --silent \
    "playwright@${PLAYWRIGHT_VERSION}" \
    "@axe-core/playwright@${AXE_PLAYWRIGHT_VERSION}" >/tmp/npm-install.log 2>&1 || {
  echo "could not install the scanner - TOOLING failure." >&2
  tail -10 /tmp/npm-install.log >&2
  exit 2
}

# Skipped when a channel is set: that browser is already installed. Bounded, so a hung install reads
# as TOOLING rather than as the caller's timeout (Fhi.Metadata-l9l2n.131).
if [ -z "${PLAYWRIGHT_BROWSER_CHANNEL:-}" ]; then
  timeout 600 npx --prefix "$ROOT" --yes playwright install chromium >/tmp/pw-install.log 2>&1 || {
    echo "could not install chromium - TOOLING failure." >&2
    echo "PLAYWRIGHT_BROWSER_CHANNEL=msedge uses an installed browser instead (a different engine build)." >&2
    tail -10 /tmp/pw-install.log >&2
    exit 2
  }
  # A Linux box with no root and no browser libraries, the Forge's, gets them unpacked into a prefix.
  . "$ROOT/scripts/chromium-deps.sh"
  chromium_deps_ensure || { echo "could not provide chromium's libraries - TOOLING failure." >&2; exit 2; }
else
  echo "==> BROWSER: ${PLAYWRIGHT_BROWSER_CHANNEL} (not the bundled chromium)"
fi

echo "==> checking browser state preparation"
node --test "$ROOT/scripts/test-axe-states.mjs" "$ROOT/scripts/test-scan-shard.mjs" "$ROOT/scripts/test-axe-pages.mjs" "$ROOT/scripts/test-stuck-bar.mjs" || {
  echo "the state-preparation or stuck-bar tests failed - TOOLING failure, so nothing was scanned." >&2
  exit 2
}

# Product code, not tooling: the browser list as the package's module keeps it. A failure is a finding (Fhi.Metadata-emsc0.3.12).
echo "==> checking the package's browser list module"
module_status=0
node --test "$ROOT/scripts/test-anonymous-list.mjs" "$ROOT/scripts/test-anonymous-list.heldout.mjs" "$ROOT/scripts/test-focus-if-still-on.mjs" "$ROOT/scripts/test-focus-if-still-on.heldout.mjs" "$ROOT/scripts/test-focus-if-still-on.heldout2.mjs" "$ROOT/scripts/test-focus-if-lost.mjs" "$ROOT/scripts/test-focus-stays.mjs" "$ROOT/scripts/test-focus-stays-ancestor.heldout.mjs" || module_status=1
# The one module test that starts a browser: a browser that will not start is tooling, not a defect in the module.
if ! node --test "$ROOT/scripts/test-list-picker-sheet-name.heldout.mjs" >/tmp/accessibility-picker-sheet.log 2>&1; then
  cat /tmp/accessibility-picker-sheet.log
  if grep -q "TOOLING:" /tmp/accessibility-picker-sheet.log; then
    echo "the list picker's sheet test could not start a browser - TOOLING failure." >&2
    exit 2
  fi
  module_status=1
fi
module_failed() {
  echo "The browser list module's own tests failed (scripts/test-anonymous-list*.mjs, test-focus-if-still-on*.mjs, test-focus-if-lost.mjs, test-focus-stays*.mjs, test-list-picker-sheet-name.heldout.mjs): a defect in the package's" >&2
  echo "explorer-interop.js, not in a page and not in the tooling. See the node test output above." >&2
}

set +e
# Each state again at a phone's two widths once reached, resized in place (Fhi.Metadata-mhqx0.1).
AXE_EXTRA_WIDTHS="${AXE_EXTRA_WIDTHS-375,320}" AXE_KNOWN_VIOLATIONS="$ROOT/test/axe-known-violations.txt" \
  node "$ROOT/scripts/axe-scan.mjs" $(for t in "${TARGETS[@]}"; do printf '%s ' "${BASE}${t}"; done)
scan_status=$?
set -e

# 2 is the scanner saying it could not run. Passing that through unchanged keeps a
# broken toolchain from reading as a broken page.
if [ "$scan_status" -eq 2 ]; then
  # A product defect already found is not hidden behind a broken scanner.
  if [ "$module_status" -ne 0 ]; then
    module_failed
    exit 1
  fi
  exit 2
fi

# WCAG 1.4.10 Reflow is stated at 320px and nothing here measured any page there: geometry-scan.mjs
# drives six widths and the narrowest is 843. Three pages. The kildeutforsker in three states, all
# waiting for a row so an empty page fails as TOOLING rather than fitting 320 with nothing in it;
# the second ticks one, since the ribbon is widest there and the untouched page fits 320 whether or
# not the handover can wrap, and the third turns every column on, the widest the table draws.
#
# And the variable explorer twice: at rest, and with Vis avgrensning and Utvid alle pressed. The panel
# folds below 1024px, so only the second draws its toolbar and facets, and check-hostile-host.sh's
# 320px step does not run in CI. (Fhi.Metadata-kd9ts, Fhi.Metadata-7484a)
#
# And the composed explorer on /utforsker twice: in list-carry-over-refused, the carry-over's offer and its named
# refusal beside the saved list's own controls (Fhi.Metadata-emsc0.3.16), and in list-import-notice, an imported
# list's notice with a code that has no break in it (Fhi.Metadata-9huq2.42). A third list state, list-picker-open, is
# measured at 320 in a pass of its own further down, on a padded stub (Fhi.Metadata-9huq2.52).
#
# Three of the twenty-two assertions. Four of the nineteen left out were measured here first; nine are
# scoped to states none of these is, three of them to the explorer-* states on /utforsker; three
# measure a detail page's contents column and fact list, which none of the eight states here opens (the list
# view in the three list states draws only the body, which they skip) - / and /kilder each draw a detail page in a
# state not driven at 320; and three are not asked for and never ran here. Which and why: AGENTS.md, "And
# check-accessibility.sh measures reflow at the one width WCAG names for it".
echo
# A CI shard (SCAN_SHARD=k/n, scripts/scan-shard.mjs) splits the axe states above; the eight reflow states, the
# picker's pass included, run in shard 1 only, so each is measured once per run.
if [ -z "${SCAN_SHARD:-}" ] || [ "${SCAN_SHARD%%/*}" = 1 ]; then
  echo "==> measuring the reflow width WCAG 1.4.10 names"
  set +e
  # Unindented on purpose: GeometryScanGuardTest reads these three lines from column 0.
GEOMETRY_WIDTHS=320 \
GEOMETRY_EXCEPT= \
GEOMETRY_ASSERTIONS='no horizontal overflow,hidden means hidden,text a reader is meant to see has a box to see it in' \
    node "$ROOT/scripts/geometry-scan.mjs" \
      "${BASE}${REFLOW_TARGET}" "${BASE}${REFLOW_TICKED_TARGET}" "${BASE}${REFLOW_EXPLORER_TARGET}" \
      "${BASE}${REFLOW_FACETS_TARGET}" "${BASE}${REFLOW_WIDEST_TARGET}" "${BASE}${REFLOW_CARRY_OVER_TARGET}" \
      "${BASE}${REFLOW_IMPORT_TARGET}"
  reflow_status=$?
  set -e
else
  echo "==> reflow width: measured in shard 1/${SCAN_SHARD#*/}, not this one (${SCAN_SHARD})"
  reflow_status=0
fi

# The samples turn the code picker and AutofitColumns on in Development, so everything above sees them on. The shape a host
# ships by default is scanned once more with both off, on a host restarted with both overridden, in shard 1 only.
# (Fhi.Metadata-l9l2n.172, Fhi.Metadata-8mscz.3)
off_status=0
axe_runs=1
if [ -z "${SCAN_SHARD:-}" ] || [ "${SCAN_SHARD%%/*}" = 1 ]; then
  axe_runs=2
  echo
  echo "==> the opened row and the result list with the code picker and AutofitColumns off"
  kill "$host_pid" 2>/dev/null || true
  wait "$host_pid" 2>/dev/null || true
  MuninExplorer__ApiBaseUrl="$STUB_BASE" MuninExplorer__Features__AutofitColumns=false MuninExplorer__Features__CodePicker=false ASPNETCORE_ENVIRONMENT=Development \
    dotnet "$HOST_DLL" --urls "$BASE" --contentRoot "$ROOT/samples/ModernHost" \
    >/tmp/accessibility-host-off.log 2>&1 &
  host_pid=$!
  for _ in $(seq 1 60); do
    curl -fsS -o /dev/null --max-time 2 "$BASE/" 2>/dev/null && break
    kill -0 "$host_pid" 2>/dev/null || break
    sleep 2
  done
  if ! curl -fsS -o /dev/null --max-time 5 "$BASE/" 2>/dev/null; then
    echo "the host with the code picker and AutofitColumns off never answered - TOOLING failure." >&2
    tail -30 /tmp/accessibility-host-off.log >&2
    off_status=2
  else
    set +e
    SCAN_SHARD= AXE_EXTRA_WIDTHS="${AXE_EXTRA_WIDTHS-375,320}" AXE_KNOWN_VIOLATIONS="$ROOT/test/axe-known-violations.txt" \
      node "$ROOT/scripts/axe-scan.mjs" "${BASE}/utforsker::list-row-picker-off" "${BASE}/::variables-autofit-off"
    off_status=$?
    set -e
  fi
else
  echo "==> code picker and AutofitColumns off: scanned in shard 1/${SCAN_SHARD#*/}, not this one (${SCAN_SHARD})"
fi

# A signed-out reader's list in the browser: one more host start with the sample's sign-out switch (and CodePicker
# set explicitly), in shard 1 only like the pass above (Fhi.Metadata-emsc0.3.12).
browser_status=0
if [ -z "${SCAN_SHARD:-}" ] || [ "${SCAN_SHARD%%/*}" = 1 ]; then
  axe_runs=$((axe_runs + 1))
  echo
  echo "==> a signed-out reader's list in the browser"
  kill "$host_pid" 2>/dev/null || true
  wait "$host_pid" 2>/dev/null || true
  MuninExplorer__ApiBaseUrl="$STUB_BASE" MuninExplorer__Features__CodePicker=true Sample__SignedOut=true \
    ASPNETCORE_ENVIRONMENT=Development \
    dotnet "$HOST_DLL" --urls "$BASE" --contentRoot "$ROOT/samples/ModernHost" \
    >/tmp/accessibility-host-browser-list.log 2>&1 &
  host_pid=$!
  for _ in $(seq 1 60); do
    curl -fsS -o /dev/null --max-time 2 "$BASE/" 2>/dev/null && break
    kill -0 "$host_pid" 2>/dev/null || break
    sleep 2
  done
  if ! curl -fsS -o /dev/null --max-time 5 "$BASE/" 2>/dev/null; then
    echo "the host with the browser list on never answered - TOOLING failure." >&2
    tail -30 /tmp/accessibility-host-browser-list.log >&2
    browser_status=2
  else
    set +e
    SCAN_SHARD= STUB_BASE="$STUB_BASE" AXE_EXTRA_WIDTHS="${AXE_EXTRA_WIDTHS-375,320}" AXE_KNOWN_VIOLATIONS="$ROOT/test/axe-known-violations.txt" \
      node "$ROOT/scripts/axe-scan.mjs" "${BASE}/utforsker::list-browser-list" "${BASE}/utforsker::list-browser-list-share" \
        "${BASE}/utforsker?delekode=FA1LED::list-shared-failed"
    browser_status=$?
    set -e
  fi
else
  echo "==> browser list: scanned in shard 1/${SCAN_SHARD#*/}, not this one (${SCAN_SHARD})"
fi

# «Velg liste» as the searchable picker needs 8 lists or more, and the captured my-lists has two: one more host start, on
# a stub of its own that pads the lists (STUB_MY_LISTS_PAD), scanned by axe at three widths and measured at 320, in
# shard 1 only like the passes above (Fhi.Metadata-9huq2.52).
picker_status=0
if [ -z "${SCAN_SHARD:-}" ] || [ "${SCAN_SHARD%%/*}" = 1 ]; then
  axe_runs=$((axe_runs + 1))
  echo
  echo "==> «Velg liste» as the searchable picker"
  STUB_MY_LISTS_PAD=12 node "$ROOT/scripts/axe-stub-api.mjs" "$PICKER_STUB_PORT" >/tmp/accessibility-stub-picker.log 2>&1 &
  picker_stub_pid=$!
  kill "$host_pid" 2>/dev/null || true
  wait "$host_pid" 2>/dev/null || true
  MuninExplorer__ApiBaseUrl="$PICKER_STUB_BASE" MuninExplorer__Features__ListPicker=true ASPNETCORE_ENVIRONMENT=Development \
    dotnet "$HOST_DLL" --urls "$BASE" --contentRoot "$ROOT/samples/ModernHost" \
    >/tmp/accessibility-host-picker.log 2>&1 &
  host_pid=$!
  for _ in $(seq 1 60); do
    curl -fsS -o /dev/null --max-time 2 "$BASE/" 2>/dev/null \
      && curl -fsS -o /dev/null --max-time 2 "${PICKER_STUB_BASE}/api/explorer/kilder" 2>/dev/null && break
    kill -0 "$host_pid" 2>/dev/null || break
    sleep 2
  done
  if ! curl -fsS -o /dev/null --max-time 5 "$BASE/" 2>/dev/null \
    || ! curl -fsS -o /dev/null --max-time 5 "${PICKER_STUB_BASE}/api/explorer/kilder" 2>/dev/null; then
    echo "the host or the padded stub for the list picker never answered - TOOLING failure." >&2
    tail -30 /tmp/accessibility-host-picker.log >&2
    tail -10 /tmp/accessibility-stub-picker.log >&2
    picker_status=2
  else
    set +e
    SCAN_SHARD= STUB_BASE="$PICKER_STUB_BASE" AXE_EXTRA_WIDTHS="${AXE_EXTRA_WIDTHS-375,320}" AXE_KNOWN_VIOLATIONS="$ROOT/test/axe-known-violations.txt" \
      node "$ROOT/scripts/axe-scan.mjs" "${BASE}/utforsker::list-picker-open"
    picker_status=$?
    if [ "$picker_status" -eq 0 ]; then
      GEOMETRY_WIDTHS=320 GEOMETRY_EXCEPT= \
        GEOMETRY_ASSERTIONS='no horizontal overflow,hidden means hidden,text a reader is meant to see has a box to see it in' \
        node "$ROOT/scripts/geometry-scan.mjs" "${BASE}/utforsker::list-picker-open"
      picker_status=$?
    fi
    set -e
  fi
else
  echo "==> list picker: scanned in shard 1/${SCAN_SHARD#*/}, not this one (${SCAN_SHARD})"
fi

# Anything non-zero is a finding, except the one code that means the step never ran.
findings=0
[ "$scan_status" -ne 0 ] && findings=1
if [ "$off_status" -ne 0 ] && [ "$off_status" -ne 2 ]; then
  findings=1
fi
if [ "$browser_status" -ne 0 ] && [ "$browser_status" -ne 2 ]; then
  findings=1
fi
if [ "$picker_status" -ne 0 ] && [ "$picker_status" -ne 2 ]; then
  findings=1
fi
if [ "$reflow_status" -ne 0 ] && [ "$reflow_status" -ne 2 ]; then
  findings=1
fi

# Every axe pass this run made reached its verdict, so a caller reading AXE_RESULTS_FILE may trust its lines (DevInfra-og3.42).
if [ -n "${AXE_RESULTS_FILE:-}" ] && [ "$scan_status" -le 1 ] && [ "$off_status" -le 1 ] && [ "$browser_status" -le 1 ] && [ "$picker_status" -le 1 ]; then
  printf '{"gate":"finished","axeRuns":%s}\n' "$axe_runs" >> "$AXE_RESULTS_FILE" \
    || { echo "could not write $AXE_RESULTS_FILE - TOOLING failure." >&2; exit 2; }
fi

echo
if [ "$module_status" -ne 0 ]; then
  module_failed
fi
if [ "$findings" -ne 0 ]; then
  cat >&2 <<'EOF'
Accessibility violations found. See the output above; an axe entry names the rule, the
element and a link to the fix, and a geometry failure names what was measured against what
was expected.

A failure at 320px is WCAG 1.4.10 Reflow: the page scrolls sideways at the width the
success criterion names, and no reader on a phone can get to what is off the edge.

Before you reach for a suppression: this gate is deliberately narrow, so a violation it
DID catch is very unlikely to be a false positive.
EOF
fi

# 2 from the geometry step is the scanner saying it could not run. Said after the guidance above
# rather than in place of it, because axe has already decided by this point and exiting 2 over a
# violation it found would report a page defect as a broken toolchain.
if [ "$off_status" -eq 2 ]; then
  echo "the pass with the code picker and AutofitColumns off could not run - TOOLING failure, so its states were not scanned." >&2

  if [ "$findings" -eq 0 ] && [ "$module_status" -eq 0 ]; then
    exit 2
  fi
fi

if [ "$browser_status" -eq 2 ]; then
  echo "the browser-list pass could not run - TOOLING failure, so that state was not scanned." >&2

  if [ "$findings" -eq 0 ] && [ "$module_status" -eq 0 ]; then
    exit 2
  fi
fi

if [ "$picker_status" -eq 2 ]; then
  echo "the list-picker pass could not run - TOOLING failure, so that state was not scanned." >&2

  if [ "$findings" -eq 0 ] && [ "$module_status" -eq 0 ]; then
    exit 2
  fi
fi

if [ "$reflow_status" -eq 2 ]; then
  echo "the 320px measurement could not run - TOOLING failure, so nothing was measured there." >&2

  if [ "$findings" -eq 0 ] && [ "$module_status" -eq 0 ]; then
    exit 2
  fi
fi

if [ "$findings" -ne 0 ] || [ "$module_status" -ne 0 ]; then
  exit 1
fi

cat <<'EOF'
No violations detected, and the kildeutforsker, the variable explorer's front page and the list tab
with the carry-over refused, with an imported list's notice and with «Velg liste»'s picker open fit
320px, the kildeutforsker's with every column on, the explorer's with its facets unfolded as well as at rest.

Read that literally. This gate sees the sample stylesheet, not the one the component
ships into, and automated checking cannot see missing structure at all. A green run is
evidence of no detected regression, and nothing more.

The 320px measurement is narrower still: three of the twenty-two assertions, on three pages, in
eight states - the kilder table at rest, with a row ticked and with every column on, the
variable explorer at rest and with Vis avgrensning and Utvid alle pressed, the list tab with the
signed-in carry-over refused, with an imported list's notice and with «Velg liste»'s picker open, and nothing else behind a press in the filter panel. Every other width and every other assertion belongs to
check-hostile-host.sh.

Why, at length: AGENTS.md, "Accessibility is a requirement, not a preference".
EOF
