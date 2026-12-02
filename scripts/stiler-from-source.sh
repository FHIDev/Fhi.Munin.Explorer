# shellcheck shell=bash
# Sourced by check-hostile-host.sh under STILER_FROM_SOURCE=1: a Stiler source newer than main.css rebuilds it, so
# the run measures the checkout it names (Fhi.Metadata-l9l2n.189).

# Prints why wwwroot/css/main.css needs a build, or nothing when it is newer than every input; fails when it cannot tell.
stiler_css_stale_reason() {
  local repo=$1 css="$1/wwwroot/css/main.css" inputs=() p newer
  if [ ! -f "$css" ]; then
    echo "main.css is missing"
    return 0
  fi
  for p in Static package.json package-lock.json; do
    if [ -e "$repo/$p" ]; then inputs+=("$repo/$p"); fi
  done
  if [ "${#inputs[@]}" = 0 ]; then
    echo "no Static/ or package.json to compare main.css with"
    return 0
  fi
  newer="$(find "${inputs[@]}" -newer "$css" -print -quit)" || return 1
  if [ -n "$newer" ]; then echo "$newer is newer than main.css"; fi
}

# The checkout's commit, marked when the build inputs carry uncommitted edits.
stiler_source_commit() {
  local repo=$1 sha
  sha="$(git -C "$repo" rev-parse --short=12 HEAD 2>/dev/null)" || { echo "unknown (git could not read HEAD)"; return 0; }
  if [ -n "$(git -C "$repo" status --porcelain -- Static package.json package-lock.json 2>/dev/null)" ]; then
    sha="$sha plus uncommitted changes"
  fi
  echo "$sha"
}

ensure_stiler_css() {
  local repo=$1 css="$1/wwwroot/css/main.css" how="built from source" reason
  reason="$(stiler_css_stale_reason "$repo")" || {
    echo "could not compare Stiler's main.css with its sources - TOOLING failure." >&2; exit 2; }
  if [ -n "$reason" ]; then
    echo "==> building Stiler from source in $repo ($reason)"
    # Removed first, so a build that writes nothing is caught; and after, since a failed sass can leave an error stylesheet.
    rm -f "$css"
    if ! (cd "$repo" && npm install --silent && npm run build) || [ ! -f "$css" ]; then
      rm -f "$css"
      echo "Stiler would not build main.css - TOOLING failure." >&2; exit 2
    fi
  else
    how="reusing main.css (newer than its sources)"
  fi
  echo "==> STILER: $how at $repo, commit $(stiler_source_commit "$repo") (the checkout, NOT the pinned package)"
}
