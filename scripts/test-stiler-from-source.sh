#!/usr/bin/env bash
# STILER_FROM_SOURCE rebuilds a main.css older than its Stiler sources and names the commit (Fhi.Metadata-l9l2n.189).
#   bash scripts/test-stiler-from-source.sh
set -u
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WORK="$(mktemp -d)"
# A C:/ path would split PATH at its colon and run the real npm.
if command -v cygpath >/dev/null; then WORK="$(cygpath -u "$WORK")"; fi
trap 'rm -rf "$WORK"' EXIT
pass=0; fail=0
ok() { pass=$((pass + 1)); }
bad() { fail=$((fail + 1)); echo "FAIL: $1"; }
OLD='2026-10-15 12:00'; NEW='2026-11-30 12:00'

# A stand-in npm: `run build` writes a fresh main.css; both commands record that they ran.
mkdir -p "$WORK/bin"
good_npm() {
  cat > "$WORK/bin/npm" <<'NPM'
#!/usr/bin/env bash
echo "$1" >> "$PWD/npm-calls"
[ "${1:-}" = "run" ] || exit 0
echo built >> "$PWD/npm-builds"
mkdir -p wwwroot/css && echo "/* fresh */" > wwwroot/css/main.css
NPM
  chmod +x "$WORK/bin/npm"
}
good_npm

new_repo() { # $1 dir: a committed Stiler checkout whose main.css is newer than every source
  mkdir -p "$1/Static/scss" "$1/wwwroot/css"
  echo '{}' > "$1/package.json"
  echo 'a { color: red; }' > "$1/Static/scss/main.scss"
  echo '/* old */' > "$1/wwwroot/css/main.css"
  printf 'wwwroot/css/\n' > "$1/.gitignore"
  git -C "$1" init -q && git -C "$1" -c core.autocrlf=false add -A \
    && git -C "$1" -c user.name=t -c user.email=t@t -c commit.gpgsign=false -c core.hooksPath=/dev/null commit -qm init \
    || { echo "TOOLING: could not commit the fixture $1" >&2; exit 2; }
  touch -d "$OLD" "$1/Static/scss/main.scss" "$1/Static/scss" "$1/Static" "$1/package.json"
  touch -d "$NEW" "$1/wwwroot/css/main.css"
}
make_stale() { touch -d '2026-12-01 12:00' "$@"; }

run_ensure() { # $1 repo; prints the output, exit status of the subshell
  PATH="$WORK/bin:$PATH" bash -c 'set -euo pipefail; . "$1"; ensure_stiler_css "$2"' _ \
    "$ROOT/scripts/stiler-from-source.sh" "$1" 2>&1
}

# 1. A scss newer than main.css is rebuilt; the log names the commit and no uncommitted edits.
R="$WORK/stale"; new_repo "$R"; make_stale "$R/Static/scss/main.scss"
out="$(run_ensure "$R")"; status=$?
sha="$(git -C "$R" rev-parse --short=12 HEAD)"
[ "$status" = 0 ] && ok || bad "stale: exit $status: $out"
[ -f "$R/npm-builds" ] && ok || bad "stale: a main.css older than its scss was served without a build"
[ "$(tr '\n' ' ' < "$R/npm-calls")" = "install run " ] && ok || bad "stale: npm install did not run before the build"
grep -q 'fresh' "$R/wwwroot/css/main.css" && ok || bad "stale: main.css was not replaced"
grep -q "STILER: built from source at .*commit $sha (the checkout" <<< "$out" && ok || bad "stale: the log does not name commit $sha: $out"
! grep -q "uncommitted" <<< "$out" && ok || bad "stale: a clean checkout is logged as having uncommitted changes: $out"

# 2. A main.css newer than every source is not rebuilt.
R="$WORK/fresh"; new_repo "$R"
out="$(run_ensure "$R")"
[ ! -f "$R/npm-builds" ] && ok || bad "fresh: rebuilt a main.css newer than its sources"
grep -q "STILER: reusing main.css" <<< "$out" && ok || bad "fresh: no line saying it reused the CSS: $out"
! grep -q "built from source" <<< "$out" && ok || bad "fresh: a reused CSS is logged as built: $out"

# 3. A missing main.css is built.
R="$WORK/missing"; new_repo "$R"; rm "$R/wwwroot/css/main.css"
run_ensure "$R" >/dev/null
[ -f "$R/npm-builds" ] && ok || bad "missing: no build"

