#!/usr/bin/env bash
# The review line check's second step: the last registered review round read the head, or only docs or merges of
# main with no change of their own came after it; and after a round with an Important finding and only confirming
# rounds since, every later commit changes only text by its name (DevInfra-0f5.68). Run as `bash -e head.sh` with
# BODY, GH_TOKEN, REPO, PR, BASE_REF, HEAD_SHA, CREATED.
set -o pipefail
# shellcheck source=scripts/review-line/rules.sh
. "$(dirname "${BASH_SOURCE[0]}")/rules.sh"
body=$(printf '%s' "$BODY" | tr -d '\r' | sed -E 's/[[:space:]]+$//')
if ! grep -Eq '^🤖 Generated with (AI|\[Claude Code\]\(https://claude\.com/claude-code\))$' <<< "$body"; then
  echo "Not a session's PR: nothing to check."; exit 0
fi
if grep -Eq '^Pre-PR review: skipped, ' <<< "$body"; then
  echo "The review was skipped: no round to compare."; exit 0
fi
if [[ "$CREATED" < "$HEAD_ROUNDS_FROM" ]]; then
  echo "Opened before $HEAD_ROUNDS_FROM: the rounds need no head."; exit 0
fi
# gh api with the HTTP status kept apart: 404 and 422 mean GitHub does not know the commit or cannot
# compare it, anything else is a read that failed and says so.
api() {
  local out err
  err=$(mktemp)
  if out=$(gh api "$@" 2>"$err"); then rm -f "$err"; printf '%s' "$out"; return 0; fi
  if grep -Eq 'HTTP (404|422)' "$err"; then rm -f "$err"; return 4; fi
  echo "::error::Reading GitHub failed ($1): $(head -c 300 "$err" | tr '\n' ' '). Re-run this check." >&2
  rm -f "$err"; return 1
}
must() { local rc=0 out; out=$("$@") || rc=$?; [ "$rc" -eq 0 ] && { printf '%s' "$out"; return 0; }
  [ "$rc" -eq 4 ] && echo "::error::GitHub does not know or cannot compare a commit this check needs ($2). Re-run this check; if it stays red, run ${kind:-a round} over the head." >&2
  return 1; }
# The same line deploydash reads: the first whose start, after spaces, is the comment; JSON up to '-->'.
line=$(sed -nE 's/^[[:space:]]*<!--[[:space:]]*review-registration[[:space:]]+//p' <<< "$body")
line=${line%%$'\n'*}
if [ -z "$line" ]; then
  hint=''
  if grep -q 'review-registration' <<< "$body"; then hint=" The text is there, but not at the start of a line: no list or quote marker in front of it."; fi
  echo "::error::The description has no '<!-- review-registration {…} -->' line. Add it under the review line, with a \"head\" in each round (the munin-lane skill).$hint"
  exit 1
fi
if [[ $line != *'-->'* ]]; then
  echo "::error::The review-registration comment is not closed with '-->' on the same line."
  exit 1
fi
reg=${line%%-->*}
if ! jq -es 'length == 1' <<< "$reg" >/dev/null 2>&1; then
  echo "::error::The review-registration block does not parse as one JSON value."
  exit 1
fi
if ! head=$(jq -er '.rounds[-1].head | strings' <<< "$reg" 2>/dev/null); then
  echo "::error::The last round in the review-registration block has no \"head\": the commit it read, as git rev-parse HEAD gives it."
  exit 1
fi
if [[ ! $head =~ ^[0-9a-f]{40}$ ]]; then
  echo "::error::The last round's head is not a full commit id (40 lowercase hex characters, as git rev-parse HEAD gives it); GitHub may not find a rebased-away commit by a shorter one."
  exit 1
