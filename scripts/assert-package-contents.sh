#!/usr/bin/env bash
#
# Fails if a built package does not have exactly the shape we intend to publish.
#
# A published version cannot be taken back. The internal feed does allow one to be deleted, but
# that does not reach anyone who already restored it, and by the time anyone notices that 0.4.0
# shipped a stray stylesheet the wrong bytes are already on helsedata's build server. So the
# check runs before the push, and on every PR, rather than after someone reports it.
#
# The rule is "exactly this set", not "at least this set". A missing file and an unexpected one
# are both packaging bugs, and the unexpected one is the more dangerous of the two:
#
#   * A staticwebassets/ entry other than the two named below would mean the component started
#     shipping something it does not — a stylesheet above all, which would silently compete with
#     helsedata's own. The RCL emits their class names so Stiler styles it, and the rule that it
#     ships no CSS is unchanged: what it ships is one JavaScript module (Fhi.Metadata-35w0p.14),
#     the build-written version.json that says which version a host serves
#     (Fhi.Metadata-l9l2n.123), both listed by name, and the five props files the SDK writes to
#     make the browser able to fetch them.
#   * A second lib/<tfm>/ directory would mean the target framework moved without anyone saying
#     so, which changes who can install the package at all.
#   * A .pdb or content file means something got included that we never decided to support, and
#     support is exactly what shipping it implies.
#   * The nuspec's dependencies must equal what dependency-floors.ps1 reads at HEAD, which the
#     release compares with the previous tag; so it needs pwsh and a tree packed from HEAD.
#
# Usage:
#   scripts/assert-package-contents.sh [artifacts-dir] [expected-version]
#
# Defaults to ./artifacts and does not check the version. The release workflow passes the
# version derived from the tag, so a mis-tagged build fails before it is pushed anywhere.

set -euo pipefail

DIR="${1:-artifacts}"
EXPECTED_VERSION="${2:-}"

# Every package we publish, and the framework they all target. Adding a package here is the
# deliberate act that makes the check aware of it — a new .nupkg nobody listed is an error.
PACKAGES=(
  Fhi.Munin.Explorer
)
TFM=net10.0

failures=0
note() { printf '  %s\n' "$*"; }
bad() { printf '  FAIL  %s\n' "$*" >&2; failures=$((failures + 1)); }

# Git Bash on Windows may lack unzip (Fhi.Metadata-l9l2n.231), so read the archive with a python
# that has zipfile; raw names, since namelist() turns a Windows backslash into "/". ZIP_READER=python
# forces that path, which is how a Linux run with unzip installed still exercises it.
PY=""
for candidate in python3 python; do
  if "$candidate" -I -c 'import sys, zipfile; sys.stdout.buffer' >/dev/null 2>&1; then PY=$candidate; break; fi
done
use_unzip() { [ "${ZIP_READER:-}" != python ] && command -v unzip >/dev/null; }
if ! use_unzip && [ -z "$PY" ]; then
  echo "Neither unzip nor a python3 or python that can import zipfile was found, so no package can be read." >&2
  exit 1
fi
zip_list() {
  if use_unzip; then unzip -Z1 "$1"; return; fi
  "$PY" -I -c 'import sys, zipfile; sys.stdout.buffer.write(b"".join(i.orig_filename.encode() + b"\n" for i in zipfile.ZipFile(sys.argv[1]).infolist()))' "$1"
}
zip_cat() {
  if use_unzip; then unzip -p "$1" "$2"; return; fi
  "$PY" -I -c 'import sys, zipfile; sys.stdout.buffer.write(zipfile.ZipFile(sys.argv[1]).read(sys.argv[2]))' "$1" "$2"
}

if [ ! -d "$DIR" ]; then
  echo "No such directory: $DIR — run 'dotnet pack -c Release -o $DIR' first." >&2
  exit 1
fi

