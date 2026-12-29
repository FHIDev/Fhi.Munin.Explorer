#!/usr/bin/env bash
# The review line check's first step: the Pre-PR review, Testing, Risk and How to revert lines, and the Risk tier
# against the label. Run as `bash -e body.sh` with BODY, GH_TOKEN, REPO, PR, HEAD_SHA, ACTION, UPDATED and FORMS_DOC.
FORMS_DOC=${FORMS_DOC:-the pull request template}
# Carriage returns and trailing blanks go first: GitHub stores CRLF, and editors leave spaces.
body=$(printf '%s' "$BODY" | tr -d '\r' | sed -E 's/[[:space:]]+$//')
# Both footers the sessions write: the short one and Claude Code's own, which ends in a link.
if ! printf '%s\n' "$body" | grep -Eq '^🤖 Generated with (AI|\[Claude Code\]\(https://claude\.com/claude-code\))$'; then
  echo "Not a session's PR (the description has no footer line): nothing to check."
  exit 0
fi
lines=$(printf '%s\n' "$body" | grep -E '^Pre-PR review:' || true)
if [ -z "$lines" ]; then
  hint=''
  if printf '%s\n' "$body" | grep -q 'Pre-PR review:'; then hint=" The text is there, but not at the start of a line: no bold, list or quote marker in front of it."; fi
  echo "::error::The description has no line that starts with 'Pre-PR review:'. Add one of the four forms (see $FORMS_DOC), on a line of its own.$hint"
  exit 1
fi
if [ "$(printf '%s\n' "$lines" | wc -l)" -ne 1 ]; then
  echo "::error::The description has more than one 'Pre-PR review:' line; keep one."
  exit 1
fi
left='^Pre-PR review: ran, ([0-9]{1,6}) (findings?), ([0-9]{1,6}) fixed, ([0-9]{1,6}) left: .+$'
allfixed='^Pre-PR review: ran, ([0-9]{1,6}) (findings?), fixed$'
# «ran, 3 findings, 3 fixed» says the same as «fixed» (DevInfra-0f5.5); unequal numbers need «Y left: why».
countfixed='^Pre-PR review: ran, ([0-9]{1,6}) (findings?), ([0-9]{1,6}) fixed$'
other='^Pre-PR review: (ran, no findings|skipped, .+)$'
found=''; noun=''
if [[ $lines =~ $left ]]; then
  found=${BASH_REMATCH[1]}; noun=${BASH_REMATCH[2]}; fixed=${BASH_REMATCH[3]}; rest=${BASH_REMATCH[4]}
  if [ "$(( 10#$fixed + 10#$rest ))" -ne "$(( 10#$found ))" ]; then
    echo "::error::$fixed fixed and $rest left do not add up to $found findings."
    exit 1
  fi
  if [ "$(( 10#$rest ))" -eq 0 ] && [ "$(( 10#$found ))" -ne 0 ]; then
    echo "::error::With nothing left the form is 'Pre-PR review: ran, $found $noun, fixed'."
    exit 1
  fi
elif [[ $lines =~ $allfixed ]]; then
  found=${BASH_REMATCH[1]}; noun=${BASH_REMATCH[2]}
elif [[ $lines =~ $countfixed ]]; then
  found=${BASH_REMATCH[1]}; noun=${BASH_REMATCH[2]}; fixed=${BASH_REMATCH[3]}
  if [ "$(( 10#$fixed ))" -gt "$(( 10#$found ))" ]; then
    echo "::error::$(( 10#$fixed )) fixed is more than $(( 10#$found )) $noun; correct the counts."
    exit 1
  fi
  if [ "$(( 10#$fixed ))" -lt "$(( 10#$found ))" ]; then
    echo "::error::$(( 10#$fixed )) fixed of $(( 10#$found )): say what is left, 'Pre-PR review: ran, $found $noun, $fixed fixed, $(( 10#$found - 10#$fixed )) left: why'."
    exit 1
  fi
elif [[ ! $lines =~ $other ]]; then
  echo "::error::The Pre-PR review line is not one of the four forms: 'ran, no findings' | 'ran, N findings, fixed' | 'ran, N findings, X fixed, Y left: why' | 'skipped, reason'."
  exit 1
fi
if [ -n "$found" ]; then
  want=findings; [ "$(( 10#$found ))" -ne 1 ] || want=finding
  if [ "$(( 10#$found ))" -eq 0 ]; then
    echo "::error::With nothing found the form is 'Pre-PR review: ran, no findings'."
    exit 1
  fi
  if [ "$noun" != "$want" ]; then
    echo "::error::Write '$(( 10#$found )) $want', not '$found $noun'."
    exit 1
  fi
