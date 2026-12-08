#!/usr/bin/env bash
# Held-out test: assert-dotnet-version.py must fail on every way a project can target net11.0,
# not only the plain one-line <TargetFramework>. Exits non-zero if any shape slips through.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
note="docs/decisions/dotnet-version.md"

run_check() {
  python3 "$here/assert-dotnet-version.py" "$1" 2>&1
}

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
failures=0

check_shape() {
  local name="$1" csproj="$2" tree out rc
  tree="$work/$name"
  mkdir -p "$tree/src"
  printf '<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n' >"$tree/Directory.Build.props"
  printf '{ "sdk": { "version": "10.0.300" } }\n' >"$tree/global.json"
  printf '%s\n' "$csproj" >"$tree/src/App.csproj"
  out="$(run_check "$tree")"
  rc=$?
  if [ "$rc" -eq 1 ] && grep -qF "$note" <<<"$out"; then
    echo "PASS  $name"
  else
    echo "FAIL  $name: exit $rc, expected 1 naming $note"
    echo "$out" | sed 's/^/        /'
    failures=$((failures + 1))
  fi
}

check_shape attribute '<Project><PropertyGroup><TargetFramework Condition="'"'"'$(X)'"'"' == '"'"''"'"'">net11.0</TargetFramework></PropertyGroup></Project>'
check_shape multiline-frameworks '<Project><PropertyGroup><TargetFrameworks>
    net10.0;
    net11.0
  </TargetFrameworks></PropertyGroup></Project>'
check_shape lowercase '<Project><PropertyGroup><targetframework>net11.0</targetframework></PropertyGroup></Project>'
check_shape uppercase-frameworks '<Project><PropertyGroup><TARGETFRAMEWORKS>net10.0;net11.0</TARGETFRAMEWORKS></PropertyGroup></Project>'

if [ "$failures" -ne 0 ]; then
  echo "$failures shape(s) not caught"
  exit 1
fi
echo "all shapes caught"