fi
nondocs() { awk 'BEGIN { d = ENVIRON["DOCS"]; i = ENVIRON["INSTR"] } NF && ($0 !~ d || $0 ~ i) { print }' <<< "$1"; }
# The pull request's own change against the base branch, one line per file: name, old name, status and the
# patch with its @@ line numbers dropped (base64). "incomplete" when GitHub cuts the list or omits the
# patch of a file that is not docs (a binary, a rename or mode change with no patch, a very large diff).
change() {
  api "repos/$REPO/compare/$BASE_REF...$1" --jq '
    (if (.files | length) >= 300 then ["incomplete"] else [] end)
    + [.files[] | if .patch == null and ((.filename | test(env.DOCS)) and (.filename | test(env.INSTR) | not) | not)
        then "incomplete" else
        [.filename, (.previous_filename // ""), .status,
         ((.patch // "") | gsub("(?m)^@@ [^@]* @@"; "@@") | @base64)] | join("\t") end] | .[]' | LC_ALL=C sort
}
# change() without the docs files (MODE text: without the text files), a file left out only when its old name is too.
# The patch keeps its context, so a conflict resolution or a line moved in the merge shows, and so does main changing
# lines next to the pull request's hunks (that merge needs a round as well).
mchange() {
  MODE=${2:-docs} api "repos/$REPO/compare/$BASE_REF...$1" --jq '
    def docs: if env.MODE == "text"
      then test(env.TEXT) and (test(env.INSTR) | not) and (ascii_downcase | test(env.STEER) | not)
      else test(env.DOCS) and (test(env.INSTR) | not) end;
    (if (.files | length) >= 300 then ["incomplete"] else [] end)
    + [.files[] | select((.filename | docs) and ((.previous_filename // .filename) | docs) | not)
        | if .patch == null then "incomplete" else
        [.filename, (.previous_filename // ""), .status,
         (.patch | gsub("(?m)^@@ [^@]* @@"; "@@") | @base64)] | join("\t") end] | .[]' | LC_ALL=C sort
}
# The pull request's own commits, read once: id, parents and message (base64), one line each.
own=''
owned() {
  [ -z "$own" ] || return 0
  own=$(must api "repos/$REPO/pulls/$PR/commits?per_page=100" --paginate --jq '.[] | [.sha, ([.parents[].sha] | join(" ")), (.commit.message | @base64)] | @tsv') || return 1
  if [ "$(awk 'NF { n++ } END { print n + 0 }' <<< "$own")" -ge 250 ]; then
    echo "::error::GitHub lists at most 250 commits of a pull request; this one has that many, so the commits after the last round cannot all be read. Run ${kind:-a round} over the head."
    return 1
  fi
}
# Not text: a name TEXT does not match, or one INSTR names, or one STEER names in any letter case.
nontext() { awk 'BEGIN { t = ENVIRON["TEXT"]; i = ENVIRON["INSTR"]; s = ENVIRON["STEER"] } NF && ($0 !~ t || $0 ~ i || tolower($0) ~ s) { print }' <<< "$1"; }
# walk FROM MODE [ROUND]: the head must descend from FROM, and each of the pull request's own commits after it must be a
# merge of the base with no change of its own, empty, or (MODE docs) docs only or (MODE text) text by its name
# only. Prints why a commit is not, and returns 1 then.
walk() {
  local from=$1 mode=$2 n=${3:-} cmp bad='' sha parents msg64 st msg ps p pst why mine first rest fl files n2 cut note
  # What the messages ask for (a global: must and owned read it): in text mode only a full round passes.
  kind='a round'; [ "$mode" != text ] || kind='a full round, or a confirming one registered with "decidedBy",'
  cmp=$(must api "repos/$REPO/compare/$from...$HEAD_SHA" --jq '.status') || return 1
  if [ "$cmp" != ahead ] && [ "$cmp" != identical ]; then
    if [ "$mode" = text ]; then
      echo "::error::Round $n registered an Important finding and the head does not descend from the commit it read (${from:0:12}). Run a full round over the head, or a confirming one registered with \"decidedBy\" (the reason in the PR body); after a round, merge main instead of rebasing."
    else
      echo "::error::The change differs from what the last round read (${from:0:12}) and the head does not descend from it (an amend, a squash, or a rebase after which the change is not the same). Run a round over the head; after a round, merge main instead of rebasing."
    fi
    return 1
  fi
  owned || return 1
  # The round must have read one of this pull request's own commits, and the list must reach the head.
  if ! awk -F'\t' -v h="$from" '$1 == h { f = 1 } END { exit !f }' <<< "$own"; then
    if [ "$mode" = text ]; then
      echo "::error::Round $n registered an Important finding and read ${from:0:12}, which is not a commit of this pull request. Run a full round over the head, or a confirming one registered with \"decidedBy\" (the reason in the PR body)."
    else
      echo "::error::The last round read ${from:0:12}, which is not a commit of this pull request, and the change differs from what it read. Run a round over the head."
    fi
    return 1
  fi
  if ! awk -F'\t' -v h="$HEAD_SHA" '$1 == h { f = 1 } END { exit !f }' <<< "$own"; then
    echo "::error::GitHub's list of this pull request's commits does not reach its head yet. Re-run this check."
    return 1
  fi
  while IFS=$'\t' read -r sha parents msg64; do
    [ -n "$sha" ] || continue
    [ "$sha" != "$from" ] || continue
    st=$(must api "repos/$REPO/compare/$from...$sha" --jq '.status') || return 1
    # Not after the round: a side branch's commit. The merge that brought it in is checked below.
    if [ "$st" = diverged ]; then echo "  ${sha:0:12} not after the round, reached through a merge"; continue; fi
    [ "$st" = ahead ] || continue
    # Commit messages stay out of the log and the annotations: the id is enough, and a message can carry a secret.
    msg=$(base64 -d <<< "$msg64" | tr -d '\r')
    read -r -a ps <<< "$parents"
    if [ "${#ps[@]}" -gt 1 ]; then
      # A merge passes when every parent but the first is already on the base branch (a merge of main),
      # and it changes nothing of the pull request's own outside docs.
      why=''
      for p in "${ps[@]:1}"; do
        pst=$(must api "repos/$REPO/compare/$BASE_REF...$p" --jq '.status') || return 1
        if [ "$pst" != behind ] && [ "$pst" != identical ]; then why="it brings in ${p:0:12}, which is not on $BASE_REF"; break; fi
      done
      if [ -z "$why" ]; then
        mine=$(must mchange "$sha" "$mode") || return 1; first=$(must mchange "${ps[0]}" "$mode") || return 1
        case $'\n'"$mine"$'\n'"$first"$'\n' in *$'\n'incomplete$'\n'*) why="GitHub gave no complete patch to compare" ;; esac
        if [ -z "$why" ] && [ "$mine" != "$first" ]; then why="it changes the pull request's own lines outside $([ "$mode" = text ] && echo text || echo docs) (a conflict resolved, or an edit in the merge)"; fi
      fi
      if [ -z "$why" ]; then echo "  ${sha:0:12} merge of $BASE_REF, no change of its own."; continue; fi
      bad="$bad ${sha:0:12}"
      if [ "$mode" = text ]; then
        echo "::error::Merge ${sha:0:12} came after round $n, which registered an Important finding, and $why: run a full round over the head, or a confirming one registered with \"decidedBy\" (the reason in the PR body)."
      else
        echo "::error::Merge ${sha:0:12} came after the last round and $why: run a round over the head."
      fi
      continue
    fi
    rest=${msg#*$'\n'}; [ "$rest" != "$msg" ] || rest=''
    # One line per file: name, old name. The endpoint lists at
    # most 3000 files, so a list that long may hide a code file and is never docs only.
    fl=$(must api "repos/$REPO/commits/$sha" --paginate --jq '.files[] | [.filename, (.previous_filename // "")] | @tsv') || return 1
    files=$(awk -F'\t' '{ print $1; if ($2 != "") print $2 }' <<< "$fl" | sed '/^$/d')
    n2=$(awk 'NF { n++ } END { print n + 0 }' <<< "$fl")
    cut=no; [ "$n2" -lt 3000 ] || cut=yes
    if [ -z "$files" ]; then echo "  ${sha:0:12} no change."; continue; fi
    if [ "$mode" = text ]; then
      if [ "$cut" = no ] && [ -z "$(nontext "$files")" ]; then echo "  ${sha:0:12} text only."; continue; fi
      bad="$bad ${sha:0:12}"
      echo "::error::Commit ${sha:0:12} came after round $n, which registered an Important finding, and changes more than text (a file that is not markdown, .rst or .adoc by its name, or one that is agent instructions). The check cannot tell what a commit answers: a code change after an Important finding needs a full round over the head (Opus medium and Sonnet high), registered with no \"confirm\"; a confirming round is enough only when every later file is text, or when it was chosen on purpose and registered with \"decidedBy\": \"<who chose it>\" and the reason in the PR body."
      continue
    fi
    if [ "$cut" = no ] && [ -z "$(nondocs "$files")" ]; then echo "  ${sha:0:12} docs only."; continue; fi
    # «Review-exempt:» lines no longer count (DevInfra-0f5.76); a commit with one is told so.
    note=''
    if grep -Eiq '^Review-exempt:' <<< "$rest"; then note=" Its Review-exempt line no longer counts."; fi
    bad="$bad ${sha:0:12}"
    echo "::error::Commit ${sha:0:12} came after the last round and changes more than docs: run a round over it. That is a full round when it changes code (agent instructions included) to answer an Important finding, otherwise a confirming round (one Sonnet-medium reviewer since the last round's head, with the doc-claim check), a text-only Important fix included. A commit that changes only comments or whitespace follows the same rule.$note"
  done <<< "$own"
  [ -z "$bad" ]
}
# After a round that registered an Important finding (not Pre-existing, not left), a later change that is not text by
# its name needs a full round (DevInfra-0f5.68). The first such round since the last full round is the one to walk
# from: a full round covers what came before it, and a later Important round must not hide an earlier code fix. A
# confirming round that names who chose it ("decidedBy", the reason in the PR body; Robin, 7 December 2026) counts as
# a full round here. Its value never reaches the log.
# Only the round's index (or its numeric "round") and the first 12 characters of a head reach the log, never other text from the block.
imp=$(jq -r '[.rounds | arrays | .[]] as $r
  | def full: type == "object" and ((.confirm != true and .kind != "confirming")
      or ((.decidedBy | strings | gsub("^\\s+|\\s+$"; "")) // "" | length > 0));
    def important: type == "object" and ([.findings | arrays | .[] | objects
      | select(((.severity // "") | strings | ascii_downcase) == "important" and .preExisting != true and .left != true)]
      | length > 0);
    ([range(0; $r | length) | select($r[.] | full)] | last // -1) as $f
  | ([range([$f, 0] | max; $r | length) | select($r[.] | important)] | first) as $i
  | if $i == null then empty
    else "\(($r[$i].round | if type == "number" and . == floor and . > 0 then tostring else null end) // ($i + 1 | tostring))\t\(($r[$i].head | strings) // "")" end' <<< "$reg") || {
  echo "::error::The review-registration block could not be read for its Important findings (a round or a finding that is not a JSON object?). Fix its shape: the munin-lane skill shows it."
  exit 1
}
if [ -n "$imp" ]; then
  IFS=$'\t' read -r imp_n imp_head <<< "$imp"
  if [[ ! $imp_head =~ ^[0-9a-f]{40}$ ]]; then
    echo "::error::Round $imp_n registered an Important finding and has no \"head\" that is a full commit id, so the commits after it cannot be read. Register the commit it read, or run a full round over the head (or a confirming one registered with \"decidedBy\")."
    exit 1
  fi
  if [ "$imp_head" != "$HEAD_SHA" ]; then
    echo "Round $imp_n registered an Important finding, and no full round came after it; the commits since ${imp_head:0:12}:"
    walk "$imp_head" text "$imp_n" || exit 1
    kind='a round'
  fi
fi
if [ "$head" = "$HEAD_SHA" ]; then
  echo "The last round read the head (${head:0:12}): covered."; exit 0
fi
rc=0; want=$(change "$head") || rc=$?
if [ "$rc" -eq 4 ]; then
  echo "::error::The last round read ${head:0:12}, which GitHub does not know or cannot compare with $BASE_REF (a diff too large to generate gives the same answer). Run a round over the head, or register a round that read a pushed commit; if the diff is too large, ask your coordinator."
  exit 1
fi
[ "$rc" -eq 0 ] || exit 1
got=$(must change "$HEAD_SHA")
complete=yes
case $'\n'"$want"$'\n'"$got"$'\n' in *$'\n'incomplete$'\n'*) complete=no ;; esac
if [ "$complete" = yes ] && [ "$want" = "$got" ]; then
  echo "The pull request's change is the one the last round read (${head:0:12}): covered."
  exit 0
fi
differ=$({ diff <(printf '%s\n' "$want") <(printf '%s\n' "$got") || true; } | sed -nE 's/^[<>] //p' | cut -f1,2 | tr '\t' '\n' | sed '/^$/d' | sort -u)
if [ "$complete" = yes ] && [ -n "$differ" ] && [ -z "$(nondocs "$differ")" ]; then
  echo "Since the last round (${head:0:12}) only docs changed:"; echo "  ${differ//$'\n'/$'\n'  }"
  exit 0
fi
# Otherwise the head must descend from the round's commit, and each of the pull request's own later commits
# must be a merge of the base with no change of its own, empty or docs only.
walk "$head" docs || exit 1
echo "Every commit after the last round is covered."
