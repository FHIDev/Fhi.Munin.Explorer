#!/usr/bin/env bash
# scripts/review-line/head.sh, the review line check's head step (DevInfra-0f5.8), against a fake gh: one case per rule.
#   bash scripts/pre-pr-review-head.test.sh
# The fake answers each API path from a JSON file per case.
set -u
ROOT=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
WORK=$(mktemp -d)
trap 'rm -rf "$WORK"' EXIT
STEP="$ROOT/scripts/review-line/head.sh"

mkdir -p "$WORK/bin"
cat > "$WORK/bin/gh" <<'PY'
#!/usr/bin/env python3
import json, os, subprocess, sys
args = sys.argv[1:]
assert args[0] == "api", args
path, jq = args[1].split("?")[0], None
i = 2
while i < len(args):
    if args[i] == "--jq": jq = args[i + 1]; i += 2
    else: i += 1
world = json.load(open(os.environ["FAKE_WORLD"]))
if path not in world:
    sys.stderr.write(f"gh: Not Found (HTTP 404) {path}\n"); sys.exit(1)
val = world[path]
if isinstance(val, dict) and "__http" in val:
    sys.stderr.write(f"gh: Server Error (HTTP {val['__http']})\n"); sys.exit(1)
if jq is None:
    print(json.dumps(val)); sys.exit(0)
out = subprocess.run(["jq", "-r", jq], input=json.dumps(val), capture_output=True, text=True)
sys.stdout.write(out.stdout); sys.stderr.write(out.stderr); sys.exit(out.returncode)
PY
chmod +x "$WORK/bin/gh"

# Builds the world for one case. R is the round's head; the main commit M0 is on the base branch.
cat > "$WORK/world.py" <<'PY'
import json, sys
case, out = sys.argv[1], sys.argv[2]
R, X, Y, M, P = (c * 40 for c in "abcde")
SECRET = "SUBJECTMARK-ghp_notarealtoken"
def f(name, patch="@@ -1 +1 @@\n-a\n+b", status="modified", prev=None):
    d = {"filename": name, "status": status, "patch": patch}
    if prev: d["previous_filename"] = prev
    if patch is None: del d["patch"]
    return d
def own(*cs): return [{"sha": s, "parents": [{"sha": p} for p in ps], "commit": {"message": m}} for s, ps, m in cs]
code = [f("src/a.cs")]
more = [f("src/a.cs", "@@ -1 +1,2 @@\n-a\n+b\n+c")]
w = {}
head = R
def after(sha, files):
    w[f"repos/o/r/compare/{R}...{sha}"] = {"status": "ahead"}
    # A line count, so that a size-based exemption would pass here and fail the exempt cases.
    w[f"repos/o/r/commits/{sha}"] = {"files": files, "stats": {"additions": 3, "deletions": 0}}
w[f"repos/o/r/compare/main...{R}"] = {"files": code}
if case == "covered":
    hs = R
    w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"))
elif case == "covered-moved":
    # Main moved the hunk down five lines: the same change, other @@ numbers.
    hs = X
    w[f"repos/o/r/compare/main...{R}"] = {"files": [f("src/a.cs", "@@ -1 +1 @@\n-a\n+b\n@@ -9 +9 @@ M()\n-c\n+d")]}
    w[f"repos/o/r/compare/main...{X}"] = {"files": [f("src/a.cs", "@@ -6 +6 @@\n-a\n+b\n@@ -14 +14 @@ M()\n-c\n+d")]}
    w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (X, [R], SECRET))
elif case == "docs-differ":
    hs = X
    w[f"repos/o/r/compare/main...{X}"] = {"files": code + [f("docs/x.md")]}
    w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (X, [R], SECRET))
elif case == "read-fails":
    hs = X
    w[f"repos/o/r/compare/main...{R}"] = {"__http": 500}
    w[f"repos/o/r/compare/main...{X}"] = {"__http": 500}
