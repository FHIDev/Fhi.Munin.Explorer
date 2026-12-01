#!/usr/bin/env bash
# Held-out check: a floor the script cannot read (a Version range) must exit 2, not the finding code 1.
set -euo pipefail
export GIT_CONFIG_PARAMETERS="'core.autocrlf=false' 'init.defaultBranch=main' 'user.name=t' 'user.email=t@t' 'commit.gpgsign=false' 'tag.gpgsign=false'"
unset GITHUB_ACTIONS

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
command -v pwsh >/dev/null 2>&1 || { echo "pwsh is not on PATH" >&2; exit 2; }
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

dir="$work/repo"
mkdir -p "$dir/src/Fhi.Munin.Explorer" "$dir/scripts"
cp "$here/dependency-floors.ps1" "$dir/scripts/"
printf '<Project>\n</Project>\n' > "$dir/Directory.Build.props"

csproj () {
  printf '<Project Sdk="Microsoft.NET.Sdk.Razor">\n  <ItemGroup>\n'
  printf '    <PackageReference Include="A.Lib" Version="%s" />\n' "$1"
  printf '  </ItemGroup>\n</Project>\n'
}

git -C "$dir" init -q
csproj 10.0.14 > "$dir/src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj"
git -C "$dir" add -A && git -C "$dir" commit -q -m released
git -C "$dir" tag v1.0.0
csproj '[10.0.14,11.0)' > "$dir/src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj"
git -C "$dir" add -A && git -C "$dir" commit -q -m range

got=0
out="$(cd "$dir" && pwsh -NoProfile ./scripts/dependency-floors.ps1 -Ref HEAD -Version 1.1.0 2>&1)" || got=$?
if [ "$got" = 2 ]; then
  echo "  ok    an unreadable floor exits 2 (exit $got)"
else
  printf '  FAIL  an unreadable floor: wanted exit 2, got %s\n%s\n' "$got" "$out"
  exit 1
fi
