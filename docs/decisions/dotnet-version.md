# .NET version: stay on .NET 10 until .NET 12

**Decision** (Robin, 7 December 2026; `Fhi.Metadata-l9l2n.227`, Munin's twin `Fhi.Metadata-eeuey.109`): Fhi.Munin.Explorer
skips .NET 11 and moves from .NET 10 (LTS) straight to .NET 12 (LTS, expected November 2027). Munin made the same
decision on the same day.

## Why

- .NET 10 and .NET 11 both end support on 14 November 2028, so moving to 11 buys no support time.
- What .NET 11 would bring Munin (EF Core 11's leaner split queries) does not reach this package, which has no
  database.
- Its costs fall on every host, not only on us. The package's `TargetFramework` is a floor for whoever installs it: a
  `net11.0` build cannot be restored by a host on .NET 10, so moving the package would force helsedata, whose host
  pins the Microsoft 10.0.x packages, onto .NET 11 the day they take the release (`Fhi.Metadata-l9l2n.187`). The package's target has to stay
  one helsedata's host can run.

## What enforces it

- **Dependabot** (`.github/dependabot.yml`) ignores version 11 of the `Microsoft.AspNetCore.*`,
  `Microsoft.Extensions.*` and `System.*` packages, the families that follow the .NET version line. Patch and minor
  updates on 10 still come, and so will version 12 when it ships.
- **CI** (`dotnet version` job, `scripts/assert-dotnet-version.sh`) fails when any project, `.props` or `.targets`
  file targets anything but `net10.0`, or when `global.json` names an SDK other than 10, with the message
  «.NET 11 is skipped on purpose: see docs/decisions/dotnet-version.md».

## When to revisit

When .NET 12 ships, or earlier if helsedata moves its host to a newer .NET and asks for the package to follow. The move
is one pull request: the target in `Directory.Build.props`, the Microsoft package references, `global.json`, the
`net10.0` paths in `scripts/assert-package-contents.sh` and `scripts/assert-host-needs-no-glue.sh`, this note, the
Dependabot ignore and the check's expected version. Agree the timing with helsedata first.

## Sources

- Microsoft's .NET support policy and the .NET 11 release notes, read on 7 December 2026 for Munin's decision
  (`Fhi.Metadata-eeuey.109`).
