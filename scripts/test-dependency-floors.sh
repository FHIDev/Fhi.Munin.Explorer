#!/usr/bin/env bash
# Guard for dependency-floors.ps1 and its call in release-changelog.sh: a floor that rises with no
# host note must stop the dry run, and an unchanged or noted one must not (Fhi.Metadata-l9l2n.202).
set -euo pipefail
export GIT_CONFIG_PARAMETERS="'core.autocrlf=false' 'init.defaultBranch=main' 'user.name=t' 'user.email=t@t' 'commit.gpgsign=false' 'tag.gpgsign=false'"
unset GITHUB_ACTIONS

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
command -v pwsh >/dev/null 2>&1 || { echo "pwsh is not on PATH — install PowerShell 7." >&2; exit 2; }
fail=0
fragments=0
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

csproj () { # one PackageReference line per "id version" argument
  printf '<Project Sdk="Microsoft.NET.Sdk.Razor">\n  <ItemGroup>\n'
  for ref in "$@"; do
    printf '    <PackageReference Include="%s" Version="%s" />\n' "${ref% *}" "${ref#* }"
  done
  printf '  </ItemGroup>\n</Project>\n'
}

props () { # the analyzer's version, then the child-element reference's version
  printf '<Project>\n  <ItemGroup>\n'
  printf '    <PackageReference Include="Some.Analyzer" Version="%s">\n      <PrivateAssets>all</PrivateAssets>\n    </PackageReference>\n' "$1"
  printf '    <PackageReference Include="Other.Analyzer" Version="%s" PrivateAssets="all" />\n' "$1"
  if [ -n "${2:-}" ]; then
    printf '    <PackageReference Include="Child.Lib">\n      <Version>%s</Version>\n    </PackageReference>\n' "$2"
  fi
  printf '  </ItemGroup>\n</Project>\n'
}

commit () { git -C "$1" add -A && git -C "$1" commit -q -m "$2"; }

new_repo () { # name, then the floors released as v1.0.0
  local dir="$work/$1"; shift
  mkdir -p "$dir/src/Fhi.Munin.Explorer" "$dir/changelog.d" "$dir/scripts"
  cp "$here/dependency-floors.ps1" "$here/release-changelog.sh" "$here/assemble-changelog.ps1" "$dir/scripts/"
  printf '# Changelog\n' > "$dir/CHANGELOG.md"
  printf 'Fragments.\n' > "$dir/changelog.d/README.md"
  props 1.0.0 > "$dir/Directory.Build.props"
  csproj "$@" > "$dir/src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj"
  git -C "$dir" init -q
  commit "$dir" released
  git -C "$dir" tag v1.0.0
  echo "$dir"
}

next_commit () { # dir, then the floors for the next release
  local dir="$1"; shift
  csproj "$@" > "$dir/src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj"
  fragments=$((fragments + 1))
  printf 'category: Fixed\n- **Something a host sees.** Detail.\n' > "$dir/changelog.d/fix-$fragments.md"
  commit "$dir" next
}

note () { # dir, file, bullet text
  printf 'category: Notes for hosts\n- %s\n' "$3" > "$1/changelog.d/$2"
  commit "$1" note
}

release () { # dir, tag: tag HEAD and consume its fragments, as a merged changelog PR does
  git -C "$1" tag "$2"
  find "$1/changelog.d" -name '*.md' ! -name README.md -delete
  commit "$1" "assemble $2"
}