elif case == "head-incomplete":
    # The round read the head itself: covered even when patches are missing and the commit list is too long.
    hs = R
    w[f"repos/o/r/compare/main...{R}"] = {"files": [f("img/x.png", None)] * 300}
    w[f"repos/o/r/pulls/1/commits"] = own(*[(c * 40, [P], "x") for c in "0123456789"] * 25)
elif case == "confirm-round":
    # A confirming round: sonnet only, "confirm": true, its head is the PR's head.
    hs = X
    w["confirm"] = True
    w[f"repos/o/r/compare/main...{X}"] = {"files": more}
    w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (X, [R], SECRET))
    head = X
elif case == "bad-head":
    head, hs = "abcSECRETHEAD", R
elif case.startswith("exempt") or case.startswith("plain") or case.startswith("docs"):
    hs = X
    files = {"exempt-comments": more, "exempt-nit": more, "exempt-spaced": more, "exempt-docs": [f("docs/x.md")],
             "exempt-subject": more, "plain": more, "plain-files-fail": more, "docs-nested-claude": [f("docs/x/CLAUDE.md")],
             "docs-agents-changelog": [f(".agents/CHANGELOG.md")], "docs-nested-dotclaude": [f("api/.claude/CHANGELOG.md")],
             "docs-plugin-changelog": [f(".claude-plugin/CHANGELOG.md")], "docs-dotlike": [f("src/x.claude/CHANGELOG.md")],
             "docs-claude-changelog": [f(".claude/agents/CHANGELOG.md")], "docs-ok": [f("docs/x.md")],
             "docs-from-code": [f("docs/x.md", status="renamed", prev="src/x.cs")],
             "docs-3000": [f(f"docs/{i}.md") for i in range(3000)]}[case]
    w[f"repos/o/r/compare/main...{X}"] = {"files": more if not case.startswith("docs") else code + [f("src/hidden.cs")]}
    msg = {"exempt-comments": SECRET + "\n\nReview-exempt: comments\n", "exempt-nit": SECRET + "\n\nReview-exempt: nit\n",
           "exempt-spaced": SECRET + "\n\nReview-exempt: comments  \n", "exempt-docs": SECRET + "\n\nReview-exempt: comments\n",
           "exempt-subject": "Review-exempt: comments"}.get(case, SECRET)
    after(X, files)
    if case == "plain-files-fail": w[f"repos/o/r/commits/{X}"] = {"__http": 500}
    w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (X, [R], msg))
elif case == "two-exempt":
    # One commit with the line and one with no change: each is judged on its own.
    hs = Y
    w[f"repos/o/r/compare/main...{Y}"] = {"files": more}
    after(X, more); after(Y, [])
    w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (X, [R], SECRET + "\n\nReview-exempt: comments\n"), (Y, [X], SECRET))
elif case.startswith("merge"):
    # R, then a merge M of the main commit P, then a docs commit Y.
    hs = Y
    w[f"repos/o/r/compare/main...{Y}"] = {"files": more}
    mfiles = {"merge-ok": code, "merge-edit": more,
              "merge-into-docs": code + [f("docs/x.md", "@@ -0,0 +1 @@\n+k", "renamed", "roller/x.yaml")],
              "merge-side": code,
              "merge-moved": [f("src/a.cs", "@@ -40 +40 @@ void Other()\n-a\n+b")],
              "merge-octopus": code, "merge-docs-only": code + [f("docs/y.md")], "merge-nopatch": code + [f("img/x.png", None)]}[case]
    w[f"repos/o/r/compare/main...{M}"] = {"files": mfiles}
    w[f"repos/o/r/compare/main...{P}"] = {"status": "ahead" if case == "merge-side" else "behind"}
    w[f"repos/o/r/compare/{R}...{M}"] = {"status": "ahead"}
    after(Y, [f("docs/y.md")])
    parents = [R, P, "f" * 40] if case == "merge-octopus" else [R, P]
    w[f"repos/o/r/compare/main...{'f' * 40}"] = {"status": "ahead"}
    w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (M, parents, SECRET), (Y, [M], SECRET))