# ---------------------------------------------------------------------------------------------
# Nothing unlisted may be packed. A stray .nupkg cannot reach the feed by itself any more —
# push-packages.sh names the one file it pushes and release.yml has no wildcard push — so this is
# not the last line of defence it once was, when a set of packages went out together. It is still
# the earliest sign that packing did something nobody asked for: a sample host that lost its
# IsPackable=false, a project that gained one, a rename that produced two ids where there is meant
# to be one. Whatever produced it, the answer to "which package are we shipping" stopped being
# obvious, and that is worth failing a PR over before it is worth reasoning about at tag time.
# ---------------------------------------------------------------------------------------------
shopt -s nullglob
for path in "$DIR"/*.nupkg; do
  base=$(basename "$path")
  known=0
  for pkg in "${PACKAGES[@]}"; do
    case "$base" in "$pkg".[0-9]*.nupkg) known=1 ;; esac
  done
  [ "$known" = "1" ] || bad "unexpected package in $DIR: $base (add it to PACKAGES if it is meant to ship)"
done
shopt -u nullglob

for pkg in "${PACKAGES[@]}"; do
  echo "$pkg"

  matches=("$DIR/$pkg".[0-9]*.nupkg)
  if [ ! -e "${matches[0]}" ]; then
    bad "not built — no $DIR/$pkg.<version>.nupkg"
    continue
  fi
  if [ "${#matches[@]}" -gt 1 ]; then
    bad "more than one build present: ${matches[*]} — clear $DIR and pack again"
    continue
  fi
  nupkg="${matches[0]}"

  # ------------------------------------------------------------------------------------------
  # Contents. Everything under _rels/ and package/services/ is OPC plumbing written by the
  # packer itself, and [Content_Types].xml likewise — none of it is ours to assert on.
  # ------------------------------------------------------------------------------------------
  # `|| true` for the same reason as below: a package whose every entry was filtered out would
  # otherwise abort the script rather than be reported as the empty package it is.
  actual=$(zip_list "$nupkg" \
    | grep -Ev '^(_rels/|package/services/)' \
    | grep -Fxv '[Content_Types].xml' \
    | LC_ALL=C sort || true)

  # The staticwebassets/ entry and the five props files came in together and only together: the
  # SDK writes the props for any RCL with a wwwroot, and without them the module is in the .nupkg
  # and a 404 in the browser. Named one by one so this stays an exact set — a second module, or a
  # stylesheet beside it, still fails. version.json is the one data file: the build writes it from
  # the package version (Fhi.Metadata-l9l2n.123), and its content is checked further down.
  expected=$(printf '%s\n' \
    "$pkg.nuspec" \
    "README.md" \
    "lib/$TFM/$pkg.dll" \
    "lib/$TFM/$pkg.xml" \
    "staticwebassets/explorer-interop.js" \
    "staticwebassets/version.json" \
    "build/$pkg.props" \
    "build/Microsoft.AspNetCore.StaticWebAssetEndpoints.props" \
    "build/Microsoft.AspNetCore.StaticWebAssets.props" \
    "buildMultiTargeting/$pkg.props" \
    "buildTransitive/$pkg.props" \
    | LC_ALL=C sort)

  if [ "$actual" = "$expected" ]; then
    note "contents ok ($(echo "$actual" | wc -l | tr -d ' ') entries)"
  else
    bad "contents differ from what we intend to publish:"
    diff <(echo "$expected") <(echo "$actual") | sed 's/^/        /' >&2 || true
    note "        (< expected, > actually in the package)"
  fi

  # ------------------------------------------------------------------------------------------
  # Metadata that a stranger sees before they trust the package. An empty description is not a
  # cosmetic problem: it is the whole of what the feed shows next to the name, and for this
  # version it can never be corrected.
  # ------------------------------------------------------------------------------------------
  nuspec=$(zip_cat "$nupkg" "$pkg.nuspec")
  flat=$(echo "$nuspec" | tr '\n' ' ')

  # Note what this compares against. When no <Description> property is set, dotnet pack does not
  # leave the element empty — it substitutes the literal string "Package Description". Checking
  # only for emptiness therefore passes happily on exactly the package this check exists to
  # stop, and "Package Description" would be the headline text on the feed for good.
  # The `|| true` matters. grep exits 1 when it matches nothing, and under `set -e` a bare
  # assignment from a failing pipeline kills the script — so a nuspec with no <description> at
  # all would abort the run with a bare exit code instead of reporting which package is wrong
  # and carrying on to check the others. An absent element must reach the check as "".
  description=$(echo "$flat" | grep -o '<description>.*</description>' | sed 's/<[^>]*>//g' | tr -d ' \t' || true)
  case "$description" in
    "")
      bad "empty <description> — this is the text the feed shows, and it cannot be edited after publish"
      ;;
    "PackageDescription")
      bad "<description> is still dotnet pack's placeholder 'Package Description' — set <Description> in $pkg.csproj"
      ;;
    *)
      note "description present"
      ;;
  esac

  # Here-strings for the reason spelled out in check-changelog-fragment.sh. `$flat` is one
  # flattened nuspec, far too small for that SIGPIPE race to fire, so this is the construct
  # leaving rather than a defect being fixed (Fhi.Metadata-v198s).
  grep -q '<license type="expression">MIT</license>' <<< "$flat" \
    || bad "license is not the MIT expression we publish under"
  grep -q '<readme>README.md</readme>' <<< "$flat" \
    || bad "README not declared in the nuspec — the package page would render empty"

  version=$(echo "$flat" | grep -o '<version>[^<]*</version>' | head -1 | sed 's/<[^>]*>//g' || true)

  # The file a host serves to say which version it runs. Compared whole, against the nuspec of this
  # same package: a hand-written or left-over file with another version is the failure to catch.
  served=$(zip_cat "$nupkg" staticwebassets/version.json 2>/dev/null | tr -d '\r\n' || true)
  wanted="{\"package\":\"$pkg\",\"version\":\"$version\"}"
  if [ "$served" = "$wanted" ]; then
    note "version.json says $version"
  else
    bad "staticwebassets/version.json is '$served' but the package is $wanted"
  fi

  # dependency-floors.ps1 reads the floors from the project files for the release's comparison;
  # this holds that reading to what pack actually wrote (Fhi.Metadata-l9l2n.202).
  packed_floors=$(grep -o '<dependency id="[^"]*" version="[^"]*"' <<< "$nuspec" \
    | sed 's/<dependency id="\([^"]*\)" version="\([^"]*\)"/\1 \2/' | sort || true)
  if ! command -v pwsh >/dev/null 2>&1; then
    bad "pwsh is not on PATH, so the dependency floors cannot be compared — install PowerShell 7 (Git Bash: export PATH=\"/c/Program Files/PowerShell/7:\$PATH\")"
  elif floors_out=$(cd "$(dirname "$0")/.." && pwsh -NoProfile ./scripts/dependency-floors.ps1 -Ref HEAD 2>&1); then
    read_floors=$(tr -d '\r' <<< "$floors_out" | sort)
    if [ "$packed_floors" = "$read_floors" ]; then
      note "dependency floors match the project files at HEAD ($(wc -l <<< "$packed_floors" | tr -d ' '))"
    else
      bad "the nuspec's dependency floors differ from what dependency-floors.ps1 reads at HEAD (packed from another tree, or the script misreads the project):"
      diff <(echo "$read_floors") <(echo "$packed_floors") | sed 's/^/        /' >&2 || true
      note "        (< read from the project files, > in the package)"
    fi
  else
    bad "dependency-floors.ps1 could not read the floors at HEAD: $(tr -d '\r' <<< "$floors_out" | tail -1)"
  fi

  if [ -n "$EXPECTED_VERSION" ]; then
    if [ "$version" = "$EXPECTED_VERSION" ]; then
      note "version $version"
    else
      bad "version is $version but the tag says $EXPECTED_VERSION"
    fi
  fi
done

echo
if [ "$failures" -gt 0 ]; then
  echo "$failures package check(s) failed — nothing has been published." >&2
  exit 1
fi
echo "All packages have the expected shape."
