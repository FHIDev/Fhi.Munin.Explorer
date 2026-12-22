---
name: explorer-release
description: >
  Cut a Fhi.Munin.Explorer release (v0.1.0-alpha.N and friends). Use when asked to
  cut, publish or tag an Explorer release, or to open the changelog PR that follows
  one. Covers the preconditions, the two local traps that waste a step every time,
  and the changelog PR that must merge before the next release. NOT for
  Fhi.Helsedata.Stiler — that one releases on merge to main and has no tag at all.
---

# Cutting an Explorer release

**A published version is permanent and a spent version cannot be reused.** Everything
below is ordered so that the irreversible act — pushing the tag — happens last, after
the things that can still be corrected for free.

## What actually triggers a release

Pushing the tag IS the release. The tag starts `release-tag.yml` (the run is on the tag),
which only starts `release.yml` **on `main`** (its run is on `main`, named «Release v…»).
`release.yml` publishes, in four jobs:

1. **check the tag**: a clean version, on a commit `main` has, and every earlier changelog
   landed.
2. **build and pack**: release notes → restore → build → **test again** → pack (the section
   becomes `PackageReleaseNotes`) → `assert-package-contents.sh`. No secret here.
3. **put the changelog up for main**: the `changelog/v…` branch and its PR.
4. **publish to the internal feed**: checks the package's sha256, name and version and that
   the tag has not moved → push to the feed → the GitHub release (prerelease auto-detected
   from the version string).

It is **`main`'s `release.yml`** that runs, as `main` is when the tag is pushed. The tag's
commit must hold `release-tag.yml`: one older than that file starts the old `release.yml`
instead, so tag a commit that has it (Fhi.Metadata-l9l2n.244).

**The environment `github-app` must let in `main` only.** That is what keeps the feed's token
from a changed workflow on a tag. README «Releasing» has the two commands that show what it
lets in. Only the owner changes it.

## Preconditions — check all four before tagging

1. **The tag commit must be on `origin/main`.** The workflow refuses otherwise:
   *"Tag points at a commit that is not on origin/main. Merge it first, then tag the
   merge commit."* Verify with `git merge-base --is-ancestor <sha> origin/main`.
2. **Every earlier `changelog/v*` version must have its section on main.** The guard
   greps `CHANGELOG.md` on main for `^##[[:space:]]+<version>([[:space:]]|$)`.
   **It tests the SECTION, not branch ancestry** — deliberately, because a squash merge
   makes a new object and an ancestry test would call a merged branch unmerged. So
   **leftover `changelog/v*` branches on origin are NOT blockers** if their sections
   landed. Do not delete them in a panic; check `git show origin/main:CHANGELOG.md`.
3. **The previous release's changelog PR must have merged.** This is the same check as
   (2) from the other side, and it is the usual reason a release refuses to run.
4. **Ask the peer sessions whether anything should be in it.** Someone usually has a PR
   an hour from landing, and a release that misses it costs another whole cycle.

## Rehearse first — `--dry-run` spends no VERSION, but it is not safe for a dirty tree

```bash
git status --porcelain      # must be empty first — see the warning below
scripts/release-changelog.sh 0.1.0-alpha.N --dry-run
```

Note the version takes **no leading `v`** here, though the tag does.

> **RUN THIS FROM A CLEAN WORKTREE, OR STASH FIRST.** "Dry run" means it spends no
> version and pushes nothing. It does **not** mean it leaves your working tree alone.
> The script does `git checkout -q -B "$BRANCH" "$BASE_SHA"` to assemble, and its `EXIT`
> trap restores with `git checkout -q -f "$ORIGINAL_HEAD"` — and **`-f` discards local
> modifications**. The script does not check for a dirty tree and does not warn. So
> uncommitted work in this checkout can be destroyed by the *rehearsal*, which is the
> step everyone reaches for precisely because it sounds harmless.

### Two local traps, both of which will cost you a step