elif case.startswith("imp-") and case not in ("imp-merge", "imp-merge-txt", "imp-merge-steer", "imp-merge-wf", "imp-chain", "imp-rebased", "imp-not-own",
                                                     "imp-merge-edit", "imp-merge-readfail", "imp-mid-fails", "imp-kind-reset",
                                                     "imp-status-null", "imp-behind", "imp-diverged"):
    # DevInfra-0f5.68: a round with an Important finding, then a commit X (and a confirming round over it unless the
    # case says otherwise). full = a full round, conf = a confirming one; imp = it has an Important finding.
    def rnd(n, h, kind, sev=None, **extra):
        r = {"round": n, "head": h, "findings": [dict({"by": "both", "warden": "2", "severity": sev}, **extra)] if sev else []}
        if kind == "conf": r.update({"confirm": True, "sonnet": {"tokens": 1, "noise": 0}})
        else: r.update({"opus": {"tokens": 1, "noise": 0}, "sonnet": {"tokens": 1, "noise": 0}})
        return r
    hs = head = X
    files = {"imp-code": more, "imp-text": [f("docs/x.md"), f("notes.adoc"), f("changelog.d/a.md"), f("src/notes.rst")],
             "imp-agents": [f("AGENTS.md")], "imp-readme": [f("README.md")], "imp-skill": [f("x/.claude/skills/a/notes.md")],
             "imp-steer": [f("pr-review/briefs/full.md")], "imp-from-code": [f("docs/x.md", status="renamed", prev="src/x.cs")],
             "imp-full-after": more, "imp-preexisting": more, "imp-left": more, "imp-upper": more,
             "imp-in-confirm": more, "imp-no-head": more, "imp-at-head": more, "imp-nit": more,
             "imp-kind": more, "imp-txt": [f(".github/sql-test-selection.txt")], "imp-lower": [f("x/readme.md")],
             "imp-template": [f(".github/pull_request_template.md")], "imp-beads": [f("BEADS.md")],
             "imp-copilot": [f("api/.github/copilot-review.md")], "imp-at-agents": [f("@AGENTS.md")],
             "imp-readme-rst": [f("README.rst")], "imp-claude-local": [f("CLAUDE.local.md")],
             "imp-template-dir": [f(".github/PULL_REQUEST_TEMPLATE/bug.md")], "imp-round-text": more, "imp-bad-finding": more,
             "imp-pre-string": more, "imp-null-round": more, "imp-read-fails": more, "imp-files-fail": more,
             "imp-confirm-string": more, "imp-decided": more, "imp-decided-blank": more, "imp-decided-number": more,
             "imp-decided-then-imp": more, "imp-markdown": [f("docs/x.markdown")],
             "imp-actions": [f(".github/actions/review-line/notes.md")], "imp-review-line": [f("scripts/review-line/notes.md")],
             "imp-dotbeads": [f(".beads/notes.md")], "imp-prompts": [f(".github/prompts/a.md")],
             "imp-varde-skill": [f("varde/skills/x/notes.md")], "imp-munin-lane": [f("devbox/chart/files/munin-lane/x.md")],
             "imp-empty": [], "imp-3000": [f(f"docs/x{i}.md") for i in range(3000)], "imp-sev-space": more,
             "imp-workflow-md": [f(".github/workflows/x.md")], "imp-250": more, "imp-forge": [f(".forge/conventions.md")],
             "imp-triage": [f("varde/config/triage-regler.md")], "imp-gh-agents": [f(".github/agents/x.md")]}[case]
    rounds = [rnd(1, R, "full", "important"), rnd(2, X, "conf")]
    if case == "imp-full-after": rounds = [rnd(1, R, "full", "important"), rnd(2, X, "full")]
    if case == "imp-preexisting": rounds = [rnd(1, R, "full", "important", preExisting=True), rnd(2, X, "conf")]
    if case == "imp-left": rounds = [rnd(1, R, "full", "important", left=True), rnd(2, X, "conf")]
    if case == "imp-upper": rounds = [rnd(1, R, "full", "Important"), rnd(2, X, "conf")]
    if case == "imp-sev-space": rounds = [rnd(1, R, "full", " important "), rnd(2, X, "conf")]
    if case == "imp-nit": rounds = [rnd(1, R, "full", "nit"), rnd(2, X, "conf")]
    if case == "imp-in-confirm": rounds = [rnd(1, P, "full"), rnd(2, R, "conf", "important"), rnd(3, X, "conf")]
    if case == "imp-no-head":
        rounds = [rnd(1, R, "full", "important"), rnd(2, X, "conf")]; del rounds[0]["head"]
    if case == "imp-at-head": rounds = [rnd(1, X, "full", "important")]
    if case == "imp-kind":
        rounds = [rnd(1, R, "full", "important"), rnd(2, X, "conf")]; del rounds[1]["confirm"]; rounds[1]["kind"] = "confirming"
    if case == "imp-round-text": rounds = [rnd("::error::INJECTED", R, "full", "important"), rnd(2, X, "conf")]
    if case == "imp-bad-finding": rounds = [rnd(1, R, "full"), rnd(2, X, "conf")]; rounds[0]["findings"] = ["x"]
    if case == "imp-pre-string": rounds = [rnd(1, R, "full", "important", preExisting="false"), rnd(2, X, "conf")]
    if case == "imp-null-round": rounds = [rnd(1, R, "full", "important"), None, rnd(3, X, "conf")]
    # "confirm" as a string is no confirming round (Varde reads only true), so round 2 counts as full: passes.
    # A confirming round that names who chose it counts as a full round: passes. A blank or
    # non-string name does not. The name never reaches the log.
    if case == "imp-decided": rounds = [rnd(1, R, "full", "important"), rnd(2, X, "conf")]; rounds[1]["decidedBy"] = "Odin INJECTED"
    if case == "imp-decided-blank": rounds = [rnd(1, R, "full", "important"), rnd(2, X, "conf")]; rounds[1]["decidedBy"] = "  "
    if case == "imp-decided-number": rounds = [rnd(1, R, "full", "important"), rnd(2, X, "conf")]; rounds[1]["decidedBy"] = 7
    # The decided round itself has an Important finding: the walk starts there, and X after it is code.
    if case == "imp-decided-then-imp":
        rounds = [rnd(1, P, "full", "important"), rnd(2, R, "conf", "important"), rnd(3, X, "conf")]; rounds[1]["decidedBy"] = "Odin"
    if case == "imp-confirm-string": rounds = [rnd(1, R, "full", "important"), rnd(2, X, "conf")]; rounds[1]["confirm"] = "true"
    w["rounds"] = rounds
    w[f"repos/o/r/compare/main...{X}"] = {"files": more}
    after(X, files)
    # A read that fails inside the text walk must fail the check, not skip the commit.
    if case == "imp-read-fails": w[f"repos/o/r/compare/{R}...{X}"] = {"__http": 500}
    if case == "imp-files-fail": w[f"repos/o/r/commits/{X}"] = {"__http": 500}
    w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (X, [R], SECRET))
    # 250 commits or more cannot all be read: red, even with a round over the head.
    if case == "imp-250":
        w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), *[(f"{i:040x}", [R], "x") for i in range(1, 249)], (X, [R], SECRET))
