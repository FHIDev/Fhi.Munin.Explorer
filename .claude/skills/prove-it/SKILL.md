---
name: prove-it
description: >
  Evidence-based verification before committing, pushing, or opening a pull request in
  Fhi.Munin.Explorer. Runs the build, the tests, dotnet format and the repository's own guard
  scripts, checks the changelog fragment and the comment budget, and checks the pull request
  body carries a `Closes-Bead: <bead-id>` line (or `Bead: <bead-id>` for partial work). Use
  instead of declaring work done because it looks right.
allowed-tools: "Read, Grep, Glob, Bash(dotnet:*), Bash(git:*), Bash(./scripts/:*), Bash(scripts/:*), Bash(gh:*), Bash(bd:*)"
version: "1.0.0"
license: "MIT"
---

# Prove it — verify before declaring done

Never declare work complete on belief. Run the steps and report what they said.

This repository's failures are almost all *quiet* ones: a guard that fails open, a stylesheet
copy that drifted, a `Closes` that closed nothing. None of them announce themselves, so the only
thing standing between them and a merge is somebody actually running the checks.

## When to activate

- About to commit
- About to push
- About to open a pull request
- Right after thinking "this should be fine"

## 1. Build and test

```bash
dotnet build && dotnet test
```

`TreatWarningsAsErrors` is on, so a warning is already a failure here. No warnings allowed unless
they pre-existed — say so explicitly if they did.

## 2. Format

```bash
dotnet format --verify-no-changes
```

**On a Windows checkout this reports pre-existing whitespace noise from CRLF.** Compare the count
against untouched `main` before believing it is yours. `.gitattributes` normalises to LF, so CI
sees clean files. Do not "fix" a hundred files you did not touch.

## 3. The guard scripts

Each of these exists because the thing it checks broke silently at least once. Run the ones your
change reaches; run all of them if unsure — they are cheap next to a bad publish.

```bash
dotnet pack -c Release -o artifacts && ./scripts/assert-package-contents.sh artifacts   # from a committed tree: it reads HEAD
```

Always. Packaging is the deliverable, and a publish to `Fhi.Helsedata.no` cannot be walked back —
the feed lets you delete a version, but whoever already restored it keeps what they got.

```bash
./scripts/assert-sample-css-in-step.sh          # touched samples/ or invented a class name
./scripts/assert-sample-css-matches-stiler.sh   # same trigger; needs the Stiler package restored
./scripts/assert-portability-guard-armed.sh     # touched Directory.Build.props
./scripts/check-accessibility.sh                # touched markup
./scripts/check-hostile-host.sh                 # touched markup or layout
```

`check-hostile-host.sh` is the same component in helsedata's real stylesheet under a header that
overlaps document flow, measured with `getBoundingClientRect` and then scanned with axe. It needs
credentials for helsedata's Azure Artifacts feed — the Azure Artifacts Credential Provider locally
— because `samples/HostileHost` references `Fhi.Helsedata.Stiler`. Run it for anything that changes
what an element IS or where it sits; axe was green through all four of the layout defects that made
it exist.

`check-accessibility.sh` needs `dotnet`, `node` and a Chrome on PATH. **A green run means "no
detected regression" and nothing else.** Automated checking finds on the order of a third of WCAG
issues and is blind to structure that is simply absent — `VariableExplorer` scored 95 while being
unnavigable by column. Never write a pass down as more than the gate can see; `AGENTS.md` under
"Accessibility is a requirement, not a preference" is the full statement and the reason the
script carries no such claim of its own.

`assert-drift-ran.sh` is for the scheduled live-contract job, not for a pull request.

## 4. Changelog fragment

A `src/` change needs one, and CI fails without it. Same script CI runs:

```bash
scripts/check-changelog-fragment.sh
```

**Fragments here are English only** — one file, no language suffix. This is a deliberate
difference from Munin's bilingual `.en.md` / `.nb.md` pair and is explained in
`changelog.d/README.md`; do not "fix" it back. Line 1 is `category: <Category>`, one category per
file, and the bullet is written as the released line because that is what it becomes. The audience
is a host developer: *what changed for me, and what do I have to do about it?* Test refactors, CI
tweaks and sample-host changes are invisible to a consuming host and need no fragment — CI does
not ask for one.

## 5. Comment budget

The ceiling is in `AGENTS.md` under "Comments" and is three lines. This is the mechanical screen
for the lines *you* wrote, and the `comment budget` CI job runs it too — an error there is a red
check, and a warning is where you stop and justify the block:

