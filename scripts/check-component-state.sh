#!/usr/bin/env bash
#
# Drives the component in a real browser and asks whether the DOM and the component still agree
# after a press the component REFUSED. Nothing else here does: bUnit renders a render tree, so the
# browser's own flip of a checkbox — which happens before any handler runs — never happens in it.
#
# It asks the contents nav a neighbouring question on the same terms: what a browser RESOLVES an
# href to against the page's <base> element — neither of which a render tree has.
# A criteria fragment jump is also measured at desktop/mobile widths under a fixed test header;
# removing its anchor class must reproduce the obscured heading (Fhi.Metadata-17k34).
#
# It asks the facet tree's branch disclosures a neighbouring question, and for the same reason: a
# shut branch's values have to be absent from the page rather than hidden on it, and a tab order is
# not something a render tree has. (Fhi.Metadata-adog5)
#
# WHY THIS EXISTS. The column picker and the facet panel both call
# `builder.SetUpdatesAttributeName("checked")`, and it is there for one reason: a render that equals
# the render before it writes nothing back to the DOM, so a press the component declines leaves the
# browser's tick standing over a column that is still drawn, or a filter that is off. Removing
# either call leaves every test in test/ green — measured rather than assumed, once per call site —
# because the disagreement is invisible to bUnit. This run fails on either, and each removal fails
# only its own assertion. (Fhi.Metadata-1s7z1)
#
# It asks the filter panel's Ikoner switch a question of the same shape over a press it ACCEPTS:
# the glyph slot sits inside the label the checkbox is in, so what a redraw does to the browser's
# own tick beside it is a question a render tree cannot answer. (Fhi.Metadata-kd9ts)
#
# And it asks both row chevrons which PICTURE they draw in each of their four states. That is a
# question about a cascade rather than about a class name: base icon rules draw the rest state and
# the explorer's hover rules sit over them (Fhi.Metadata-trfs0), and no test in test/ resolves a
# rule at all. (Fhi.Metadata-l9l2n.84)
#
# And it asks a detail page's sticky fact bar when it appears, which is neither a press nor a render
# tree question at all: the bar is drawn hidden and an IntersectionObserver shows it, so the answer
# depends on a viewport and a scroll position. The half that matters is the one a headless assertion
# can still pin — that the bar is away on a viewport short enough for the hero row to start BELOW the
# fold, which is where a page load starts and where dropping the `boundingClientRect.top < 0` half of
# the predicate would flash it. (Fhi.Metadata-35w0p.28)
# The kilde drill-in is JUMPED past that row and back in single steps as well, and its contents nav
# is pressed both ways: an observer is told nothing by a jump, so the module reads the row's own box
# instead, and nothing but a browser can tell the two mechanisms apart (Fhi.Metadata-14j7i).
# The collection's compact primary action is also focused while the hero returns, then blurred:
# hiding its ancestor during focus would strand a keyboard reader (Fhi.Metadata-35w0p.23.4).
# A whole-variable contents jump at 320px must clear the wrapped bar and keep its entry current;
# disconnecting the contents observer must reproduce the covered heading (Fhi.Metadata-r0qd6).
#
# And it follows a kilde row's "Vis alle variabler" link and goes Back, asking that the row comes
# back open at the scroll position it was left at — a save racing the router (Fhi.Metadata-95j8b).
#
# And it types a word into the two fields that filter as they are typed, the code picker's search and «Velg liste»'s, and
# straight on after Enter into four that are sent on Enter: the kilde facet's search, the kildeutforsker's facet search,
# the MeSH search and a condition's text value. It goes through a proxy that delays every chunk 150 ms each way: a field
# the server writes back to loses letters mostly when the circuit is slower than the reader (Fhi.Metadata-l9l2n.237,
# Fhi.Metadata-l9l2n.255).
#
# WHAT IT DOES NOT SEE, so nobody reads a green run as more than it is:
#   - the assertions in state-assertions.mjs and tree-assertions.mjs are the whole of it;
#     the clicks each one needs to reach its
#     subject are setup rather than subject. scripts/state-assertions.mjs lists what that leaves
#     out — the kildeutforsker's copy of the same picker, the facet panel's other refusal path,
#     the contents nav's focus step, the sticky bar's paint timing, and every other control in the
#     component;
#   - another field that filters as it is typed or is sent on Enter, until someone adds it to slowTypingAssertions; nor
#     what a condition's text value is sent as, only that its field keeps the letters;
#   - one press per call site. The picker's other columns and the panel's other facets go the same
#     way by construction, but by construction is not measured;
#   - the sample stylesheet, not helsedata's. This runs ModernHost, as check-accessibility.sh does,
#     because a control's own state is mostly not a question about CSS. The chevron assertions are,
#     and what they measure is the sample's MIRROR of HostileHost's pinned Stiler rather than any Stiler a host
#     has restored; what a rule of Stiler's does to the same markup is check-hostile-host.sh's;
#   - whether the refusal is the RIGHT rule. It asks the picker and the header to say the same
#     thing, not whether the last column should be the one that cannot be turned off.
#
# Usage:  ./scripts/check-component-state.sh   (SCAN_SHARD=k/n runs the k-th of n slices of the (page,
#         assertion) pairs, as CI does with 4; unset runs everything)
# Needs:  dotnet, node (for npx), and a Chrome/Chromium on PATH. No feed credentials: a control's
#         own state does not depend on a stylesheet. PLAYWRIGHT_BROWSER_CHANNEL=msedge runs an
#         installed browser instead of the bundled chromium; the run says which it used and CI sets
#         neither.

