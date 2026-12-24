using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// ADO 118720, behind MuninExplorer:Features:EndedVariablesSection: an own list's ended variables in their own section
// above the table, five a page, removable and not opened; the table and the download leave them out (Fhi.Metadata-qfvb4.2).
public sealed class EndedVariablesSectionTest : ExplorerTestContext
{
    private static readonly Guid Mine = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();
    private static readonly Guid ActiveKilde = Guid.NewGuid();
    private static readonly Guid EndedKilde = Guid.NewGuid();

    private sealed class SplitClient(
        int active, int ended, bool endedWithoutItemId = false, bool firstEndedFromActiveKilde = false, bool annotateFirstEnded = false, bool codesOnSecondEnded = false)
        : EmptyMuninExplorerClient
    {
        private readonly List<VariableListItem> _otherEnded = [Row("Annen utgått", "historical", EndedKilde)];
        private readonly List<VariableListItem> _active = [.. Enumerable.Range(1, active).Select(i => Row($"Aktiv {i}", null, ActiveKilde))];
        private readonly List<VariableListItem> _ended = [.. Enumerable.Range(1, ended)
            .Select(i => Row($"Utgått {i}", "historical", i == 1 && firstEndedFromActiveKilde ? ActiveKilde : EndedKilde) with
            {
                ItemId = endedWithoutItemId ? null : Guid.NewGuid(),
                Notes = i == 1 && annotateFirstEnded ? "\r\nFørste linje\r\nAndre linje\n" : null,
                DesiredDataFreeText = i == 1 && annotateFirstEnded ? "Alder i hele år\r\nKjønn" : null,
                DesiredDataCodes = i == 2 && codesOnSecondEnded
                    ? [new DesiredCodeView { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = "kode", Code = "E11" }]
                    : [],
            })];

        public bool FailEnded { get; set; }

        // Holds every ?ended=true read until released.
        public TaskCompletionSource? HoldEnded { get; set; }

        // Holds each ?ended=true read on its own, so a test can let a newer one land before an older one.
        public List<TaskCompletionSource> Held { get; } = [];
        public bool HoldEach { get; set; }
        public bool TwoLists { get; init; }
        public bool RefusesRemovals { get; init; }
        public bool MineDeletedElsewhere { get; set; }

        public List<Guid> RemovedVariables { get; } = [];

        public List<(bool? Ended, int Page, int Size)> Reads { get; } = [];
        public List<Guid> Removed { get; } = [];
        public bool? ExportedWithoutEnded { get; private set; }

        private static VariableListItem Row(string name, string? status, Guid kilde) => new()
        {
            VariableId = Guid.NewGuid(),
            ItemId = Guid.NewGuid(),
            AddedAt = DateTimeOffset.UtcNow,
            VariableName = name,
            VariableCode = "V_" + name.Replace(' ', '_'),
            KildeId = kilde,
            KildeName = "Kilde",
            DatasamlingId = Guid.NewGuid(),
            DatasamlingName = "Inklusjon",
            VersionStatus = status,
        };

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
            [
                new VariableList
                {
                    Id = Mine, Name = "Mine", VariableCount = _active.Count + _ended.Count,
                    HasEndedVariables = _ended.Count > 0, EndedVariableCount = _ended.Count,
                },
                .. TwoLists ? [new VariableList { Id = Other, Name = "Annen", VariableCount = 1, HasEndedVariables = true, EndedVariableCount = 1 }] : Array.Empty<VariableList>(),
            ]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            GetMyListVariablesAsync(id, null, page, pageSize, kildeIds, cancellationToken);

        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, bool? ended, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            Reads.Add((ended, page, pageSize));

            if (MineDeletedElsewhere && id == Mine)
            {
                return null;
            }

            if (ended == true && HoldEnded is { } hold)
            {
                await hold.Task;
            }

            if (ended == true && HoldEach)
            {
                var own = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Held.Add(own);
                await own.Task;
            }

            if (ended == true && FailEnded)
            {
                throw new HttpRequestException("ended");
            }

            var rows = (id != Mine ? (ended == false ? [] : _otherEnded) : ended switch { true => _ended, false => _active, null => _ended.Concat(_active).ToList() })
                .Where(r => kildeIds is not { Count: > 0 } || kildeIds.Contains(r.KildeId!.Value)).ToList();
            return new Page<VariableListItem>
            {
                Items = [.. rows.Skip((page - 1) * pageSize).Take(pageSize)],
                TotalCount = rows.Count,
                PageNumber = page,
                Size = pageSize,
                TotalPages = Math.Max(1, (rows.Count + pageSize - 1) / pageSize),
            };
        }

