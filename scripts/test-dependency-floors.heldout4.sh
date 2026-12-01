#!/usr/bin/env bash
# Held-out: a host note counts only in the lead the package feed shows (leading bold, else first sentence).
set -uo pipefail
export GIT_CONFIG_PARAMETERS="'core.autocrlf=false' 'init.defaultBranch=main' 'user.name=t' 'user.email=t@t' 'commit.gpgsign=false' 'tag.gpgsign=false'"
unset GITHUB_ACTIONS

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
command -v pwsh >/dev/null 2>&1 || { echo "pwsh is not on PATH" >&2; exit 2; }
fail=0
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

csproj () {
  printf '<Project Sdk="Microsoft.NET.Sdk.Razor">\n  <ItemGroup>\n    <PackageReference Include="A.Lib" Version="%s" />\n  </ItemGroup>\n</Project>\n' "$1"
}

check () { # name, bullet
  local dir="$work/$1" got=0 out
  mkdir -p "$dir/src/Fhi.Munin.Explorer" "$dir/changelog.d" "$dir/scripts"
  cp "$here/dependency-floors.ps1" "$dir/scripts/"
  printf '# Changelog\n' > "$dir/CHANGELOG.md"
  csproj 10.0.14 > "$dir/src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj"
  git -C "$dir" init -q
  git -C "$dir" add -A && git -C "$dir" commit -q -m released
  git -C "$dir" tag v1.0.0
  csproj 10.0.15 > "$dir/src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj"
  printf 'category: Notes for hosts\n- %s\n' "$2" > "$dir/changelog.d/hosts.md"
  git -C "$dir" add -A && git -C "$dir" commit -q -m next
  out="$(cd "$dir" && pwsh -NoProfile ./scripts/dependency-floors.ps1 -Ref HEAD -Version 1.1.0 2>&1)" || got=$?
  if [ "$got" = 1 ]; then
    printf '  ok    %s (exit 1)\n' "$1"
  else
    printf '  FAIL  %s: wanted exit 1, got %s\n%s\n' "$1" "$got" "$out"
    fail=1
  fi
}

check "later bold does not count" "Raise your pin. **A.Lib 10.0.15 is the floor.**"
check "no bold, named after the first sentence, does not count" "Hosts must raise their pin. A.Lib 10.0.15 is the floor."

exit "$fail"
