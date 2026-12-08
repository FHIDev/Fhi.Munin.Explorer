#!/usr/bin/env bash
# Every project targets net10.0 and global.json names a 10.x SDK: .NET 11 is skipped on purpose
# (docs/decisions/dotnet-version.md). Takes the tree to read as $1, the repository root by default.
set -euo pipefail

root="${1:-$(git rev-parse --show-toplevel)}"
expected=net10.0
expected_sdk_major=10
note="docs/decisions/dotnet-version.md"
fail=0
seen=0

while IFS= read -r -d '' file; do
  while IFS= read -r value; do
    seen=$((seen + 1))
    IFS=';' read -r -a tfms <<<"$value"
    for tfm in "${tfms[@]}"; do
      tfm="${tfm//[[:space:]]/}"
      [ -z "$tfm" ] && continue
      if [ "$tfm" != "$expected" ] && [[ "$tfm" != "$expected"-* ]]; then
        echo "::error file=${file#"$root"/}::targets $tfm, expected $expected. .NET 11 is skipped on purpose: see $note"
        fail=1
      fi
    done
  done < <(grep -oP '<TargetFrameworks?>\K[^<]*' "$file" || true)
done < <(find "$root" \( -name bin -o -name obj -o -name node_modules -o -name .git \) -prune -o \
  \( -name '*.csproj' -o -name '*.props' -o -name '*.targets' \) -type f -print0)

if [ "$seen" -eq 0 ]; then
  echo "::error::no TargetFramework found under $root: the check read nothing"
  exit 2
fi

if [ -f "$root/global.json" ]; then
  sdk=$(grep -oP '"version"\s*:\s*"\K[^"]+' "$root/global.json" | head -n1 || true)
  if [ -n "$sdk" ] && [ "${sdk%%.*}" != "$expected_sdk_major" ]; then
    echo "::error file=global.json::SDK $sdk, expected $expected_sdk_major.x. .NET 11 is skipped on purpose: see $note"
    fail=1
  fi
fi

if [ "$fail" -ne 0 ]; then
  exit 1
fi
echo "dotnet version: $seen TargetFramework value(s) are $expected, global.json's SDK is $expected_sdk_major.x"
