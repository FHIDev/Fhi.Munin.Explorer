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

        public bool Creates { get; set; }

        private readonly List<VariableList> _made = [];

        public override Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default)
        {
            var list = new VariableList { Id = Guid.NewGuid(), Name = name, CreatedAt = Day };
            _made.Add(list);
            return Creates ? Task.FromResult(list) : base.CreateMyListAsync(name, cancellationToken);
        }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([.. lists, .. _made]);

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
        int count = 9, bool flag = true, string language = "no", List<VariableList>? lists = null, bool ended = false)
    {
        var client = new ListsClient(lists ?? MakeLists(count));
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton(new ListPickerSwitch(flag));
        Services.AddSingleton(new EndedVariablesSwitch(ended));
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

    // A write or reveal can follow the last render, and WaitForAssertion only looks again on a render, so poll the calls instead.
    private static async Task WrittenAsync(BunitJSModuleInterop module, string key, string value)
    {
        for (var waited = 0; waited < 5000; waited += 10)
        {
            if (module.Invocations["writePreference"].Any(call => Equals(call.Arguments[0], key) && Equals(call.Arguments[1], value)))
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail($"{key} was never written as {value}");
    }

    private static async Task AskedAsync(BunitJSModuleInterop module, string identifier)
    {
        for (var waited = 0; waited < 5000; waited += 10)
        {
            if (module.Invocations[identifier].Count > 0)
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail($"{identifier} was never asked");
    }

    // The same list's option under «Nylig brukt»: the id's last «-list-» becomes «-recent-».
    private static string AsRecent(string optionId)
    {
        var at = optionId.LastIndexOf("-list-", StringComparison.Ordinal);
        return optionId[..at] + "-recent-" + optionId[(at + "-list-".Length)..];
    }

    private static async Task RevealedAsync(BunitJSModuleInterop module, string? id, int after)
    {
        for (var waited = 0; waited < 5000; waited += 10)
        {
            if (module.Invocations["revealOption"].Skip(after).Any(call => Equals(call.Arguments[0], id)))
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail($"{id} was never revealed after call {after}");
    }

    [Theory]
    [InlineData(9, true, true)]
    [InlineData(8, true, true)]
    [InlineData(7, true, false)]
    [InlineData(9, false, false)]
    public void VariableListView_WhenTheFlagAndTheCountDecide_ThenThePickerReplacesTheSelectFromEightListsUp(int count, bool flag, bool picker)
    {
        var (cut, _) = RenderView(count, flag);

        Assert.Equal(picker, cut.FindAll(".munin-explorer-list-picker__button").Count == 1);
        Assert.Equal(!picker, cut.FindAll("select").Count == 1);
    }

    [Theory]
    [InlineData(true, "3 variabler", true)]
    [InlineData(false, "5 variabler", false)]
    public void Render_WhenEndedVariablesSectionDecides_ThenAListsCountAndMarkAreTheSelects(bool ended, string count, bool marked)
    {
        // With both flags on, the picker must say what the select says: the count without ended items and the mark.
        var lists = MakeLists(9);
        var at = lists.FindIndex(l => l.Name == "Beta");
        lists[at] = lists[at] with { VariableCount = 5, EndedVariableCount = 2, HasEndedVariables = true };
        var (cut, _) = RenderView(lists: lists, ended: ended);

        Open(cut);
        var beta = cut.FindAll("[role=option]").First(o => o.QuerySelector("span")!.TextContent == "Beta");
        var others = cut.FindAll("[role=option]").Where(o => o.QuerySelector("span")!.TextContent != "Beta");

        Assert.Contains(count, beta.TextContent, StringComparison.Ordinal);
        Assert.Equal(marked, beta.TextContent.Contains("Utgåtte variabler", StringComparison.Ordinal));
        Assert.DoesNotContain(others, o => o.TextContent.Contains("Utgåtte variabler", StringComparison.Ordinal));

        cut.FindAll("[role=option]").First(o => o.QuerySelector("span")!.TextContent == "Beta").Click();
        cut.WaitForAssertion(() => Assert.Equal(
            marked, cut.Find(".munin-explorer-list-picker__button").TextContent.Contains("– Utgåtte variabler", StringComparison.Ordinal)));
    }

    [Fact]
    public void Render_WhenClosed_ThenTheButtonNamesTheShownListAndThePanelIsAbsent()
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
    public void Toggle_WhenNothingIsTyped_ThenEveryListIsShownInNorwegianOrderWithItsCount()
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
    public void Render_WhenAListWasImported_ThenItsRowSaysSoAndOthersDoNot()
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
    public void SortAsync_WhenCreatedIsChosen_ThenTheNewestComesFirstAndTheChoiceIsKept()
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
    public void ReadPreferencesAsync_WhenTheBrowserKeptTheSortAndRecentChoices_ThenTheyAreUsedAndRecentComesFirstInTheirOwnOrder()
    {
        var module = PlanExplorerModule();
        var lists = MakeLists(9);
        module.Setup<string?>("readPreference", ListPicker.SortKey).SetResult("created");
        module.Setup<string?>("readPreference", ListPicker.RecentKey)
            .SetResult($"{lists[2].Id:N},{Guid.NewGuid():N},nonsense,{lists[5].Id:N}");
        var (cut, _) = RenderView();
        Open(cut);

        cut.WaitForAssertion(() => Assert.Equal(["Nylig brukt", "Alle lister, nyeste først"],
            cut.FindAll(".munin-explorer-list-picker__heading").Select(h => h.TextContent)));
        // Stored oldest-created first, so drawing them by the chosen sort would put Øre first.
        cut.WaitForAssertion(() => Assert.Equal(["alfa", "Øre"], OptionNames(cut).Take(2)));
        Assert.Equal(9, OptionNames(cut).Count);
        Assert.Equal("true", cut.FindAll("input[type=radio]")[1].GetAttribute("checked") is null ? "false" : "true");

        // A recent list that matches stays under «Nylig brukt», drawn once.
        cut.Find("input[role=combobox]").Input("øre");
        Assert.Equal(["Øre"], OptionNames(cut));
    }

    [Fact]
    public void KeyAsync_WhenArrowDownAndEnter_ThenTheActiveOptionIsChosenRememberedAndThePanelCloses()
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
    public void KeyAsync_WhenArrowUpFromNothing_ThenTheLastOptionIsActive()
    {
        var (cut, _) = RenderView();
        Open(cut);

        cut.Find("input[role=combobox]").KeyDown("ArrowUp");

        Assert.Equal(cut.FindAll("[role=option]")[^1].Id, cut.Find("input[role=combobox]").GetAttribute("aria-activedescendant"));
    }

    [Fact]
    public void PickerKey_WhenEscapeIsPressed_ThenItClosesWithoutChoosingAndFocusGoesToTheButton()
    {
        var (cut, client) = RenderView();
        var asked = client.PagesAskedFor.Count;
        Open(cut);

        cut.Find("[role=dialog]").KeyDown("Escape");

        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Equal("false", cut.Find(".munin-explorer-list-picker__button").GetAttribute("aria-expanded"));
        Assert.Equal(asked, client.PagesAskedFor.Count);
        cut.WaitForAssertion(() => Assert.Equal(Picker(cut).Button.Id, LastFocusedId()));
    }

    [Fact]
    public void ChooseAsync_WhenTheShownListIsChosen_ThenNothingIsReadAgain()
    {
        var (cut, client) = RenderView();
        var asked = client.PagesAskedFor.Count;
        Open(cut);

        cut.FindAll("[role=option]").Single(o => o.GetAttribute("aria-selected") == "true").Click();

        Assert.Empty(cut.FindAll("[role=dialog]"));
        Assert.Equal(asked, client.PagesAskedFor.Count);
    }

    [Fact]
    public void Render_WhenTheReaderIsEnglish_ThenTheWordsAreEnglishAndTheOrderStaysNorwegian()
    {
        var (cut, _) = RenderView(language: "en");
        Open(cut);

        Assert.Equal("9 lists, sorted A–Z", Status(cut));
        Assert.Equal("Search your lists", cut.Find("[role=dialog] label").FirstChild!.TextContent.Trim());
        Assert.Equal(["Zeta", "Øre", "Åsane"], OptionNames(cut).TakeLast(3));
    }

    // Focus is the keyboard reader's only way in and out of the panel: into the search field on opening, back to the
    // button on a choice; closing from the button puts focus back on the button.
    [Fact]
    public void Toggle_WhenOpenedAndAListIsChosen_ThenFocusGoesToTheSearchFieldAndThenBackToTheButton()
    {
        var (cut, _) = RenderView();
        Open(cut);
        cut.WaitForAssertion(() => Assert.Equal(Picker(cut).SearchField.Id, LastFocusedId()));

        cut.FindAll("[role=option]")[1].Click();

        cut.WaitForAssertion(() => Assert.Equal(Picker(cut).Button.Id, LastFocusedId()));
        var focused = FocusCalls();
        Open(cut);
        Open(cut);
        // Once to the search field and once back to the button that closed it; the choice's own move is not repeated.
        Assert.Equal(focused + 2, FocusCalls());
    }

    // Making a list folds the create form the reader stands in; focus goes to the control naming the list, which with
    // the picker drawn is its button and not the select it replaced.
    [Fact]
    public void VariableListView_WhenAListIsCreatedWithThePickerDrawn_ThenFocusGoesToThePickerButton()
    {
        var (cut, client) = RenderView();
        client.Creates = true;

        cut.Find("button[id^='munin-explorer-create-toggle-']").Click();
        cut.Find("input[id^='munin-explorer-new-list-']").Change("Ny liste");
        cut.Find("form.munin-explorer-list-create").Submit();

        cut.WaitForAssertion(() => Assert.Equal(Picker(cut).Button.Id, LastFocusedId()));
    }

    // The eighth list swaps the select for the picker in the same render that should take focus; focus must find the
    // picker's button, not the select that is gone.
    [Fact]
    public void VariableListView_WhenTheEighthListIsCreated_ThenThePickerReplacesTheSelectAndTakesFocus()
    {
        var (cut, client) = RenderView(count: ListPicker.Threshold - 1);
        client.Creates = true;
        Assert.Empty(cut.FindAll(".munin-explorer-list-picker"));

        cut.Find("button[id^='munin-explorer-create-toggle-']").Click();
        cut.Find("input[id^='munin-explorer-new-list-']").Change("Ny liste");
        cut.Find("form.munin-explorer-list-create").Submit();

        cut.WaitForAssertion(() => Assert.Equal(Picker(cut).Button.Id, LastFocusedId()));
    }

    // Focus moving between the picker's own controls passes through no man's land; only focus that stays out closes it.
    [Fact]
    public void FocusOutAsync_WhenFocusLeavesThePicker_ThenThePanelClosesButNotWhenItMovesInside()
    {
        var (cut, _) = RenderView();
        Open(cut);
        var search = cut.Find("input[role=combobox]");
        var radio = cut.FindAll("input[type=radio]")[1];

        search.FocusOut();
        radio.FocusIn();
        Thread.Sleep(ListPicker.FocusLeaveGrace * 3);
        Assert.Single(cut.FindAll("[role=dialog]"));

        var focused = FocusCalls();
        cut.Find("input[role=combobox]").FocusOut();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role=dialog]")));
        Assert.Equal("false", cut.Find(".munin-explorer-list-picker__button").GetAttribute("aria-expanded"));
        // The reader put focus somewhere else; pulling it back to the button would undo their move.
        Assert.Equal(focused, FocusCalls());
    }

    // A press on the panel's own text, its heading or status, takes no focus unless the panel can hold it; the browser
    // then sends focus to the page and the press reads as leaving.
    [Fact]
    public void FocusOutAsync_WhenTheReaderPressesThePanelItself_ThenFocusStaysInsideAndThePanelStaysOpen()
    {
        var (cut, _) = RenderView();
        Open(cut);
        var search = cut.Find("input[role=combobox]");
        var panel = cut.Find("[role=dialog]");

        Assert.Equal("-1", panel.GetAttribute("tabindex"));
        search.FocusOut();
        panel.FocusIn();
        Thread.Sleep(ListPicker.FocusLeaveGrace * 3);
        Assert.Single(cut.FindAll("[role=dialog]"));
    }

    // A window or tab switch, or a press on the button in Safari, sends a focusout no focusin follows; the module tells
    // them from the reader leaving, so the panel and what was typed stay.
    [Fact]
    public void FocusOutAsync_WhenTheModuleSaysFocusStays_ThenThePanelStaysOpenWithWhatWasTyped()
    {
        var module = PlanExplorerModule();
        var asked = module.Setup<bool>("focusStays", _ => true);
        asked.SetResult(true);
        var (cut, _) = RenderView();
        Open(cut);
        cut.Find("input[role=combobox]").Input("hjerte");

        cut.Find(".munin-explorer-list-picker").FocusOut();
        Thread.Sleep(ListPicker.FocusLeaveGrace * 3);

        Assert.Single(cut.FindAll("[role=dialog]"));
        Assert.Equal(["Hjerte og kar", "Hjerteinfarkt"], OptionNames(cut));
        var call = Assert.Single(module.Invocations["focusStays"]);
        Assert.Equal(cut.Find(".munin-explorer-list-picker").Id, call.Arguments[0]);
        Assert.Equal(cut.Find(".munin-explorer-list-picker__button").Id, call.Arguments[1]);
    }

    // The module's answer comes after the grace; a panel the reader closed and opened again meanwhile is not the one it
    // was asked about, and a «no» for the old one must not close it.
    [Fact]
    public async Task FocusOutAsync_WhenTheAnswerComesAfterThePanelWasOpenedAgain_ThenItStaysOpen()
    {
        var module = PlanExplorerModule();
        var answer = module.Setup<bool>("focusStays", _ => true);
        var (cut, _) = RenderView();
        Open(cut);

        cut.Find(".munin-explorer-list-picker").FocusOut();
        await AskedAsync(module, "focusStays");
        Open(cut);
        Open(cut);
        await cut.InvokeAsync(() => answer.SetResult(false));
        await Task.Delay(ListPicker.FocusLeaveGrace);

        Assert.Single(cut.FindAll("[role=dialog]"));
    }

    // Focus came back inside while the answer was out: the reader never left, whatever the answer says.
    [Fact]
    public async Task FocusOutAsync_WhenFocusComesBackWhileTheAnswerIsOut_ThenItStaysOpen()
    {
        var module = PlanExplorerModule();
        var answer = module.Setup<bool>("focusStays", _ => true);
        var (cut, _) = RenderView();
        Open(cut);

        cut.Find(".munin-explorer-list-picker").FocusOut();
        await AskedAsync(module, "focusStays");
        cut.Find("input[role=combobox]").FocusIn();
        await cut.InvokeAsync(() => answer.SetResult(false));
        await Task.Delay(ListPicker.FocusLeaveGrace);

        Assert.Single(cut.FindAll("[role=dialog]"));
    }

    // In Safari the press on the button left focus on nothing, so closing puts it back on the button.
    [Fact]
    public void Toggle_WhenTheButtonClosesThePanel_ThenFocusGoesToTheButton()
    {
        var (cut, _) = RenderView();
        Open(cut);
        cut.WaitForAssertion(() => Assert.Equal(Picker(cut).SearchField.Id, LastFocusedId()));

        Open(cut);

        Assert.Empty(cut.FindAll("[role=dialog]"));
        cut.WaitForAssertion(() => Assert.Equal(Picker(cut).Button.Id, LastFocusedId()));
    }

    // The header is the phone sheet's alone: the module shows it there, and no host rule may show it elsewhere.
    [Fact]
    public void Toggle_WhenThePanelOpens_ThenItsSheetHeaderIsHiddenInlineUntilTheScriptShowsIt()
    {
        var (cut, _) = RenderView();
        Open(cut);

        var head = cut.Find(".munin-explorer-list-picker__panel > .munin-explorer-list-picker__sheet-head");
        Assert.True(head.HasAttribute("hidden"));
        Assert.Contains("display: none", head.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Equal("Lukk", AccessibleName.Of(head.QuerySelector(".munin-explorer-list-picker__close")!));
    }

    [Fact]
    public void Close_WhenTheSheetsCloseButtonIsPressed_ThenThePanelClosesAndFocusGoesToTheButton()
    {
        var (cut, _) = RenderView();
        Open(cut);

        cut.Find(".munin-explorer-list-picker__close").Click();

        Assert.Empty(cut.FindAll("[role=dialog]"));
        cut.WaitForAssertion(() => Assert.Equal(Picker(cut).Button.Id, LastFocusedId()));
    }

    // Shift+Tab from the search field lands on the button, which sits outside the panel.
    [Fact]
    public void PickerKey_WhenEscapeIsPressedOnTheButton_ThenThePanelCloses()
    {
        var (cut, _) = RenderView();
        Open(cut);

        cut.Find(".munin-explorer-list-picker__button").KeyDown("Escape");

        Assert.Empty(cut.FindAll("[role=dialog]"));
    }

    // The approved design marks what matched; the option's name must still read as the whole list name, the mark adding
    // no words and no break, and a name's own markup characters stay text.
    [Theory]
    [InlineData("hjertes", "Hjertesvikt, oppfølging", "Hjertes", "Hjertesvikt, oppfølging")]
    [InlineData("t, o", "Hjertesvikt, oppfølging", "t, o", "Hjertesvikt, oppfølging")]
    [InlineData("<b>", "Liste <b>fet</b> & co", "<b>", "Liste <b>fet</b> & co")]
    [InlineData("åre", "Lungeåreforkalkning", "åre", "Lungeåreforkalkning")]
    [InlineData("Ha", "Haaland-studien, oppfølging", "Ha", "Haaland-studien, oppfølging")]
    [InlineData("aa", "Aasen-kohorten", "Aa", "Aasen-kohorten")]
    [InlineData("å", "Åsane-utvalget", "Å", "Åsane-utvalget")]
    [InlineData("A\u030Asa", "Åsane-utvalget", "Åsa", "Åsane-utvalget")]
    public void Search_WhenANameMatches_ThenTheMatchIsMarkedAndTheOptionIsNamedByTheWholeName(
        string typed, string name, string marked, string optionName)
    {
        var lists = MakeLists(9);
        lists[0] = new VariableList { Id = lists[0].Id, Name = name, CreatedAt = lists[0].CreatedAt, VariableCount = 1 };
        var (cut, _) = RenderView(lists: lists);
        Open(cut);

        cut.Find("input[role=combobox]").Input(typed);

        // An option is named from its content, so the name span's text, the mark's included, is what is read out first.
        var option = cut.FindAll("[role=option]").Single(o => o.QuerySelector("span")!.TextContent == optionName);
        Assert.Equal(marked, option.QuerySelector("mark")!.TextContent);
        Assert.StartsWith(optionName, option.TextContent.TrimStart(), StringComparison.Ordinal);
        Assert.DoesNotContain("<b>fet", option.InnerHtml, StringComparison.Ordinal);
    }

    [Fact]
    public void Search_WhenTheInvariantMatchFindsNorwegianNames_ThenTheyStandInTheNorwegianOrder()
    {
        // The search matches in the invariant culture, the sort stays Norwegian: Ø and Å after Z, and «Aa» read as «Å».
        var lists = MakeLists(9);
        string[] names = ["Åsane", "Zalto", "Aasen", "Ørsta", "Bra"];
        for (var i = 0; i < names.Length; i++)
        {
            lists[i] = new VariableList { Id = lists[i].Id, Name = names[i], CreatedAt = lists[i].CreatedAt, VariableCount = 1 };
        }
        var (cut, _) = RenderView(lists: lists);
        Open(cut);

        cut.Find("input[role=combobox]").Input("a");

        Assert.Equal(["Bra", "Zalto", "Ørsta", "Åsane", "Aasen"], OptionNames(cut).Where(names.Contains));
    }

    [Fact]
    public void Toggle_WhenNothingIsTyped_ThenNoNameIsMarked()
    {
        var (cut, _) = RenderView();
        Open(cut);

        Assert.Empty(cut.FindAll("[role=option] mark"));
    }

    // Regression guard: a value written from the server on each key's render puts an older value back while the reader
    // is still typing on a Blazor Server circuit, and letters are lost; VariableSearchTest guards its own field the same way.
    [Fact]
    public void Search_WhenTheReaderTypes_ThenTheServerWritesNoValueIntoTheField()
    {
        var (cut, _) = RenderView();
        Open(cut);

        cut.Find("input[role=combobox]").Input("hjerte");

        Assert.Null(cut.Find("input[role=combobox]").GetAttribute("value"));
        Assert.Equal(2, OptionNames(cut).Count);
    }

    // Focus stays in the search field, so the browser does not scroll a listbox to the active option by itself.
    [Fact]
    public async Task KeyAsync_WhenTheArrowKeysMove_ThenTheActiveOptionIsScrolledIntoView()
    {
        var module = PlanExplorerModule();
        module.SetupVoid("revealOption", _ => true).SetVoidResult();
        var (cut, _) = RenderView();
        Open(cut);

        cut.Find("input[role=combobox]").KeyDown("ArrowUp");

        var last = cut.FindAll("[role=option]")[^1].Id;
        await RevealedAsync(module, last, 0);
    }

    [Fact]
    public void Toggle_WhenTheStoredChoicesHaveNotAnswered_ThenFocusIsAlreadyInTheSearchField()
    {
        var module = PlanExplorerModule();
        module.Setup<string?>("readPreference", ListPicker.SortKey);
        module.Setup<string?>("readPreference", ListPicker.RecentKey);
        var (cut, _) = RenderView();

        Open(cut);

        cut.WaitForAssertion(() => Assert.Equal(Picker(cut).SearchField.Id, LastFocusedId()));
    }

    [Fact]
    public async Task ReadPreferencesAsync_WhenAnActiveOptionIsRestoredAfterTheRead_ThenItIsScrolledIntoView()
    {
        var module = PlanExplorerModule();
        module.SetupVoid("revealOption", _ => true).SetVoidResult();
        var lists = MakeLists(9);
        var storedSort = module.Setup<string?>("readPreference", ListPicker.SortKey);
        var storedRecent = module.Setup<string?>("readPreference", ListPicker.RecentKey);
        var (cut, _) = RenderView();
        Open(cut);
        cut.Find("input[role=combobox]").KeyDown("ArrowDown");
        var active = cut.Find("input[role=combobox]").GetAttribute("aria-activedescendant");
        var before = module.Invocations["revealOption"].Count;

        await cut.InvokeAsync(() => storedSort.SetResult("created"));
        await cut.InvokeAsync(() => storedRecent.SetResult($"{lists[2].Id:N}"));

        // The active list moved into «Nylig brukt»; it is that option that is revealed.
        await RevealedAsync(module, AsRecent(active!), before);
    }

    [Fact]
    public void Search_WhenOnlySpacesAreTyped_ThenItIsNotASearch()
    {
        var module = PlanExplorerModule();
        module.Setup<string?>("readPreference", ListPicker.RecentKey).SetResult($"{MakeLists(9)[2].Id:N}");
        var (cut, _) = RenderView();
        Open(cut);
        cut.WaitForAssertion(() => Assert.Equal("Nylig brukt", cut.Find(".munin-explorer-list-picker__heading").TextContent));

        cut.Find("input[role=combobox]").Input("   ");

        Assert.Equal("Nylig brukt", cut.Find(".munin-explorer-list-picker__heading").TextContent);
        Assert.Equal("9 lister, sortert A–Å", Status(cut));
    }

    [Fact]
    public void Search_WhenTyped_ThenTheListHeadingSaysTheyAreMatchesNotAllLists()
    {
        var (cut, _) = RenderView();
        Open(cut);

        cut.Find("input[role=combobox]").Input("hjerte");

        Assert.Equal("Treff", cut.Find(".munin-explorer-list-picker__heading").TextContent);
    }

    // The stored choices arrive two round trips after the panel opens; a press meanwhile is the reader's newer word.
    [Fact]
    public async Task ReadPreferencesAsync_WhenTheReaderChoosesASortBeforeTheReadAnswers_ThenTheStoredSortDoesNotUndoIt()
    {
        var module = PlanExplorerModule();
        module.SetupVoid("writePreference", _ => true).SetVoidResult();
        var stored = module.Setup<string?>("readPreference", ListPicker.SortKey);
        var (cut, _) = RenderView();
        Open(cut);

        cut.FindAll("input[type=radio]")[0].Change(true);
        await cut.InvokeAsync(() => stored.SetResult("created"));

        cut.WaitForAssertion(() => Assert.Equal("9 lister, sortert A–Å", Status(cut)));
    }

    // Only a sort choice is the reader's word on the sort: an arrow key, a search or closing the panel before the reads
    // answer must not cost the stored sort and the last choices.
    [Fact]
    public async Task ReadPreferencesAsync_WhenTheReaderMovesTheActiveOptionBeforeTheReadAnswers_ThenTheStoredChoicesStillApply()
    {
        var module = PlanExplorerModule();
        var lists = MakeLists(9);
        var storedSort = module.Setup<string?>("readPreference", ListPicker.SortKey);
        var storedRecent = module.Setup<string?>("readPreference", ListPicker.RecentKey);
        var (cut, _) = RenderView();
        Open(cut);
        var search = cut.Find("input[role=combobox]");

        search.KeyDown("ArrowDown");
        var active = search.GetAttribute("aria-activedescendant");
        await cut.InvokeAsync(() => storedSort.SetResult("created"));
        await cut.InvokeAsync(() => storedRecent.SetResult($"{lists[2].Id:N}"));

        cut.WaitForAssertion(() => Assert.Equal("9 lister, sortert nyeste først", Status(cut)));
        Assert.Equal("Nylig brukt", cut.Find(".munin-explorer-list-picker__heading").TextContent);
        // The read moved the active list into «Nylig brukt», drawn there only, so it stays active under that option's id.
        Assert.Equal(AsRecent(active!), cut.Find("input[role=combobox]").GetAttribute("aria-activedescendant"));
    }

    [Fact]
    public async Task ReadPreferencesAsync_WhenThePanelClosesBeforeTheReadAnswers_ThenTheStoredChoicesAreThereOnReopening()
    {
        var module = PlanExplorerModule();
        var lists = MakeLists(9);
        var storedSort = module.Setup<string?>("readPreference", ListPicker.SortKey);
        var storedRecent = module.Setup<string?>("readPreference", ListPicker.RecentKey);
        var (cut, _) = RenderView();
        Open(cut);

        cut.Find("[role=dialog]").KeyDown("Escape");
        await cut.InvokeAsync(() => storedSort.SetResult("created"));
        await cut.InvokeAsync(() => storedRecent.SetResult($"{lists[2].Id:N}"));
        Open(cut);

        cut.WaitForAssertion(() => Assert.Equal("9 lister, sortert nyeste først", Status(cut)));
        Assert.Equal("Nylig brukt", cut.Find(".munin-explorer-list-picker__heading").TextContent);
    }

    [Fact]
    public async Task ReadPreferencesAsync_WhenAChoiceMeetsThreeStoredOnes_ThenOnlyThreeAreKeptWithTheChoiceFirst()
    {
        var module = PlanExplorerModule();
        module.SetupVoid("writePreference", _ => true).SetVoidResult();
        var lists = MakeLists(9);
        module.Setup<string?>("readPreference", ListPicker.SortKey).SetResult(null);
        var storedRecent = module.Setup<string?>("readPreference", ListPicker.RecentKey);
        var (cut, _) = RenderView();
        Open(cut);
        var chosen = lists.Single(l => l.Name == OptionNames(cut)[4]);

        cut.FindAll("[role=option]")[4].Click();
        await cut.InvokeAsync(() => storedRecent.SetResult($"{lists[1].Id:N},{lists[2].Id:N},{lists[3].Id:N}"));

        var expected = $"{chosen.Id:N},{lists[1].Id:N},{lists[2].Id:N}";
        await WrittenAsync(module, ListPicker.RecentKey, expected);
    }

    // A choice made before the stored ones arrive goes first, and the stored ones are kept behind it, not overwritten.
    [Fact]
    public async Task ReadPreferencesAsync_WhenAListIsChosenBeforeTheReadAnswers_ThenTheStoredChoicesFollowItAndAreKept()
    {
        var module = PlanExplorerModule();
        module.SetupVoid("writePreference", _ => true).SetVoidResult();
        var lists = MakeLists(9);
        var storedSort = module.Setup<string?>("readPreference", ListPicker.SortKey);
        var storedRecent = module.Setup<string?>("readPreference", ListPicker.RecentKey);
        var (cut, _) = RenderView();
        Open(cut);
        var chosenName = OptionNames(cut)[3];
        var chosen = lists.Single(l => l.Name == chosenName);

        cut.FindAll("[role=option]")[3].Click();
        await Task.Delay(50);
        Assert.DoesNotContain(module.Invocations["writePreference"], call => Equals(call.Arguments[0], ListPicker.RecentKey));
        await cut.InvokeAsync(() => storedSort.SetResult(null));
        await cut.InvokeAsync(() => storedRecent.SetResult($"{lists[2].Id:N},{chosen.Id:N}"));

        var expected = $"{chosen.Id:N},{lists[2].Id:N}";
        await WrittenAsync(module, ListPicker.RecentKey, expected);
        Open(cut);
        Assert.Equal([chosen.Name, lists[2].Name], OptionNames(cut).Take(2));
    }

    // The stored ids outlive a sign-out, so the next reader in the browser can hold the last one's: none may be drawn.
    [Fact]
    public void ReadPreferencesAsync_WhenTheBrowserHoldsAnotherReadersListIds_ThenOnlyThisReadersOwnListIsShown()
    {
        var module = PlanExplorerModule();
        var lists = MakeLists(9);
        var (stranger, other) = (Guid.NewGuid(), Guid.NewGuid());
        module.Setup<string?>("readPreference", ListPicker.SortKey).SetResult(null);
        module.Setup<string?>("readPreference", ListPicker.RecentKey).SetResult($"{stranger:N},{lists[2].Id:N},{other:N}");
        var (cut, _) = RenderView();
        Open(cut);

        cut.WaitForAssertion(() => Assert.Equal("Nylig brukt", cut.Find(".munin-explorer-list-picker__heading").TextContent));
        Assert.Equal(lists[2].Name, OptionNames(cut)[0]);
        Assert.Equal(lists.Count, OptionNames(cut).Count);
        Assert.DoesNotContain($"{stranger:N}", cut.Markup);
        Assert.DoesNotContain($"{stranger}", cut.Markup);
        Assert.DoesNotContain($"{other}", cut.Markup);
    }

    // The README promises the key holds the last choices whoever was signed in: a choice keeps another reader's ids.
    [Fact]
    public async Task ChooseAsync_WhenAnotherReadersIdsAreStored_ThenTheChoiceGoesFirstAndTheirsAreKept()
    {
        var module = PlanExplorerModule();
        module.SetupVoid("writePreference", _ => true).SetVoidResult();
        var lists = MakeLists(9);
        var stranger = Guid.NewGuid();
        module.Setup<string?>("readPreference", ListPicker.SortKey).SetResult(null);
        module.Setup<string?>("readPreference", ListPicker.RecentKey).SetResult($"{stranger:N},{lists[2].Id:N}");
        var (cut, _) = RenderView();
        Open(cut);
        cut.WaitForAssertion(() => Assert.Equal("Nylig brukt", cut.Find(".munin-explorer-list-picker__heading").TextContent));

        var chosen = lists.Single(l => l.Name == OptionNames(cut)[3]);
        cut.FindAll("[role=option]")[3].Click();

        await WrittenAsync(module, ListPicker.RecentKey, $"{chosen.Id:N},{stranger:N},{lists[2].Id:N}");
    }

    // The merge writes another reader's ids back as they were, and they can push this reader's own out of the three.
    [Fact]
    public async Task ReadPreferencesAsync_WhenAListIsChosenBeforeAnotherReadersIdsAreRead_ThenOnlyTheChoiceIsShownAndTheirIdsAreKept()
    {
        var module = PlanExplorerModule();
        module.SetupVoid("writePreference", _ => true).SetVoidResult();
        var lists = MakeLists(9);
        var (stranger, other) = (Guid.NewGuid(), Guid.NewGuid());
        var storedSort = module.Setup<string?>("readPreference", ListPicker.SortKey);
        var storedRecent = module.Setup<string?>("readPreference", ListPicker.RecentKey);
        var (cut, _) = RenderView();
        Open(cut);
        var chosen = lists.Single(l => l.Name == OptionNames(cut)[3]);

        cut.FindAll("[role=option]")[3].Click();
        await cut.InvokeAsync(() => storedSort.SetResult(null));
        await cut.InvokeAsync(() => storedRecent.SetResult($"{stranger:N},{other:N},{lists[2].Id:N}"));

        await WrittenAsync(module, ListPicker.RecentKey, $"{chosen.Id:N},{stranger:N},{other:N}");
        Open(cut);
        Assert.Equal("Nylig brukt", cut.Find(".munin-explorer-list-picker__heading").TextContent);
        Assert.Equal(chosen.Name, OptionNames(cut)[0]);
        Assert.Equal(lists.Count, OptionNames(cut).Count);
        Assert.DoesNotContain($"{stranger}", cut.Markup);
        Assert.DoesNotContain($"{other}", cut.Markup);
    }

    // The approved canvas: a search keeps «Nylig brukt» with the recent lists that match, and each list is drawn once.
    [Fact]
    public void Search_WhenARecentListMatches_ThenItStaysUnderNyligBruktAndIsNotDrawnAgain()
    {
        var module = PlanExplorerModule();
        var lists = MakeLists(9);
        module.Setup<string?>("readPreference", ListPicker.RecentKey).SetResult($"{lists[3].Id:N},{lists[0].Id:N}");
        var (cut, _) = RenderView();
        Open(cut);
        cut.WaitForAssertion(() => Assert.Equal("Nylig brukt", cut.Find(".munin-explorer-list-picker__heading").TextContent));

        cut.Find("input[role=combobox]").Input("hjerte");

        Assert.Equal(["Nylig brukt", "Treff"], cut.FindAll(".munin-explorer-list-picker__heading").Select(h => h.TextContent));
        Assert.Equal(["Hjerteinfarkt", "Hjerte og kar"], OptionNames(cut));
        Assert.Equal("2 av 9 lister passer", Status(cut));
    }

    [Fact]
    public void Render_WhenTheShownListIsRecent_ThenItIsDrawnOnceAndMarkedThere()
    {
        var module = PlanExplorerModule();
        var lists = MakeLists(9);
        module.Setup<string?>("readPreference", ListPicker.RecentKey).SetResult($"{lists[0].Id:N}");
        var (cut, _) = RenderView();
        Open(cut);
        cut.WaitForAssertion(() => Assert.Equal("Nylig brukt", cut.Find(".munin-explorer-list-picker__heading").TextContent));

        Assert.Equal(9, OptionNames(cut).Count);
        Assert.Single(OptionNames(cut), name => name == lists[0].Name);
        var selected = Assert.Single(cut.FindAll("[role=option][aria-selected=true]"));
        Assert.Contains("-recent-", selected.Id, StringComparison.Ordinal);
    }

    private const string Focus = "Blazor._internal.domWrapper.focus";

    private int FocusCalls() => JSInterop.Invocations[Focus].Count;

    private string? LastFocusedId() =>
        JSInterop.Invocations[Focus] is { Count: > 0 } calls && calls[^1].Arguments[0] is Microsoft.AspNetCore.Components.ElementReference reference
            ? reference.Id
            : null;

    private static ListPicker Picker(IRenderedComponent<VariableListView> cut) => cut.FindComponent<ListPicker>().Instance;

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
