#!/usr/bin/env bash
#
# Renders the component inside samples/HostileHost — helsedata's real stylesheet, helsedata's
# header positioned over the top of document flow — and measures it. Geometry first, then axe on
# the same page, because the two see different things and only one of them was here before.
#
# WHY THIS EXISTS. On 2026-09-03 four layout defects reached a branch having passed 1317 unit tests
# and eight axe states. All four were found by a human looking at the component inside helsedata,
# and all four were invisible to everything we run because the sample hosts render the package on a
# bare page: no author stylesheet whose element rules beat the browser's defaults, and no header
# over the content. Two of the four were collisions with rules only Stiler has. A synthesised
# stylesheet would have caught neither. (Fhi.Metadata-l9l2n.40)
#
# WHAT IT DOES NOT SEE, so nobody reads a green run as more than it is:
#   - general scrolled layouts: geometry measures at scroll offset 0; the toolbar step checks
#     its hidden state and the datasamling action's focus through a scroll;
#   - the search-only mount, which this host does not render. The kildeutforsker IS measured, on
#     /kilder, as of Fhi.Metadata-fih3y;
#   - widths other than the six in GEOMETRY_WIDTHS, 320 and 767, and any height at all — nothing here
#     asks about vertical layout. At 320 some assertions are left out in some states, by name;
#   - whether it LOOKS right. Boxes in the right places can still be the wrong design;
#   - the code picker and AutofitColumns off, except in the off pass at the end: list-row-picker-off,
#     variables-autofit-off and variable-detail at the six widths, 320 and 1279 with axe at 1440, explorer-tabs and
#     variables-shared-name at the six widths. No Tab walk there. The sample turns both on in Development. Likewise a signed-out reader's list in the browser, only in
#     list-browser-list, on a host started with MuninExplorer__Features__CodePicker and Sample__SignedOut;
#     its share (list-browser-list-share) is not driven here: check-accessibility.sh scans it (Fhi.Metadata-emsc0.3.19).
#   - of the signed-in carry-over, only its offer and its named refusal, in list-carry-over-refused; not its busy state,
#     a press that succeeds, the sentences after «Fjern disse radene», a failure that names nothing (Fhi.Metadata-emsc0.3.16),
#     or «Listen lagres allerede …» when another tab or view holds the claim (Fhi.Metadata-emsc0.3.22).
#   - an imported list's notice (list-import-notice): check-accessibility.sh scans it at 1280, 375 and 320 on the
#     sample stylesheet only, so its geometry under real Stiler rests on the declarations match (Fhi.Metadata-9huq2.42).
#
# Exits: 0 measured and correct; 1 measured and wrong; 3 not measured, because a geometry assertion
#        stopped firing against the defect it exists for; 2 could not measure at all (TOOLING).
#        Callers that report unattended runs need 1 and 3 apart — see devbox drift.yaml.
#
# Usage:  ./scripts/check-hostile-host.sh
# Needs:  dotnet, node (for npx), a Chrome/Chromium on PATH — and credentials for helsedata's
#         Azure Artifacts feed, because HostileHost has a PackageReference to
#         Fhi.Helsedata.Stiler. Locally that is the Azure Artifacts Credential Provider; in CI it
#         is VSS_NUGET_EXTERNAL_FEED_ENDPOINTS from a repository secret. See nuget.config.

set -euo pipefail

# Pinned, for the reason check-accessibility.sh pins them: an unpinned npx resolves to whatever is
# newest on the day, which turns an unrelated PR red for a reason nobody changed.
PLAYWRIGHT_VERSION="1.62.1"
AXE_PLAYWRIGHT_VERSION="4.10.1"

PORT="${HOSTILE_PORT:-5097}"
BASE="http://localhost:${PORT}"
STUB_PORT="${HOSTILE_STUB_PORT:-5096}"
STUB_BASE="http://127.0.0.1:${STUB_PORT}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
. "$ROOT/scripts/browser-path-guard.sh"
refuse_shared_browser_path
HOST_PROJECT="$ROOT/samples/HostileHost/HostileHost.csproj"