# 4. Each manifest alone counts: a newer package.json, a newer package-lock.json (a bumped sass).
R="$WORK/manifest"; new_repo "$R"; make_stale "$R/package.json"
run_ensure "$R" >/dev/null
[ -f "$R/npm-builds" ] && ok || bad "manifest: a newer package.json did not rebuild"
R="$WORK/lock"; new_repo "$R"; echo '{}' > "$R/package-lock.json"; make_stale "$R/package-lock.json"
run_ensure "$R" >/dev/null
[ -f "$R/npm-builds" ] && ok || bad "lock: a newer package-lock.json did not rebuild"

# 5. A deleted partial rebuilds, through its folder's mtime.
R="$WORK/deleted"; new_repo "$R"
echo 'b {}' > "$R/Static/scss/_part.scss"; touch -d "$OLD" "$R/Static/scss/_part.scss" "$R/Static/scss"
rm "$R/Static/scss/_part.scss"; make_stale "$R/Static/scss"
run_ensure "$R" >/dev/null
[ -f "$R/npm-builds" ] && ok || bad "deleted: removing a partial did not rebuild"

# 6. Uncommitted edits to each build input are named in the log.
for p in Static/scss/main.scss package.json package-lock.json; do
  R="$WORK/dirty-${p//\//-}"; new_repo "$R"; echo ' ' >> "$R/$p"; make_stale "$R/$p"
  out="$(run_ensure "$R")"
  grep -q "plus uncommitted changes" <<< "$out" && ok || bad "dirty $p: the log hides uncommitted edits: $out"
done

# 7. A folder whose HEAD git cannot read says so instead of naming a commit.
R="$WORK/nogit"; new_repo "$R"; rm -rf "$R/.git"
out="$(run_ensure "$R")"
grep -q "commit unknown (git could not read HEAD)" <<< "$out" && ok || bad "nogit: $out"

# 8. A find that fails stops the run as TOOLING instead of reading as fresh.
R="$WORK/nofind"; new_repo "$R"; make_stale "$R/Static/scss/main.scss"
printf '#!/usr/bin/env bash\nexit 1\n' > "$WORK/bin/find"; chmod +x "$WORK/bin/find"
run_ensure "$R" >/dev/null; status=$?
rm "$WORK/bin/find"
[ "$status" = 2 ] && ok || bad "nofind: a failed find exited $status, wanted 2"
[ ! -f "$R/npm-builds" ] && ok || bad "nofind: built after a failed comparison"

# 9. A failed build exits 2 and leaves no main.css the next run could trust.
R="$WORK/broken"; new_repo "$R"; make_stale "$R/Static/scss/main.scss"
printf '#!/usr/bin/env bash\n[ "${1:-}" = run ] && echo "/* sass error */" > wwwroot/css/main.css && exit 1\nexit 0\n' > "$WORK/bin/npm"
run_ensure "$R" >/dev/null; status=$?
[ "$status" = 2 ] && ok || bad "broken: a failed build exited $status, wanted 2"
[ ! -f "$R/wwwroot/css/main.css" ] && ok || bad "broken: the failed build's main.css was left for the next run"

# 10. A build that exits 0 without writing main.css is a failed build, whether or not an old one was there.
printf '#!/usr/bin/env bash\nexit 0\n' > "$WORK/bin/npm"
R="$WORK/silent"; new_repo "$R"; make_stale "$R/Static/scss/main.scss"
out="$(run_ensure "$R")"; status=$?
[ "$status" = 2 ] && ok || bad "silent: a build that wrote nothing exited $status, wanted 2: $out"
R="$WORK/silent-missing"; new_repo "$R"; rm "$R/wwwroot/css/main.css"
out="$(run_ensure "$R")"; status=$?
[ "$status" = 2 ] && ok || bad "silent-missing: exited $status, wanted 2: $out"
good_npm

# 11. The gate itself goes through the helper, not an inline build of its own.
grep -q '^  ensure_stiler_css "\$STILER_REPO"$' "$ROOT/scripts/check-hostile-host.sh" && ok \
  || bad "check-hostile-host.sh no longer calls ensure_stiler_css under STILER_FROM_SOURCE"

echo "stiler-from-source: $pass passed, $fail failed"
[ "$fail" = 0 ]