expect () { # name, wanted exit, dir [, version [, ref [, text the output must hold]]]
  local got=0 out want
  out="$(cd "$3" && pwsh -NoProfile ./scripts/dependency-floors.ps1 -Ref "${5:-HEAD}" -Version "${4:-1.1.0}" 2>&1)" || got=$?
  # The exit alone cannot tell the check firing from the script crashing, so each code has its words.
  # An exit 0 without a text of its own must have compared with a tag, not found none.
  case "$2" in 0) want="Dependency floors" ;; 1) want="- no host note" ;; *) want="could not read the floors" ;; esac
  local also="${6:-}"
  if [ -z "$also" ]; then also="$want"; [ "$2" = 0 ] && also="Dependency floors, v"; fi
  if [ "$got" = "$2" ] && grep -qF -- "$want" <<< "$out" && grep -qF -- "$also" <<< "$out"; then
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
note "$r" "longer-version-hosts.md" "**A.Lib 10.0.150 is the floor.** A version that only starts the same."
expect "a note naming a longer version does not count" 1 "$r"
note "$r" "longer-id-hosts.md" "**A.Lib.Extra 10.0.15 is the floor.** A package whose id only starts the same."
expect "a note naming a longer package id does not count" 1 "$r"
note "$r" "prefixed-id-hosts.md" "**Other.A.Lib 10.0.15 is the floor.** A package whose id only ends the same."
expect "a note naming a package id that ends the same does not count" 1 "$r"
note "$r" "prefixed-version-hosts.md" "**A.Lib 110.0.15 is the floor.** A version that only ends the same."
expect "a note naming a version that ends the same does not count" 1 "$r"
note "$r" "boundaries-hosts.md" "**A.LibX 10.0.15, XA.Lib 10.0.15.** Ids that only share letters.
- **A.Lib 10.0.15.1 and A.Lib 1.10.0.15.** Versions that only share digits."
expect "ids and versions that only share characters do not count" 1 "$r"
note "$r" "prerelease-of-it-hosts.md" "**A.Lib 10.0.15-preview.1 is the floor.** A prerelease of the version."
expect "a prerelease of the new version does not count" 1 "$r"
note "$r" "detail-only-hosts.md" "**A dependency moved.** A.Lib is now 10.0.15, said only after the lead."
expect "package and version outside the bold lead do not count" 1 "$r"
note "$r" "late-bold-hosts.md" "Raise your pin. **A.Lib 10.0.15 is the floor.**"
expect "a bold later in the bullet is not its lead" 1 "$r"
note "$r" "no-bold-later-hosts.md" "Hosts must raise their pin. A.Lib 10.0.15 is the floor."
expect "without a bold lead, only the first sentence counts" 1 "$r"
note "$r" "split-hosts.md" "**A.Lib moves.** Detail.
- **Something else is now 10.0.15.** The version in another bullet."
expect "package and version in different bullets do not count" 1 "$r"
printf 'category: Fixed\n- **A.Lib 10.0.15 is the floor.** In the wrong category.\n' > "$r/changelog.d/wrong-category.md"
commit "$r" wrong
expect "a fragment outside Notes for hosts does not count" 1 "$r"
note "$r" "raise-hosts.md" "**a.lib 10.0.15 is now the lowest version a host can pin.** Raise yours."
expect "a raised floor with a host note naming it passes" 0 "$r"

