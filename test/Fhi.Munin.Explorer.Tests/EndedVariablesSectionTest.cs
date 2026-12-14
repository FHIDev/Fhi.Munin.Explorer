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

    private sealed class SplitClient(int active, int ended) : EmptyMuninExplorerClient
    {
        private readonly List<VariableListItem> _active = [.. Enumerable.Range(1, active).Select(i => Row($"Aktiv {i}", null))];
        private readonly List<VariableListItem> _ended = [.. Enumerable.Range(1, ended).Select(i => Row($"Utgått {i}", "historical"))];

        public List<(bool? Ended, int Page, int Size)> Reads { get; } = [];
        public List<Guid> Removed { get; } = [];
        public bool? ExportedWithoutEnded { get; private set; }

        private static VariableListItem Row(string name, string? status) => new()
        {
            VariableId = Guid.NewGuid(),
            ItemId = Guid.NewGuid(),
            AddedAt = DateTimeOffset.UtcNow,
            VariableName = name,
            VariableCode = "V_" + name.Replace(' ', '_'),
            KildeId = Guid.NewGuid(),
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
            ]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            GetMyListVariablesAsync(id, null, page, pageSize, kildeIds, cancellationToken);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, bool? ended, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            Reads.Add((ended, page, pageSize));
            var rows = ended switch { true => _ended, false => _active, null => _ended.Concat(_active).ToList() };
            return Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [.. rows.Skip((page - 1) * pageSize).Take(pageSize)],
                TotalCount = rows.Count,
                PageNumber = page,
                Size = pageSize,
                TotalPages = Math.Max(1, (rows.Count + pageSize - 1) / pageSize),
            });
        }

        public override Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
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

    private (IRenderedComponent<VariableListView> Cut, SplitClient Client) Mount(bool flag, int active, int ended, string language = "no")
    {
        var client = new SplitClient(active, ended);
        Services.AddSingleton(new EndedVariablesSwitch(flag));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();

        return (Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, language)), client);
    }

    private static IElement? Section(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("section").SingleOrDefault(s => s.QuerySelector("h1, h2, h3, h4, h5, h6")?.TextContent.Trim() is "Utgåtte variabler" or "Ended variables");

    private static string[] Names(IElement scope) =>
        [.. scope.QuerySelectorAll("tbody th[scope=row] .munin-explorer-dataitem-main__column__text").Select(n => n.TextContent.Trim())];

    private static IElement MainTable(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("table.munin-explorer-data-list").Single(t => t.Closest("section") is null);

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

        var next = cut.FindAll("section [role=navigation] button").Single(b => b.GetAttribute("aria-label") == "Neste side");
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
}
