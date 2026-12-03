using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// Holds <c>scripts/geometry-scan.mjs</c> to this: a run that would measure nothing exits 2 instead of reporting success.
/// No browser starts: each check runs before the script imports playwright, which <c>build + test</c> does not install.
/// </summary>
[Collection(GuardScripts.Name)]
public class GeometryScanGuardTest
{
    /// <summary>A target the script parses and never loads, since every case exits before that.</summary>
    private const string Target = "http://127.0.0.1:1/kilder";

    [Fact]
    public void TheCaller_WhenItNamesAssertions_ThenGeometryAssertionsDefinesEveryOne()
    {
        var known = Assertions.Keys.ToList();

        Assert.NotEmpty(Chosen);

        foreach (var name in Chosen)
        {
            Assert.True(
                known.Contains(name),
                $"check-accessibility.sh asks for the assertion '{name}', which "
                + $"geometry-assertions.mjs does not define. It defines:{Environment.NewLine}  "
                + string.Join(Environment.NewLine + "  ", known));
        }
    }

    [Fact]
    public void TheCaller_WhenItNamesAssertions_ThenEachOneAppliesToTheStateItMeasures()
    {
        // The second false green: an assertion scoped away from a state is an assertion that never
        // runs there. Asked of every target, because a run that measures in one state and prints
        // n/a in the other still exits 0 having measured nothing in the state somebody added.
        Assert.NotEmpty(ReflowTargets);

        foreach (var (path, state) in ReflowTargets)
        {
            foreach (var name in Chosen)
            {
                var scopes = Assertions[name];

                Assert.True(
                    scopes is null || scopes.Contains(state),
                    $"check-accessibility.sh measures {path}::{state} at 320px and asks for "
                    + $"'{name}', which is only measured in {string.Join(", ", scopes ?? [])}. It "
                    + "would print n/a there and measure nothing.");
            }
        }
    }

    [Fact]
    public void TheCaller_WhenItNamesAssertions_ThenEachOneMeasuresAt320()
    {
        // `from` is a second way to print n/a, and the 320px run would exit 0 on the other names (Fhi.Metadata-8mscz.8).
        // The autofit pin's value shows that the reader finds one at all.
        Assert.Equal(768, MeasuresFrom(AutofitPin));

        Assert.All(Chosen, name => Assert.True(
            MeasuresFrom(name) is null or <= 320,
            $"check-accessibility.sh asks for '{name}' at 320px, which is only measured from {MeasuresFrom(name)}px."));
    }

    [NodeFact]
    public void Scan_WhenAskedForANameNothingDefines_ThenItExitsTwoAndSaysWhichNamesExist()
    {
        var run = Scan("no such assertion", $"{Target}::kilder-list");

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("unknown assertion \"no such assertion\"", run.Output, StringComparison.Ordinal);
        Assert.Contains("known assertions:", run.Output, StringComparison.Ordinal);
    }

    [NodeFact]
    public void Scan_WhenEveryNameAskedForIsScopedToAnotherState_ThenItExitsTwo()
    {
        // Every pin in geometry-assertions.mjs is state-scoped, so this is a caller's ordinary
        // mistake rather than an exotic one: ask for one against a target it is not written for.
        var run = Scan("the tablist clears the header", $"{Target}::kilder-list");

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("no assertion asked for applies", run.Output, StringComparison.Ordinal);
    }

    [NodeFact]
    public void Scan_WhenTheOnlyPinAskedForStartsAboveEveryWidth_ThenItExitsTwo()
    {
        // Below 768px the autofit pin measures nothing, so a run of it alone there would be green on nothing (Fhi.Metadata-8mscz.8).
        // Picked by leaving out the rest: its name holds a comma, which GEOMETRY_ASSERTIONS splits on.
        var run = Scan(null, $"{Target}::variables-autofit-panel", AllButTheAutofitPin, "320,767");

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("no assertion asked for applies", run.Output, StringComparison.Ordinal);
        Assert.Contains("widths: 320, 767", run.Output, StringComparison.Ordinal);
    }