r=$(new_repo wrapped "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.15"
printf 'category: Notes for hosts\n\nProse before the first bullet.\n- **A.Lib is now at least\n  v10.0.15.** Raise your pin.\n' > "$r/changelog.d/wrapped-hosts.md"
commit "$r" wrapped
expect "a bullet wrapped onto a second line counts (prose before it, which assemble refuses, is skipped)" 0 "$r" 1.1.0 HEAD "noted in wrapped-hosts.md"

r=$(new_repo first-sentence "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.15"
note "$r" "plain-hosts.md" "A.Lib 10.0.15 is now the lowest version a host can pin. Raise yours."
expect "without a bold lead, a first sentence naming both counts" 0 "$r" 1.1.0 HEAD "noted in plain-hosts.md"

r=$(new_repo label-case "A.Lib 2.0.0-preview.2")
next_commit "$r" "A.Lib 2.0.0-Preview.10"
expect "prerelease labels compare without case" 1 "$r"

r=$(new_repo added "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.14" "C.Lib 2.0.0"
expect "an added dependency with no host note fails" 1 "$r" 1.1.0 HEAD "ADDED"
note "$r" "added-hosts.md" "**C.Lib 2.0.0 is a new dependency.** Pin it at 2.0.0 or later."
expect "an added dependency with a host note passes" 0 "$r" 1.1.0 HEAD "ADDED (noted in added-hosts.md)"

r=$(new_repo lowered "A.Lib 10.0.15" "B.Lib 1.0.0")
next_commit "$r" "A.Lib 10.0.14"
expect "a lowered or removed floor passes and is shown" 0 "$r" 1.1.0 HEAD "lowered"
expect "a removed floor is shown" 0 "$r" 1.1.0 HEAD "removed"

r=$(new_repo release-to-prerelease "A.Lib 2.0.0")
next_commit "$r" "A.Lib 2.0.0-preview.1"
expect "a prerelease of the same version is lower" 0 "$r" 1.1.0 HEAD "lowered"

r=$(new_repo numeric-vs-word "A.Lib 2.0.0-1")
next_commit "$r" "A.Lib 2.0.0-alpha"
expect "a word label is above a number label" 1 "$r"

r=$(new_repo same-prerelease "A.Lib 2.0.0-preview.1")
next_commit "$r" "A.Lib 2.0.0-preview.1"
expect "an unchanged prerelease floor passes" 0 "$r"

r=$(new_repo paragraph-after "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.15"
printf 'category: Notes for hosts\n- **Something else for hosts.** Unrelated.\n\nA.Lib 10.0.15 in a paragraph after the bullet.\n' > "$r/changelog.d/para-hosts.md"
commit "$r" paragraph
expect "a paragraph after a blank line is not part of the bullet" 1 "$r"

r=$(new_repo longer-label "A.Lib 2.0.0-preview")
next_commit "$r" "A.Lib 2.0.0-preview.1"
expect "a longer label with the same start is a raise" 1 "$r"

r=$(new_repo unreadable "A.Lib 10.0.14")
next_commit "$r" "A.Lib [10.0.14,11.0)"
expect "a version range stops the script as unreadable, not as a finding" 2 "$r"

r=$(new_repo moved "A.Lib 10.0.14")
git -C "$r" mv src/Fhi.Munin.Explorer src/Renamed
commit "$r" moved
expect "a moved project file stops the script as unreadable" 2 "$r"

r=$(new_repo prerelease "A.Lib 2.0.0-preview.1")
next_commit "$r" "A.Lib 2.0.0"
expect "a release after its prerelease is a raise" 1 "$r"

r=$(new_repo numeric-label "A.Lib 2.0.0-preview.9")
next_commit "$r" "A.Lib 2.0.0-Preview.10"
expect "preview.10 after preview.9 is a raise" 1 "$r"

r=$(new_repo fourth-part "A.Lib 1.2.3.4")
next_commit "$r" "A.Lib 1.2.3.5"
expect "a raise in the fourth part is a raise" 1 "$r"

r=$(new_repo three-to-four "A.Lib 1.2.3")
next_commit "$r" "A.Lib 1.2.3.1"
expect "1.2.3 to 1.2.3.1 is a raise" 1 "$r" 1.1.0 HEAD "RAISED"

r=$(new_repo four-to-three "A.Lib 1.2.3.1")
next_commit "$r" "A.Lib 1.2.3"
expect "1.2.3.1 to 1.2.3 is a lowering" 0 "$r" 1.1.0 HEAD "lowered"

r=$(new_repo zero-fourth "A.Lib 1.2.3")
next_commit "$r" "A.Lib 1.2.3.0"
expect "1.2.3.0 after 1.2.3 is the same floor" 0 "$r"
listed="$(cd "$r" && pwsh -NoProfile ./scripts/dependency-floors.ps1 -Ref HEAD | tr -d '\r')"
if [ "$listed" = "A.Lib 1.2.3" ]; then printf '  ok    1.2.3.0 is listed as 1.2.3, the way pack writes it\n'
else printf '  FAIL  1.2.3.0 listed as %s, but pack writes 1.2.3\n' "$listed"; fail=1; fi

r=$(new_repo private "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.14"
props 9.9.9 > "$r/Directory.Build.props"
commit "$r" analyzers
expect "PrivateAssets=all, as attribute or element, is not a floor" 0 "$r"

r=$(new_repo child-version "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.14"
props 1.0.0 3.0.0 > "$r/Directory.Build.props"
note "$r" "child-hosts.md" "**Child.Lib 3.0.0 is the floor.** Added."
release "$r" v1.1.0
next_commit "$r" "A.Lib 10.0.14"
expect "a Version written as an element is read" 0 "$r" 1.2.0
props 1.0.0 3.1.0 > "$r/Directory.Build.props"
commit "$r" child
expect "a Version written as an element is a floor" 1 "$r" 1.2.0

# Which tag is "the previous release".
r=$(new_repo newest-tag "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.15"
note "$r" "raise-hosts.md" "**A.Lib 10.0.15 is the floor.** Noted when it rose."
release "$r" v1.1.0
next_commit "$r" "A.Lib 10.0.15"
expect "compares with the newest tag, not an older one" 0 "$r" 1.2.0

r=$(new_repo rerun "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.15"
git -C "$r" tag v1.1.0
expect "a re-run of a tag compares with the tag before it" 1 "$r" 1.1.0

r=$(new_repo rc-then-final "A.Lib 10.0.14")
git -C "$r" tag -d v1.0.0 >/dev/null
git -C "$r" tag v1.0.0-rc.1
next_commit "$r" "A.Lib 10.0.15"
note "$r" "raise-hosts.md" "**A.Lib 10.0.15 is the floor.** Noted in the final."
release "$r" v1.0.0
next_commit "$r" "A.Lib 10.0.15"
expect "a final release outranks its own release candidate" 0 "$r" 1.0.1

r=$(new_repo stray-tag "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.15"
git -C "$r" tag v1.1
git -C "$r" tag vnext
next_commit "$r" "A.Lib 10.0.15"
expect "a tag that is no release version is not the previous release" 1 "$r" 1.2.0 HEAD "v1.0.0 -> 1.2.0"

r=$(new_repo side-tag "A.Lib 10.0.14")
git -C "$r" checkout -q -b side
next_commit "$r" "A.Lib 10.0.15"
git -C "$r" tag v1.0.5
git -C "$r" checkout -q main
next_commit "$r" "A.Lib 10.0.15"
expect "a tag outside the release's history is ignored" 1 "$r"

r=$(new_repo no-tag "A.Lib 10.0.14")
git -C "$r" tag -d v1.0.0 >/dev/null
expect "no earlier tag passes a local rehearsal" 0 "$r" 1.1.0 HEAD "no earlier v* tag"
got=0
out="$(cd "$r" && GITHUB_ACTIONS=true pwsh -NoProfile ./scripts/dependency-floors.ps1 -Ref HEAD -Version 1.1.0 2>&1)" || got=$?
if [ "$got" = 2 ] && grep -qF 'must have the earlier tags' <<< "$out"; then printf '  ok    no earlier tag stops a release run as unreadable (exit 2)\n'
else printf '  FAIL  no earlier tag in a release run: wanted exit 2, got %s\n%s\n' "$got" "$out"; fail=1; fi

# The dry run itself: release-changelog.sh must stop on the raise before it checks out or assembles.
r=$(new_repo dryrun "A.Lib 10.0.14")
next_commit "$r" "A.Lib 10.0.15"
got=0
out="$(cd "$r" && bash ./scripts/release-changelog.sh 1.1.0 --base main --dry-run 2>&1)" || got=$?
if [ "$got" != 0 ] && grep -q 'RAISED - no host note' <<< "$out" && ! grep -q 'assembled=' <<< "$out" \
   && [ -z "$(git -C "$r" branch --list 'changelog/*')" ]; then
  printf '  ok    the dry run stops on an unnoted raise before it checks out (exit %s)\n' "$got"
else
  printf '  FAIL  the dry run did not stop first on an unnoted raise (exit %s)\n%s\n' "$got" "$out"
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
