# .NET version: stay on .NET 10 until .NET 12

**Decision** (Robin, 7 December 2026; `Fhi.Metadata-l9l2n.227`): Fhi.Munin.Explorer skips .NET 11 and moves from
.NET 10 (LTS) straight to .NET 12, the next LTS. Munin's twin of this decision is
`Fhi.Metadata-eeuey.109`.

## Why

- .NET 10 and .NET 11 both end support on 14 November 2028 (source below), so moving to 11 buys no support time.
- The package's `TargetFramework` is a floor for every host that installs it: a `net11.0` package cannot be restored
  by a host on .NET 10. Helsedata's host is a .NET 10 Blazor Server app (README, «A legacy Blazor Server host on
  .NET 10»), so moving the package to 11 would force helsedata onto .NET 11 the day they take the release. The
  package's target has to stay one helsedata's host can run, and so do the .NET-line packages it references, which
  raise the same floor.

## What enforces it

- **Dependabot** (`.github/dependabot.yml`) ignores versions 11 and 12 of the package families the check holds:
  `Microsoft.AspNetCore.*`, `Microsoft.Extensions.*`, `Microsoft.JSInterop` with `Microsoft.JSInterop.*`,
  `Microsoft.Bcl.*`, `Microsoft.EntityFrameworkCore` and `Microsoft.Data.Sqlite`, each with its `.*`, and `System.*`
  (only the first two are referenced here today). These are the families on the .NET version line this repository has
  met, not a complete list of them. Patch and minor updates on 10 still come. Bounding the range at 12 keeps a
  `System.*` package with majors of its own, such as `System.IO.Abstractions` at 22, updating; the move to 12 lifts
  the block. A package in one of these families that has majors of its own and sits at 11 or 12 is held and failed
  too: narrow the pattern in the check and the ignore together when one turns up.
- **CI** (the `dotnet version` job, which `ci summary` requires; `scripts/assert-dotnet-version.py`) fails when a
  project, `.props` or `.targets` file targets anything but `net10.0`, when one of those package families is
  referenced at major 11 or 12, or when `global.json` names an SDK other than 10 or rolls forward to a later
  major. For a .NET 11 value the message reads «.NET 11 is skipped on purpose: see docs/decisions/dotnet-version.md»;
  for any other it says only .NET 10 is allowed, naming this note. Not read: a version held in an MSBuild
  property (`Version="$(X)"`) or floating from the start (`Version="*"`), the Central Package Management shapes
  `VersionOverride`, `GlobalPackageReference` and `PackageDownload`, which this repository does not use, and a major
  above 12, which no .NET release ships before the move to 12 revises the range.

## When to revisit

When .NET 12 ships, or earlier if helsedata moves its host to a newer .NET and asks for the package to follow. The
move is one pull request, agreed with helsedata first. It changes at least: the target in `Directory.Build.props`,
the Microsoft package references, `global.json`, the check's expected values and its test fixtures, the Dependabot
ignore, this note and its paragraph in `AGENTS.md`, and every place that names .NET 10;
`git grep -nE 'net10|\.NET 10|10\.0\.x'` finds them (the scripts' `net10.0` paths, the README, `docs/running-locally.md`).

## Sources

- Microsoft's .NET and .NET Core support policy, https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core,
  as read for Robin's decision on 7 December 2026 (recorded in `Fhi.Metadata-eeuey.109`): .NET 10 (LTS) and .NET 11
  (STS) both end support on 14 November 2028.
