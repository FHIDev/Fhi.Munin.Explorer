# shellcheck shell=bash disable=SC2034 # sourced: head.sh reads these
# The review line check's path rules, sourced by head.sh (DevInfra-0f5.49). Explorer's copy must stay
# byte-identical, which pr-checks verifies once Explorer carries it.

# Required of pull requests opened from this moment, so none already open turns red (DevInfra-0f5.8).
HEAD_ROUNDS_FROM="2026-11-10T00:00:00Z"

# Docs: markdown under docs/, anything under changelog.d/, a CHANGELOG. INSTR wins: the team's rule docs, those
# instruction file names, and the agent folders at any depth can tell agents what to run.
export DOCS='^(docs/.*\.md|changelog\.d/.*)$|(^|/)CHANGELOG[^/]*\.md$'
export INSTR='^docs/(team/|review-)|(^|/)(README|AGENTS|CLAUDE|SKILL|REVIEW)\.md$|(^|/)\.(claude|agents|claude-plugin)/|^\.github/(instructions/|copilot-instructions\.md$|workflows/)'
# Text by its name, for the commits after a round with an Important finding (DevInfra-0f5.68): markdown, reStructuredText
# and AsciiDoc. Plain .txt is left out, since repositories keep config in it (risk tiers, test selections, snapshots).
# INSTR and STEER win: agent instructions count as code. STEER, matched against the lowercased name, adds what the
# repositories' risk-tiers.txt «steer agents» groups hold beyond INSTR, and the instruction names in any letter case.
export TEXT='\.(md|markdown|rst|adoc)$'
export STEER='(^|/)@?(readme|agents|claude|skill|review|beads|copilot-instructions|pull_request_template)(\.[^/]*)?\.(md|markdown|rst|adoc)$|(^|/)\.(claude|agents|claude-plugin|beads)/|(^|/)\.github/(instructions|prompts|agents|pull_request_template)/|(^|/)\.github/copilot-|(^|/)\.github/actions/|^scripts/review-line/|^docs/(team/|review-)|^(pr-review/briefs/|varde/skills/|devbox/chart/files/(munin-lane|varde-chat)/)|^varde/config/triage-regler\.md$'