**`pwsh` "is not on PATH" while pwsh is plainly installed.** The script shells out to
`assemble-changelog.ps1`, and **Git Bash does not inherit a Windows PATH entry that
contains a space**, so `C:\Program Files\PowerShell\7` is invisible to it. Export the
POSIX form inside bash:

```bash
export PATH="/c/Program Files/PowerShell/7:$PATH"
```

**The dry run really does assemble into the working tree.** It announces writing the new
`## <version>` heading into `CHANGELOG.md` and deleting the consumed fragments from
`changelog.d/` — then restores. Both the count and the heading's date come from the run,
so expect different numbers every time; it is the *shape* of the output that matters, not
the figures in this file. It does restore correctly, but **verify rather than trust it**:
`git status` clean, and the `changelog.d/*.md` count on disk equal to the count on
`origin/main`. The sibling repo's `Fhi.Metadata/scripts/assemble-changelog.ps1` deletes
fragments for real and has eaten all 70 of them once (bead `Fhi.Metadata-zqy4d`), so the
alarm is well-earned even though this script is well-behaved.

### Read the dry run, do not skim it

The fragment list is the release notes. **Build them from `changelog.d/`, never from
memory or from a list of merged PRs** — on 2026-09-23 both a peer session and I named
merges from memory and the dry run found **fifteen** neither of us had listed. Count the
`-hosts` fragments separately and say how many there are: those are what a host has to
read before its pin moves.