```bash
python3 scripts/comment-budget.py   # diffs against origin/main; CI runs the same script
```

For each hit, the question is whether the block carries knowledge a reader cannot recover from
the code — a race, a non-obvious invariant, a workaround for behaviour outside this repository.
If it is incident history, it belongs in the bead and the block becomes a bead id. If it is
something everyone needs rather than everyone touching this file, it belongs in `AGENTS.md`.

Two things this screen deliberately does not do. It exempts `///` on the package's public types
and members, the standing exception — their reader has only the package — so read those yourself
for padding. And it is scoped to the diff on purpose: **the repository holds hundreds of
pre-existing blocks over the ceiling.** The ceiling arrived after most of this code did, and
cleaning up files you did not otherwise touch is a separate piece of work with its own bead, not
something to smuggle into an unrelated pull request.

## 6. Scope

```bash
git diff --stat
```

Every file in the list should relate to the stated task. Revert what does not.

## 7. The pull request reference — the one that has actually cost us

**A PR that finishes a bead carries `Closes-Bead: <bead-id>` on a line of its own.** The
bead-closer reads merged PRs here and closes the bead a few minutes after the merge. It is the
same line as in Munin, and beads have no GitHub issues, so no `Closes` reference to an issue
closes a bead:

```
Closes-Bead: Fhi.Metadata-l9l2n.111   # yes
Closes FHIDev/Munin#1234              # closes no bead
```

Thirty-two merged pull requests here once carried a reference that closed nothing, and nobody
noticed. Check the line before opening the PR, and check it again on any PR body an agent
generated.

Write `Bead: <bead-id>` instead when the change only partly satisfies the bead: `Closes-Bead`
shuts it whether or not the acceptance criteria are met.

A PR that fixes a bug an earlier merged PR brought in also carries `Fixes-PR: #N` (`<Repo>#N` for
another repository), one line per PR, on a line of its own (AGENTS.md).

Then, only where Varde's bead tools are missing (the Forge):

```bash
bd preflight --check
```

## 8. The pre-PR review

For a fix of an Important finding or of a defect on a risk:high path, add a held-out test first (DevInfra `docs/team/working-together.md` §4, «Held-out test»).

Run the `pre-pr-reviewer` agent (`.claude/agents/pre-pr-reviewer.md`) on the committed branch before
`gh pr create`: tell it to read `git diff origin/main...HEAD`, so that new files are in what it reviews.
Every session does, on every PR; the Forge has a review step of its own and is not covered by this.

- Brief it with what the change is for and what to try to break. Fix what it finds, or say in the PR why a
  finding stands.
- It is the review of the diff the PR is opened with, and each round names the commit it read (below). A fix that answers an Important finding, whoever found it (the reviewers, the independent review or a person), gets a new full round when it changes code (anything outside the text list here counts as code: config, JSON, YAML, workflows and agent instructions, the files listed below). When every change in it is text (the PR body, `changelog.d/`, markdown docs that are not agent instructions, code comments outside agent instructions, story text with no logic change), it gets a short confirming round instead, and so does any other later commit that changes code, a nit, CI or independent-review fix included: Sonnet, effort medium, reads only `git diff <previous head>..HEAD`,
  and it is registered as the next round with its own `head`, `"confirm": true` and only a `"sonnet"` entry; it is
  outside the limit of two review rounds, and an Important finding in it is answered the same way: a full round when its fix changes code, another confirming round when the fix is text only. A fix that is only a PR-body edit has no commit: the round reads the edited body, and the fragments and docs it makes claims about, against the unchanged head and is registered with that head. A commit that changes only code comments or whitespace follows the same rule: a confirming round,
  or a full one when it answers an Important finding in what counts as code (a `Review-exempt:` line no longer counts,
  DevInfra-0f5.76). Agent instructions are a README, AGENTS, CLAUDE, SKILL or REVIEW file, `.claude/`, `.agents/` or
  `.claude-plugin/` at any depth, `.github/instructions/`, `.github/copilot-instructions.md`, a workflow,
  `.github/actions/`, the check's own rules under `scripts/review-line/`, `docs/team/`, `docs/review-*`, and what
  `.github/risk-tiers.txt` lists under its «steer agents» header. A docs-only commit (markdown under `docs/`, anything
  under `changelog.d/`, a CHANGELOG file; not those instruction files) that answers no Important finding needs none;
  the check cannot see what a commit answers, so that part is the author's word. After a round that registered an
  Important finding (not Pre-existing or left), with no full round and no confirming round with `"decidedBy"` since, the check also requires every later commit
  other than a clean merge of main to change only markdown, `.rst` or `.adoc` files that are not agent instructions; a
  confirming round over anything else (a code comment, story text, a nit fix in code) passes it only when its entry
  carries `"decidedBy": "<who chose it>"`; the PR body must then say why a confirming round was enough, which the
  check does not read (DevInfra §4). The
  marker records a choice this section already allows; an Important finding fixed in code still gets a full round.
  The registration example below has no numbers of its
  own: `tokens` is each reviewer's `subagent_tokens`, and `findings` lists each real finding (DevInfra's munin-lane
  skill, which also says when two reviewers run and are registered as `opus` and `sonnet`).