    [NodeFact]
    public void Scan_WhenTheWidthIsWhereThePinStarts_ThenItGetsPastTheWidthCheck()
    {
        // Scan() points playwright at an empty folder, so with it installed or not the run ends before a browser starts.
        var run = Scan(null, $"{Target}::variables-autofit-panel", AllButTheAutofitPin, "768");

        Assert.Equal(2, run.ExitCode);
        Assert.DoesNotContain("no assertion asked for applies", run.Output, StringComparison.Ordinal);
        Assert.Matches("could not (import playwright|start a browser)", run.Output);
    }

    [Fact]
    public void NegativeControl_WhenACaseIsNarrowerThanItsAssertionMeasures_ThenItExitsTwo()
    {
        // Read, not run: the script imports playwright before anything else.
        var source = File.ReadAllText(Repo.In("scripts", "geometry-negative-control.mjs"));

        Assert.Matches(
            @"const tooNarrow = cases\.filter\(c => c\.width < \(assertions\.find\(a => a\.name === c\.assertion\)\?\.from \?\? 0\)\);\r?\n"
            + @"if \(tooNarrow\.length > 0\) \{\r?\n(?:  [^\n]*\n)*?  process\.exit\(2\);\r?\n\}",
            source);
    }

    [NodeFact]
    public void Scan_WhenANameIsGivenTwice_ThenTheBannerCountsItOnce()
    {
        // An unreachable state, because it is the last thing checked before a browser starts: the
        // banner is printed by then, and nothing here has to install playwright to read it.
        var run = Scan("hidden means hidden,hidden means hidden", $"{Target}::no-such-state");

        Assert.Equal(2, run.ExitCode);
        Assert.Contains(
            $"==> ASSERTIONS: 1 of {Assertions.Count}: hidden means hidden{Environment.NewLine}",
            run.Output.ReplaceLineEndings(),
            StringComparison.Ordinal);
    }

    [NodeFact]
    public void Scan_WhenGivenTheNamesTheCallerPasses_ThenItGetsPastEveryNameCheck()
    {
        var run = Scan(string.Join(',', Chosen), $"{Target}::no-such-state");

        Assert.Equal(2, run.ExitCode);
        Assert.Contains($"==> ASSERTIONS: {Chosen.Count} of {Assertions.Count}:", run.Output, StringComparison.Ordinal);
        Assert.Contains("unknown state \"no-such-state\"", run.Output, StringComparison.Ordinal);
    }

    [NodeFact]
    public void Scan_WhenLeavingOutANameNothingDefines_ThenItExitsTwo()
    {
        // A misspelt exception would leave out nothing and still be read as a named, known gap.
        var run = Scan(null, $"{Target}::kilder-list", except: "no such assertion");

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("unknown assertion \"no such assertion\"", run.Output, StringComparison.Ordinal);
    }

    [NodeFact]
    public void Scan_WhenBothRunAndLeaveOutListsAreGiven_ThenItExitsTwo()
    {
        var run = Scan("hidden means hidden", $"{Target}::kilder-list", except: "no horizontal overflow");

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("GEOMETRY_ASSERTIONS and GEOMETRY_EXCEPT are both set", run.Output, StringComparison.Ordinal);
    }

    [NodeFact]
    public void Scan_WhenLeavingOutOneName_ThenTheBannerCountsEveryOtherAssertion()
    {
        var run = Scan(null, $"{Target}::no-such-state", except: "hidden means hidden");

        Assert.Equal(2, run.ExitCode);
        Assert.Contains(
            $"==> ASSERTIONS: {Assertions.Count - 1} of {Assertions.Count}, leaving out: hidden means hidden{Environment.NewLine}",
            run.Output.ReplaceLineEndings(),
            StringComparison.Ordinal);
    }