        public override Task<bool> RemoveVariablesFromMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default)
        {
            RemovedVariables.AddRange(variableIds);
            _ended.RemoveAll(r => variableIds.Contains(r.VariableId));
            _active.RemoveAll(r => variableIds.Contains(r.VariableId));
            return Task.FromResult(true);
        }

        public override Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            if (RefusesRemovals || (MineDeletedElsewhere && id == Mine))
            {
                return Task.FromResult(false);
            }

            foreach (var key in items)
            {
                Removed.Add(key.VariableId);
                _ended.RemoveAll(r => r.VariableId == key.VariableId);
                _active.RemoveAll(r => r.VariableId == key.VariableId);
            }

            return Task.FromResult(true);
        }

        public override Task<ExportedList?> ExportMyListAsync(
            Guid id, Uri? explorerPageUrl, bool excludeEnded, ExportFormat format = ExportFormat.Xlsx,
            bool includeKodeverk = false, IReadOnlyCollection<Guid>? kildeIds = null, CancellationToken cancellationToken = default)
        {
            ExportedWithoutEnded = excludeEnded;
            return Task.FromResult<ExportedList?>(new ExportedList([1], "text/csv", "liste.csv"));
        }
    }

    private (IRenderedComponent<VariableListView> Cut, SplitClient Client) Mount(
        bool flag, int active, int ended, string language = "no", SplitClient? given = null)
    {
        var client = given ?? new SplitClient(active, ended);
        Services.AddSingleton(new EndedVariablesSwitch(flag));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();

        return (Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, language)), client);
    }

    private static IElement? Section(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("h1, h2, h3, h4, h5, h6")
            .SingleOrDefault(h => h.TextContent.Trim() is "Utgåtte variabler" or "Ended variables")?.ParentElement;

    private static string[] Names(IElement scope) =>
        [.. scope.QuerySelectorAll("tbody th[scope=row] .munin-explorer-dataitem-main__column__text").Select(n => n.TextContent.Trim())];

    private static IElement MainTable(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("table.munin-explorer-data-list").Single(t => t.Closest("[role=region]")?.GetAttribute("id")?.StartsWith("munin-explorer-list-ended-region-", StringComparison.Ordinal) != true);

    [Fact]
    public void VariableListView_WhenTheFlagIsOnAndTheListHoldsEndedVariables_ThenTheyStandInTheirOwnSectionAboveTheRest()
    {
        var (cut, client) = Mount(flag: true, active: 2, ended: 2);

        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));
        var section = Section(cut)!;
        Assert.Equal(["Utgått 1", "Utgått 2"], Names(section));
        Assert.Contains("telles ikke med", section.TextContent, StringComparison.Ordinal);
        Assert.Equal(["Aktiv 1", "Aktiv 2"], Names(MainTable(cut)));
        Assert.True(section.CompareDocumentPosition(MainTable(cut)).HasFlag(DocumentPositions.Following));
        Assert.Contains(client.Reads, r => r is { Ended: true, Size: 5 });
        Assert.Contains(client.Reads, r => r is { Ended: false, Size: 25 });
    }

    [Fact]
    public void VariableListView_WhenAnEndedRowIsShown_ThenItsNameOpensNothingAndItsRemoveSaysWhichRow()
    {
        var (cut, _) = Mount(flag: true, active: 1, ended: 1);
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));
        var section = Section(cut)!;

        Assert.Empty(section.QuerySelectorAll("[aria-expanded]"));
        var remove = section.QuerySelector("tbody button")!;
        Assert.Equal("Fjern Utgått 1", AccessibleName.Of(remove));
        Assert.Contains("Historisk", section.QuerySelector("tbody th")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void VariableListView_WhenTheReaderReadsInEnglish_ThenTheSectionIsHeadedEndedVariables()
    {
        var (cut, _) = Mount(flag: true, active: 1, ended: 1, language: "en");

        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));
        Assert.Contains("not counted in the list", Section(cut)!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void VariableListView_WhenTheFlagIsOff_ThenNoSectionIsDrawnAndTheTableReadsEveryEntry()
    {
        var (cut, client) = Mount(flag: false, active: 2, ended: 2);

        cut.WaitForAssertion(() => Assert.Equal(4, Names(MainTable(cut)).Length));
        Assert.Null(Section(cut));
        Assert.DoesNotContain(client.Reads, r => r.Ended is not null);
    }

    [Fact]
    public void VariableListView_WhenTheListHoldsNoEndedVariables_ThenNoSectionIsDrawn()
    {
        var (cut, _) = Mount(flag: true, active: 2, ended: 0);

        cut.WaitForAssertion(() => Assert.Equal(2, Names(MainTable(cut)).Length));
        Assert.Null(Section(cut));
    }

    [Fact]
    public async Task VariableListView_WhenMoreThanFiveHaveEnded_ThenTheSectionPagesFiveAtATime()
    {
        var (cut, _) = Mount(flag: true, active: 1, ended: 7);
        cut.WaitForAssertion(() => Assert.Equal(5, Names(Section(cut)!).Length));
        var pager = Section(cut)!.QuerySelector("[role=navigation]")!;
        Assert.Equal("Sider med utgåtte variabler", pager.GetAttribute("aria-label"));

        var next = pager.QuerySelectorAll("button").Single(b => b.GetAttribute("aria-label") == "Neste side");
        await cut.InvokeAsync(() => next.Click());

        cut.WaitForAssertion(() => Assert.Equal(["Utgått 6", "Utgått 7"], Names(Section(cut)!)));
        Assert.Equal(["Aktiv 1"], Names(MainTable(cut)));
    }

    [Fact]
    public void VariableListView_WhenAnEndedRowIsRemoved_ThenItLeavesTheSectionAndTheReaderIsTold()
    {
        var (cut, client) = Mount(flag: true, active: 1, ended: 2);
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));

        Section(cut)!.QuerySelector("tbody button")!.Click();

        cut.WaitForAssertion(() => Assert.Equal(["Utgått 2"], Names(Section(cut)!)));
        Assert.Single(client.Removed);
        Assert.Contains("Utgått 1 er fjernet fra listen.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void VariableListView_WhenAnEndedRowIsRemovedFromAListDeletedElsewhere_ThenTheViewSaysSoAndShowsTheNext()
    {
        var client = new SplitClient(active: 1, ended: 1) { TwoLists = true };
        var (cut, _) = Mount(flag: true, active: 1, ended: 1, given: client);
        cut.WaitForAssertion(() => Assert.Equal(["Utgått 1"], Names(Section(cut)!)));

        client.MineDeletedElsewhere = true;
        Section(cut)!.QuerySelector("tbody button")!.Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "Listen «Mine» finnes ikke lenger. Den kan være slettet i en annen fane.",
            cut.Find("div[role=alert][aria-live=assertive]").TextContent.Trim()));
        Assert.Equal("Annen", cut.Find("[id^=munin-explorer-list-heading-]").TextContent.Trim());
    }

    [Fact]
    public void VariableListView_WhenTheApiWillNotRemoveAnEndedRow_ThenTheListStaysAndTheViewSaysSo()
    {
        var client = new SplitClient(active: 1, ended: 1) { RefusesRemovals = true };
        var (cut, _) = Mount(flag: true, active: 1, ended: 1, given: client);
        cut.WaitForAssertion(() => Assert.Equal(["Utgått 1"], Names(Section(cut)!)));

        Section(cut)!.QuerySelector("tbody button")!.Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "Kunne ikke endre listen nå. Prøv igjen om litt.",
            cut.Find("div[role=alert][aria-live=assertive]").TextContent.Trim()));
        Assert.Equal(["Utgått 1"], Names(Section(cut)!));
    }

    [Fact]
    public void VariableListView_WhenTheLastEndedRowIsRemoved_ThenTheSectionGoes()
    {
        var (cut, _) = Mount(flag: true, active: 1, ended: 1);
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));

        Section(cut)!.QuerySelector("tbody button")!.Click();

        cut.WaitForAssertion(() => Assert.Null(Section(cut)));
        Assert.Equal(["Aktiv 1"], Names(MainTable(cut)));
    }

    [Fact]
    public void VariableListView_WhenOnlyEndedVariablesAreLeft_ThenTheTableSaysSoRatherThanThatTheListIsEmpty()
    {
        var (cut, _) = Mount(flag: true, active: 0, ended: 2);

        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));
        Assert.Contains("Listen har ingen variabler utenom de utgåtte.", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Denne listen er tom.", cut.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void VariableListView_WhenTheListIsDownloaded_ThenTheEndedAreLeftOutOnlyWithTheFlagOn(bool flag)
    {
        var (cut, client) = Mount(flag, active: 2, ended: 1);
        cut.WaitForAssertion(() => Assert.NotEmpty(Names(MainTable(cut))));

        cut.FindAll("button").First(b => b.TextContent.Contains("Excel", StringComparison.Ordinal)).Click();

        cut.WaitForAssertion(() => Assert.Equal(flag, client.ExportedWithoutEnded));
    }

    [Fact]
    public void VariableListView_WhenTheSectionCannotBeRead_ThenALineSaysSoAndAListOfOnlyEndedOnesIsNotCalledEmpty()
    {
        var (cut, _) = Mount(flag: true, active: 0, ended: 2, given: new SplitClient(0, 2) { FailEnded = true });

        cut.WaitForAssertion(() => Assert.Contains("Kunne ikke hente de utgåtte variablene", cut.Markup, StringComparison.Ordinal));
        Assert.Null(Section(cut));
        Assert.Contains("Listen har ingen variabler utenom de utgåtte.", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Denne listen er tom.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void VariableListView_WhenAKildeWithOnlyEndedOnesIsTicked_ThenTheTableSaysNoneApartFromTheEnded()
    {
        var (cut, _) = Mount(flag: true, active: 1, ended: 1);
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));

        cut.InvokeAsync(() => Services.GetRequiredService<VariableListState>().ToggleKildeFilter(EndedKilde));

        cut.WaitForAssertion(() => Assert.Contains("Ingen variabler fra de valgte kildene utenom de utgåtte.", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(["Utgått 1"], Names(Section(cut)!));
    }

    [Fact]
    public async Task VariableListView_WhenTheOnlyRowOnTheLastSectionPageIsRemoved_ThenTheSectionStepsBackAPage()
    {
        var (cut, _) = Mount(flag: true, active: 1, ended: 6);
        cut.WaitForAssertion(() => Assert.Equal(5, Names(Section(cut)!).Length));
        var next = cut.FindAll("[role=navigation] button").Single(b => b.GetAttribute("aria-label") == "Neste side" && b.Closest("[aria-label='Sider med utgåtte variabler']") is not null);
        await cut.InvokeAsync(() => next.Click());
        cut.WaitForAssertion(() => Assert.Equal(["Utgått 6"], Names(Section(cut)!)));

        Section(cut)!.QuerySelector("tbody button")!.Click();

        cut.WaitForAssertion(() => Assert.Equal(["Utgått 1", "Utgått 2", "Utgått 3", "Utgått 4", "Utgått 5"], Names(Section(cut)!)));
    }

    [Fact]
    public void VariableListView_WhenAnEndedRowHasNoItemId_ThenItsVariableIsRemovedFromEveryDatasamling()
    {
        var (cut, client) = Mount(flag: true, active: 1, ended: 1, given: new SplitClient(1, 1, endedWithoutItemId: true));
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));

        Section(cut)!.QuerySelector("tbody button")!.Click();

        cut.WaitForAssertion(() => Assert.Single(client.RemovedVariables));
        Assert.Empty(client.Removed);
    }

    [Fact]
    public async Task VariableListView_WhenAnEndedRowIsRemoved_ThenFocusIsAskedForOnlyOnceTheSectionHasBeenReadAgain()
    {
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        var (cut, client) = Mount(flag: true, active: 1, ended: 2);
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.HoldEnded = hold;

        await cut.InvokeAsync(() => Section(cut)!.QuerySelector("tbody button")!.Click());
        cut.WaitForAssertion(() => Assert.Contains(client.Reads, r => r.Ended == true && client.Reads.Count(x => x.Ended == true) > 1));
        Assert.DoesNotContain(module.Invocations, i => i.Identifier == "focusIfLost");

        client.HoldEnded = null;
        await cut.InvokeAsync(hold.SetResult);

        cut.WaitForAssertion(() => Assert.Contains(module.Invocations, i => i.Identifier == "focusIfLost" && (string?)i.Arguments[0] == Section(cut)!.QuerySelector("[role=region]")!.Id));
    }

    [Fact]
    public async Task VariableListView_WhenTheReaderOpensTheMenuWhileTheRemovalIsOut_ThenFocusIsLeftWhereTheyPutIt()
    {
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        var (cut, client) = Mount(flag: true, active: 1, ended: 2);
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        client.HoldEnded = hold;

        await cut.InvokeAsync(() => Section(cut)!.QuerySelector("tbody button")!.Click());
        await cut.InvokeAsync(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == "Flere valg").Click());
        client.HoldEnded = null;
        await cut.InvokeAsync(hold.SetResult);

        cut.WaitForAssertion(() => Assert.Equal(["Utgått 2"], Names(Section(cut)!)));
        await Settle(cut);
        Assert.DoesNotContain(module.Invocations, i => i.Identifier == "focusIfLost");
    }

    [Fact]
    public async Task IMuninExplorerClient_WhenAHostsOwnClientLacksTheNewMembers_ThenTheDefaultsAnswerNoEndedAndForwardTheRest()
    {
        var unupgraded = new UnupgradedHostClient();
        IMuninExplorerClient host = unupgraded;
        Guid[] kilder = [ActiveKilde];

        var ended = await host.GetMyListVariablesAsync(Mine, ended: true, page: 2, pageSize: 5);
        Assert.Null(unupgraded.LastListRead);
        var rest = await host.GetMyListVariablesAsync(Mine, ended: false, page: 3, pageSize: 7, kildeIds: kilder);

        Assert.NotNull(ended);
        Assert.Empty(ended.Items);
        Assert.Equal(0, ended.TotalCount);
        Assert.NotNull(rest);
        Assert.Equal((Mine, 3, 7, (IReadOnlyCollection<Guid>?)kilder), unupgraded.LastListRead);
        await Assert.ThrowsAsync<NotSupportedException>(() => host.ExportMyListAsync(Mine, null, excludeEnded: true));
    }

    private static async Task Release(IRenderedComponent<VariableListView> cut, TaskCompletionSource read) =>
        await cut.InvokeAsync(read.SetResult);

    // The released read's continuation is queued behind SetResult: let it run before asserting what did not change.
    private static async Task Settle(IRenderedComponent<VariableListView> cut)
    {
        await cut.InvokeAsync(() => { });
        await cut.InvokeAsync(() => { });
        cut.Render();
    }

    [Fact]
    public async Task VariableListView_WhenAnOlderSectionReadLandsAfterAKildeTick_ThenItIsDropped()
    {
        var client = new SplitClient(1, 2, firstEndedFromActiveKilde: true) { HoldEach = true };
        var (cut, _) = Mount(flag: true, active: 1, ended: 2, given: client);
        cut.WaitForAssertion(() => Assert.Single(client.Held));
        await Release(cut, client.Held[0]);
        cut.WaitForAssertion(() => Assert.Equal(["Utgått 1", "Utgått 2"], Names(Section(cut)!)));
        var state = Services.GetRequiredService<VariableListState>();

        // Narrowed to the ended kilde first (Utgått 2 only), then to the active one (Utgått 1 only); the older lands last.
        await cut.InvokeAsync(() => state.ToggleKildeFilter(EndedKilde));
        cut.WaitForAssertion(() => Assert.Equal(2, client.Held.Count));
        var older = client.Held[1];
        await cut.InvokeAsync(() => state.ToggleKildeFilter(EndedKilde));
        await cut.InvokeAsync(() => state.ToggleKildeFilter(ActiveKilde));
        cut.WaitForAssertion(() => Assert.True(client.Held.Count >= 3));
        while (client.Held.FirstOrDefault(h => h != older && !h.Task.IsCompleted) is { } newer)
        {
            await Release(cut, newer);
        }

        cut.WaitForAssertion(() => Assert.Equal(["Utgått 1"], Names(Section(cut)!)));
        await Release(cut, older);
        await Settle(cut);

        Assert.Equal(["Utgått 1"], Names(Section(cut)!));
    }

    [Fact]
    public async Task VariableListView_WhenAnOlderSectionPageLandsAfterTheNext_ThenTheNewerPageStands()
    {
        var client = new SplitClient(1, 12) { HoldEach = true };
        var (cut, _) = Mount(flag: true, active: 1, ended: 12, given: client);
        cut.WaitForAssertion(() => Assert.Single(client.Held));
        await Release(cut, client.Held[0]);
        cut.WaitForAssertion(() => Assert.Equal(5, Names(Section(cut)!).Length));
        IElement NextIn() => Section(cut)!.QuerySelector("[role=navigation]")!.QuerySelectorAll("button").Single(b => b.GetAttribute("aria-label") == "Neste side");

        await cut.InvokeAsync(() => NextIn().Click());
        cut.WaitForAssertion(() => Assert.Equal(2, client.Held.Count));
        await cut.InvokeAsync(() => NextIn().Click());
        cut.WaitForAssertion(() => Assert.Equal(3, client.Held.Count));
        await Release(cut, client.Held[2]);
        cut.WaitForAssertion(() => Assert.Equal(["Utgått 11", "Utgått 12"], Names(Section(cut)!)));
        await Release(cut, client.Held[1]);
        await Settle(cut);

        Assert.Equal(["Utgått 11", "Utgått 12"], Names(Section(cut)!));
    }

    [Fact]
    public async Task VariableListView_WhenTheOldListsSectionReadLandsAfterASwitch_ThenTheNewListKeepsItsOwnSection()
    {
        var client = new SplitClient(1, 2) { HoldEach = true, TwoLists = true };
        var (cut, _) = Mount(flag: true, active: 1, ended: 2, given: client);
        cut.WaitForAssertion(() => Assert.Single(client.Held));
        var mine = client.Held[0];

        // The new list's reads land first; the old list's answer comes last.
        cut.Find("select").Change(Other.ToString());
        cut.WaitForAssertion(() => Assert.True(client.Held.Count >= 2));
        foreach (var newer in client.Held.Skip(1).Reverse().ToList())
        {
            await Release(cut, newer);
        }

        cut.WaitForAssertion(() => Assert.Equal(["Annen utgått"], Names(Section(cut)!)));
        await Release(cut, mine);
        await Settle(cut);

        Assert.Equal(["Annen utgått"], Names(Section(cut)!));
    }

    [Fact]
    public void VariableListView_WhenTheSectionCannotBeReadForAListWithNoneEnded_ThenNoLineIsShown()
    {
        var (cut, client) = Mount(flag: true, active: 1, ended: 0, given: new SplitClient(1, 0) { FailEnded = true });

        cut.WaitForAssertion(() => Assert.Contains(client.Reads, r => r.Ended == true));
        cut.WaitForAssertion(() => Assert.Contains("Aktiv 1", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Kunne ikke hente de utgåtte variablene", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VariableListView_WhenTheReaderTurnsTheTablesPageWhileTheSectionReads_ThenFocusIsLeftWhereTheyPutIt()
    {
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        var client = new SplitClient(30, 2) { HoldEach = true };
        var (cut, _) = Mount(flag: true, active: 30, ended: 2, given: client);
        cut.WaitForAssertion(() => Assert.Single(client.Held));
        await Release(cut, client.Held[0]);
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));

        await cut.InvokeAsync(() => Section(cut)!.QuerySelector("tbody button")!.Click());
        cut.WaitForAssertion(() => Assert.True(client.Held.Count >= 2));
        var tablePager = cut.FindAll("[role=navigation]").Single(n => n.GetAttribute("aria-label") != "Sider med utgåtte variabler");
        await cut.InvokeAsync(() => tablePager.QuerySelectorAll("button").Single(b => b.GetAttribute("aria-label") == "Neste side").Click());
        cut.WaitForAssertion(() => Assert.Contains("Aktiv 26", cut.Markup, StringComparison.Ordinal));
        while (client.Held.FirstOrDefault(h => !h.Task.IsCompleted) is { } held)
        {
            await Release(cut, held);
        }

        cut.WaitForAssertion(() => Assert.Equal(["Utgått 2"], Names(Section(cut)!)));
        await Settle(cut);
        Assert.DoesNotContain(module.Invocations, i => i.Identifier == "focusIfLost");
    }

    [Fact]
    public void VariableListView_WhenTheFlagIsOnAndTheListIsTrulyEmpty_ThenItIsCalledEmpty()
    {
        var (cut, client) = Mount(flag: true, active: 0, ended: 0);

        cut.WaitForAssertion(() => Assert.Contains(client.Reads, r => r.Ended == true));
        cut.WaitForAssertion(() => Assert.Contains("Denne listen er tom.", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("utenom de utgåtte", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VariableListView_WhenAnotherListIsChosenAndItsSectionStillReads_ThenTheOldListsEndedRowsAreNotShown()
    {
        var client = new SplitClient(1, 2) { HoldEach = true, TwoLists = true };
        var (cut, _) = Mount(flag: true, active: 1, ended: 2, given: client);
        cut.WaitForAssertion(() => Assert.Single(client.Held));
        await Release(cut, client.Held[0]);
        cut.WaitForAssertion(() => Assert.Equal(["Utgått 1", "Utgått 2"], Names(Section(cut)!)));

        // The new list's table lands while its section read is held: Mine's rows must not stand under «Annen».
        cut.Find("select").Change(Other.ToString());
        cut.WaitForAssertion(() => Assert.True(client.Held.Count >= 2));
        await Settle(cut);
        Assert.Null(Section(cut));

        while (client.Held.FirstOrDefault(h => !h.Task.IsCompleted) is { } held)
        {
            await Release(cut, held);
        }

        cut.WaitForAssertion(() => Assert.Equal(["Annen utgått"], Names(Section(cut)!)));
    }

    private static IElement EndedRow(IRenderedComponent<VariableListView> cut, string name) =>
        Section(cut)!.QuerySelectorAll("tbody tr").Single(r => r.QuerySelector("th")!.TextContent.Contains(name, StringComparison.Ordinal));

    [Fact]
    public void VariableListView_WhenAnEndedRowHasANoteAndDesiredData_ThenBothAreShownAsTextWithNoField()
    {
        var (cut, _) = Mount(flag: true, active: 1, ended: 2, given: new SplitClient(1, 2, annotateFirstEnded: true));
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));

        var name = EndedRow(cut, "Utgått 1").QuerySelector("th")!;
        var text = name.TextContent;
        Assert.Contains("Ønskede data: Alder i hele årKjønn", text, StringComparison.Ordinal);
        Assert.Contains("Egne notater: Første linjeAndre linje", text, StringComparison.Ordinal);
        Assert.Equal(2, name.QuerySelectorAll("br").Length);
        Assert.Empty(Section(cut)!.QuerySelectorAll("textarea, input, [contenteditable]"));
        Assert.Contains("Har notat", text, StringComparison.Ordinal);
    }

    [Fact]
    public void VariableListView_WhenAnEndedRowHasNeither_ThenNoLabelIsShownForIt()
    {
        var (cut, _) = Mount(flag: true, active: 1, ended: 2, given: new SplitClient(1, 2, annotateFirstEnded: true));
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));

        var text = EndedRow(cut, "Utgått 2").QuerySelector("th")!.TextContent;
        Assert.DoesNotContain("Ønskede data", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Egne notater", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Har notat", text, StringComparison.Ordinal);
    }

    [Fact]
    public void VariableListView_WhenTheReaderReadsInEnglish_ThenAnEndedRowsNoteAndDesiredDataAreLabelledInEnglish()
    {
        var (cut, _) = Mount(flag: true, active: 1, ended: 1, language: "en", given: new SplitClient(1, 1, annotateFirstEnded: true));
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));

        var text = EndedRow(cut, "Utgått 1").QuerySelector("th")!.TextContent;
        Assert.Contains("Desired data:", text, StringComparison.Ordinal);
        Assert.Contains("Your notes:", text, StringComparison.Ordinal);
    }

    [Fact]
    public void VariableListView_WhenTheFlagIsOff_ThenNoRowShowsItsNoteAsText()
    {
        var (cut, _) = Mount(flag: false, active: 1, ended: 1, given: new SplitClient(1, 1, annotateFirstEnded: true));
        cut.WaitForAssertion(() => Assert.Contains("Utgått 1", cut.Markup, StringComparison.Ordinal));

        Assert.Null(Section(cut));
        Assert.DoesNotContain("Egne notater:", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Første linje", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void VariableListView_WhenAnEndedRowHasChosenCodesOnly_ThenTheyAreShownUnderDesiredData()
    {
        var (cut, _) = Mount(flag: true, active: 1, ended: 2, given: new SplitClient(1, 2, codesOnSecondEnded: true));
        cut.WaitForAssertion(() => Assert.NotNull(Section(cut)));

        var text = EndedRow(cut, "Utgått 2").QuerySelector("th")!.TextContent;
        Assert.Contains("Ønskede data:", text, StringComparison.Ordinal);
        Assert.Contains("E11", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Ønskede data", EndedRow(cut, "Utgått 1").QuerySelector("th")!.TextContent, StringComparison.Ordinal);
    }
}
