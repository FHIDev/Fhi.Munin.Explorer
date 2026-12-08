#!/usr/bin/env bash
# Proves the .NET version check fails on every shape a .NET 11 target, package or SDK can take, naming
# the decision note, passes what it allows, and refuses a tree it could not read rather than passing.
set -euo pipefail

check="$(cd "$(dirname "$0")" && pwd)/assert-dotnet-version.py"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
fails=0

tree() { # $1 name, $2 Directory.Build.props body, $3 global.json ("" for none), $4 csproj body
  mkdir -p "$work/$1/src/App"
  printf '<Project>%s</Project>\n' "$2" >"$work/$1/Directory.Build.props"
  printf '<Project Sdk="Microsoft.NET.Sdk">%s</Project>\n' "${4:-}" >"$work/$1/src/App/App.csproj"
  [ -z "$3" ] || printf '%s\n' "$3" >"$work/$1/global.json"
}

expect() { # $1 name, $2 expected exit, $3 text the output must hold
  local out code=0
  out="$(python3 "$check" "$work/$1" 2>&1)" || code=$?
  if [ "$code" -ne "$2" ] || ! grep -qF -- "$3" <<<"$out"; then
    echo "FAIL $1: exit $code (wanted $2), output: $out"
    fails=1
  else
    echo "ok   $1"
  fi
}

ten='<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>'
sdk='{ "sdk": { "version": "10.0.300", "rollForward": "latestFeature" } }'
note="docs/decisions/dotnet-version.md"

tree on-ten "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.Extensions.Http" Version="10.0.15" /></ItemGroup>'
expect on-ten 0 "are net10.0"

tree platform-ten '<PropertyGroup><TargetFramework> net10.0-windows </TargetFramework></PropertyGroup>' "$sdk"
expect platform-ten 0 "are net10.0"

tree tfm-eleven '<PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup>' "$sdk"
expect tfm-eleven 1 "targets net11.0, expected net10.0. .NET 11 is skipped on purpose: see $note"

tree tfm-nine '<PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup>' "$sdk"
expect tfm-nine 1 "only .NET 10 is allowed: see $note"

tree csproj-override "$ten" "$sdk" '<PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup>'
expect csproj-override 1 "targets net11.0"

tree with-condition "$ten" "$sdk" "<PropertyGroup><TargetFramework Condition=\"'\$(X)'=='1'\">net11.0</TargetFramework></PropertyGroup>"
expect with-condition 1 "targets net11.0"

tree multi-line "$ten" "$sdk" $'<PropertyGroup><TargetFrameworks>\n  net10.0;\n  net11.0\n</TargetFrameworks></PropertyGroup>'
expect multi-line 1 "targets net11.0"

tree lower-case "$ten" "$sdk" '<PropertyGroup><targetframework>net11.0-windows</targetframework></PropertyGroup>'
expect lower-case 1 "targets net11.0-windows"

tree empty-value "$ten" "$sdk" '<PropertyGroup><TargetFrameworks> ; </TargetFrameworks></PropertyGroup>'
expect empty-value 1 "an empty TargetFramework"

tree package-eleven "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.AspNetCore.Components.Web" Version="11.0.0" /></ItemGroup>'
expect package-eleven 1 "Microsoft.AspNetCore.Components.Web 11.0.0, expected major 10"

tree package-element "$ten" "$sdk" $'<ItemGroup><PackageReference Update="System.Text.Json">\n<Version>[11.0.1]</Version></PackageReference></ItemGroup>'
expect package-element 1 "System.Text.Json [11.0.1], expected major 10. .NET 11 is skipped on purpose"

tree after-self-closing "$ten" "$sdk" $'<ItemGroup><PackageReference Include="Markdig" Version="1.6.0" />\n<PackageReference Include="Microsoft.Extensions.Logging" Version="11.0.0"><PrivateAssets>all</PrivateAssets></PackageReference></ItemGroup>'
expect after-self-closing 1 "Microsoft.Extensions.Logging 11.0.0"

