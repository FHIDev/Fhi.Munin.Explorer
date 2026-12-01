#!/usr/bin/env bash
# Held-out check: a final release outranks its release candidate as "the previous release".
set -u
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
tmp="$(mktemp -d)"
trap 'cd /; rm -rf "$tmp"' EXIT
export GIT_CONFIG_PARAMETERS="'user.name=Held Out' 'user.email=noreply@anthropic.com' 'core.autocrlf=false' 'init.defaultBranch=main' 'commit.gpgsign=false'"

cd "$tmp" || exit 1
git init -q -b main . || exit 1
mkdir -p scripts src/Fhi.Munin.Explorer changelog.d
cp "$here/dependency-floors.ps1" scripts/

props() {
  printf '<Project>\n  <ItemGroup>\n    <PackageReference Include="Some.Package" Version="%s" />\n  </ItemGroup>\n</Project>\n' "$1" > Directory.Build.props
}
printf '<Project Sdk="Microsoft.NET.Sdk">\n</Project>\n' > src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj

props 1.0.0
git add -A && git commit -qm rc && git tag v1.0.0-rc.1
props 1.2.0
printf 'category: Notes for hosts\n- **Some.Package 1.2.0 is now the lowest version a host can pin.**\n' > changelog.d/hosts.md
git add -A && git commit -qm "raise floor" && git tag v1.0.0
git rm -q changelog.d/hosts.md && git commit -qm "release 1.0.0 consumed the fragment"

out="$(pwsh -NoProfile ./scripts/dependency-floors.ps1 -Ref HEAD -Version 1.0.1 2>&1)"
code=$?
if [ "$code" -eq 0 ]; then
  echo "ok: 1.0.1 passes with unchanged floors (previous release is v1.0.0, not its rc)"
  exit 0
fi
echo "FAIL: exit $code for 1.0.1 with floors unchanged since v1.0.0; script output:"
echo "$out"
exit 1
