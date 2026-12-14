using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// ADO 118720, behind MuninExplorer:Features:EndedVariablesSection: the picker marks a list that holds ended variables,
// and a list's count leaves them out (Fhi.Metadata-qfvb4.2).
public sealed class EndedVariablesOverviewTest : ExplorerTestContext
{
    private static readonly Guid Mine = Guid.NewGuid();
    private static readonly Guid Andre = Guid.NewGuid();
    private static readonly VariableList AndreList =
        new() { Id = Andre, Name = "Andre", VariableCount = 4, HasEndedVariables = false, EndedVariableCount = 0 };

    private sealed class ListsClient(VariableList mine, VariableListItem[] rows) : EmptyMuninExplorerClient
    {
        // What the next my/lists read answers for Mine: Munin's count after a removal.
        public VariableList Mine { get; set; } = mine;

        public int ListReads { get; private set; }

        // Holds a lists read until released, answering what Munin said when the read began.
        public TaskCompletionSource? Gate { get; set; }

        public bool Fail { get; set; }

        public override async Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default)
        {
            ListReads++;
            var answer = Mine;

            if (Gate is { } gate)
            {
                await gate.Task;
            }

            return Fail ? throw new HttpRequestException("lists") : [answer, AndreList];
        }

        // The walk reads every stored row, ended ones included, as Munin answers without ?ended.
        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            var items = id == EndedVariablesOverviewTest.Mine ? rows : Array.Empty<VariableListItem>();
            return Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = items,
                TotalCount = items.Length,
                PageNumber = page,
                Size = pageSize,
                TotalPages = 1,
            });
        }

        public override Task<bool> RemoveVariablesFromMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }

    private static VariableListItem Row(Guid variable, Guid? datasamling = null) => new()
    {
        VariableId = variable,
        AddedAt = DateTimeOffset.UtcNow,
        VariableName = "Alder",
        VariableCode = "V_ALDER",
        KildeId = Guid.NewGuid(),
        KildeName = "Kilde",
        DatasamlingId = datasamling ?? Guid.NewGuid(),
        DatasamlingName = "Inklusjon",
        DataType = "2",
    };

    private static VariableListItem[] Rows(int count) => [.. Enumerable.Range(0, count).Select(_ => Row(Guid.NewGuid()))];

    private (IRenderedComponent<VariableListView> Cut, ListsClient Client) Mount(
        bool flag, VariableList mine, VariableListItem[]? rows = null, string language = "no")
    {
        var client = new ListsClient(mine, rows ?? Rows(mine.VariableCount));
        Services.AddSingleton(new EndedVariablesSwitch(flag));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();

        return (Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, language)), client);
    }

    private static string Option(IRenderedComponent<VariableListView> cut, string name) =>
        cut.FindAll("option").Single(o => o.TextContent.Trim().StartsWith(name + " (", StringComparison.Ordinal)).TextContent.Trim();

    private static VariableList Ended(int count, int? ended, bool? has) =>
        new() { Id = Mine, Name = "Mine", VariableCount = count, HasEndedVariables = has, EndedVariableCount = ended };

    [Fact]
    public void VariableListView_WhenTheFlagIsOnAndAListHasEndedVariables_ThenItsOptionSaysSoAndCountsTheRest()
    {
        var (cut, _) = Mount(flag: true, Ended(5, 2, true));

        Assert.Equal("Mine (3 variabler) – Utgåtte variabler", Option(cut, "Mine"));
        Assert.Equal("Andre (4 variabler)", Option(cut, "Andre"));
        Assert.StartsWith("3 variabler", cut.Find("p.caption").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void VariableListView_WhenTheReaderReadsInEnglish_ThenTheMarkSaysEndedVariables()
    {
        var (cut, _) = Mount(flag: true, Ended(5, 2, true), language: "en");

        Assert.Equal("Mine (3 variables) – Ended variables", Option(cut, "Mine"));
    }

    [Fact]
    public void VariableListView_WhenTheFlagIsOff_ThenNothingIsMarkedAndTheCountIsAsBefore()
    {
        var (cut, _) = Mount(flag: false, Ended(5, 2, true));

        Assert.Equal("Mine (5 variabler)", Option(cut, "Mine"));
        Assert.DoesNotContain("Utgåtte", cut.Markup, StringComparison.Ordinal);
        Assert.StartsWith("5 variabler", cut.Find("p.caption").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void VariableListView_WhenMuninIsRebuildingAndSendsNoEndedCount_ThenTheListCountsEveryVariableAndIsNotMarked()
    {
        var (cut, _) = Mount(flag: true, Ended(5, null, null));

        Assert.Equal("Mine (5 variabler)", Option(cut, "Mine"));
    }

    [Fact]
    public void VariableListView_WhenTheEndedCountIsAboveTheStoredCount_ThenTheCountStopsAtZero()
    {
        var (cut, _) = Mount(flag: true, Ended(1, 2, true));

        Assert.Equal("Mine (0 variabler) – Utgåtte variabler", Option(cut, "Mine"));
    }

    [Fact]
    public void VariableListView_WhenTheFlagIsOnAndAVariableIsInTwoRows_ThenTheStoredItemsAreCountedWithoutRows()
    {
        var alder = Guid.NewGuid();

        var (cut, _) = Mount(flag: true, Ended(3, 0, false), [Row(alder), Row(alder), Row(Guid.NewGuid())]);
        cut.WaitForAssertion(() => Assert.Equal((2, 3), Services.GetRequiredService<VariableListState>().ActiveListCounts));

        Assert.StartsWith("3 variabler ·", cut.Find("p.caption").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("rader", cut.Find("p.caption").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VariableListView_WhenAVariableIsRemovedFromAListWithEndedVariables_ThenTheListsAreReadAgainForTheCount()
    {
        var rows = Rows(5);
        var (cut, client) = Mount(flag: true, Ended(5, 2, true), rows);
        var state = Services.GetRequiredService<VariableListState>();
        Assert.Equal("Mine (3 variabler) – Utgåtte variabler", Option(cut, "Mine"));
        var reads = client.ListReads;

        // An ended one goes: Munin counts 4 stored, 1 ended. Kept as first read, the count would say 2.
        client.Mine = Ended(4, 1, true);
        await cut.InvokeAsync(() => state.RemoveVariablesAsync(Mine, [rows[0].VariableId]));

        cut.WaitForAssertion(() => Assert.Equal("Mine (3 variabler) – Utgåtte variabler", Option(cut, "Mine")));
        Assert.Equal(reads + 1, client.ListReads);
    }

    [Fact]
    public async Task VariableListView_WhenASecondRemovalLandsWhileTheFirstsReadIsOut_ThenTheListsAreReadOnceMore()
    {
        var rows = Rows(5);
        var (cut, client) = Mount(flag: true, Ended(5, 2, true), rows);
        var state = Services.GetRequiredService<VariableListState>();
        var reads = client.ListReads;
        var gate = new TaskCompletionSource();
        client.Gate = gate;

        client.Mine = Ended(4, 1, true);
        await cut.InvokeAsync(() => state.RemoveVariablesAsync(Mine, [rows[0].VariableId]));
        client.Mine = Ended(3, 0, false);
        await cut.InvokeAsync(() => state.RemoveVariablesAsync(Mine, [rows[1].VariableId]));
        client.Gate = null;
        await cut.InvokeAsync(gate.SetResult);

        cut.WaitForAssertion(() => Assert.Equal("Mine (3 variabler)", Option(cut, "Mine")));
        Assert.Equal(reads + 2, client.ListReads);
    }

    [Fact]
    public async Task VariableListView_WhenTheReadAfterARemovalFails_ThenTheRemovalStandsAndNoListsFailureIsSet()
    {
        var rows = Rows(5);
        var (cut, client) = Mount(flag: true, Ended(5, 2, true), rows);
        var state = Services.GetRequiredService<VariableListState>();
        var reads = client.ListReads;
        client.Fail = true;

        var removed = await cut.InvokeAsync(() => state.RemoveVariablesAsync(Mine, [rows[0].VariableId]));

        Assert.True(removed);
        cut.WaitForAssertion(() => Assert.Equal(reads + 1, client.ListReads));
        Assert.False(state.ListsReadFailed);
        Assert.True(state.HasLoaded);
        Assert.Equal("Mine (2 variabler) – Utgåtte variabler", Option(cut, "Mine"));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task VariableListView_WhenTheFlagIsOffOrTheListHasNoEndedVariables_ThenARemovalReadsNoLists(
        bool flag, bool hasEnded)
    {
        var rows = Rows(5);
        var (cut, client) = Mount(flag, Ended(5, hasEnded ? 2 : 0, hasEnded), rows);
        var state = Services.GetRequiredService<VariableListState>();
        var reads = client.ListReads;

        await cut.InvokeAsync(() => state.RemoveVariablesAsync(Mine, [rows[0].VariableId]));

        Assert.Equal(reads, client.ListReads);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    public void AddMuninExplorer_WhenTheKeyIsSet_ThenTheSwitchAndTheListStateFollowItInBothOverloads(string? value, bool on)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MuninExplorer:ApiBaseUrl"] = "https://explorer.munin.skytest.fhi.no",
            ["MuninExplorer:Features:EndedVariablesSection"] = value,
        }).Build();

        var section = new ServiceCollection().AddMuninExplorer(configuration).BuildServiceProvider();
        var code = new ServiceCollection().AddSingleton<IConfiguration>(configuration)
            .AddMuninExplorer(o => o.ApiBaseUrl = "https://explorer.munin.skytest.fhi.no").BuildServiceProvider();

        Assert.Equal(on, section.GetRequiredService<EndedVariablesSwitch>().On);
        Assert.Equal(on, code.GetRequiredService<EndedVariablesSwitch>().On);
        Assert.Equal(on, section.CreateScope().ServiceProvider.GetRequiredService<VariableListState>().CountsEndedApart);
        Assert.Equal(on, code.CreateScope().ServiceProvider.GetRequiredService<VariableListState>().CountsEndedApart);
    }

    [Fact]
    public void AddMuninExplorer_WhenTheDelegateTurnsTheFlagOnWithoutTheKey_ThenTheDelegateWins()
    {
        var services = new ServiceCollection().AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddMuninExplorer(o =>
            {
                o.ApiBaseUrl = "https://explorer.munin.skytest.fhi.no";
                o.Features.EndedVariablesSection = true;
            }).BuildServiceProvider();

        Assert.True(services.GetRequiredService<EndedVariablesSwitch>().On);
    }
}