    [Fact]
    public void HostileHost_WhenItLeavesAssertionsOutAt320_ThenEveryNameAndStateExists()
    {
        // Only the credentialed CI job runs that script, so a rename would otherwise surface there
        // alone. Every call is parsed or the count below disagrees, so none is skipped unread.
        var source = File.ReadAllText(Repo.In("scripts", "check-hostile-host.sh"));
        var calls = Regex.Matches(
            source,
            @"^(?:REFLOW_WIDTH=(?<width>\d+) )?reflow ""(?<except>[^""]*)""(?<targets>(?:[ \t]*\\?\r?\n?[ \t]*""[^""]+"")+)",
            RegexOptions.Multiline);

        Assert.NotEmpty(calls);
        Assert.Equal(Regex.Matches(source, @"^(?:REFLOW_WIDTH=\d+ )?reflow ", RegexOptions.Multiline).Count, calls.Count);

        foreach (Match call in calls)
        {
            var width = call.Groups["width"].Success ? call.Groups["width"].Value : "320";
            var names = call.Groups["except"].Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            foreach (var name in names)
            {
                Assert.True(
                    Assertions.ContainsKey(name),
                    $"check-hostile-host.sh leaves out '{name}' at {width}px, which geometry-assertions.mjs "
                    + "does not define.");
            }

            var states = Regex.Matches(call.Groups["targets"].Value, @"""[^"":]*::(?<state>[^""]+)""")
                .Select(match => match.Groups["state"].Value)
                .ToList();

            Assert.NotEmpty(states);

            foreach (var state in states)
            {
                Assert.True(
                    KnownStates.Value.Contains(state),
                    $"check-hostile-host.sh measures the state '{state}' at {width}px, which axe-states.mjs "
                    + "does not define.");
            }
        }
    }

    [Fact]
    public void HostileHost_WhenMeasuringAt320_ThenEveryTargetIsInExactlyOneCall()
    {
        // A state added to TARGETS and not to a reflow call would never be measured at 320, and
        // both the gate and the test above would stay green. Only the 320 calls: no REFLOW_WIDTH.
        var source = File.ReadAllText(Repo.In("scripts", "check-hostile-host.sh"));
        var array = Regex.Match(source, @"^TARGETS=\((?<items>[^)]*)^\)", RegexOptions.Multiline);

        Assert.True(array.Success, "check-hostile-host.sh no longer declares TARGETS=( ... ).");

        var targets = Regex.Matches(array.Groups["items"].Value, @"""(?<target>[^""]+)""")
            .Select(match => match.Groups["target"].Value)
            .Order(StringComparer.Ordinal)
            .ToList();
        var measured = Regex.Matches(
                source,
                @"^reflow ""[^""]*""(?<targets>(?:[ \t]*\\?\r?\n?[ \t]*""[^""]+"")+)",
                RegexOptions.Multiline)
            .SelectMany(call => Regex.Matches(call.Groups["targets"].Value, @"""(?<target>[^""]+)"""))
            .Select(match => match.Groups["target"].Value)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(targets);
        Assert.Equal(targets, measured);
    }

    [Theory]
    [InlineData(767, new[] { "/kilder::kilde-hierarchy-metadata" })]
    [InlineData(1279, new[] { "/::explorer-list-tab", "/::list-row-notes", "/::list-row-panel" })]
    public void HostileHost_WhenMeasuringAtACardBreakpoint_ThenEveryCardPageIsMeasured(int width, string[] expected)
    {
        // The widest widths Stiler still draws the cards at: the kilde cards' 767, the saved list's 1279
        // (Fhi.Metadata-b2w2z). Deleting a call, moving its width or dropping a page left every other guard green.
        var source = File.ReadAllText(Repo.In("scripts", "check-hostile-host.sh"));
        var call = Assert.Single(Regex.Matches(
            source,
            $@"^REFLOW_WIDTH={width} reflow ""[^""]*""(?<targets>(?:[ \t]*\\?\r?\n?[ \t]*""[^""]+"")+)",
            RegexOptions.Multiline));
        var targets = Regex.Matches(call.Groups["targets"].Value, @"""(?<target>[^""]+)""")
            .Select(match => match.Groups["target"].Value)
            .Order(StringComparer.Ordinal);

        Assert.Equal(expected, targets);
    }

    [Fact]
    public void HostileHost_WhenMeasuringAt320_ThenAnExportedWidthCannotMoveIt()
    {
        // reflow() reads REFLOW_WIDTH, so one left exported would run every 320 call elsewhere.
        var source = File.ReadAllText(Repo.In("scripts", "check-hostile-host.sh"));

        Assert.Matches(@"(?m)^unset REFLOW_WIDTH\r?\n(?:[^\n]*\n)*?^reflow\(\) \{", source);
    }