set -euo pipefail

# Pinned, for the reason check-accessibility.sh pins it: an unpinned npx resolves to whatever is
# newest on the day, which turns an unrelated PR red for a reason nobody changed.
PLAYWRIGHT_VERSION="1.62.1"

PORT="${STATE_PORT:-5095}"
BASE="http://localhost:${PORT}"
STUB_PORT="${STATE_STUB_PORT:-5094}"
STUB_BASE="http://127.0.0.1:${STUB_PORT}"
SLOW_PORT="${STATE_SLOW_PORT:-5093}"
SLOW_BASE="http://127.0.0.1:${SLOW_PORT}"
TYPING_STUB_PORT="${STATE_TYPING_STUB_PORT:-5091}"
TYPING_STUB_BASE="http://127.0.0.1:${TYPING_STUB_PORT}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
. "$ROOT/scripts/browser-path-guard.sh"
refuse_shared_browser_path
HOST_PROJECT="$ROOT/samples/ModernHost/ModernHost.csproj"

# `/` is VariableSearch on its own, which is where the four refused presses live: the column picker
# above the results and the facet panel beside them. `variables-list` is the state that waits for a
# row, so no assertion stages a press against a list whose data never arrived.
#
# The last two are a contents nav drawn over a path WITH a query, which is what the nav assertion
# needs: ModernHost's App.razor emits `<base href="/">`, and a bare `#id` href resolves against
# that rather than against the page, which is how every entry came to leave the kilde for the site
# root on helsedata (Fhi.Metadata-l9l2n.114). Two of them rather than one because the address is
# reached two ways — `/kilder` mounts the sample's own wrapper, which navigates, so the nav reads
# NavigationManager; `/utforsker` mounts VariableExplorer, which moves the address bar with
# history.replaceState and so has to hand the nav an address Blazor was never told about.
#
# `/kilder` is entered twice: the hierarchy of one kilde for the nav, and the list of them all for
# Kelda's row chevron, which is a control on the list page and gone by the time a kilde is open.
#
# The last two are for Back and Forward: VariableExplorer and KildeExplorer write their own history
# entries, which the bare components on `/` and `/kilder` leave to the page (Fhi.Metadata-l9l2n.124).
TARGETS=(
  "/::tree-collapsed"
  "/::tree-populated"
  "/::tree-empty-results"
  "/::variables-list"
  "/kilder::kilde-hierarchy-collapsed"
  "/kilder::kilder-list"
  "/utforsker::variable-whole"
  "/utforsker::variable-datasamling"
  "/utforsker::explorer-tabs"
  "/utforsker::explorer-list-tab"
  "/::variable-detail"
  "/utforsker::utforsker-list"
  "/kildeutforsker::kildeutforsker-list"
)

