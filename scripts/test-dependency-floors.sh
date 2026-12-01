#!/usr/bin/env bash
# Guard for dependency-floors.ps1 and its call in release-changelog.sh: a floor that rises with no
# host note must stop the dry run, and an unchanged or noted one must not (Fhi.Metadata-l9l2n.202).
set -euo pipefail
export GIT_CONFIG_PARAMETERS="'core.autocrlf=false'"

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
command -v pwsh >/dev/null 2>&1 || { echo "pwsh is not on PATH — install PowerShell 7." >&2; exit 2; }
fail=0
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

csproj () { # one PackageReference line per "id version" argument
  printf '<Project Sdk="Microsoft.NET.Sdk.Razor">\n  <ItemGroup>\n'
  for ref in "$@"; do
    printf '    <PackageReference Include="%s" Version="%s" />\n' "${ref% *}" "${ref#* }"
  done
  printf '  </ItemGroup>\n</Project>\n'
}

props='<Project>
  <ItemGroup>
    <PackageReference Include="Some.Analyzer" Version="1.0.0">
      <PrivateAssets>all</PrivateAssets>
    </PackageReference>
  </ItemGroup>
</Project>'

new_repo () { # name, then the floors released as v1.0.0
  local dir="$work/$1"; shift
  mkdir -p "$dir/src/Fhi.Munin.Explorer" "$dir/changelog.d" "$dir/scripts"
  cp "$here/dependency-floors.ps1" "$here/release-changelog.sh" "$here/assemble-changelog.ps1" "$dir/scripts/"
  printf '# Changelog\n' > "$dir/CHANGELOG.md"
  printf 'Fragments.\n' > "$dir/changelog.d/README.md"
  printf '%s\n' "$props" > "$dir/Directory.Build.props"
  csproj "$@" > "$dir/src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj"
  git -C "$dir" init -q -b main
  git -C "$dir" add -A
  git -C "$dir" -c user.name=t -c user.email=t@t commit -q -m released
  git -C "$dir" tag v1.0.0
  echo "$dir"
}

next_commit () { # dir, then the floors for the next release
  local dir="$1"; shift
  csproj "$@" > "$dir/src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj"
  printf 'category: Fixed\n- **Something a host sees.** Detail.\n' > "$dir/changelog.d/fix.md"
  git -C "$dir" add -A
  git -C "$dir" -c user.name=t -c user.email=t@t commit -q -m next
}

note () { # dir, file, text
  printf 'category: Notes for hosts\n- %s\n' "$3" > "$1/changelog.d/$2"
  git -C "$1" add -A
  git -C "$1" -c user.name=t -c user.email=t@t commit -q -m note
}

expect () { # name, wanted exit, dir
  local got=0 out
  out="$(cd "$3" && pwsh -NoProfile ./scripts/dependency-floors.ps1 -Ref HEAD -Version 1.1.0 2>&1)" || got=$?
  if [ "$got" = "$2" ]; then
    printf '  ok    %s (exit %s)\n' "$1" "$got"
  else
    printf '  FAIL  %s: wanted exit %s, got %s\n%s\n' "$1" "$2" "$got" "$out"
    fail=1
  fi
}

r=$(new_repo unchanged "A.Lib 10.0.14" "B.Lib 1.6.0")
next_commit "$r" "A.Lib 10.0.14" "B.Lib 1.6.0"
expect "an unchanged floor passes" 0 "$r"

r=$(new_repo raised "A.Lib 10.0.14" "B.Lib 1.6.0")
next_commit "$r" "A.Lib 10.0.15" "B.Lib 1.6.0"
expect "a raised floor with no host note fails" 1 "$r"
note "$r" "wrong-version-hosts.md" "**A.Lib moves.** Pin A.Lib 10.0.1 or later."
expect "a note naming another version does not count" 1 "$r"
note "$r" "other-package-hosts.md" "**B.Lib.Extra 10.0.15 is the floor.** Not the package that rose."
expect "a note naming another package does not count" 1 "$r"
printf 'category: Fixed\n- **A.Lib 10.0.15 is the floor.** In the wrong category.\n' > "$r/changelog.d/wrong-category.md"
git -C "$r" add -A && git -C "$r" -c user.name=t -c user.email=t@t commit -q -m wrong
expect "a fragment outside Notes for hosts does not count" 1 "$r"
note "$r" "raise-hosts.md" "**A.Lib 10.0.15 is now the lowest version a host can pin.** Raise yours."
expect "a raised floor with a host note naming it passes" 0 "$r"

r=$(new_repo added "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.14" "C.Lib 2.0.0"
expect "an added dependency with no host note fails" 1 "$r"

r=$(new_repo lowered "A.Lib 10.0.15")
next_commit "$r" "A.Lib 10.0.14"
expect "a lowered floor passes" 0 "$r"

r=$(new_repo prerelease "A.Lib 2.0.0-preview.1")
next_commit "$r" "A.Lib 2.0.0"
expect "a release after its prerelease is a raise" 1 "$r"

r=$(new_repo private "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.14"
sed -i 's/Version="1.0.0"/Version="9.9.9"/' "$r/Directory.Build.props"
git -C "$r" add -A && git -C "$r" -c user.name=t -c user.email=t@t commit -q -m analyzer
expect "a PrivateAssets=all reference is not a floor" 0 "$r"

# The dry run itself: release-changelog.sh must stop on the raise before it assembles anything.
r=$(new_repo dryrun "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.15"
got=0
out="$(cd "$r" && bash ./scripts/release-changelog.sh 1.1.0 --base main --dry-run 2>&1)" || got=$?
if [ "$got" != 0 ] && grep -q 'RAISED - no host note' <<< "$out" && ! grep -q 'assembled=' <<< "$out"; then
  printf '  ok    the dry run stops on an unnoted raise (exit %s)\n' "$got"
else
  printf '  FAIL  the dry run did not stop on an unnoted raise (exit %s)\n%s\n' "$got" "$out"
  fail=1
fi
note "$r" "raise-hosts.md" "**A.Lib 10.0.15 is now the lowest version a host can pin.** Raise yours."
got=0
out="$(cd "$r" && bash ./scripts/release-changelog.sh 1.1.0 --base main --dry-run 2>&1)" || got=$?
if [ "$got" = 0 ] && grep -q 'noted in raise-hosts.md' <<< "$out" && grep -q 'assembled=true' <<< "$out"; then
  printf '  ok    the dry run prints the noted raise and assembles\n'
else
  printf '  FAIL  the dry run with a noted raise (exit %s)\n%s\n' "$got" "$out"
  fail=1
fi

exit "$fail"
