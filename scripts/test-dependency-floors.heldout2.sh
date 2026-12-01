#!/usr/bin/env bash
# Held-out check: a 3-part floor must compare with a 4-part one as versions (Fhi.Metadata-l9l2n.202).
set -uo pipefail
export GIT_CONFIG_PARAMETERS="'core.autocrlf=false' 'init.defaultBranch=main' 'user.name=t' 'user.email=t@t' 'commit.gpgsign=false' 'tag.gpgsign=false'"
unset GITHUB_ACTIONS

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
command -v pwsh >/dev/null 2>&1 || { echo "pwsh is not on PATH" >&2; exit 2; }
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
fail=0

make_repo () { # name, released version, next version
  local dir="$work/$1"
  mkdir -p "$dir/src/Fhi.Munin.Explorer" "$dir/changelog.d" "$dir/scripts"
  cp "$here/dependency-floors.ps1" "$dir/scripts/"
  printf 'Fragments.\n' > "$dir/changelog.d/README.md"
  printf '<Project>\n</Project>\n' > "$dir/Directory.Build.props"
  proj () { printf '<Project Sdk="Microsoft.NET.Sdk.Razor">\n  <ItemGroup>\n    <PackageReference Include="A.Lib" Version="%s" />\n  </ItemGroup>\n</Project>\n' "$1"; }
  proj "$2" > "$dir/src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj"
  git -C "$dir" init -q
  git -C "$dir" add -A && git -C "$dir" commit -q -m released
  git -C "$dir" tag v1.0.0
  proj "$3" > "$dir/src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj"
  git -C "$dir" add -A && git -C "$dir" commit -q -m next
  echo "$dir"
}

check () { # name, wanted exit, dir, text the output must hold
  local got=0 out
  out="$(cd "$3" && pwsh -NoProfile ./scripts/dependency-floors.ps1 -Ref HEAD -Version 1.1.0 2>&1)" || got=$?
  if [ "$got" = "$2" ] && grep -qF -- "$4" <<< "$out"; then
    printf '  ok    %s (exit %s)\n' "$1" "$got"
  else
    printf '  FAIL  %s: wanted exit %s with "%s", got %s\n%s\n' "$1" "$2" "$4" "$got" "$out"
    fail=1
  fi
}

r=$(make_repo raise 1.2.3 1.2.3.1)
check "1.2.3 -> 1.2.3.1 is a raise with no host note" 1 "$r" "RAISED"

r=$(make_repo lower 1.2.3.1 1.2.3)
check "1.2.3.1 -> 1.2.3 is a lowering" 0 "$r" "Dependency floors"

exit $fail