**Read the dependency floors too.** Before it assembles anything, the dry run prints every
dependency the package ships, with its version at the previous `v*` tag beside this release's
(`scripts/dependency-floors.ps1`; `git fetch --tags` first, or it finds no tag or an older one to
compare with: check the tag the table names).
Each version is a floor: a host that pins one of these packages lower gets NU1605 at restore, or the NU1510 warning
where the ASP.NET Core shared framework carries the package at or above the pin. A floor that
rose, or a new dependency, stops the run unless a `Notes for hosts` bullet names both the package
and its new version in its lead (its leading bold, else its first sentence: the part the feed shows); the run prints a fragment to start from. Dependabot raises floors with no
fragment (#778 took Components.Web to 10.0.15 unnoticed, Fhi.Metadata-l9l2n.202), so expect this
stop after a Dependabot merge; Markdig counts like the Microsoft packages. The check asks only for the note: when a
dependency's major version moved, cut a major release yourself (README «Releasing», Georgi 1.12). The tag runs the same
check and reads the note from the tag's own tree, so commit the note before tagging. A tag the check
stops has published nothing: delete it (`git push origin :refs/tags/v<version>` and `git tag -d v<version>`),
merge the note, and tag again. A refused tag left standing would be the next release's previous one.

## Cut it

```bash
git fetch origin --tags
git tag -a v0.1.0-alpha.N <sha-on-origin-main> -m "Explorer 0.1.0-alpha.N"
git push origin v0.1.0-alpha.N
```

## Then merge the changelog PR — it blocks the next release

The workflow pushes `changelog/v0.1.0-alpha.N` and **opens its PR itself, as
`fhi-munin[bot]`** (the fhi-munin GitHub App; org policy still keeps `GITHUB_TOKEN` from
opening PRs, so the App does it). The run summary links the PR. Your job is to get it
merged: an App-opened PR runs CI like any other, then needs a review. Leaving it unmerged
does not fail today; it fails the *next* release, confusingly, with a message about an old
version.

**If the run summary says it could not open the PR**, the App step failed (the release
itself still went out). Open it by hand with the `gh pr create` command the summary prints,
and say in the body that the next release is blocked until it merges. If the body ends with a
session's footer, add `Pre-PR review: skipped, generated changelog` on a line of its own.

## Verify, then report

- `git ls-remote --heads origin 'changelog/v0.1.0-alpha.N'` — the branch exists
- `gh pr list --repo FHIDev/Fhi.Munin.Explorer --head changelog/v0.1.0-alpha.N --author app/fhi-munin`
  — its PR is open and was opened by the App (a hand-opened PR does not match)
- `gh release view v0.1.0-alpha.N --repo FHIDev/Fhi.Munin.Explorer` — published,
  `isPrerelease` true for an alpha
- `gh run list --repo FHIDev/Fhi.Munin.Explorer --workflow release.yml -L 3` — find «Release
  v0.1.0-alpha.N»; the run on the tag itself only started it. Then `gh run view <id> --json jobs`:
  the job «publish to the internal feed» succeeded

**If it failed**, a version is spent only when the feed has taken it. Get the same tag out before you
push another one: a release that failed before its changelog branch was up does not stop the next
version, which then takes its fragments. Look at which job failed before doing anything:

- `release-tag.yml` failed, no «Release v…» run came, or a later tag cancelled it while it waited:
  start it by hand, with
  `gh workflow run release.yml --repo FHIDev/Fhi.Munin.Explorer --ref main -f tag=v0.1.0-alpha.N`.
  Release it that way, or delete the tag, before you tag the next version: the dependency check compares
  with the highest earlier tag, whether it was released or not.
- A step up to and including the push failed, and the feed does not have the version: nothing is
  published. Fix the cause and re-run all jobs («Re-run failed jobs» is refused when the build
  or the changelog job failed, since it leaves out the check of the tag). If the fault is in the tagged commit, delete
  the tag, merge the fix and tag again.
- The fix is in `release.yml` or `push-packages.sh`, or in `release-changelog.sh` as the job «put the
  changelog up for main» runs it: a re-run uses the files the run started with. Merge the fix, then
  start a new run with the command above. (The build job runs the tagged commit's own scripts: a fault
  there needs a new tag, as above.)
- The fix is in `assemble-changelog.ps1`: both jobs run the copy that `main` has at that moment. Merge
  the fix and re-run all jobs, with the same tag.
- The run says that another version has taken the tag's fragments: its notes describe these changes.
  Release nothing under this tag. If there is more to release, tag a newer commit as a new version.
- More than a day later, the package is gone from the run: re-run all its jobs, or start a new run.
- The push to the feed succeeded and a later step failed: the version is out. A new run refuses it,
  and only the GitHub release is missing. Make it by hand, with the version's section from the
  changelog PR in a file (and without `--prerelease` for a version with no suffix):
  `gh release create v0.1.0-alpha.N --repo FHIDev/Fhi.Munin.Explorer --verify-tag --title v0.1.0-alpha.N --prerelease --generate-notes --notes-file notes.md`

Tell the peer sessions the tag name: deploy watchers fire on it. Whoever follows the run finds it on
`main` as «Release v…»; the run on the tag succeeds as soon as it has started that one.

## The release is not finished until helsedata pins it

**A published package nobody pins changes nothing.** The pin bump is a separate PR in a
separate repo with its own ADO work item — but it is part of the job, not an optional
extra, and the release is only half done without it. Robin, 2026-09-23.

**The repo is `Fhi.Helsedata`** — the Optimizely host, NOT `Fhi.Helsedata.Stiler` and
NOT the RCL. Both of our pins live in one file:

```
Fhi.Helsedata/Fhi.Helsedata.Optimizely/Fhi.Helsedata.Optimizely.csproj
  Fhi.Helsedata.Stiler
  Fhi.Munin.Explorer
```

Line numbers drift — **locate by package id**. Both sit in the `!= 'true'` ItemGroups;
the `== 'true'` `ProjectReference` branches are local-dev and must not be touched.

**Leave `Fhi.Helsedata.Backend.Legacy.Business.csproj` alone, even when it drifts.** It pins
Stiler too, and a comment there says «bump begge samtidig», but that pin is the Søknader team's
(every change to it is theirs); ours never touch it. Bumping it at 2.17.0 (PR 40624) was a
mistake, reverted in the same PR. A grep for `Fhi.Helsedata.Stiler` that finds a pin outside
Optimizely names someone else's: ask whose it is before touching it.

**BUMP BOTH IN ONE COMMIT, AND STILER FIRST IF YOU EVER SPLIT THEM.** The ordering is
load-bearing and has bitten: Explorer `vdnm4` deleted a name tooltip on the assumption
that a newer Stiler wraps the names. Explorer-first reintroduces ADO 121065 *worse* than
the original — clipped names with no tooltip at all. One commit avoids the question.

**Which Stiler version?** Stiler publishes on *merge*, so every merged Stiler PR that day
is a new `0.1.x`. Check the feed for the newest rather than assuming — and say in the PR
which Stiler PRs are included, because helsedata's reviewers cannot see the ADO repo's
history from the GitHub side.

**Microsoft package versions in helsedata.** Explorer's Microsoft 10.0.x packages, at the versions
the dry run prints, are a floor for the host. A pin below one gets **NU1605** (package downgrade) at restore and fails the build, unless
the ASP.NET Core shared framework carries the package at or above the pin: a Web SDK host then gets the **NU1510**
warning, which asks it to remove the pin. Before the pin PR, list helsedata **main's** Microsoft pins (not a local
checkout, which may be stale) against the floors the dry run printed (`pwsh ./scripts/dependency-floors.ps1 -Ref
v<version>` prints them again), and raise, or where NU1510 says so remove, any lower one in the same helsedata PR;
name them in the PR text.