elif case == "imp-chain":
    # Round 1 (full) has an Important at R, X fixes it in code, round 2 (confirming) at X has an Important of its own,
    # Y changes docs only, round 3 (confirming) at Y: X's code fix never had a full round, so this fails.
    hs = head = Y
    w["rounds"] = [{"round": 1, "head": R, "opus": {"tokens": 1, "noise": 0}, "sonnet": {"tokens": 1, "noise": 0},
                    "findings": [{"by": "opus", "warden": "2", "severity": "important"}]},
                   {"round": 2, "head": X, "confirm": True, "sonnet": {"tokens": 1, "noise": 0},
                    "findings": [{"by": "sonnet", "warden": "2", "severity": "important"}]},
                   {"round": 3, "head": Y, "confirm": True, "sonnet": {"tokens": 1, "noise": 0}, "findings": []}]
    w[f"repos/o/r/compare/main...{Y}"] = {"files": more}
    after(X, more); after(Y, [f("docs/y.md")])
    w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (X, [R], SECRET), (Y, [X], SECRET))
elif case in ("imp-rebased", "imp-not-own", "imp-merge-edit"):
    # The text walk's own refusals: a head that does not descend from the Important round's commit, a round that read a
    # commit not in the pull request, and a merge after it that edits the pull request's own lines.
    hs = head = Y
    w["rounds"] = [{"round": 1, "head": R, "opus": {"tokens": 1, "noise": 0}, "sonnet": {"tokens": 1, "noise": 0},
                    "findings": [{"by": "opus", "warden": "2", "severity": "important"}]},
                   {"round": 2, "head": Y, "confirm": True, "sonnet": {"tokens": 1, "noise": 0}, "findings": []}]
    w[f"repos/o/r/compare/main...{Y}"] = {"files": more}
    if case == "imp-rebased":
        w[f"repos/o/r/compare/{R}...{Y}"] = {"status": "diverged"}
        w[f"repos/o/r/pulls/1/commits"] = own((Y, [P], SECRET))
    elif case == "imp-not-own":
        w[f"repos/o/r/pulls/1/commits"] = own((Y, [R], SECRET))
    else:
        w[f"repos/o/r/compare/main...{M}"] = {"files": more}
        w[f"repos/o/r/compare/main...{P}"] = {"status": "behind"}
        w[f"repos/o/r/compare/{R}...{M}"] = {"status": "ahead"}
        after(Y, [f("docs/y.md")])
        w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (M, [R, P], SECRET), (Y, [M], SECRET))
