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

    private sealed class ListsClient(VariableList mine, VariableList andre) : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([mine, andre]);

        // The walk reads every stored row, ended ones included, as Munin answers without ?ended.
        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            var count = id == Mine ? mine.VariableCount : andre.VariableCount;
            VariableListItem[] rows = [.. Enumerable.Range(0, count).Select(_ => new VariableListItem
            {
                VariableId = Guid.NewGuid(),
                AddedAt = DateTimeOffset.UtcNow,
                VariableName = "Alder",
                VariableCode = "V_ALDER",
                KildeId = Guid.NewGuid(),
                KildeName = "Kilde",
                DataType = "2",
            })];
            return Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = rows,
                TotalCount = count,
                PageNumber = page,
                Size = pageSize,
                TotalPages = 1,
            });
        }
    }

    private IRenderedComponent<VariableListView> Mount(bool flag, VariableList mine, string language = "no")
    {
        Services.AddSingleton(new EndedVariablesSwitch(flag));
        Services.AddSingleton<IMuninExplorerClient>(new ListsClient(
            mine, new VariableList { Id = Andre, Name = "Andre", VariableCount = 4, HasEndedVariables = false, EndedVariableCount = 0 }));
        Services.AddScoped<VariableListState>();

        return Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, language));
    }

    private static string Option(IRenderedComponent<VariableListView> cut, string name) =>
        cut.FindAll("option").Single(o => o.TextContent.Trim().StartsWith(name + " (", StringComparison.Ordinal)).TextContent.Trim();

    private static VariableList Ended(int count, int? ended, bool? has) =>
        new() { Id = Mine, Name = "Mine", VariableCount = count, HasEndedVariables = has, EndedVariableCount = ended };

    [Fact]
    public void Picker_WhenTheFlagIsOnAndAListHasEndedVariables_ThenItsOptionSaysSoAndCountsTheRest()
    {
        var cut = Mount(flag: true, Ended(5, 2, true));

        cut.WaitForAssertion(() => Assert.Equal("Mine (3 variabler) – Utgåtte variabler", Option(cut, "Mine")));
        Assert.Equal("Andre (4 variabler)", Option(cut, "Andre"));
        Assert.StartsWith("3 variabler", cut.Find("p.caption").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Picker_WhenTheReaderReadsInEnglish_ThenTheMarkSaysEndedVariables()
    {
        var cut = Mount(flag: true, Ended(5, 2, true), "en");

        cut.WaitForAssertion(() => Assert.Equal("Mine (3 variables) – Ended variables", Option(cut, "Mine")));
    }

    [Fact]
    public void Picker_WhenTheFlagIsOff_ThenNothingIsMarkedAndTheCountIsAsBefore()
    {
        var cut = Mount(flag: false, Ended(5, 2, true));

        cut.WaitForAssertion(() => Assert.Equal("Mine (5 variabler)", Option(cut, "Mine")));
        Assert.DoesNotContain("Utgåtte", cut.Markup, StringComparison.Ordinal);
        Assert.StartsWith("5 variabler", cut.Find("p.caption").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Picker_WhenMuninIsRebuildingAndSendsNoEndedCount_ThenTheListCountsEveryVariableAndIsNotMarked()
    {
        var cut = Mount(flag: true, Ended(5, null, null));

        cut.WaitForAssertion(() => Assert.Equal("Mine (5 variabler)", Option(cut, "Mine")));
    }

    [Fact]
    public void Picker_WhenTheEndedCountIsAboveTheStoredCount_ThenTheCountStopsAtZero()
    {
        // EndedVariableCount stays as last read while a removal moves VariableCount, so the difference can go below 0.
        var cut = Mount(flag: true, Ended(1, 2, true));

        cut.WaitForAssertion(() => Assert.Equal("Mine (0 variabler) – Utgåtte variabler", Option(cut, "Mine")));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    public void AddMuninExplorer_WhenTheKeyIsSet_ThenTheSwitchFollowsItInBothOverloads(string? value, bool on)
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
    }
}