host_pid=""
stub_pid=""
slow_pid=""
typing_stub_pid=""
cleanup() {
  for pid in "$host_pid" "$stub_pid" "$slow_pid" "$typing_stub_pid"; do
    if [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null; then
      kill "$pid" 2>/dev/null || true
      wait "$pid" 2>/dev/null || true
    fi
  done
}

# Anything already answering on these ports is driven in place of what this run starts — an orphan
# from a previous run is the usual case, and a green run that belongs to someone else's page is the
# result. Worse here than in the sibling scans: this one ARMS a failure at the stub, so a stub that
# is not ours would be handed one and never spend it.
#
# Before the trap is armed, so the one exit path that has established the process is somebody
# else's does not then kill it - and kill it silently, having just asked them to stop it themselves.
for occupied in "$BASE/" "${STUB_BASE}/api/explorer/kilder" "$SLOW_BASE/" "${TYPING_STUB_BASE}/api/explorer/kilder"; do
  if curl -fsS -o /dev/null --max-time 2 "$occupied" 2>/dev/null; then
    echo "something is already listening on ${occupied} - TOOLING failure." >&2
    echo "stop it, or set STATE_PORT / STATE_STUB_PORT / STATE_SLOW_PORT / STATE_TYPING_STUB_PORT to free ports." >&2
    exit 2
  fi
done

trap cleanup EXIT

echo "==> starting the stub API on ${STUB_BASE}"
node "$ROOT/scripts/axe-stub-api.mjs" "$STUB_PORT" >/tmp/state-stub.log 2>&1 &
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
  tail -10 /tmp/state-stub.log >&2
  exit 2
fi

# Built here and started below, rather than `dotnet run`: that is a launcher which starts the app
# as a SEPARATE child, so nothing $! can name is the server, and the trap killed a shell while
# ModernHost kept the port. Started this way the host is one process, as the stub already was.
echo "==> building ModernHost"
if ! dotnet build "$HOST_PROJECT" --nologo -v quiet >/tmp/state-build.log 2>&1; then
  echo "ModernHost would not build - TOOLING failure." >&2
  tail -20 /tmp/state-build.log >&2
  exit 2
fi

# set +e, because a plain assignment carries the substitution's status: `set -e` would abort here
# on an msbuild that failed, before the message below - and with its stderr on the build log rather
# than the screen, that abort says nothing at all.
set +e
HOST_DLL="$(dotnet msbuild "$HOST_PROJECT" -getProperty:TargetPath -nologo 2>>/tmp/state-build.log | tr -d '\r')"
located=$?
set -e
if [ "$located" -ne 0 ] || [ -z "$HOST_DLL" ] || [ ! -f "$HOST_DLL" ]; then
  echo "could not find what the ModernHost build produced - TOOLING failure." >&2
  tail -20 /tmp/state-build.log >&2
  exit 2
fi

echo "==> starting ModernHost on ${BASE}"
# The environment and the content root `dotnet run` would have supplied, from launchSettings.json
# and the project directory. Nothing reads either when the build output is started directly, and
# the sample's stylesheet and the RCL's interop are Development-only assets.
MuninExplorer__ApiBaseUrl="$STUB_BASE" ASPNETCORE_ENVIRONMENT=Development \
  dotnet "$HOST_DLL" --urls "$BASE" --contentRoot "$ROOT/samples/ModernHost" \
  >/tmp/state-host.log 2>&1 &
host_pid=$!

echo "==> waiting for the host"
for _ in $(seq 1 60); do
  if curl -fsS -o /dev/null --max-time 2 "$BASE/" 2>/dev/null; then
    break
  fi
  if ! kill -0 "$host_pid" 2>/dev/null; then
    echo "the host exited before it answered - TOOLING failure." >&2
    tail -30 /tmp/state-host.log >&2
    exit 2
  fi
  sleep 2
done

if ! curl -fsS -o /dev/null --max-time 5 "$BASE/" 2>/dev/null; then
  echo "the host never answered on ${BASE} - TOOLING failure." >&2
  tail -30 /tmp/state-host.log >&2
  exit 2
fi

SETTLE_MS="${ACCESSIBILITY_SETTLE_MS:-4000}"

echo "==> installing the driver"
# Without a manifest, npm otherwise finds a parent checkout's node_modules from a worktree.
npm install --prefix "$ROOT" --no-save --silent "playwright@${PLAYWRIGHT_VERSION}" >/tmp/state-npm-install.log 2>&1 || {
  echo "could not install the driver - TOOLING failure." >&2
  tail -10 /tmp/state-npm-install.log >&2
  exit 2
}

# Skipped when a channel is set: that browser is already installed. Bounded, so a hung install reads
# as TOOLING rather than as the caller's timeout (Fhi.Metadata-l9l2n.131).
if [ -z "${PLAYWRIGHT_BROWSER_CHANNEL:-}" ]; then
  timeout 600 npx --prefix "$ROOT" --yes playwright install chromium >/tmp/state-pw-install.log 2>&1 || {
    echo "could not install chromium - TOOLING failure." >&2
    echo "PLAYWRIGHT_BROWSER_CHANNEL=msedge uses an installed browser instead (a different engine build)." >&2
    tail -10 /tmp/state-pw-install.log >&2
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
ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" STATE_STUB_BASE="$STUB_BASE" \
  node "$ROOT/scripts/state-scan.mjs" "${urls[@]}"
scan_status=$?
set -e

# A pass that could not run answers 2 before anything else starts (the reason is below).
if [ "$scan_status" -eq 2 ]; then
  exit 2
fi

# A signed-out reader's list in the browser needs a host started with the sample's sign-out switch, as
# check-accessibility.sh starts one; in shard 1 only, like that pass (Fhi.Metadata-emsc0.3.13).
if [ -z "${SCAN_SHARD:-}" ] || [ "${SCAN_SHARD%%/*}" = 1 ]; then
  echo
  echo "==> a signed-out reader's list in the browser"
  kill "$host_pid" 2>/dev/null || true
  wait "$host_pid" 2>/dev/null || true
  MuninExplorer__ApiBaseUrl="$STUB_BASE" MuninExplorer__Features__CodePicker=true Sample__SignedOut=true \
    ASPNETCORE_ENVIRONMENT=Development \
    dotnet "$HOST_DLL" --urls "$BASE" --contentRoot "$ROOT/samples/ModernHost" \
    >/tmp/state-host-browser-list.log 2>&1 &
  host_pid=$!
  for _ in $(seq 1 60); do
    curl -fsS -o /dev/null --max-time 2 "$BASE/" 2>/dev/null && break
    kill -0 "$host_pid" 2>/dev/null || break
    sleep 2
  done
  if ! curl -fsS -o /dev/null --max-time 5 "$BASE/" 2>/dev/null; then
    echo "the host with the browser list on never answered - TOOLING failure." >&2
    tail -30 /tmp/state-host-browser-list.log >&2
    exit 2
  fi
  set +e
  SCAN_SHARD= ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" STATE_STUB_BASE="$STUB_BASE" \
    node "$ROOT/scripts/state-scan.mjs" "${BASE}/utforsker::list-browser-list"
  browser_status=$?
  set -e
  if [ "$browser_status" -eq 2 ]; then
    exit 2
  elif [ "$browser_status" -ne 0 ]; then
    scan_status=$browser_status
  fi
else
  echo "==> browser list: run in shard 1/${SCAN_SHARD#*/}, not this one (${SCAN_SHARD})"
fi

# The fields a slow circuit can take letters from, typed into through a delayed one. Three are drawn only for long data
# (8 lists, over 200 codes, over 10 databehandlere), so on a stub of its own; in shard 2 only, since shard 1 has the pass
# above (Fhi.Metadata-l9l2n.237, Fhi.Metadata-l9l2n.255).
if [ -z "${SCAN_SHARD:-}" ] || [ "$SCAN_SHARD" = 1/1 ] || [ "${SCAN_SHARD%%/*}" = 2 ]; then
  echo
  echo "==> typing through a slow circuit"
  STUB_MY_LISTS_PAD=12 STUB_LARGE_CODES=1 STUB_LONG_FACET=1 node "$ROOT/scripts/axe-stub-api.mjs" "$TYPING_STUB_PORT" >/tmp/state-stub-typing.log 2>&1 &
  typing_stub_pid=$!
  node "$ROOT/scripts/delay-proxy.mjs" "$SLOW_PORT" "$PORT" 150 >/tmp/state-delay-proxy.log 2>&1 &
  slow_pid=$!
  kill "$host_pid" 2>/dev/null || true
  wait "$host_pid" 2>/dev/null || true
  MuninExplorer__ApiBaseUrl="$TYPING_STUB_BASE" MuninExplorer__Features__CodePicker=true MuninExplorer__Features__ListPicker=true \
    MuninExplorer__Features__AdvancedSearch=true ASPNETCORE_ENVIRONMENT=Development \
    dotnet "$HOST_DLL" --urls "$BASE" --contentRoot "$ROOT/samples/ModernHost" \
    >/tmp/state-host-typing.log 2>&1 &
  host_pid=$!
  for _ in $(seq 1 60); do
    curl -fsS -o /dev/null --max-time 5 "$SLOW_BASE/" 2>/dev/null \
      && curl -fsS -o /dev/null --max-time 2 "${TYPING_STUB_BASE}/api/explorer/kilder" 2>/dev/null && break
    kill -0 "$host_pid" 2>/dev/null && kill -0 "$slow_pid" 2>/dev/null && kill -0 "$typing_stub_pid" 2>/dev/null || break
    sleep 2
  done
  # Both alive as well: another gate's stub on the same port would answer in this one's place.
  if ! kill -0 "$slow_pid" 2>/dev/null || ! kill -0 "$typing_stub_pid" 2>/dev/null \
    || ! curl -fsS -o /dev/null --max-time 10 "$SLOW_BASE/" 2>/dev/null \
    || ! curl -fsS -o /dev/null --max-time 5 "${TYPING_STUB_BASE}/api/explorer/kilder" 2>/dev/null; then
    echo "the host behind the delay, the delay proxy or the stub never answered - TOOLING failure." >&2
    tail -30 /tmp/state-host-typing.log >&2
    tail -n 10 /tmp/state-stub-typing.log >&2
    tail -n 10 /tmp/state-delay-proxy.log >&2
    exit 2
  fi
  set +e
  SCAN_SHARD= ACCESSIBILITY_SETTLE_MS="$SETTLE_MS" STATE_STUB_BASE="$TYPING_STUB_BASE" \
    node "$ROOT/scripts/state-scan.mjs" "${SLOW_BASE}/utforsker::code-picker-typing" "${SLOW_BASE}/utforsker::list-picker-typing" \
    "${SLOW_BASE}/::kilde-facet-typing" "${SLOW_BASE}/kilder::kilder-facet-typing" \
    "${SLOW_BASE}/::mesh-typing" "${SLOW_BASE}/::condition-text-typing"
  typing_status=$?
  set -e
  if [ "$typing_status" -eq 2 ]; then
    exit 2
  elif [ "$typing_status" -ne 0 ]; then
    scan_status=$typing_status
  fi
else
  echo "==> slow typing: run in shard 2/${SCAN_SHARD#*/}, not this one (${SCAN_SHARD})"
fi

# 2 is the scanner saying it could not run, which includes an assertion that held against the very
# defect it exists for. Passing it through unchanged keeps a harness that has stopped measuring from
# reading as a component that is fine.
if [ "$scan_status" -eq 2 ]; then
  exit 2
fi

echo
if [ "$scan_status" -ne 0 ]; then
  cat >&2 <<'EOF'
The DOM and the component disagree, after a press the component refused or while a reader typed.

Each failure above names the control, what the browser says about it and what the component drew.
A field that lost letters on a slow circuit has its value written by the server while the reader types: use @bind with
@bind:event="oninput" ("onchange" for a field sent on Enter), or write no value at all (ListPicker).
The usual cause of the others is a missing builder.SetUpdatesAttributeName("checked") beside the checkbox's
onchange: without it a render equal to the render before it writes nothing back, so the browser's
own flip is left standing.
EOF
  exit 1
fi

cat <<'EOF'
A refused press left the DOM and the component agreeing. The populated tree checks also passed,
and every assertion detected its deliberately introduced defect.

Read that for what it is. Two REFUSED presses were staged in the variable explorer - the picker's
last visible column, and a facet value pressed a second time while its own refetch was in flight -
and four the component ACCEPTS beside them: the facet tree's two branch disclosures, the
panel's Ikoner switch, and native dataperiode fields corrected, cleared and left incomplete. Both
row chevrons were pressed as well, and what was asked there is which
image the sample stylesheet resolved for each of their four states. The two contents navs are read rather than pressed, and what is asked there
is the address the browser resolved each href to. The two detail pages are SCROLLED rather than
pressed, on a viewport short enough for the hero row to start below the fold, and what is asked is
whether the sticky bar stayed away before the scroll and arrived after it. The kilde one is also
JUMPED past the row and back in one step each way, and its contents nav pressed both ways, which is
the scroll no observer crossing reports. All of it against the
sample stylesheet. A whole-variable contents jump at 320px also clears the wrapped sticky bar and
marks the destination current. The collection action retains focus when its hero returns and releases the
bar after focus leaves. The header of this script and of scripts/state-assertions.mjs list what that
leaves out - the contents nav's focus step in particular, which this host's router takes over, and
the bar painting for a single frame, which nothing headless sees.

In shard 2, and in a run that is not split (1/1 included), a word was also typed into the code picker's search and «Velg liste»'s,
and straight on after Enter into the kilde facet's search, the kildeutforsker's facet search, the MeSH search and a condition's
text value, through a circuit delayed 150 ms each way, and every letter stayed. Their deliberate defect loses letters in the field;
none was introduced in what the API is asked for or in how the lists are filtered.

The tree fixtures cover Filter="1"/"2"/unset, repeated placements, direct datasamlinger, groups
at delkilde and kilde level, an opted-out container, 120 child groups, and empty results. Their
assertions check shared selection, chip removal, independent disclosure, and facet-search focus.
They exercise browser state against synthetic responses, not the API's cross-filtering logic.
EOF