elif case in ("imp-behind", "imp-diverged"):
    # imp-behind: a commit A of the pull request before the round's commit R is skipped, and text X after R passes.
    # imp-diverged: a side commit S is skipped as reached through a merge; the merge M brings in S, not on main: red.
    A, S = "9" * 40, "8" * 40
    hs = head = Y
    imp = {"by": "opus", "warden": "2", "severity": "important"}
    w["rounds"] = [{"round": 1, "head": R, "opus": {"tokens": 1, "noise": 0}, "sonnet": {"tokens": 1, "noise": 0}, "findings": [imp]},
                   {"round": 2, "head": Y, "confirm": True, "sonnet": {"tokens": 1, "noise": 0}, "findings": []}]
    if case == "imp-behind":
        w[f"repos/o/r/compare/{R}...{A}"] = {"status": "behind"}
        after(Y, [f("docs/y.md")])
        w[f"repos/o/r/pulls/1/commits"] = own((A, [P], "x"), (R, [A], "x"), (Y, [R], SECRET))
    else:
        w[f"repos/o/r/compare/{R}...{S}"] = {"status": "diverged"}
        w[f"repos/o/r/compare/{R}...{M}"] = {"status": "ahead"}
        w[f"repos/o/r/compare/main...{S}"] = {"status": "ahead"}
        after(Y, [f("docs/y.md")])
        w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (S, [P], "x"), (M, [R, S], SECRET), (Y, [M], SECRET))