# `explorer-tabs` is the search results as they load; `explorer-list-tab` is the second tab open,
# which is the state defect 2 was found in and the only one where a panel is asked to be hidden at
# all. Both are on the front page.
#
# `/kilder::kilder-list` is the kildeutforsker, and it is the page most worth measuring: the kilder
# table is the widest thing this package draws and the only part whose overflow lands on the HOST's
# page. Three fixture problems had to be solved before it could go in - the Stiler pin, a
# deliberate host un-hide, and pins that need a tablist - and the widths and numbers are recorded
# on Fhi.Metadata-fih3y.
#
# `/kilder::kilder-counts` is the same table with Delkilder turned on, and it is here for one
# assertion: Delkilder starts hidden, so the count column whose alignment nothing else in either
# repository measures is also the one `kilder-list` never draws (Fhi.Metadata-y7ilr).
#
# `/kilder::kilder-columns` is the one state with «Kolonner» open: one menu at a time, so the list's
# states have shut it by the time «Last ned» is open. Its rows are what the label-beside-checkbox pin is for (Fhi.Metadata-l9l2n.232).
#
# `/kilder::kilde-facets` is here rather than only in check-accessibility.sh because the fold it
# stages is the browser's own and an author rule can beat it: helsedata's bare `div { display:
# block }` is what left a folded panel on screen at 3798px, and ModernHost's stylesheet cannot
# reproduce that. The state asserts a folded facet's values are off screen before it opens one, so
# this is the run where that assertion means anything (Fhi.Metadata-co3sf).
#
# `variable-detail-about`, `variable-whole` and `explorer-search-code` are where the stub's long code
# is drawn, and a code is one unbroken word: what decides the reflow width (Fhi.Metadata-ofg1h).
# `variable-detail` stays for the Data tab, which opens first (Fhi.Metadata-l9l2n.101).
# `variable-statistics` and `variable-statistics-suppressed` are that tab with numbers in it, which
# no captured variable has: the bars, and a sixty-character label beside its count (Fhi.Metadata-9mxmw).
#
# `filters-level-lines` and `filters-node-icons-off` unfold the facets, whose values include a
# variabelgruppe name with no break in it; only the label rule wraps it (Fhi.Metadata-7484a).
#
# `kilde-drilldown`, `kilde-datasamling`, `kilde-delkilde` and `variable-page` are the four detail pages whose fact
# lists count their tracks against the container; `variable-page` presses a row's name, because a
# `?variabelId=` load draws the drill-in's grid instead and measures nothing (Fhi.Metadata-2w7fx).
#
# `variables-advanced-form`, `variables-advanced-chips` and `variables-advanced-mesh` are avansert søk: its selects must
# shrink inside a 320 column under real Stiler, which the sample stylesheet cannot show (Fhi.Metadata-ipok2.2, ipok2.16).
TARGETS=(
  "/::explorer-tabs"
  "/::explorer-list-tab"
  "/::list-row-panel"
  "/::list-row-notes"
  "/::list-row-picker"
  "/::list-actions-menu"
  "/::list-actions-and-columns"
  "/::list-download-and-columns"
  "/::list-carry-over-refused"
  "/::search-download-open"
  "/::variable-detail"
  "/::variable-detail-about"
  "/::variable-detail-long-name"
  "/::variables-shared-name"
  "/::variables-autofit-panel"
  "/::variable-statistics"
  "/::variable-statistics-suppressed"
  "/::variable-whole"
  "/::explorer-search-code"
  "/::tree-collapsed"
  "/::tree-populated"
  "/::tree-empty-results"
  "/::tree-no-match"
  "/::filters-level-lines"
  "/::filters-node-icons-off"
  "/kilder::kilder-list"
  "/kilder::kilder-counts"
  "/kilder::kilder-columns"
  "/kilder::kilde-hierarchy-collapsed"
  "/kilder::kilde-hierarchy-expanded"
  "/kilder::kilde-hierarchy-metadata"
  # hierarchy-fixture.mjs: shapes hierarchy.json lacks, its empty and failing answers, and the variable
  # explorer's drill-in with Ikoner on and off, for Fhi.Metadata-zkl14.
  "/kilder?kilde=dddddddd-0000-4000-8000-000000000001::kilde-hierarchy-deep"
  "/kilder?kilde=dddddddd-0000-4000-8000-000000000002::kilde-hierarchy-empty"
  "/kilder?kilde=dddddddd-0000-4000-8000-000000000003::kilde-hierarchy-error"
  "/::variable-kilde-hierarchy"
  "/::variable-kilde-hierarchy-icons-off"
  "/kilder::kilde-facets"
  "/kilder::kilde-drilldown"
  "/kilder::kilde-datasamling"
  "/kilder::kilde-delkilde"
  "/::variable-page"
  "/::variables-advanced-form"
  "/::variables-advanced-chips"
  "/::variables-advanced-mesh"
)

