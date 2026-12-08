#!/usr/bin/env bash
# Held-out test: assert-dotnet-version.py must catch an 11.x .NET-line package reference that follows a
# self-closing PackageReference in the same file, and must say ".NET 11 is skipped on purpose" for a
# bracketed version. Exits non-zero if any case fails.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
note="docs/decisions/dotnet-version.md"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
failures=0

run_check() {
  python3 "$here/assert-dotnet-version.py" "$1" 2>&1
}

# check_case <name> <expected text> <csproj body>
check_case() {
  local name="$1" expect="$2" body="$3" tree out rc
  tree="$work/$name"
  mkdir -p "$tree/src"
  printf '<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n' >"$tree/Directory.Build.props"
  printf '{ "sdk": { "version": "10.0.300" } }\n' >"$tree/global.json"
  printf '<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup>\n%s\n</ItemGroup></Project>\n' "$body" >"$tree/src/App.csproj"
  out="$(run_check "$tree")"
  rc=$?
  if [ "$rc" -eq 1 ] && grep -qF "$note" <<<"$out" && grep -qF "$expect" <<<"$out"; then
    echo "PASS  $name"
  else
    echo "FAIL  $name: exit $rc, expected 1 naming $note and containing: $expect"
    echo "$out" | sed 's/^/        /'
    failures=$((failures + 1))
  fi
}

check_case selfclosing-then-bodied "Microsoft.Extensions.Logging 11.0.1" \
  '<PackageReference Include="Newtonsoft.Json" Version="13.0.3" />
<PackageReference Include="Microsoft.Extensions.Logging" Version="11.0.1" />
<PackageReference Include="Some.Analyzer" Version="1.0.0">
  <PrivateAssets>all</PrivateAssets>
</PackageReference>'

check_case selfclosing-then-bodied-aspnetcore "Microsoft.AspNetCore.Components 11.0.0" \
  '<PackageReference Include="Foo" Version="1.0.0" />
<PackageReference Include="Microsoft.AspNetCore.Components" Version="11.0.0" />
<PackageReference Include="Bar" Version="2.0.0"><PrivateAssets>all</PrivateAssets></PackageReference>'

check_case bracketed-version ".NET 11 is skipped on purpose" \
  '<PackageReference Include="System.Text.Json" Version="[11.0.1]" />'

check_case bracketed-range ".NET 11 is skipped on purpose" \
  '<PackageReference Include="Microsoft.Extensions.Http" Version="[11.0.1, 12.0.0)" />'

if [ "$failures" -ne 0 ]; then
  echo "$failures case(s) failed"
  exit 1
fi
echo "all cases passed"