- The PR body carries one line, on a line of its own, in one of four forms:

```
Pre-PR review: ran, no findings
Pre-PR review: ran, 3 findings, fixed
Pre-PR review: ran, 2 findings, 1 fixed, 1 left: <why>
Pre-PR review: skipped, <reason>
```

Write the form that is true, with the real count and a real reason: the words in angle brackets are not text to
keep. "Skipped" is for a change with nothing in it to review: a version pin, a generated file, a typo in prose.
"Small" is not a reason; a `risk:low` PR skips the independent review, not this. A PR without the line reads as "did not run".

Right under that line, unless the review was skipped, one hidden comment registers each round, its JSON on one line:
`<!-- review-registration {"v":2,"rounds":[{"round":1,"head":"<the 40-character sha the reviewers read>","opus":{"tokens":null,"noise":0},"sonnet":{"tokens":null,"noise":0},"findings":[]}],"copilotReReview":null} -->`. Each round's `head` is the full id from `git rev-parse HEAD` when the reviewers start, pushed so
GitHub knows it. From pull requests opened on 10 November 2026, `pre-pr-review-line.yml` holds the PR's head to the
last round's `head` with the rule above. A merge of main with no change of its own passes too, unless main changed
lines next to the PR's own or already holds part of its change, a file in the change has no patch, or the change
has 300 files or more. After a round, merge
main instead of rebasing, and never amend or squash. The full block format is in DevInfra's
munin-lane skill.

## Output format

Report what ran, not what you believe, and on which commit.

A «fixed» or «passes» report names the clean head commit the tests ran on (`git rev-parse --short HEAD`), or for CI
the pull request's head SHA: `Tests: 42 passed on 3f2a91c`. A fix of an Important finding, or of a defect on a
risk:high path, also gets a held-out test: a fresh subagent, given only the defect, writes it in a new file in its own
worktree at the pre-fix commit; it fails there on the defect and passes on the head (DevInfra `docs/team/working-together.md` §4,
DevInfra-og3.48). A risk:high fix
with no Important finding may show a mutation run instead: a test the PR adds fails with the fix's non-test lines
reverted (`Held-out test: mutation – <test> fails with <fix sha> reverted, passes on <head sha>`, §4 step 7). The report looks like this:

```
✓ Build + test: passes, 0 warnings, 214 tests on 3f2a91c
✓ Format:       clean (12 CRLF diffs, same count as main — not mine)
✓ Package:      assert-package-contents.sh green
✓ Sample CSS:   assert-sample-css-in-step.sh green
✓ Stiler match: assert-sample-css-matches-stiler.sh green, 175 known divergences, none added
– Portability:  not run, Directory.Build.props untouched
✓ Accessibility: no detected regression on / and /kilder
✓ Changelog:    changelog.d/Fhi.Metadata-abc12.md, category: Fixed
✓ Comments:     no block over three lines in the diff
✓ Scope:        5 files, all related
✓ PR reference: Closes-Bead: Fhi.Metadata-abc12
✓ Pre-PR review: ran, 2 findings, fixed
```

Or, when something fails, say which and what you are doing about it:

```
✓ Build + test: passes
✗ Sample CSS:   host.css copies differ — kodeverk block only in LegacyHost
                → copying ModernHost's over it and re-running
✗ Changelog:    src/ changed, no fragment in changelog.d/
```

Fix every failure before proceeding.

## Anti-patterns

- **"The tests passed last time."** Run them.
- **"CI will catch it."** CI catching it costs a round trip and a red check on the board.
- **"It's only a docs change."** Then most of this is one `git diff --stat` and you are done in
  seconds — cheap enough that skipping it saves nothing.
- **Quoting a green accessibility run as "accessible".** It is not what the gate measured.
- **Pushing before it is verified.** Work is not done until it is pushed, but pushed is not the
  same as done.