elif case in ("imp-mid-fails", "imp-kind-reset", "imp-status-null"):
    # imp-mid-fails: a failed read of a middle commit X fails the check; it is not skipped. imp-kind-reset: after a text
    # walk that passes, a later read GitHub does not know asks for "a round", not the text walk's full round.
    hs = Y
    head = R
    imp = {"by": "opus", "warden": "2", "severity": "important"}
    w["rounds"] = [{"round": 1, "head": R, "opus": {"tokens": 1, "noise": 0}, "sonnet": {"tokens": 1, "noise": 0}, "findings": [imp]}]
    if case in ("imp-mid-fails", "imp-status-null"):
        # imp-status-null: a comparison of X with no known status fails too; it does not skip X.
        w["rounds"].append({"round": 2, "head": Y, "confirm": True, "sonnet": {"tokens": 1, "noise": 0}, "findings": []})
        head = Y
        # X is text, so only the failed read or the unknown status can turn the run red.
        after(X, [f("docs/x.md")]); w[f"repos/o/r/compare/{R}...{X}"] = {"__http": 500} if case == "imp-mid-fails" else {}
        after(Y, [f("docs/y.md")])
        w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (X, [R], SECRET), (Y, [X], SECRET))
    else:
        after(Y, [f("docs/y.md")])
        w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (Y, [R], SECRET))
elif case in ("imp-merge", "imp-merge-txt", "imp-merge-steer", "imp-merge-wf", "imp-merge-readfail"):
    # An Important round at R, a clean merge of main M, a text commit Y, a confirming round over Y: passes. A merge that
    # itself changes a file that is not text (a .txt under changelog.d/, a steer name under docs/) fails as a commit would.
    hs = head = Y
    w["rounds"] = [{"round": 1, "head": R, "opus": {"tokens": 1, "noise": 0}, "sonnet": {"tokens": 1, "noise": 0},
                    "findings": [{"by": "opus", "warden": "2", "severity": "important"}]},
                   {"round": 2, "head": Y, "confirm": True, "sonnet": {"tokens": 1, "noise": 0}, "findings": []}]
    w[f"repos/o/r/compare/main...{Y}"] = {"files": more}
    w[f"repos/o/r/compare/main...{M}"] = {"files": code + {"imp-merge": [], "imp-merge-txt": [f("changelog.d/x.txt")],
                                                           "imp-merge-steer": [f("docs/x/Agents.md")], "imp-merge-wf": [f(".github/workflows/x.md")],
                                                           "imp-merge-readfail": []}[case]}
    if case == "imp-merge-readfail":
        # Both sides of the merge's comparison fail to read: two empty answers must not compare equal.
        w[f"repos/o/r/compare/main...{M}"] = {"__http": 500}; w[f"repos/o/r/compare/main...{R}"] = {"__http": 500}
    w[f"repos/o/r/compare/main...{P}"] = {"status": "behind"}
    w[f"repos/o/r/compare/{R}...{M}"] = {"status": "ahead"}
    after(Y, [f("docs/y.md")])
    w[f"repos/o/r/pulls/1/commits"] = own((R, [P], "x"), (M, [R, P], SECRET), (Y, [M], SECRET))
w["head"], w["hs"] = head, hs
w[f"repos/o/r/compare/{R}...{hs}"] = w.get(f"repos/o/r/compare/{R}...{hs}", {"status": "ahead" if hs != R else "identical"})
json.dump(w, open(out, "w"))
PY