**The ADO work item**: a **Task** under feature **120543**, area
`Fhi.Helsedata\Helsedata\Metadata`. Norwegian, HTML body, signed *Skrevet av AI* — see
the `ado-work-item` skill, which also says to draft it and **ask before creating**.
Precedent to copy: **ADO 121492** with **PR 39516** (alpha.13 + Stiler 0.1.98, both pins,
one commit). Linking the PR to the item is a separate `ArtifactLink`, not a field.

**Tasks per flag and per fix to verify** (DevInfra `docs/team/working-together.md` §4): beside the release Task, each
flag the pin brings in, and each Explorer fix helsedata should verify, gets a Task of its own in helsedata's project.
The session that makes the pin drafts them, and they are created on that session's owner's yes, the way that owner's
lanes file says.

**Finding the fixes to verify.** Each release's GitHub body holds the version's assembled changelog section and,
under it, «What's Changed», the titles of its PRs, which carry the bead ids most changelog bullets leave out:

1. Read the current `Fhi.Munin.Explorer` pin from helsedata **main's** csproj above, not a local checkout; the new one
   is the version you pin.
2. For every version after the old pin, up to and including the new one, read its release:
   `gh release view v<version> --repo FHIDev/Fhi.Munin.Explorer`. Take the bullets under `### Fixed` and
   `### Security`. The new version's section is on `CHANGELOG.md` on `main` only once its changelog PR merges; the
   release has it from the tag.
   A fix can also be filed under another category: skim the `fix(` titles under «What's Changed» too.
3. Draft a Task for each fix a reader on helsedata.no can see, and each fix helsedata asked for: find the bead, named in
   the bullet or in the title of the PR that added its fragment
   (`git log v<old>..v<new> --diff-filter=A --name-only --format=%s -- changelog.d/` lists each PR title over the
   fragment it added), and see whether it names an ADO item. A fix only to a sample host, a test, a guard or the build
   is not one, nor a fix inside a feature whose flag helsedata has not turned on; that one waits for the flag's Task.
   Where you cannot tell, ask your owner in step 4.
4. Put the list to your owner with the Tasks: each fix you drafted a Task for, with the ADO item its bead names if
   any, and each you left out with a word on why.
   They are created on the yes above, which picks among them (DevInfra-og3.242).

**`az` mangles æøå in both directions** on this console. Create the PR with an ASCII
placeholder, then PATCH title and description over REST with explicit UTF-8, read back
over REST, and verify by codepoint — never through `az ... -o json`.

## Stiler is not like this at all

`Fhi.Helsedata.Stiler` publishes **on merge to main** — merging IS the release, the csproj
stays `0.0.0-lokal`, CI assigns the version, and there are no tags. See
`reference_stiler_releases_on_merge`.