fi
if [[ $lines =~ \<(N|X|Y|why|reason)\> ]]; then
  echo "::error::The Pre-PR review line still holds a placeholder from the template."
  exit 1
fi
echo "Pre-PR review line: present, in one of the four forms."

# Testing, Risk and How to revert (DevInfra-0f5.2): one line each, filled in, the Risk tier as the label says.
for key in "Testing" "Risk" "How to revert"; do
  got=$(printf '%s\n' "$body" | grep -E "^${key}:" || true)
  if [ -z "$got" ]; then
    hint=''
    if printf '%s\n' "$body" | grep -q "${key}:"; then hint=" The text is there, but not at the start of a line: no bold, list or quote marker in front of it."; fi
    echo "::error::The description has no line that starts with '${key}:'. Add it on a line of its own (see $FORMS_DOC).$hint"
    exit 1
  fi
  if [ "$(printf '%s\n' "$got" | wc -l)" -ne 1 ]; then
    echo "::error::The description has more than one '${key}:' line; keep one."
    exit 1
  fi
  value=$(printf '%s' "${got#"${key}:"}" | sed -E 's/^[[:space:]]+//')
  placeholder='^<.*>$|<why>|<low\|medium\|high>|<what ran|<revert this PR'
  if [ "${#value}" -lt 3 ] || [[ $value =~ $placeholder ]]; then
    echo "::error::The '${key}:' line is not filled in."
    exit 1
  fi
  echo "${key}: present."
done
risk=$(printf '%s\n' "$body" | grep -E '^Risk:')
tiered='^Risk: (low|medium|high) (–|—|-) .+$'
if [[ ! $risk =~ $tiered ]]; then
  echo "::error::The Risk line does not start with a tier: 'Risk: low|medium|high – why'."
  exit 1
fi
tier=${BASH_REMATCH[1]}
# The labeller runs on pull_request_target, so its check runs sit on the base commit; its workflow run records
# this pull request's head commit. Wait for the runs this event started (created from 2 minutes before the
# event, which also covers a retarget), then read the labels as they are now. A label event starts no labeller run,
# but can come while one is under way, as when a pull request is opened with a label (DevInfra-0f5.110): wait for every
# run on the head, which are long done when a person changes the label later. An older run on the same commit can be done
# before this change's has shown up, so with no risk label yet it looks for as long as when there is no run.
risk_label() { gh api "repos/$REPO/issues/$PR/labels" --jq '[.[].name | select(startswith("risk:"))] | first // ""'; }
since=''
if [ "$ACTION" != labeled ] && [ "$ACTION" != unlabeled ]; then since=$(date -u -d "$UPDATED - 2 minutes" +%Y-%m-%dT%H:%M:%SZ); fi
state=none
for attempt in $(seq 1 24); do
  state=$(gh api "repos/$REPO/actions/runs?event=pull_request_target&head_sha=$HEAD_SHA&per_page=100" \
    --jq "[.workflow_runs[] | select((.name | startswith(\"Risk label\")) and .created_at >= \"$since\")] | if length == 0 then \"none\" else (map(.status) | if all(. == \"completed\") then \"done\" else \"running\" end) end")
  if [ "$state" = "done" ]; then
    if [ -n "$since" ]; then break; fi
    label=$(risk_label)
    if [ -n "$label" ]; then break; fi
  fi
  if [ "$state" != "running" ] && [ "$attempt" -ge 6 ]; then break; fi
  sleep 5
done
# No labeller run: after a push the label can be the last commit's, so there is nothing to compare with. On a label
# event the label is compared as it stands.
if [ "$state" = "none" ] && [ -n "$since" ]; then
  echo "::notice::No Risk label run for $HEAD_SHA since $since, so the Risk line is not compared with a label."
  exit 0
fi
if [ "$state" = "running" ]; then
  echo "::error::The Risk label run for this change has not finished, so the Risk line could not be compared with its label. Re-run this check when it has."
  exit 1
fi
if [ "$state" = "none" ]; then echo "::notice::No Risk label run for $HEAD_SHA: the Risk line is compared with the label as it stands."; fi
label=$(risk_label)
if [ -z "$label" ]; then
  echo "::notice::The pull request has no risk label, so the Risk line is not compared with one."
elif [ "${label#risk:}" != "$tier" ]; then
  echo "::error::The Risk line says $tier, the label says ${label#risk:}. The label comes from the changed paths (docs/review-risk-tiers.md in Fhi.Munin.DevInfra); write its tier and why."
  exit 1
fi