fails=0
check() {  # case, expected exit (0 or 1), a text the log must hold
  local c=$1 want=$2 text=$3 rc=0 head hs body world=$1 created=2026-11-11T00:00:00Z
  # The plain case's world, opened before rules.sh's HEAD_ROUNDS_FROM: it passes without a round.
  if [ "$c" = opened-before ]; then world=plain created=2000-01-01T00:00:00Z; fi
  python3 "$WORK/world.py" "$world" "$WORK/$c.json"
  head=$(jq -r .head "$WORK/$c.json"); hs=$(jq -r .hs "$WORK/$c.json")
  if [ "$(jq -r 'has("rounds")' "$WORK/$c.json")" = true ]; then
    body=$(printf 'Pre-PR review: ran, 1 finding, fixed\n<!-- review-registration %s -->\n\xf0\x9f\xa4\x96 Generated with [Claude Code](https://claude.com/claude-code)\n' "$(jq -c '{v: 2, rounds: .rounds}' "$WORK/$c.json")")
  elif [ "$(jq -r '.confirm // false' "$WORK/$c.json")" = true ]; then
    body=$(printf 'Pre-PR review: ran, no findings\n<!-- review-registration {"v":2,"rounds":[{"round":1,"head":"%s","opus":{"tokens":1,"noise":0},"sonnet":{"tokens":1,"noise":0},"findings":[]},{"round":2,"head":"%s","confirm":true,"sonnet":{"tokens":1,"noise":0},"findings":[]}]} -->\n\xf0\x9f\xa4\x96 Generated with [Claude Code](https://claude.com/claude-code)\n' "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" "$head")
  else
    body=$(printf 'Pre-PR review: ran, no findings\n<!-- review-registration {"v":2,"rounds":[{"round":1,"head":"%s"}]} -->\n\xf0\x9f\xa4\x96 Generated with [Claude Code](https://claude.com/claude-code)\n' "$head")
  fi
  PATH="$WORK/bin:$PATH" FAKE_WORLD="$WORK/$c.json" BODY="$body" REPO=o/r PR=1 BASE_REF=main HEAD_SHA="$hs" \
    CREATED="$created" \
    bash -e "$STEP" > "$WORK/$c.log" 2>&1 || rc=$?
  local ok=yes
  [ "$rc" -eq "$want" ] || ok=no
  grep -qF -- "$text" "$WORK/$c.log" || ok=no
  if [ "$c" = plain ] && grep -q 'Review-exempt' "$WORK/$c.log"; then ok=no; fi
  if grep -qE 'SUBJECTMARK|SECRETHEAD|INJECTED' "$WORK/$c.log"; then ok=no; echo "  $c: a commit subject, the head or registration text reached the output"; fi
  if [ "$ok" = yes ]; then echo "ok   $c"; else echo "FAIL $c (exit $rc, want $want)"; sed 's/^/     /' "$WORK/$c.log"; fails=$((fails + 1)); fi
}

check covered          0 "covered."
check head-incomplete  0 "The last round read the head"
check docs-agents-changelog 1 "came after the last round and changes more than docs"
check docs-nested-dotclaude 1 "came after the last round and changes more than docs"
check docs-plugin-changelog 1 "came after the last round and changes more than docs"
check docs-dotlike     0 "docs only."
check confirm-round    0 "The last round read the head"
check bad-head         1 "is not a full commit id"
check covered-moved    0 "covered."
check docs-differ      0 "only docs changed"
check read-fails       1 "Reading GitHub failed"
check merge-moved      1 "changes the pull request's own lines outside docs"
check merge-octopus    1 "which is not on main"
check merge-nopatch    1 "GitHub gave no complete patch to compare"
check docs-claude-changelog 1 "came after the last round and changes more than docs"
check merge-docs-only  0 "no change of its own."
check docs-nested-claude    1 "came after the last round and changes more than docs"
check plain-files-fail 1 "Reading GitHub failed"
check plain            1 "otherwise a confirming round (one Sonnet-medium reviewer since the last round's head, with the doc-claim check)"
check opened-before    0 "Opened before "
check docs-ok          0 "docs only."
check docs-3000        1 "came after the last round and changes more than docs"
check merge-ok         0 "no change of its own."
check merge-edit       1 "changes the pull request's own lines outside docs"
check merge-into-docs  1 "changes the pull request's own lines outside docs"
check merge-side       1 "which is not on main"

# DevInfra-0f5.76: a Review-exempt line, whatever its word, counts for nothing; the same commit without it is refused the same way.
check exempt-comments 1 "a text-only Important fix included. A commit that changes only comments or whitespace follows the same rule. Its Review-exempt line no longer counts."
check exempt-nit 1 "a text-only Important fix included. A commit that changes only comments or whitespace follows the same rule. Its Review-exempt line no longer counts."
check exempt-spaced 1 "a text-only Important fix included. A commit that changes only comments or whitespace follows the same rule. Its Review-exempt line no longer counts."
check exempt-subject 1 "came after the last round and changes more than docs"
check exempt-docs 0 "docs only."
check two-exempt 1 "Its Review-exempt line no longer counts."
check docs-from-code 1 "came after the last round and changes more than docs"