tree hidden-by-body "$ten" "$sdk" $'<ItemGroup><PackageReference Include="bunit" Version="2.15.2" />\n<PackageReference Include="Microsoft.Extensions.Http" Version="11.0.0" />\n<PackageReference Include="xunit" Version="2.9.3"><PrivateAssets>all</PrivateAssets></PackageReference></ItemGroup>'
expect hidden-by-body 1 "Microsoft.Extensions.Http 11.0.0"

tree single-quoted "$ten" "$sdk" "<ItemGroup><PackageReference Include='System.Text.Json' Version='11' /></ItemGroup>"
expect single-quoted 1 "System.Text.Json 11, expected major 10"

tree commented-out "$ten" "$sdk" '<!-- <TargetFramework>net11.0</TargetFramework> <PackageReference Include="System.Memory" Version="11.0.0" /> -->'
expect commented-out 0 "are net10.0"

tree gt-in-condition "$ten" "$sdk" $'<ItemGroup><PackageReference Include="System.Text.Json" Condition="$(X) >= 5" Version="11.0.0" />\n<PackageReference Include="Microsoft.Extensions.Http" Version="11.0.0" />\n<PackageReference Include="xunit" Version="2.9.3"><PrivateAssets>all</PrivateAssets></PackageReference></ItemGroup>'
expect gt-in-condition 1 "System.Text.Json 11.0.0"
expect gt-in-condition 1 "Microsoft.Extensions.Http 11.0.0"

tree package-version "$ten" "$sdk" '<ItemGroup><PackageVersion Include="Microsoft.Extensions.Logging" Version="11.0.0-rc.1" /></ItemGroup>'
expect package-version 1 "Microsoft.Extensions.Logging 11.0.0-rc.1"

tree range-from-ten "$ten" "$sdk" '<ItemGroup><PackageReference Include="System.Text.Json" Version="[10.0.15,12.0)" /></ItemGroup>'
expect range-from-ten 0 "are net10.0"

tree targets-file "$ten" "$sdk"
printf '<Project><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>\n' >"$work/targets-file/Directory.Build.targets"
expect targets-file 1 "targets net11.0"

tree jsinterop-eleven "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.JSInterop" Version="11.0.0" /></ItemGroup>'
expect jsinterop-eleven 1 "Microsoft.JSInterop 11.0.0, expected major 10. .NET 11 is skipped on purpose"

tree bcl-twelve "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.Bcl.AsyncInterfaces" Version="12.0.0" /></ItemGroup>'
expect bcl-twelve 1 "Microsoft.Bcl.AsyncInterfaces 12.0.0, expected major 10. only .NET 10 is allowed"

tree ef-eleven "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.EntityFrameworkCore" Version="11.0.0" /></ItemGroup>'
expect ef-eleven 1 "Microsoft.EntityFrameworkCore 11.0.0"

tree off-line-system "$ten" "$sdk" '<ItemGroup><PackageReference Include="System.IO.Abstractions" Version="22.0.15" /></ItemGroup>'
expect off-line-system 0 "are net10.0"

tree jsinterop-lookalike "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.JSInteropExtras" Version="11.0.0" /></ItemGroup>'
expect jsinterop-lookalike 0 "are net10.0"

tree jsinterop-dotted "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.JSInterop.WebAssembly" Version="11.0.0" /></ItemGroup>'
expect jsinterop-dotted 1 "Microsoft.JSInterop.WebAssembly 11.0.0"

tree ef-dotted "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.EntityFrameworkCore.SqlServer" Version="12.0.0" /></ItemGroup>'
expect ef-dotted 1 "Microsoft.EntityFrameworkCore.SqlServer 12.0.0"

tree ef-lookalike "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.EntityFrameworkCoreX" Version="11.0.0" /></ItemGroup>'
expect ef-lookalike 0 "are net10.0"

tree sqlite-eleven "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.Data.Sqlite.Core" Version="11.0.0" /></ItemGroup>'
expect sqlite-eleven 1 "Microsoft.Data.Sqlite.Core 11.0.0"

tree sqlite-bare "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.Data.Sqlite" Version="11.0.0" /></ItemGroup>'
expect sqlite-bare 1 "Microsoft.Data.Sqlite 11.0.0"