    [Fact]
    public void TheCaller_WhenItMeasures320_ThenAnExportedExceptListCannotStopIt()
    {
        // geometry-scan.mjs exits 2 when both lists are set, so an exported GEOMETRY_EXCEPT would stop
        // check-accessibility.sh's 320px scan before it measured anything.
        var source = File.ReadAllText(Repo.In("scripts", "check-accessibility.sh"));

        Assert.Matches(@"(?m)^GEOMETRY_EXCEPT= \\\r?\n(?:GEOMETRY_[A-Z_]+=[^\n]*\\\r?\n)*\s+node [^\n]*geometry-scan\.mjs", source);
    }

    [Fact]
    public void HostileHost_WhenA320ScanFails_ThenTheRunFailsAndAnExportedListCannotStopOrNarrowIt()
    {
        // Read, not run: the step needs a browser and the feed. Without the status lines a real run
        // printed a 320px FAIL and exited 0; without clearing, an exported list exits 2 or narrows a scan.
        var source = File.ReadAllText(Repo.In("scripts", "check-hostile-host.sh"));
        Assert.Matches(@"(?m)^GEOMETRY_EXCEPT= [^\n]*geometry-scan\.mjs"" ""\$\{urls\[@\]\}""$", source);

        var body = Regex.Match(source, @"^reflow\(\) \{(?<body>.*?)^\}", RegexOptions.Multiline | RegexOptions.Singleline);

        Assert.True(body.Success, "check-hostile-host.sh no longer defines reflow() { ... }.");
        Assert.Matches(@"GEOMETRY_ASSERTIONS=\s", body.Groups["body"].Value);
        Assert.Matches(@"\[ ""\$status"" -ne 0 \] && reflow_status=1", body.Groups["body"].Value);

        var verdict = Regex.Match(
            source,
            @"^if (?<condition>[^\n]*); then\s+cat >&2 <<'EOF'\s+The component does not render correctly",
            RegexOptions.Multiline);

        Assert.True(verdict.Success, "check-hostile-host.sh no longer has the failing verdict this reads.");
        Assert.Contains(@"[ ""$reflow_status"" -ne 0 ]", verdict.Groups["condition"].Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("control_status", "-ne 0")]
    [InlineData("toolbar_status", "-eq 3")]
    public void HostileHost_WhenTheNegativeControlFails_ThenItExitsThreeAndNotOne(string status, string comparison)
    {
        // The exit code is this script's only channel to an unattended caller, and 1 there means
        // "renders wrong" while this means "nobody measured". Sharing 1 put a control failure and a
        // real defect under one title for a month (Fhi.Metadata-pvwzl, Fhi.Munin.Explorer#345).
        var source = File.ReadAllText(Repo.In("scripts", "check-hostile-host.sh"));

        var control = Regex.Match(
            source,
            @"^if (?<condition>[^\n]*\$control_status[^\n]*); then\r?\n(?<body>.*?)^fi$",
            RegexOptions.Multiline | RegexOptions.Singleline);

        Assert.True(control.Success, "check-hostile-host.sh no longer branches on control_status.");
        Assert.Contains($"[ \"${status}\" {comparison} ]", control.Groups["condition"].Value, StringComparison.Ordinal);

        // Both halves of the name. Asserting only that a 3 is present would let a later edit leave
        // an `exit 1` earlier in the branch: the shell returns on the first one it reaches, so the
        // guard would pass while the script still called a control failure a measured defect.
        var body = control.Groups["body"].Value;
        Assert.Matches(@"(?m)^  exit 3$", body);
        Assert.DoesNotMatch(@"(?m)^\s*exit 1$", body);
    }

    [Fact]
    public void HostileHost_WhenTheTabWalkFailsOrIsUnmeasured_ThenTheRunSaysSo()
    {
        // Read, not run, for the reason the two above are. Without the status in the verdict a Tab
        // stop inside a hidden panel prints FAIL and exits 0; without its own 3, a walk that never
        // reached its planted stop reads as a measured defect (Fhi.Metadata-w8sms).
        var source = File.ReadAllText(Repo.In("scripts", "check-hostile-host.sh"));

        Assert.Matches(@"(?m)node ""\$ROOT/scripts/tab-stop-scan\.mjs""", source);
        Assert.Matches(@"(?m)^tab_stop_status=\$\?$", source);
        Assert.Matches(@"(?m)^\[ ""\$tab_stop_status"" -eq 2 \] && exit 2$", source);

        var unmeasured = Regex.Match(
            source,
            @"^if \[ ""\$tab_stop_status"" -eq 3 \]; then\r?\n(?<body>.*?)^fi$",
            RegexOptions.Multiline | RegexOptions.Singleline);

        Assert.True(unmeasured.Success, "check-hostile-host.sh no longer branches on the Tab walk's 3.");
        Assert.Matches(@"(?m)^  exit 3$", unmeasured.Groups["body"].Value);
        Assert.DoesNotMatch(@"(?m)^\s*exit 1$", unmeasured.Groups["body"].Value);

        var verdict = Regex.Match(
            source,
            @"^if (?<condition>[^\n]*); then\s+cat >&2 <<'EOF'\s+The component does not render correctly",
            RegexOptions.Multiline);

        Assert.True(verdict.Success, "check-hostile-host.sh no longer has the failing verdict this reads.");
        Assert.Contains(@"[ ""$tab_stop_status"" -ne 0 ]", verdict.Groups["condition"].Value, StringComparison.Ordinal);
        Assert.True(
            unmeasured.Index < verdict.Index,
            "the Tab walk's 3 has to be answered before the verdict, or an unmeasured walk exits 1.");
    }

    /// <summary>
    /// One run of the real script, from a directory that is not the checkout — which holds it to
    /// resolving its sibling modules by its own path rather than by where the caller stood.
    /// </summary>
    private static GuardRun Scan(string? assertions, string target, string? except = null, string? widths = null)
    {
        var dir = Directory.CreateTempSubdirectory("munin-geometry-scan");

        try
        {
            var start = new ProcessStartInfo(NodeFactAttribute.Node!)
            {
                WorkingDirectory = dir.FullName,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            start.ArgumentList.Add(Repo.In("scripts", "geometry-scan.mjs"));
            start.ArgumentList.Add(target);
            start.Environment["GEOMETRY_ASSERTIONS"] = assertions;
            start.Environment["GEOMETRY_EXCEPT"] = except;
            if (widths is not null)
            {
                start.Environment["GEOMETRY_WIDTHS"] = widths;
            }

            start.Environment["PLAYWRIGHT_BROWSERS_PATH"] = dir.FullName;
            start.Environment.Remove("PLAYWRIGHT_BROWSER_CHANNEL");

            return Guard.Run(start, "geometry-scan.mjs");
        }
        finally
        {
            try
            {
                dir.Delete(recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A temp directory left behind is the lesser problem, and the OS clears it.
            }
        }
    }

    private const string AutofitPin =
        "the autofit list breaks no word, lines up with its header and shows the focused save button";

    private static string AllButTheAutofitPin =>
        string.Join(',', Assertions.Keys.Where(name => name != AutofitPin));

    /// <summary>The narrowest viewport the named assertion declares with <c>from:</c>, or null.</summary>
    private static int? MeasuresFrom(string name)
    {
        var source = File.ReadAllText(Repo.In("scripts", "geometry-assertions.mjs"));
        var start = source.IndexOf(name, source.IndexOf("export const assertions", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.True(start >= 0, $"geometry-assertions.mjs does not define '{name}'.");
        var next = Regex.Match(source[start..], @"^    name: ", RegexOptions.Multiline);
        var block = next.Success ? source[start..(start + next.Index)] : source[start..];
        var from = Regex.Match(block, @"^    from:\s*(?<px>\d+),", RegexOptions.Multiline);

        return from.Success ? int.Parse(from.Groups["px"].Value, System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Every assertion the suite defines, against the states it is scoped to or null.</summary>
    private static IReadOnlyDictionary<string, IReadOnlyList<string>?> Assertions => KnownAssertions.Value;

    /// <summary>The names <c>check-accessibility.sh</c> passes to the 320px run.</summary>
    private static IReadOnlyList<string> Chosen => Caller.Value.Names;

    /// <summary>Every <c>path::state</c> that run measures, in the order the script declares them.</summary>
    private static IReadOnlyList<(string Path, string State)> ReflowTargets => Caller.Value.Targets;

    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyList<string>?>> KnownAssertions =
        new(ReadAssertions);

    private static readonly Lazy<IReadOnlyList<string>> KnownStates = new(ReadStates);

    private static readonly Lazy<(IReadOnlyList<string> Names, IReadOnlyList<(string Path, string State)> Targets)>
        Caller = new(ReadCaller);

    /// <summary>
    /// The assertion names and their <c>states:</c> scoping, read out of the source rather than
    /// listed here: a list of my own would go stale exactly when a rename made these checks matter.
    /// </summary>
    private static IReadOnlyDictionary<string, IReadOnlyList<string>?> ReadAssertions()
    {
        var source = File.ReadAllText(Repo.In("scripts", "geometry-assertions.mjs"));
        var names = Regex.Matches(source, @"^\s*name:\s*(['""])(?<name>.*?)\1,", RegexOptions.Multiline);
        var found = new Dictionary<string, IReadOnlyList<string>?>(StringComparer.Ordinal);

        for (var i = 0; i < names.Count; i++)
        {
            // As far as the next assertion, so a `states:` line is attributed to the one it is in.
            var start = names[i].Index;
            var end = i + 1 < names.Count ? names[i + 1].Index : source.Length;
            var block = source[start..end];
            var scopes = Regex.Match(block, @"^\s*states:\s*\[(?<states>[^\]]*)\]", RegexOptions.Multiline);

            found[names[i].Groups["name"].Value] = scopes.Success
                ? scopes.Groups["states"].Value
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(state => state.Trim('\'', '"'))
                    .ToList()
                : null;
        }

        Assert.NotEmpty(found);

        return found;
    }

    /// <summary>Every state <c>axe-states.mjs</c> defines, which is what a target may name.</summary>
    private static IReadOnlyList<string> ReadStates()
    {
        var source = File.ReadAllText(Repo.In("scripts", "axe-states.mjs"));
        var body = source[source.IndexOf("export const states = {", StringComparison.Ordinal)..];
        var found = Regex.Matches(body, @"^  '(?<state>[^']+)':", RegexOptions.Multiline)
            .Select(match => match.Groups["state"].Value)
            .ToList();

        Assert.NotEmpty(found);

        return found;
    }

    /// <summary>
    /// What the 320px run in <c>check-accessibility.sh</c> asks for, read off the script. The
    /// <c>::</c> is part of the pattern rather than something split off after: a target without one
    /// leaves no state, and every scoping check below would then pass having compared nothing.
    ///
    /// Every <c>REFLOW*_TARGET</c> the script declares, not the first: the run grew a second one
    /// under <c>Fhi.Metadata-kvgu7</c> and a pattern pinned to <c>REFLOW_TARGET</c> alone left it
    /// outside every check here, which is the false green this class exists for.
    /// </summary>
    private static (IReadOnlyList<string> Names, IReadOnlyList<(string Path, string State)> Targets) ReadCaller()
    {
        var source = File.ReadAllText(Repo.In("scripts", "check-accessibility.sh"));
        var assertions = Regex.Match(source, @"GEOMETRY_ASSERTIONS='(?<names>[^']*)'");
        var targets = Regex.Matches(
            source,
            @"^REFLOW[A-Z_]*_TARGET=""(?<path>[^"":]*)::(?<state>[^""]+)""",
            RegexOptions.Multiline);

        Assert.True(
            assertions.Success && targets.Count > 0,
            "check-accessibility.sh no longer has a GEOMETRY_ASSERTIONS='...' run driving a "
            + "REFLOW_TARGET=\"path::state\", so these checks are reading a script that has moved "
            + "on. A REFLOW_TARGET naming no state would measure the page as it first paints.");

        var found = targets
            .Select(match => (Path: match.Groups["path"].Value, State: match.Groups["state"].Value))
            .ToList();

        foreach (var (_, state) in found)
        {
            Assert.True(
                KnownStates.Value.Contains(state),
                $"check-accessibility.sh measures the state '{state}', which axe-states.mjs does "
                + $"not define. It defines:{Environment.NewLine}  "
                + string.Join(Environment.NewLine + "  ", KnownStates.Value));
        }

        return (
            assertions.Groups["names"].Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            found);
    }

    // The off pass is the only browser scan of the shape a host ships by default; deleting it leaves every other check green.
    [Fact]
    public void AccessibilityGate_WhenItRuns_ThenItAlsoScansTheOpenedRowWithTheCodePickerOff()
    {
        var source = File.ReadAllText(Repo.In("scripts", "check-accessibility.sh"));

        Assert.Contains("MuninExplorer__Features__CodePicker=false ASPNETCORE_ENVIRONMENT", source, StringComparison.Ordinal);
        Assert.Contains("::list-row-picker-off\"", source, StringComparison.Ordinal);
    }

    // The samples are signed in, so only this pass scans the browser list (Fhi.Metadata-emsc0.3.12).
    [Fact]
    public void AccessibilityGate_WhenItRuns_ThenItAlsoScansASignedOutReadersBrowserList()
    {
        var source = File.ReadAllText(Repo.In("scripts", "check-accessibility.sh"));

        Assert.Contains("MuninExplorer__Features__CodePicker=true Sample__SignedOut=true", source, StringComparison.Ordinal);
        Assert.Contains("/utforsker::list-browser-list\"", source, StringComparison.Ordinal);
        Assert.Contains("[ \"$browser_status\" -ne 0 ]", source, StringComparison.Ordinal);
    }

    // The flag-off list is what a host ships by default, and each visit below is one of the few that see it (Fhi.Metadata-8mscz.3).
    [Theory]
    [InlineData(0, "list-row-picker-off")]
    [InlineData(1, "variables-autofit-off")]
    [InlineData(1, "variables-shared-name")]
    [InlineData(1, "explorer-tabs")]
    [InlineData(1, "variable-detail")]
    [InlineData(2, "list-row-picker-off")]
    [InlineData(2, "variables-autofit-off")]
    [InlineData(2, "variable-detail")]
    [InlineData(3, "list-row-picker-off")]
    [InlineData(3, "variables-autofit-off")]
    [InlineData(3, "variable-detail")]
    public void HostileHostGate_WhenTheOffPassRuns_ThenEachCallVisitsItsStates(int call, string state)
    {
        // Six widths on the opened row, six on the list, 320 and 1279, then axe.
        var source = File.ReadAllText(Repo.In("scripts", "check-hostile-host.sh"));
        var pass = source[source.IndexOf("picker_off_pass() {", StringComparison.Ordinal)..];
        pass = pass[..pass.IndexOf("\n}\n", StringComparison.Ordinal)];
        var calls = Regex.Matches(pass, @"node ""\$ROOT/scripts/(?:geometry|axe)-scan\.mjs""(?:[^\n\\]|\\(?!\n))*(?:\\\n[^\n]*)?");

        Assert.Equal(4, calls.Count);
        Assert.Contains($"/::{state}\"", calls[call].Value, StringComparison.Ordinal);
        Assert.Contains("MuninExplorer__Features__AutofitColumns=false MuninExplorer__Features__CodePicker=false", pass, StringComparison.Ordinal);
    }

    [Fact]
    public void AccessibilityGate_WhenItRunsTheOffPass_ThenItScansTheResultListWithAutofitColumnsOff()
    {
        var source = File.ReadAllText(Repo.In("scripts", "check-accessibility.sh"));

        Assert.Contains("MuninExplorer__Features__AutofitColumns=false MuninExplorer__Features__CodePicker=false", source, StringComparison.Ordinal);
        Assert.Contains("\"${BASE}/utforsker::list-row-picker-off\" \"${BASE}/::variables-autofit-off\"", source, StringComparison.Ordinal);
    }

    // The same against helsedata's real stylesheet, which ModernHost's stand-in cannot speak for (Fhi.Metadata-l9l2n.174).
    [Fact]
    public void HostileHostGate_WhenItRuns_ThenItAlsoMeasuresTheOpenedRowWithTheCodePickerOff()
    {
        var source = File.ReadAllText(Repo.In("scripts", "check-hostile-host.sh"));

        Assert.Contains("MuninExplorer__Features__CodePicker=false ASPNETCORE_ENVIRONMENT", source, StringComparison.Ordinal);
        Assert.Contains("/::list-row-picker-off\"", source, StringComparison.Ordinal);
        Assert.Contains("[ \"$off_status\" -ne 0 ]", source, StringComparison.Ordinal);
        Assert.Contains("for width in 320 1279; do", source, StringComparison.Ordinal);
        // The controls that need autofit off run here, and a quiet one reaches the exit-3 verdict (Fhi.Metadata-8mscz.3).
        Assert.Matches(
            @"GEOMETRY_CONTROL_AUTOFIT=off [^\n]*\\\r?\n *node ""\$ROOT/scripts/geometry-negative-control\.mjs"" ""\$BASE""\r?\n"
            + @" *status=\$\?\r?\n[^\n]*return 2\r?\n[^\n]*\[ ""\$status"" -ne 0 \] && control_status=1\r?\n",
            source);
        // An unmeasured verdict (exit 3) must not be hidden by the off pass failing to run.
        Assert.True(source.LastIndexOf("exit 3", StringComparison.Ordinal)
            < source.IndexOf("if [ \"$off_status\" -eq 2 ]", StringComparison.Ordinal));
        var pass = source[source.IndexOf("picker_off_pass() {", StringComparison.Ordinal)..];
        Assert.DoesNotContain("exit ", pass[..pass.IndexOf("\n}\n", StringComparison.Ordinal)], StringComparison.Ordinal);
        Assert.Contains("AXE_VIEWPORT_WIDTH=1440 AXE_VIEWPORT_HEIGHT=900 \\\n    node \"$ROOT/scripts/axe-scan.mjs\" \"${BASE}/::list-row-picker-off\"", source, StringComparison.Ordinal);
    }

    [Fact]
    public void HostileHostGate_WhenItRuns_ThenItAlsoMeasuresASignedOutReadersBrowserList()
    {
        // The samples are signed in, so no other pass draws the browser list (Fhi.Metadata-emsc0.3.12).
        var source = File.ReadAllText(Repo.In("scripts", "check-hostile-host.sh"));

        Assert.Contains("MuninExplorer__Features__CodePicker=true Sample__SignedOut=true ASPNETCORE_ENVIRONMENT", source, StringComparison.Ordinal);
        Assert.Contains("node \"$ROOT/scripts/axe-scan.mjs\" \"${BASE}/::list-browser-list\"", source, StringComparison.Ordinal);
        Assert.Contains("[ \"$browser_status\" -ne 0 ]", source, StringComparison.Ordinal);
        Assert.True(source.LastIndexOf("exit 3", StringComparison.Ordinal)
            < source.IndexOf("if [ \"$browser_status\" -eq 2 ]", StringComparison.Ordinal));
        var pass = source[source.IndexOf("browser_list_pass() {", StringComparison.Ordinal)..];
        Assert.DoesNotContain("exit ", pass[..pass.IndexOf("\n}\n", StringComparison.Ordinal)], StringComparison.Ordinal);
    }
}

/// <summary>
/// A <see cref="FactAttribute"/> that skips itself where there is no <c>node</c> to run the scanner
/// with.
/// </summary>
/// <remarks>
/// The same shape and the same reason as <see cref="ShellFactAttribute"/>: CI is ubuntu-24.04 and
/// has node, so these always run where it matters, and a checkout without one is told why instead
/// of being shown a Win32Exception.
/// </remarks>
internal sealed class NodeFactAttribute : FactAttribute
{
    private static readonly Lazy<string?> Resolved = new(FindNode);

    internal static string? Node => Resolved.Value;

    public NodeFactAttribute()
    {
        if (Node is null)
        {
            Skip = "No node on PATH, so scripts/geometry-scan.mjs cannot be run here. CI runs on "
                   + "ubuntu-24.04, where there always is one.";
        }
    }

    private static string? FindNode() =>
        (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .SelectMany(dir => new[] { Path.Combine(dir, "node"), Path.Combine(dir, "node.exe") })
        .FirstOrDefault(File.Exists);

}
