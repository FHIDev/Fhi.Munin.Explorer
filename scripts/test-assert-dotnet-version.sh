#!/usr/bin/env bash
# Proves the .NET version check fails on a net11.0 target and an SDK 11, naming the decision note, and
# refuses an empty tree rather than passing on it.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
check="$here/assert-dotnet-version.sh"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
fails=0

tree() { # $1 name, $2 TargetFramework element, $3 SDK version
  mkdir -p "$work/$1/src/App"
  printf '<Project><PropertyGroup>%s</PropertyGroup></Project>\n' "$2" >"$work/$1/Directory.Build.props"
  printf '<Project Sdk="Microsoft.NET.Sdk" />\n' >"$work/$1/src/App/App.csproj"
  printf '{ "sdk": { "version": "%s" } }\n' "$3" >"$work/$1/global.json"
}

expect() { # $1 name, $2 expected exit, $3 text the output must hold
  local out code=0
  out="$(bash "$check" "$work/$1" 2>&1)" || code=$?
  if [ "$code" -ne "$2" ] || ! grep -qF -- "$3" <<<"$out"; then
    echo "FAIL $1: exit $code (wanted $2), output: $out"
    fails=1
  else
    echo "ok   $1"
  fi
}

tree on-ten '<TargetFramework>net10.0</TargetFramework>' 10.0.300
expect on-ten 0 "are net10.0"

tree tfm-eleven '<TargetFramework>net11.0</TargetFramework>' 10.0.300
expect tfm-eleven 1 ".NET 11 is skipped on purpose: see docs/decisions/dotnet-version.md"

tree multi-eleven '<TargetFrameworks>net10.0;net11.0</TargetFrameworks>' 10.0.300
expect multi-eleven 1 "targets net11.0"

tree sdk-eleven '<TargetFramework>net10.0</TargetFramework>' 11.0.100
expect sdk-eleven 1 "SDK 11.0.100"

mkdir -p "$work/empty"
expect empty 2 "the check read nothing"

exit "$fails"