# DevInfra-0f5.68: after a round with an Important finding and no full or "decidedBy" round since, every later file must
# be text by its name (markdown, .rst, .adoc), agent instructions excluded; else a full or "decidedBy" round is needed.
check imp-code        1 "changes more than text"
check imp-text        0 "text only."
check imp-agents      1 "changes more than text"
check imp-readme      1 "changes more than text"
check imp-skill       1 "changes more than text"
check imp-steer       1 "changes more than text"
check imp-from-code   1 "changes more than text"
check imp-upper       1 "changes more than text"
check imp-in-confirm  1 "came after round 2, which registered an Important finding"
check imp-no-head     1 "has no \"head\" that is a full commit id"
check imp-full-after  0 "The last round read the head"
check imp-preexisting 0 "The last round read the head"
check imp-left        0 "The last round read the head"
check imp-nit         0 "The last round read the head"
check imp-at-head     0 "The last round read the head"
check imp-merge       0 "text only."
check imp-kind        1 "changes more than text"
check imp-txt         1 "changes more than text"
check imp-lower       1 "changes more than text"
check imp-template    1 "changes more than text"
check imp-beads       1 "changes more than text"
check imp-copilot     1 "changes more than text"
check imp-at-agents   1 "changes more than text"
check imp-readme-rst  1 "changes more than text"
check imp-claude-local 1 "changes more than text"
check imp-template-dir 1 "changes more than text"
check imp-round-text  1 "Round 1 registered an Important finding"
check imp-bad-finding 0 "The last round read the head"  # a finding that is not an object is no finding
check imp-pre-string  1 "changes more than text"
check imp-null-round  1 "changes more than text"
check imp-chain       1 "came after round 1, which registered an Important finding"
check imp-rebased     1 "does not descend from the commit it read"
check imp-not-own     1 "which is not a commit of this pull request. Run a full round"
check imp-read-fails  1 "Reading GitHub failed"
check imp-files-fail  1 "Reading GitHub failed"
check imp-decided     0 "The last round read the head"
check imp-decided-blank 1 "chosen on purpose and registered with"
check imp-decided-number 1 "changes more than text"
check imp-decided-then-imp 1 "came after round 2, which registered an Important finding"
check imp-confirm-string 0 "The last round read the head"
check imp-markdown    0 "text only."
check imp-actions     1 "changes more than text"
check imp-review-line 1 "changes more than text"
check imp-dotbeads    1 "changes more than text"
check imp-prompts     1 "changes more than text"
check imp-varde-skill 1 "changes more than text"
check imp-munin-lane  1 "changes more than text"
check imp-empty       0 "no change."
check imp-3000        1 "changes more than text"
check imp-merge-txt   1 "changes the pull request's own lines outside text"
check imp-merge-steer 1 "changes the pull request's own lines outside text"
check imp-merge-wf    1 "changes the pull request's own lines outside text"
check imp-forge       1 "changes more than text"
check imp-triage      1 "changes more than text"
check imp-gh-agents   1 "changes more than text"
check imp-sev-space   1 "changes more than text"
check imp-workflow-md 1 "changes more than text"
check imp-mid-fails   1 "Reading GitHub failed"
check imp-merge-readfail 1 "Reading GitHub failed"
check imp-kind-reset  1 "if it stays red, run a round over the head."
check imp-status-null 1 "has no known status"
check imp-250         1 "lists at most 250 commits"
check imp-behind      0 "text only."
check imp-diverged    1 "reached through a merge"
check imp-merge-edit  1 "which registered an Important finding, and it changes the pull request's own lines"

[ "$fails" -eq 0 ] || { echo "pre-pr-review-head: $fails failed"; exit 1; }
echo "pre-pr-review-head: OK"
