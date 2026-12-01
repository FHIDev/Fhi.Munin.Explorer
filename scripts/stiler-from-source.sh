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

# The commit the CSS is built from, marked when the build inputs carry uncommitted edits.
stiler_source_commit() {
  local repo=$1 sha
  sha="$(git -C "$repo" rev-parse --short=12 HEAD 2>/dev/null)" || { echo "unknown (not a git checkout)"; return 0; }
  if [ -n "$(git -C "$repo" status --porcelain -- Static package.json package-lock.json 2>/dev/null)" ]; then
    sha="$sha plus uncommitted changes"
  fi
  echo "$sha"
}

ensure_stiler_css() {
  local repo=$1 reason
  reason="$(stiler_css_stale_reason "$repo")" || {
    echo "could not compare Stiler's main.css with its sources - TOOLING failure." >&2; exit 2; }
  if [ -n "$reason" ]; then
    echo "==> building Stiler from source in $repo ($reason)"
    # A failed sass can leave an error stylesheet newer than every source, which the next run would trust.
    (cd "$repo" && npm install --silent && npm run build) || {
      rm -f "$repo/wwwroot/css/main.css"
      echo "Stiler would not build - TOOLING failure." >&2; exit 2; }
  else
    echo "==> Stiler's main.css is newer than its sources; not rebuilding"
  fi
  echo "==> STILER: built from source at $repo, commit $(stiler_source_commit "$repo") (the checkout, NOT the pinned package)"
}
