# shellcheck shell=bash disable=SC2034 # sourced: head.sh reads these
# The review line check's path rules, sourced by head.sh (DevInfra-0f5.49). Explorer's copy must stay
# byte-identical, which pr-checks verifies once Explorer carries it.

# Required of pull requests opened from this moment, so none already open turns red (DevInfra-0f5.8).
HEAD_ROUNDS_FROM="2026-11-10T00:00:00Z"

# Docs: markdown under docs/, anything under changelog.d/, a CHANGELOG. INSTR wins: the team's rule docs, those
# instruction file names, and the agent folders at any depth can tell agents what to run.
export DOCS='^(docs/.*\.md|changelog\.d/.*)$|(^|/)CHANGELOG[^/]*\.md$'
export INSTR='^docs/(team/|review-)|(^|/)(README|AGENTS|CLAUDE|SKILL|REVIEW)\.md$|(^|/)\.(claude|agents|claude-plugin)/|^\.github/(instructions/|copilot-instructions\.md$|workflows/)'

# Review-exempt is refused past EXEMPT_MAX changed lines and on agent instructions: AGENT here, .github/actions/ and
# scripts/review-line/ among them, and the "steer agents" group of the repository's risk-tiers.txt.
EXEMPT_MAX=20
AGENT='(^|/)(AGENTS|CLAUDE|SKILL|REVIEW|README)\.md$|(^|/)\.(claude|agents|claude-plugin)/|^\.github/(instructions/|copilot-instructions\.md$|workflows/|actions/)|^docs/(team/|review-)|^scripts/review-line/'