host_pid=""
stub_pid=""
cleanup() {
  for pid in "$host_pid" "$stub_pid"; do
    if [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null; then
      kill "$pid" 2>/dev/null || true
      wait "$pid" 2>/dev/null || true
    fi
  done
}
trap cleanup EXIT

# Anything already answering on these ports is measured in place of what this run starts,
# stylesheet and all — an orphan from a previous run is the usual case, and a green run that
# belongs to someone else's page is the result.
for occupied in "$BASE/" "${STUB_BASE}/api/explorer/kilder"; do
  if curl -fsS -o /dev/null --max-time 2 "$occupied" 2>/dev/null; then
    echo "something is already listening on ${occupied} - TOOLING failure." >&2
    echo "stop it, or set HOSTILE_PORT / HOSTILE_STUB_PORT to free ports." >&2
    exit 2
  fi
done

echo "==> starting the stub API on ${STUB_BASE}"
node "$ROOT/scripts/axe-stub-api.mjs" "$STUB_PORT" >/tmp/hostile-stub.log 2>&1 &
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

if ! curl -fsS -o /dev/null --max-time 5 "${STUB_BASE}/api/explorer/kilder" 2>/dev/null; then
  echo "the stub API never answered on ${STUB_BASE} - TOOLING failure." >&2
  tail -10 /tmp/hostile-stub.log >&2
  exit 2
fi

# STILER_FROM_SOURCE=1 swaps the pinned package for the Stiler checkout beside this repository,
# which is the only way this port runs on a machine without the Azure Artifacts Credential
# Provider. What it then measures is that checkout, not the pinned package, so the
# run says which of the two it used and CI never sets it (Fhi.Metadata-wgwa0).
STILER_ARGS=()
if [ "${STILER_FROM_SOURCE:-0}" = "1" ]; then
  STILER_REPO="${STILER_REPO_PATH:-$ROOT/../Fhi.Helsedata.Stiler}"
  if [ ! -f "$STILER_REPO/Fhi.Helsedata.Stiler.csproj" ]; then
    echo "STILER_FROM_SOURCE=1 but no Stiler checkout at $STILER_REPO - TOOLING failure." >&2
    exit 2
  fi
  . "$ROOT/scripts/stiler-from-source.sh"
  ensure_stiler_css "$STILER_REPO"
  STILER_ARGS=(-p:UseLocalStiler=true "-p:StilerRepoPath=$STILER_REPO")
else
  echo "==> STILER: the pinned Fhi.Helsedata.Stiler package, as helsedata restore it"
fi

# Built here and started below, rather than `dotnet run`: that is a launcher which starts the app
# as a SEPARATE child, so nothing $! can name is the server, and the trap killed a shell while
# HostileHost kept the port. Started this way the host is one process, as the stub already was.
echo "==> building HostileHost"
if ! dotnet build "$HOST_PROJECT" "${STILER_ARGS[@]}" --nologo -v quiet >/tmp/hostile-build.log 2>&1; then
  echo "HostileHost would not build - TOOLING failure." >&2
  tail -20 /tmp/hostile-build.log >&2
  exit 2
fi

# set +e, because a plain assignment carries the substitution's status: `set -e` would abort here
# on an msbuild that failed, before the message below - and with its stderr on the build log rather
# than the screen, that abort says nothing at all.
set +e
HOST_DLL="$(dotnet msbuild "$HOST_PROJECT" "${STILER_ARGS[@]}" -getProperty:TargetPath -nologo 2>>/tmp/hostile-build.log | tr -d '\r')"
located=$?
set -e
if [ "$located" -ne 0 ] || [ -z "$HOST_DLL" ] || [ ! -f "$HOST_DLL" ]; then
  echo "could not find what the HostileHost build produced - TOOLING failure." >&2
  tail -20 /tmp/hostile-build.log >&2
  exit 2
fi

echo "==> starting HostileHost on ${BASE}"
# The environment and the content root `dotnet run` would have supplied, from launchSettings.json
# and the project directory. Nothing reads either when the build output is started directly, and
# Stiler's stylesheet is served as a Development static web asset.
MuninExplorer__ApiBaseUrl="$STUB_BASE" ASPNETCORE_ENVIRONMENT=Development \
  dotnet "$HOST_DLL" --urls "$BASE" --contentRoot "$ROOT/samples/HostileHost" \
  >/tmp/hostile-host.log 2>&1 &
host_pid=$!

echo "==> waiting for the host"
for _ in $(seq 1 90); do
  if curl -fsS -o /dev/null --max-time 2 "$BASE/" 2>/dev/null; then
    break
  fi
  if ! kill -0 "$host_pid" 2>/dev/null; then
    # 2, not 1: the host never came up, so nothing was measured. Reporting this as 1 tells an
    # unattended caller a layout defect was found, which is the confusion this exit code exists
    # to remove.
    echo "the host exited before it answered - TOOLING failure." >&2
    tail -30 /tmp/hostile-host.log >&2
    exit 2
  fi
  sleep 2
done

if ! curl -fsS -o /dev/null --max-time 5 "$BASE/" 2>/dev/null; then
  # Same reason as the loop above: unreachable is not wrong, it is unmeasured.
  echo "the host never answered on ${BASE} - TOOLING failure." >&2
  tail -30 /tmp/hostile-host.log >&2
  exit 2
fi

# The whole point of this host is that the stylesheet is helsedata's own, served out of the
# package's static web assets. If it 404s the page renders at browser defaults, every assertion
# holds, and the run is a green that means nothing. Checked here rather than assumed: a
# PackageReference that restored is not the same as an asset that is being served.
echo "==> checking Stiler is actually being served"
STILER="${BASE}/_content/Fhi.Helsedata.Stiler/css/main.css"
# Downloaded to a file rather than piped into grep. `grep -q` stops at the first match and closes
# the pipe, curl takes a SIGPIPE 350 kB from the end, and pipefail then reports the whole thing as
# a failure — a stylesheet that IS being served correctly, called missing.
stiler_copy="$(mktemp)"
if ! curl -fsS --max-time 10 -o "$stiler_copy" "$STILER" 2>/dev/null ||
   ! grep -q 'grid-template-columns: 384px' "$stiler_copy"; then
  rm -f "$stiler_copy"
  echo "the Stiler stylesheet is missing or is not the real one - TOOLING failure." >&2
  echo "expected ${STILER} to carry .munin-explorer's 384px grid." >&2
  exit 2
fi
rm -f "$stiler_copy"

SETTLE_MS="${ACCESSIBILITY_SETTLE_MS:-4000}"

echo "==> installing the scanner"
npm install --prefix "$ROOT" --no-save --silent \
    "playwright@${PLAYWRIGHT_VERSION}" \
    "@axe-core/playwright@${AXE_PLAYWRIGHT_VERSION}" >/tmp/hostile-npm-install.log 2>&1 || {
  echo "could not install the scanner - TOOLING failure." >&2
  tail -10 /tmp/hostile-npm-install.log >&2
  exit 2
}

# Skipped when a channel is set: that browser is already installed. Bounded, so a hung install reads
# as TOOLING rather than as the caller's timeout (Fhi.Metadata-l9l2n.131).
if [ -z "${PLAYWRIGHT_BROWSER_CHANNEL:-}" ]; then
  timeout 600 npx --prefix "$ROOT" --yes playwright install chromium >/tmp/hostile-pw-install.log 2>&1 || {
    echo "could not install chromium - TOOLING failure." >&2
    echo "PLAYWRIGHT_BROWSER_CHANNEL=msedge uses an installed browser instead (a different engine build)." >&2
    tail -10 /tmp/hostile-pw-install.log >&2
    exit 2
  }
  # A Linux box with no root and no browser libraries, the Forge's, gets them unpacked into a prefix.
  . "$ROOT/scripts/chromium-deps.sh"
  chromium_deps_ensure || { echo "could not provide chromium's libraries - TOOLING failure." >&2; exit 2; }
else
  echo "==> BROWSER: ${PLAYWRIGHT_BROWSER_CHANNEL} (not the bundled chromium)"
fi

urls=()
for t in "${TARGETS[@]}"; do urls+=("${BASE}${t}"); done

set +e
GEOMETRY_EXCEPT= ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" node "$ROOT/scripts/geometry-scan.mjs" "${urls[@]}"
geometry_status=$?
set -e

[ "$geometry_status" -eq 2 ] && exit 2

# 320px, WCAG 1.4.10 Reflow. Each call leaves out only what fails in its states today, with the bead
# that says why; an open bead's last step is deleting its call's exception. The last two calls
# measure Stiler's card breakpoints instead; an exported REFLOW_WIDTH would move every call.
unset REFLOW_WIDTH
reflow_status=0
reflow() {
  local except="$1"; shift
  local urls=() t status
  for t in "$@"; do urls+=("${BASE}${t}"); done
  set +e
  GEOMETRY_ASSERTIONS= GEOMETRY_WIDTHS="${REFLOW_WIDTH:-320}" GEOMETRY_EXCEPT="$except" \
    ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" \
    node "$ROOT/scripts/geometry-scan.mjs" "${urls[@]}"
  status=$?
  set -e
  [ "$status" -eq 2 ] && exit 2
  [ "$status" -ne 0 ] && reflow_status=1
  return 0
}

echo
echo "==> measuring the reflow width WCAG 1.4.10 names"
reflow "" "/::explorer-tabs" "/::explorer-list-tab" "/::list-row-panel" "/::list-row-notes" "/::list-row-picker" \
  "/::list-actions-menu" "/::list-actions-and-columns" "/::list-download-and-columns" "/::search-download-open"
# The signed-in carry-over refused: its offer and «Fjern disse radene» beside the list's controls (Fhi.Metadata-emsc0.3.16).
reflow "" "/::list-carry-over-refused"
# The closed column picker hangs 2px off the left edge; Fhi.Metadata-abmom records why that stays.
reflow "the component stays inside the box the host gave it" \
  "/kilder::kilder-list" "/kilder::kilder-counts" "/kilder::kilde-facets"
# «Kolonner» open on the cards, with every assertion: the picker is open here, not closed (Fhi.Metadata-l9l2n.232).
reflow "" "/kilder::kilder-columns"
# Fhi.Metadata-s9h1k's exception went with Stiler 0.1.79, which breaks a long value rather than
# widening its column; samples/HostileHost pins a release at or after it.
reflow "" \
  "/kilder::kilde-hierarchy-collapsed" "/kilder::kilde-hierarchy-expanded" "/kilder::kilde-hierarchy-metadata"
reflow "" \
  "/kilder?kilde=dddddddd-0000-4000-8000-000000000001::kilde-hierarchy-deep" \
  "/kilder?kilde=dddddddd-0000-4000-8000-000000000002::kilde-hierarchy-empty" \
  "/kilder?kilde=dddddddd-0000-4000-8000-000000000003::kilde-hierarchy-error"
reflow "" "/::variable-kilde-hierarchy" "/::variable-kilde-hierarchy-icons-off"
# The states the stub's long code reaches: the row panel's Kode, the whole-variable page's heading
# and fact row, and the result count that quotes a searched term (Fhi.Metadata-ofg1h).
reflow "" "/::variable-detail" "/::variable-detail-about" "/::variable-whole" "/::explorer-search-code"
# The drawer heading's unbroken name (Fhi.Metadata-yaco2).
reflow "" "/::variable-detail-long-name"
# Rows sharing an unbroken name, each with its code under it, of 41 and 59 characters (Fhi.Metadata-l9l2n.161).
reflow "" "/::variables-shared-name"
# The autofit list's cards, with a row opened and its panel's save button focused (Fhi.Metadata-8mscz.3).
reflow "" "/::variables-autofit-panel"
# The Data tab's coverage bar and frequency list, and the long label wrapping in it (Fhi.Metadata-9mxmw).
reflow "" "/::variable-statistics" "/::variable-statistics-suppressed"
reflow "" "/::tree-collapsed" "/::tree-populated" "/::tree-empty-results" "/::tree-no-match"
# The facets unfolded, and the unbroken variabelgruppe name in them (Fhi.Metadata-7484a).
reflow "" "/::filters-level-lines" "/::filters-node-icons-off"
# The four detail pages' fact lists, one track at 320 (Fhi.Metadata-2w7fx).
reflow "" "/kilder::kilde-drilldown" "/kilder::kilde-datasamling" "/kilder::kilde-delkilde" "/::variable-page"
# Avansert søk's form and its wrapping chips, whose selects must shrink inside 320 under Stiler (Fhi.Metadata-ipok2.2).
reflow "" "/::variables-advanced-form" "/::variables-advanced-chips" "/::variables-advanced-mesh"
# 767 is the widest width Stiler still draws the kilde cards at (Fhi.Metadata-n8ygv), 1279 the list's (Fhi.Metadata-b2w2z).
REFLOW_WIDTH=767 reflow "" "/kilder::kilde-hierarchy-metadata"
REFLOW_WIDTH=1279 reflow "" "/::explorer-list-tab" "/::list-row-panel" "/::list-row-notes"

# An assertion that has quietly stopped measuring anything reports success forever, so each one is
# handed a page carrying the defect it was written for and required to say so.
set +e
ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" node "$ROOT/scripts/geometry-negative-control.mjs" "$BASE"
control_status=$?
set -e

[ "$control_status" -eq 2 ] && exit 2

# Real Tab presses, read off document.activeElement: a stop inside a [hidden] subtree, or with no
# box, is one a keyboard reader lands on and cannot see. Only this host has the `div { display:
# block }` that makes a hidden panel focusable at all (Fhi.Metadata-w8sms).
echo
echo "==> walking the Tab order"
set +e
ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" node "$ROOT/scripts/tab-stop-scan.mjs" \
  "${BASE}/::explorer-tabs" "${BASE}/::explorer-list-tab" \
  "${BASE}/::variable-detail" "${BASE}/::variable-detail-about"
tab_stop_status=$?
set -e

[ "$tab_stop_status" -eq 2 ] && exit 2

# Hidden toolbar actions must stay out of the Tab order even if the optional module fails.
set +e
node "$ROOT/scripts/sticky-toolbar-scan.mjs" "$BASE"
toolbar_status=$?
set -e
[ "$toolbar_status" -eq 2 ] && exit 2

# axe on the same page, and it is not a duplicate of the accessibility job: that one scans
# ModernHost, where the cascade is the sample stylesheet's. A contrast or focus rule can hold
# there and fail here, because here the colours are helsedata's.
# 1440, not axe-scan's usual 1280: Stiler's own `@media (max-width: 1280px)` collapses every result
# row to zero height (Fhi.Metadata-l9l2n.41), so at the default viewport the states cannot be
# entered at all and the scan stops before it judges anything. Drop this line the day that lands.
set +e
# One width and no known list: what Stiler itself does at 1440 is this scan's question, and every
# finding here is one to see rather than one a sample-host line excuses (Fhi.Metadata-mhqx0.1).
AXE_EXTRA_WIDTHS= AXE_KNOWN_VIOLATIONS= \
ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" AXE_VIEWPORT_WIDTH=1440 AXE_VIEWPORT_HEIGHT=900   node "$ROOT/scripts/axe-scan.mjs" "${urls[@]}"
axe_status=$?
set -e

[ "$axe_status" -eq 2 ] && exit 2

# The sample turns the code picker and AutofitColumns on in Development, so everything above sees them on. The shape a host ships by
# default is measured once more with both off, against Stiler: geometry, then axe (Fhi.Metadata-l9l2n.174, Fhi.Metadata-8mscz.3).
echo
echo "==> the opened row and the result list with the code picker and AutofitColumns off"
# Returns 2 rather than exiting, so the unmeasured verdict (exit 3) further down is still given first.
picker_off_pass() {
  local status worst=0
  kill "$host_pid" 2>/dev/null || true
  wait "$host_pid" 2>/dev/null || true
  MuninExplorer__ApiBaseUrl="$STUB_BASE" MuninExplorer__Features__AutofitColumns=false MuninExplorer__Features__CodePicker=false ASPNETCORE_ENVIRONMENT=Development \
    dotnet "$HOST_DLL" --urls "$BASE" --contentRoot "$ROOT/samples/HostileHost" \
    >/tmp/hostile-host-off.log 2>&1 &
  host_pid=$!
  for _ in $(seq 1 90); do
    curl -fsS -o /dev/null --max-time 2 "$BASE/" 2>/dev/null && break
    kill -0 "$host_pid" 2>/dev/null || break
    sleep 2
  done
  if ! curl -fsS -o /dev/null --max-time 5 "$BASE/" 2>/dev/null; then
    echo "the host with the code picker and AutofitColumns off never answered - TOOLING failure." >&2
    tail -30 /tmp/hostile-host-off.log >&2
    return 2
  fi
  GEOMETRY_EXCEPT= ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" node "$ROOT/scripts/geometry-scan.mjs" "${BASE}/::list-row-picker-off"
  status=$?
  [ "$status" -eq 2 ] && return 2
  [ "$status" -ne 0 ] && worst=1
  # The result list as a host without AutofitColumns draws it (Fhi.Metadata-8mscz.3).
  GEOMETRY_EXCEPT= ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" node "$ROOT/scripts/geometry-scan.mjs" \
    "${BASE}/::variables-autofit-off" "${BASE}/::variables-shared-name" "${BASE}/::explorer-tabs" "${BASE}/::variable-detail"
  status=$?
  [ "$status" -eq 2 ] && return 2
  [ "$status" -ne 0 ] && worst=1
  # The controls for the list with autofit off; a quiet one is the exit-3 verdict below.
  GEOMETRY_CONTROL_AUTOFIT=off ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" \
    node "$ROOT/scripts/geometry-negative-control.mjs" "$BASE"
  status=$?
  [ "$status" -eq 2 ] && return 2
  [ "$status" -ne 0 ] && control_status=1
  for width in 320 1279; do
    GEOMETRY_ASSERTIONS= GEOMETRY_WIDTHS=$width GEOMETRY_EXCEPT= ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" \
      node "$ROOT/scripts/geometry-scan.mjs" "${BASE}/::list-row-picker-off" "${BASE}/::variables-autofit-off" "${BASE}/::variable-detail"
    status=$?
    [ "$status" -eq 2 ] && return 2
    [ "$status" -ne 0 ] && worst=1
  done
  AXE_EXTRA_WIDTHS= AXE_KNOWN_VIOLATIONS= \
  ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" AXE_VIEWPORT_WIDTH=1440 AXE_VIEWPORT_HEIGHT=900 \
    node "$ROOT/scripts/axe-scan.mjs" "${BASE}/::list-row-picker-off" "${BASE}/::variables-autofit-off" "${BASE}/::variable-detail"
  status=$?
  [ "$status" -eq 2 ] && return 2
  [ "$status" -ne 0 ] && worst=1
  return "$worst"
}
set +e
picker_off_pass
off_status=$?
set -e

# A signed-out reader's list in the browser: the same pass on a host started with the sample's sign-out switch (and
# CodePicker set explicitly) (Fhi.Metadata-emsc0.3.12).
echo
echo "==> a signed-out reader's list in the browser"
browser_list_pass() {
  local status worst=0
  kill "$host_pid" 2>/dev/null || true
  wait "$host_pid" 2>/dev/null || true
  MuninExplorer__ApiBaseUrl="$STUB_BASE" MuninExplorer__Features__CodePicker=true Sample__SignedOut=true ASPNETCORE_ENVIRONMENT=Development \
    dotnet "$HOST_DLL" --urls "$BASE" --contentRoot "$ROOT/samples/HostileHost" \
    >/tmp/hostile-host-browser-list.log 2>&1 &
  host_pid=$!
  for _ in $(seq 1 90); do
    curl -fsS -o /dev/null --max-time 2 "$BASE/" 2>/dev/null && break
    kill -0 "$host_pid" 2>/dev/null || break
    sleep 2
  done
  if ! curl -fsS -o /dev/null --max-time 5 "$BASE/" 2>/dev/null; then
    echo "the host with the browser list on never answered - TOOLING failure." >&2
    tail -30 /tmp/hostile-host-browser-list.log >&2
    return 2
  fi
  GEOMETRY_EXCEPT= ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" node "$ROOT/scripts/geometry-scan.mjs" "${BASE}/::list-browser-list"
  status=$?
  [ "$status" -eq 2 ] && return 2
  [ "$status" -ne 0 ] && worst=1
  for width in 320 1279; do
    GEOMETRY_ASSERTIONS= GEOMETRY_WIDTHS=$width GEOMETRY_EXCEPT= ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" \
      node "$ROOT/scripts/geometry-scan.mjs" "${BASE}/::list-browser-list"
    status=$?
    [ "$status" -eq 2 ] && return 2
    [ "$status" -ne 0 ] && worst=1
  done
  AXE_EXTRA_WIDTHS= AXE_KNOWN_VIOLATIONS= \
  ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" AXE_VIEWPORT_WIDTH=1440 AXE_VIEWPORT_HEIGHT=900 \
    node "$ROOT/scripts/axe-scan.mjs" "${BASE}/::list-browser-list"
  status=$?
  [ "$status" -eq 2 ] && return 2
  [ "$status" -ne 0 ] && worst=1
  return "$worst"
}
set +e
browser_list_pass
browser_status=$?
set -e

echo
if [ "$control_status" -ne 0 ] || [ "$toolbar_status" -eq 3 ]; then
  cat >&2 <<'EOF'
A geometry or toolbar assertion did not fire against the defect it exists for.

Read the geometry result above as unmeasured, whichever way it went: an assertion that holds
against a page carrying its own defect is not passing, it is absent.
EOF
  # 3, NOT 1, AND IT IS A CONTRACT, not a tidier number. 1 says the component renders wrong; this
  # says nobody knows how it renders, which is a different thing to be told at 04:00. The nightly
  # sidecar files the two under different titles off this code (Fhi.Metadata-pvwzl); 2 is taken by
  # the TOOLING failures above.
  exit 3
fi

# Same contract as the control above: the walk missed the stop it planted, so nothing was measured.
if [ "$tab_stop_status" -eq 3 ]; then
  echo "The Tab walk never landed on the hidden stop it plants; read its result above as unmeasured." >&2
  exit 3
fi

# The off pass's TOOLING failure is reported here, after the exit-3 verdicts above and before exit 1.
if [ "$off_status" -eq 2 ]; then
  echo "the pass with the code picker and AutofitColumns off could not run - TOOLING failure, so its states were not measured." >&2
  exit 2
fi
if [ "$browser_status" -eq 2 ]; then
  echo "the browser-list pass could not run - TOOLING failure, so that state was not measured." >&2
  exit 2
fi

if [ "$geometry_status" -ne 0 ] || [ "$reflow_status" -ne 0 ] || [ "$axe_status" -ne 0 ] || [ "$tab_stop_status" -ne 0 ] || [ "$toolbar_status" -ne 0 ] || [ "$off_status" -ne 0 ] || [ "$browser_status" -ne 0 ]; then
  cat >&2 <<'EOF'
The component does not render correctly inside helsedata's stylesheet and chrome.

Each failure above names what was measured and what was expected. A geometry failure marked
[invariant] is a property of any correct rendering and is very unlikely to be a false positive;
one marked [pin] is a replay of a defect from 2026-09-03 and says that defect is back.

scripts/geometry-assertions.mjs says which is which and why.
EOF
  exit 1
fi

cat <<'EOF'
Every geometry assertion that applies held, each one still fires against the defect it exists
for, and axe found no violations - against helsedata's real stylesheet.

Read that for what it is. The toolbar checks cover hiding and the compact action's focus.
The geometry checks say the boxes are where they should be at six widths and at
scroll offset 0, and at 320 minus the gaps the reflow step names, on the front page and on the
kildeutforsker; it does not say the page looks
right, and it says nothing at all about the search-only mount this host does not render. The
header of this script lists the rest. Assertions printed `n/a` measured nothing on that page or
at that width and say so; they are not passes.
EOF