tree line-thirteen "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.Extensions.Http" Version="13.0.0" /></ItemGroup>'
expect line-thirteen 0 "are net10.0"

tree other-package "$ten" "$sdk" '<ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.12.0" /></ItemGroup>'
expect other-package 0 "are net10.0"

tree sdk-eleven "$ten" '{ "sdk": { "version": "11.0.100" } }'
expect sdk-eleven 1 "SDK 11.0.100"

tree roll-major "$ten" '{ "sdk": { "version": "10.0.300", "rollForward": "latestMajor" } }'
expect roll-major 1 "rollForward latestMajor"

tree roll-major-short "$ten" '{ "sdk": { "version": "10.0.300", "rollForward": "major" } }'
expect roll-major-short 1 "rollForward major"

tree sdk-not-text "$ten" '{ "sdk": { "version": 10 } }'
expect sdk-not-text 2 "no sdk.version read"

tree pruned "$ten" "$sdk"
mkdir -p "$work/pruned/.worktrees/old/src" && printf '<Project><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>\n' >"$work/pruned/.worktrees/old/src/Old.csproj"
expect pruned 0 "are net10.0"

tree utf16 "$ten" "$sdk"
printf '<Project />' | iconv -t UTF-16 >"$work/utf16/src/App/App.csproj"
expect utf16 2 "could not be read"

tree no-global "$ten" ""
expect no-global 2 "no sdk.version read"

tree locked-dir "$ten" "$sdk"
mkdir -p "$work/locked-dir/src/Locked" && chmod 000 "$work/locked-dir/src/Locked"
if [ -r "$work/locked-dir/src/Locked" ]; then echo "skip locked-dir (a folder cannot be locked here)"
else expect locked-dir 2 "file=src/Locked"; fi
chmod 755 "$work/locked-dir/src/Locked"

# The check and Dependabot's ignore must name the same families, each entry with the same range.
same="$(python3 - "$check" "$(dirname "$check")/../.github/dependabot.yml" <<'PY'
import importlib.util, re, sys
spec = importlib.util.spec_from_file_location("check", sys.argv[1]); m = importlib.util.module_from_spec(spec); spec.loader.exec_module(m)
yml = re.sub(r"(?m)^\s*#.*$", "", open(sys.argv[2]).read()).split("ignore:", 1)[1].split("package-ecosystem", 1)[0]
entries = re.split(r"(?m)^\s*-\s*dependency-name:", yml)[1:]
want = f">= 11.0.0, < {m.NEXT + 1}.0.0"
got, wrong = set(), []
for entry in entries:
    name = entry.split("\n", 1)[0].strip().strip("\"'")
    versions = re.search(r"versions:\s*\[\s*\"([^\"]*)\"\s*\]", entry)
    got.add(name)
    if not versions or versions.group(1) != want:
        wrong.append(name)
expected = set()
for root, either in re.findall(r"((?:[A-Za-z]+\\\.)*[A-Za-z]+)(\(\\\.\|\$\)|\\\.)", m.LINE_PACKAGES.pattern):
    root = root.replace("\\.", ".")
    expected |= {root, root + ".*"} if either.startswith("(") else {root + ".*"}
print("ok" if got == expected and not wrong else f"only in yml {sorted(got - expected)}, only in check {sorted(expected - got)}, range not {want!r}: {wrong}")
PY
)"
if [ "$same" = ok ]; then echo "ok   dependabot-in-step"; else echo "FAIL dependabot-in-step: $same"; fails=1; fi

nogit="$(cd "$work" && GIT_CEILING_DIRECTORIES="$(dirname "$work")" python3 "$check" 2>&1)" && code=0 || code=$?
if [ "$code" -eq 2 ] && grep -qF "the repository root could not be read" <<<"$nogit"; then echo "ok   no-git-root"
else echo "FAIL no-git-root: exit $code, output: $nogit"; fails=1; fi

mkdir -p "$work/empty"
expect empty 2 "the check read nothing"

exit "$fails"
