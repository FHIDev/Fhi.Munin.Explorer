using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class ListPickerTest : ExplorerTestContext
{
    private static readonly DateTimeOffset Day = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    // Created a day apart in this order, so «Opprettet» reads them backwards; Å and Ø sort after Z only in Norwegian order.
    private static readonly string[] Names =
        ["Zeta", "Åsane", "alfa", "Hjerteinfarkt", "Hjerte og kar", "Øre", "Beta", "Gamma", "Delta"];

    private sealed class ListsClient(IReadOnlyList<VariableList> lists) : EmptyMuninExplorerClient
    {
        public List<Guid> PagesAskedFor { get; } = [];

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(lists);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            PagesAskedFor.Add(id);

            return Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem> { PageNumber = 1, Size = pageSize });
        }
    }

    private static List<VariableList> MakeLists(int count) =>
    [
        .. Names.Take(count).Select((name, i) => new VariableList
        {
            Id = new Guid(i + 1, 0, 0, new byte[8]),
            Name = name,
            CreatedAt = Day.AddDays(i),
            VariableCount = i + 1,
            ImportedFrom = name == "Beta" ? "helsedata-legacy" : null,
        }),
    ];

    private (IRenderedComponent<VariableListView> Cut, ListsClient Client) RenderView(
        int count = 9, bool flag = true, string language = "no")
    {
        var client = new ListsClient(MakeLists(count));
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton(new ListPickerSwitch(flag));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, language));
        cut.WaitForState(() => cut.FindAll("select, .munin-explorer-list-picker__button").Count > 0);

        return (cut, client);
    }

    private static List<string> OptionNames(IRenderedComponent<VariableListView> cut) =>
        [.. cut.FindAll("[role=option] > span:first-child").Select(e => e.TextContent)];

    private static void Open(IRenderedComponent<VariableListView> cut) =>
        cut.Find(".munin-explorer-list-picker__button").Click();

    private static string Status(IRenderedComponent<VariableListView> cut) => cut.Find("[aria-live=polite]").TextContent;

    [Theory]
    [InlineData(9, true, true)]
    [InlineData(8, true, true)]
    [InlineData(7, true, false)]
    [InlineData(9, false, false)]
    public void ChooseList_WhenTheFlagAndTheCountDecide_ThenThePickerReplacesTheSelectFromEightListsUp(int count, bool flag, bool picker)
    {
        var (cut, _) = RenderView(count, flag);

        Assert.Equal(picker, cut.FindAll(".munin-explorer-list-picker__button").Count == 1);
        Assert.Equal(!picker, cut.FindAll("select").Count == 1);
    }

    [Fact]
    public void Button_WhenClosed_ThenItNamesTheShownListAndThePanelIsAbsent()
    {
        var (cut, _) = RenderView();
        var button = cut.Find(".munin-explorer-list-picker__button");

        Assert.Equal("false", button.GetAttribute("aria-expanded"));
        Assert.Equal("dialog", button.GetAttribute("aria-haspopup"));
        Assert.Contains(button.GetAttribute("aria-labelledby")!.Split(' ')[0], cut.Find(".munin-explorer-list-picker > span").Id);
        Assert.Contains("Zeta", button.TextContent);
        // The shown list's count comes from its own read, which here holds nothing.
        Assert.Contains("(0 variabler)", button.TextContent);
        Assert.Empty(cut.FindAll("[role=dialog]"));
    }

    [Fact]
    public void Open_WhenNothingIsTyped_ThenEveryListIsShownInNorwegianOrderWithItsCount()
    {
        var (cut, _) = RenderView();
        Open(cut);

        Assert.Equal("true", cut.Find(".munin-explorer-list-picker__button").GetAttribute("aria-expanded"));
        Assert.Equal(
            ["alfa", "Beta", "Delta", "Gamma", "Hjerte og kar", "Hjerteinfarkt", "Zeta", "Øre", "Åsane"],
            OptionNames(cut));
        Assert.Equal("9 lister, sortert A–Å", Status(cut));
        Assert.Equal("Alle lister, A–Å", cut.Find(".munin-explorer-list-picker__heading").TextContent);
    }

    [Fact]
    public void Option_WhenTheListWasImported_ThenItsRowSaysSoAndOthersDoNot()
    {
        var (cut, _) = RenderView();
        Open(cut);

        var tags = cut.FindAll(".munin-explorer-list-picker__tag");
        Assert.Single(tags);
        Assert.Equal("Importert", tags[0].TextContent);
        Assert.Contains("Beta", tags[0].Closest("[role=option]")!.TextContent);
        Assert.Contains("7 variabler · opprettet 07.12.2026", tags[0].Closest("[role=option]")!.TextContent);
    }

    [Fact]
    public void Search_WhenTyped_ThenOnlyMatchingListsStayAndTheCountIsSaid()
    {
        var (cut, _) = RenderView();
        Open(cut);

        cut.Find("input[role=combobox]").Input("HJERTE");
        Assert.Equal(["Hjerte og kar", "Hjerteinfarkt"], OptionNames(cut));
        Assert.Equal("2 av 9 lister passer", Status(cut));

        cut.Find("input[role=combobox]").Input("ingenting");
        Assert.Empty(OptionNames(cut));
        Assert.Equal("Ingen lister passer", Status(cut));
    }

    [Fact]
    public void Sort_WhenCreatedIsChosen_ThenTheNewestComesFirstAndTheChoiceIsKept()
    {
        var module = PlanExplorerModule();
        module.SetupVoid("writePreference", _ => true).SetVoidResult();
        var (cut, _) = RenderView();
        Open(cut);

        cut.FindAll("input[type=radio]")[1].Change(true);

        Assert.Equal([.. Names.Reverse()], OptionNames(cut));
        Assert.Equal("9 lister, sortert nyeste først", Status(cut));
        Assert.Equal("Alle lister, nyeste først", cut.Find(".munin-explorer-list-picker__heading").TextContent);
        Assert.Contains(module.Invocations["writePreference"],
            call => Equals(call.Arguments[0], ListPicker.SortKey) && Equals(call.Arguments[1], "created"));
    }

    [Fact]
    public void Open_WhenTheBrowserKeptTheSortAndRecentChoices_ThenTheyAreUsedAndRecentComesFirst()
    {
        var module = PlanExplorerModule();
        var lists = MakeLists(9);
        module.Setup<string?>("readPreference", ListPicker.SortKey).SetResult("created");
        module.Setup<string?>("readPreference", ListPicker.RecentKey)
            .SetResult($"{lists[5].Id:N},{Guid.NewGuid():N},nonsense,{lists[2].Id:N}");
        var (cut, _) = RenderView();
        Open(cut);

        var headings = cut.FindAll(".munin-explorer-list-picker__heading").Select(h => h.TextContent).ToList();
        Assert.Equal(["Nylig brukt", "Alle lister, nyeste først"], headings);
        Assert.Equal(["Øre", "alfa"], OptionNames(cut).Take(2));
        Assert.Equal(11, OptionNames(cut).Count);
        Assert.Equal("true", cut.FindAll("input[type=radio]")[1].GetAttribute("checked") is null ? "false" : "true");

        // While searching, the recent group would only repeat what the search finds.
        cut.Find("input[role=combobox]").Input("øre");
        Assert.Equal(["Øre"], OptionNames(cut));
    }

    [Fact]
    public void Keys_WhenArrowDownAndEnter_ThenTheActiveOptionIsChosenRememberedAndThePanelCloses()
    {
        var module = PlanExplorerModule();
        module.SetupVoid("writePreference", _ => true).SetVoidResult();
        var (cut, client) = RenderView();
        Open(cut);
        var search = cut.Find("input[role=combobox]");

        search.KeyDown("ArrowDown");
        search = cut.Find("input[role=combobox]");
        var first = cut.FindAll("[role=option]")[0];
        Assert.Equal(first.Id, search.GetAttribute("aria-activedescendant"));
        Assert.Contains("munin-explorer-list-picker__option--active", first.ClassList);

        search.KeyDown("ArrowDown");
        cut.Find("input[role=combobox]").KeyDown("Enter");

        var beta = MakeLists(9)[6].Id;
        cut.WaitForAssertion(() => Assert.Contains(beta, client.PagesAskedFor));
        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Contains("Beta", cut.Find(".munin-explorer-list-picker__button").TextContent);
        Assert.Contains(module.Invocations["writePreference"],
            call => Equals(call.Arguments[0], ListPicker.RecentKey) && Equals(call.Arguments[1], $"{beta:N}"));
    }

    [Fact]
    public void Keys_WhenArrowUpFromNothing_ThenTheLastOptionIsActive()
    {
        var (cut, _) = RenderView();
        Open(cut);

        cut.Find("input[role=combobox]").KeyDown("ArrowUp");

        Assert.Equal(cut.FindAll("[role=option]")[^1].Id, cut.Find("input[role=combobox]").GetAttribute("aria-activedescendant"));
    }

    [Fact]
    public void Escape_WhenPressedInThePanel_ThenItClosesWithoutChoosing()
    {
        var (cut, client) = RenderView();
        var asked = client.PagesAskedFor.Count;
        Open(cut);

        cut.Find("[role=dialog]").KeyDown("Escape");

        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Equal("false", cut.Find(".munin-explorer-list-picker__button").GetAttribute("aria-expanded"));
        Assert.Equal(asked, client.PagesAskedFor.Count);
    }

    [Fact]
    public void Option_WhenTheShownListIsChosen_ThenNothingIsReadAgain()
    {
        var (cut, client) = RenderView();
        var asked = client.PagesAskedFor.Count;
        Open(cut);

        cut.FindAll("[role=option]").Single(o => o.GetAttribute("aria-selected") == "true").Click();

        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Equal(asked, client.PagesAskedFor.Count);
    }

    [Fact]
    public void Open_WhenTheReaderIsEnglish_ThenTheWordsAreEnglishAndTheOrderStaysNorwegian()
    {
        var (cut, _) = RenderView(language: "en");
        Open(cut);

        Assert.Equal("9 lists, sorted A–Z", Status(cut));
        Assert.Equal("Search your lists", cut.Find("[role=dialog] label").FirstChild!.TextContent.Trim());
        Assert.Equal(["Zeta", "Øre", "Åsane"], OptionNames(cut).TakeLast(3));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    public void AddMuninExplorer_WhenTheKeyIsSet_ThenThePickerFollowsItInBothOverloads(string? value, bool on)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MuninExplorer:ApiBaseUrl"] = "https://explorer.munin.skytest.fhi.no",
            ["MuninExplorer:Features:ListPicker"] = value,
        }).Build();

        var section = new ServiceCollection().AddMuninExplorer(configuration).BuildServiceProvider();
        var code = new ServiceCollection().AddSingleton<IConfiguration>(configuration)
            .AddMuninExplorer(o => o.ApiBaseUrl = "https://explorer.munin.skytest.fhi.no").BuildServiceProvider();

        Assert.Equal(on, section.GetRequiredService<ListPickerSwitch>().On);
        Assert.Equal(on, code.GetRequiredService<ListPickerSwitch>().On);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("", 0)]
    [InlineData("x,,y", 0)]
    public void ParseRecent_WhenTheStoredValueIsNotIds_ThenNothingIsRecent(string? stored, int count)
    {
        Assert.Equal(count, ListPicker.ParseRecent(stored).Count());
    }

    [Fact]
    public void ParseRecent_WhenMoreThanThreeOrRepeated_ThenTheFirstThreeDistinctAreKept()
    {
        var ids = Enumerable.Range(1, 5).Select(i => new Guid(i, 0, 0, new byte[8])).ToList();
        var stored = string.Join(',', new[] { ids[0], ids[0], ids[1], ids[2], ids[3] }.Select(id => id.ToString("N")));

        Assert.Equal([ids[0], ids[1], ids[2]], ListPicker.ParseRecent(stored));
    }
}
