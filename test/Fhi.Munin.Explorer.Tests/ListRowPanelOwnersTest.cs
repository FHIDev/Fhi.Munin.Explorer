using System.Text.Json;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>The open row of an own list leads on to its kilde, datasamling and variabelgrupper (ADO 121586).</summary>
public class ListRowPanelOwnersTest : ExplorerTestContext
{
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid KildeId = new("cccccccc-0000-0000-0000-000000000001");
    private static readonly Guid DatasamlingId = new("dddddddd-0000-0000-0000-000000000001");
    private static readonly Guid GroupId = new("eeeeeeee-0000-0000-0000-000000000001");
    private static readonly Guid OtherListId = new("22222222-2222-2222-2222-222222222222");

    private static readonly VariableListItem Age = new()
    {
        VariableId = new Guid("aaaaaaaa-0000-0000-0000-000000000002"),
        VariableName = "Alder",
        VariableCode = "V_HKR.ALDER",
    };

    private sealed class OwnersClient : EmptyMuninExplorerClient
    {
        public bool WithOwners { get; init; } = true;

        public Guid? DelkildeOnTheVariable { get; init; }

        public bool DelkildeServed { get; set; }

        public bool DelkildeFails { get; set; }

        public List<Guid> DelkilderAskedFor { get; } = [];

        public override Task<DelkildeDetail?> GetDelkildeAsync(Guid id, CancellationToken cancellationToken = default)
        {
            DelkilderAskedFor.Add(id);

            if (DelkildeFails)
            {
                throw new HttpRequestException("nede");
            }

            return Task.FromResult(DelkildeServed
                ? new DelkildeDetail { Id = id, Code = "K_HKR.W1", PreferredTerm = "Wave 1", ParentKildeId = KildeId }
                : null);
        }

        public List<Guid> KilderAskedFor { get; } = [];

        public List<Guid> DatasamlingerAskedFor { get; } = [];

        public List<(string? Search, VariableFilter? Filter)> Searches { get; } = [];

        public bool TwoLists { get; init; }

        public bool ShownListDeleted { get; set; }

        /// <summary>Holds the kilde answer until the test releases it.</summary>
        public TaskCompletionSource? KildeGate { get; init; }

        /// <summary>Holds the first search until the test releases it, as the explorer's opening fetch.</summary>
        public TaskCompletionSource? FirstSearchGate { get; init; }

        /// <summary>Holds the first search for «feber».</summary>
        public TaskCompletionSource? FeberGate { get; set; }

        /// <summary>Holds the search a pressed group starts.</summary>
        public TaskCompletionSource? GroupSearchGate { get; init; }

        public bool GroupSearchFails { get; set; }

        public IReadOnlyList<ConditionField> ConditionFields { get; init; } = [];

        public override Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ConditionFields);

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(ShownListDeleted
                ? [new VariableList { Id = OtherListId, Name = "Kopien", VariableCount = 1 }]
                : TwoLists
                ? [new VariableList { Id = ListId, Name = "Hjertelista", VariableCount = 1 },
                   new VariableList { Id = OtherListId, Name = "Kopien", VariableCount = 1 }]
                : [new VariableList { Id = ListId, Name = "Hjertelista", VariableCount = 1 }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [Age],
                TotalCount = 1,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail
            {
                Id = id,
                Code = "V_HKR.ALDER",
                PreferredTerm = "Alder",
                Description = "Om alder.",
                KildeId = WithOwners ? KildeId : Guid.Empty,
                KildeName = "Hjerte- og karregisteret",
                DatasamlingId = WithOwners ? DatasamlingId : null,
                DatasamlingName = "Alle variabler",
                DelkildeId = DelkildeOnTheVariable,
                AllVariabelgrupper = [new VariabelgruppeReference { Id = GroupId, Name = "Demografi" }],
            });

        public override async Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default)
        {
            KilderAskedFor.Add(id);

            if (KildeGate is { } gate)
            {
                await gate.Task;
            }

            return new KildeDetail { Id = id, Code = "K_HKR", PreferredTerm = "Hjerte- og karregisteret" };
        }

        public override Task<DatasamlingDetail?> GetDatasamlingAsync(Guid id, CancellationToken cancellationToken = default)
        {
            DatasamlingerAskedFor.Add(id);
            return Task.FromResult<DatasamlingDetail?>(new DatasamlingDetail
            {
                Id = id,
                Code = "D_HKR",
                PreferredTerm = "Alle variabler",
                ParentKildeId = KildeId,
            });
        }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Searches.Add((search, filter));

            if (GroupSearchFails && filter?.VariabelgruppeIds.Count > 0)
            {
                throw new HttpRequestException("nede");
            }
            var empty = new Page<VariableSummary> { Items = [], TotalCount = 0, PageNumber = 1, Size = pageSize, TotalPages = 0 };

            if (search == "feber" && FeberGate is { } feber)
            {
                FeberGate = null;
                return feber.Task.ContinueWith(_ => empty, TaskScheduler.Default);
            }

            if (search is null && filter is { VariabelgruppeIds.Count: > 0 } && GroupSearchGate is { } group)
            {
                return group.Task.ContinueWith(_ => empty, TaskScheduler.Default);
            }

            return Searches.Count == 1 && FirstSearchGate is { } gate
                ? gate.Task.ContinueWith(_ => empty, TaskScheduler.Default)
                : Task.FromResult(empty);
        }
    }

    private IRenderedComponent<VariableListView> OpenRow(OwnersClient client)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();

        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForElement("th[scope=row] button").Click();
        cut.WaitForElement("[role=region][id^='munin-explorer-list-panel-']");

        return cut;
    }

    private static AngleSharp.Dom.IElement GroupButton(IRenderedComponent<VariableExplorer> cut)
    {
        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button"), IsDemografi));
        return cut.FindAll("button").Single(IsDemografi);
    }

    // The accessible name: the hidden "Vis variablene i variabelgruppen" and the group's own name.
    private static bool IsDemografi(AngleSharp.Dom.IElement b) =>
        b.TextContent.Trim() == "Vis variablene i variabelgruppen Demografi"
        && b.QuerySelector(".screenreader-only") is not null
        && b.QuerySelector("span[lang], span:not(.screenreader-only)")?.TextContent == "Demografi";

    private static void Press(IRenderedComponent<VariableListView> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click();

    // Reopening the row is what would bring a view left behind straight back.
    private static void AssertNoViewEvenWhenTheRowIsReopened(IRenderedComponent<VariableListView> cut)
    {
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[id^='munin-explorer-list-source-']")));

        if (!cut.FindAll("[role=region][id^='munin-explorer-list-panel-']").Any())
        {
            cut.WaitForElement("th[scope=row] button").Click();
        }

        cut.WaitForElement("[role=region][id^='munin-explorer-list-panel-']");
        Assert.Empty(cut.FindAll("[id^='munin-explorer-list-source-']"));
    }

    [Fact]
    public void ShowingTheKilde_PutsItInPlaceOfTheList_AndTheWayBackFindsTheRowStillOpen()
    {
        var client = new OwnersClient();
        var cut = OpenRow(client);

        Press(cut, "Vis datakilde");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal([KildeId], client.KilderAskedFor);
            Assert.Contains("Hjerte- og karregisteret", cut.Find("[id^='munin-explorer-list-source-']").TextContent);
            Assert.Empty(cut.FindAll("th[scope=row]"));
            LastFocus().ShouldBeElementReferenceTo(cut.Find("[role=region][id^='munin-explorer-list-source-']"));
        });

        Press(cut, "← Tilbake til variabler");

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[id^='munin-explorer-list-source-']"));
            Assert.Single(cut.FindAll("[role=region][id^='munin-explorer-list-panel-']"));
            LastFocus().ShouldBeElementReferenceTo(cut.FindAll("button").Single(b => b.TextContent.Trim() == "Vis datakilde"));
        });
    }

    private object? LastFocus() => JSInterop.Invocations["Blazor._internal.domWrapper.focus"][^1].Arguments[0];

    private static readonly Guid WaveId = new("ffffffff-0000-0000-0000-000000000001");

    // The list tab offers «Vis delkilde» on the search's terms: the flag on and the page served (Fhi.Metadata-9huq2.74).
    private IRenderedComponent<VariableListView> OpenRowWithDelkilde(OwnersClient client, bool? flag, string language = "nb")
    {
        Services.AddScoped<DelkildePageProbe>();
        if (flag is { } on)
        {
            Services.AddSingleton(new DelkildePageSwitch(on));
        }

        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, language));
        cut.WaitForElement("th[scope=row] button").Click();
        cut.WaitForElement("[role=region][id^='munin-explorer-list-panel-']");

        return cut;
    }

    private static List<string> OwnerButtons(IRenderedComponent<VariableListView> cut) =>
        [.. cut.Find("[role=region][id^='munin-explorer-list-panel-']").QuerySelectorAll("button")
               .Select(button => button.TextContent.Trim())
               .Where(text => text.StartsWith("Vis d", StringComparison.Ordinal) || text.StartsWith("Show d", StringComparison.Ordinal)
                              || text == "Show sub-source")];

    [Theory]
    [InlineData("nb", "Vis datakilde", "Vis delkilde", "Vis datasamling")]
    [InlineData("en", "Show data source", "Show sub-source", "Show data collection")]
    public void Delkilde_WhenTheFlagIsOnAndMuninServesIt_ThenItsButtonStandsBetweenKildeAndDatasamling(
        string language, string kilde, string delkilde, string datasamling)
    {
        var cut = OpenRowWithDelkilde(new OwnersClient { DelkildeOnTheVariable = WaveId, DelkildeServed = true }, true, language);

        cut.WaitForAssertion(() => Assert.Equal([kilde, delkilde, datasamling], OwnerButtons(cut)));
    }

    [Fact]
    public void Delkilde_WhenItsButtonIsPressed_ThenItsPageTakesTheListsPlaceAndBackReturnsToTheButton()
    {
        var cut = OpenRowWithDelkilde(new OwnersClient { DelkildeOnTheVariable = WaveId, DelkildeServed = true }, true);
        cut.WaitForAssertion(() => Assert.Contains("Vis delkilde", OwnerButtons(cut)));

        Press(cut, "Vis delkilde");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Wave 1", cut.Find("[id^='munin-explorer-list-source-']").TextContent);
            Assert.Empty(cut.FindAll("th[scope=row]"));
            LastFocus().ShouldBeElementReferenceTo(cut.Find("[role=region][id^='munin-explorer-list-source-']"));
        });

        Press(cut, "← Tilbake til variabler");

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[id^='munin-explorer-list-source-']"));
            LastFocus().ShouldBeElementReferenceTo(cut.FindAll("button").Single(b => b.TextContent.Trim() == "Vis delkilde"));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public void Delkilde_WhenTheFlagIsOff_ThenThereIsNoButtonAndNoRequest(bool? flag)
    {
        var client = new OwnersClient { DelkildeOnTheVariable = WaveId, DelkildeServed = true };
        var cut = OpenRowWithDelkilde(client, flag);

        Assert.Equal(["Vis datakilde", "Vis datasamling"], OwnerButtons(cut));
        Assert.Empty(client.DelkilderAskedFor);
    }

    [Fact]
    public void Delkilde_WhenTheVariableNamesNone_ThenThereIsNoButtonAndNoRequest()
    {
        var client = new OwnersClient { DelkildeServed = true };
        var cut = OpenRowWithDelkilde(client, true);

        Assert.Equal(["Vis datakilde", "Vis datasamling"], OwnerButtons(cut));
        Assert.Empty(client.DelkilderAskedFor);
    }

    [Fact]
    public void Delkilde_WhenMuninAnswers404_ThenThereIsNoButton()
    {
        var client = new OwnersClient { DelkildeOnTheVariable = WaveId };
        var cut = OpenRowWithDelkilde(client, true);

        cut.WaitForAssertion(() => Assert.Equal([WaveId], client.DelkilderAskedFor));
        cut.Render();
        Assert.Equal(["Vis datakilde", "Vis datasamling"], OwnerButtons(cut));
    }

    [Fact]
    public void Delkilde_WhenTheAskFails_ThenThereIsNoButtonAndTheNextOpeningAsksAgain()
    {
        var client = new OwnersClient { DelkildeOnTheVariable = WaveId, DelkildeServed = true, DelkildeFails = true };
        var cut = OpenRowWithDelkilde(client, true);
        cut.WaitForAssertion(() => Assert.Single(client.DelkilderAskedFor));
        Assert.Equal(["Vis datakilde", "Vis datasamling"], OwnerButtons(cut));

        client.DelkildeFails = false;
        cut.Find("th[scope=row] button").Click();
        cut.WaitForElement("th[scope=row] button").Click();

        cut.WaitForAssertion(() => Assert.Equal(["Vis datakilde", "Vis delkilde", "Vis datasamling"], OwnerButtons(cut)));
        Assert.Equal(2, client.DelkilderAskedFor.Count);
    }

    [Theory]
    [InlineData(false, "Fant ingen detaljer for denne delkilden.")]
    [InlineData(true, "Kunne ikke hente delkilden nå.")]
    public void Delkilde_WhenItsPageCannotBeRead_ThenTheListTabSaysWhy(bool fails, string text)
    {
        var client = new OwnersClient { DelkildeOnTheVariable = WaveId, DelkildeServed = true };
        var cut = OpenRowWithDelkilde(client, true);
        cut.WaitForAssertion(() => Assert.Contains("Vis delkilde", OwnerButtons(cut)));
        client.DelkildeServed = false;
        client.DelkildeFails = fails;

        Press(cut, "Vis delkilde");

        cut.WaitForAssertion(() => Assert.Contains(text, cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void ShowingTheDatasamling_OpensIt_AndItsKildeFromThere()
    {
        var client = new OwnersClient();
        var cut = OpenRow(client);

        Press(cut, "Vis datasamling");
        cut.WaitForAssertion(() => Assert.Equal([DatasamlingId], client.DatasamlingerAskedFor));

        Press(cut, "Vis datakilden");
        cut.WaitForAssertion(() => Assert.Equal([KildeId], client.KilderAskedFor));
    }

    [Fact]
    public void AVariableThatNamesNoOwner_OffersNeitherButton()
    {
        var cut = OpenRow(new OwnersClient { WithOwners = false });

        var labels = cut.FindAll("button").Select(b => b.TextContent.Trim()).ToList();
        Assert.DoesNotContain("Vis datakilde", labels);
        Assert.DoesNotContain("Vis datasamling", labels);
    }

    // Sized to their own text the two share buttons were 129px and 152px, stacked at 320px (Fhi.Metadata-gdl6m).
    [Fact]
    public void ShareButtons_WhenTheHostGivesAnAddress_ThenTheySitInTheOwnerButtonsFixedTracks()
    {
        Services.AddSingleton<IMuninExplorerClient>(new OwnersClient());
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p
            .Add(c => c.IsAuthenticated, true)
            .Add(c => c.VariableHref, item => $"https://helsedata.example/variabler?variabelId={item.VariableId}"));
        cut.WaitForElement("th[scope=row] button").Click();
        cut.WaitForElement("[role=region][id^='munin-explorer-list-panel-']");

        var owner = cut.FindAll("button").Single(b => b.TextContent.Trim() == "Vis datakilde");
        var copy = cut.FindAll("button").Single(b => b.TextContent.Trim() == "Kopier lenke");
        var mail = cut.FindAll("a").Single(a => a.TextContent.Trim() == "Send via e-post");

        Assert.Same(copy.ParentElement, mail.ParentElement);
        Assert.Equal(owner.ParentElement!.GetAttribute("style"), copy.ParentElement!.GetAttribute("style"));
        Assert.Equal(owner.GetAttribute("style"), copy.GetAttribute("style"));
        Assert.Equal(owner.GetAttribute("style"), mail.GetAttribute("style"));
    }

    [Fact]
    public void AListStandingAlone_NamesItsGroupsAsWords()
    {
        var cut = OpenRow(new OwnersClient());

        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("variabelgruppen", StringComparison.Ordinal));
        Assert.Contains("Demografi", cut.Find("[role=region][id^='munin-explorer-list-panel-']").TextContent);
    }

    [Fact]
    public void InTheExplorer_AGroupOpensTheSearchNarrowedToIt_WithNothingElseLeftOver()
    {
        var client = new OwnersClient();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        this.SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/variabler?search=hjerte&kildeIds={KildeId}");

        var cut = Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true));
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click();
        cut.WaitForElement("th[scope=row] button").Click();

        GroupButton(cut).Click();

        cut.WaitForAssertion(() =>
        {
            var (search, filter) = client.Searches[^1];
            Assert.Null(search);
            Assert.Equal(VariableFilter.None with { VariabelgruppeIds = [GroupId] }, filter);
            Assert.Equal("true", cut.FindAll("[role=tab]")
                .Single(t => t.TextContent.Trim() == "Søkeresultat").GetAttribute("aria-selected"));
        });
    }

    // The group replaces every condition, so the avansert søk form left open must not apply them again.
    [Fact]
    public void InTheExplorer_AGroupPressedWithTheFormOpen_LeavesNoConditionForVisTreff()
    {
        var client = new OwnersClient
        {
            ConditionFields = JsonSerializer.Deserialize<IReadOnlyList<ConditionField>>(TestData.Read("vilkar.json"), MuninExplorerClient.Json)!
        };
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        Services.AddSingleton(new AdvancedSearchSwitch(true));
        this.SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/variabler?vilkar=navn%3Ainneholder%3Ablod");

        var cut = Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForElement("button[aria-expanded]");
        cut.FindAll("button[aria-expanded]").First(b => b.TextContent.StartsWith("Avansert søk", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.Equal("blod", cut.Find(".munin-explorer-advanced-search input[type=text]").GetAttribute("value")));
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click();
        cut.WaitForElement("th[scope=row] button").Click();

        GroupButton(cut).Click();
        cut.WaitForAssertion(() => Assert.Equal(VariableFilter.None with { VariabelgruppeIds = [GroupId] }, client.Searches[^1].Filter));
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Vis treff").Click();

        cut.WaitForAssertion(() => Assert.Equal(VariableFilter.None with { VariabelgruppeIds = [GroupId] }, client.Searches[^1].Filter));
    }

    [Fact]
    public async Task SwitchingToAnotherListHoldingTheVariable_TakesTheViewAway()
    {
        var cut = OpenRow(new OwnersClient { TwoLists = true });
        Press(cut, "Vis datakilde");
        cut.WaitForElement("[id^='munin-explorer-list-source-']");

        await cut.InvokeAsync(() => cut.Find("select").Change(OtherListId.ToString()));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[id^='munin-explorer-list-source-']")));

        // And back: the row the view came from is that list's again, but the view is not.
        await cut.InvokeAsync(() => cut.Find("select").Change(ListId.ToString()));
        AssertNoViewEvenWhenTheRowIsReopened(cut);
    }

    [Fact]
    public async Task TheShownListDeletedElsewhere_TakesTheViewAway()
    {
        var client = new OwnersClient { TwoLists = true };
        var cut = OpenRow(client);
        Press(cut, "Vis datakilde");
        cut.WaitForElement("[id^='munin-explorer-list-source-']");

        client.ShownListDeleted = true;
        await cut.InvokeAsync(() => Services.GetRequiredService<VariableListState>().RefreshAsync());

        // No list is shown afterwards, so there is no row to reopen; the view must simply be gone.
        cut.WaitForAssertion(() => Assert.Contains("Mine variabellister", cut.Markup));
        Assert.Empty(cut.FindAll("[id^='munin-explorer-list-source-']"));
    }

    [Fact]
    public void TheWayBack_AfterTheDatasamlingLedOnToItsKilde_FocusesTheButtonThatWasPressed()
    {
        var cut = OpenRow(new OwnersClient());

        Press(cut, "Vis datasamling");
        cut.WaitForAssertion(() => Press(cut, "Vis datakilden"));
        cut.WaitForAssertion(() => Assert.Contains("Hjerte- og karregisteret", cut.Find("[id^='munin-explorer-list-source-']").TextContent));
        Press(cut, "← Tilbake til variabler");

        cut.WaitForAssertion(() =>
            LastFocus().ShouldBeElementReferenceTo(cut.FindAll("button").Single(b => b.TextContent.Trim() == "Vis datasamling")));
    }

    [Fact]
    public async Task AKildeThatArrivesLate_DoesNotTakeOverTheDatasamlingOpenedSince()
    {
        // Continuations inline deliberately - see AnswerStalledCodes in VariableSearchTest.
        var gate = new TaskCompletionSource();
        var client = new OwnersClient { KildeGate = gate };
        var cut = OpenRow(client);

        Press(cut, "Vis datakilde");
        Press(cut, "← Tilbake til variabler");
        Press(cut, "Vis datasamling");
        cut.WaitForAssertion(() => Assert.Equal([DatasamlingId], client.DatasamlingerAskedFor));

        await cut.InvokeAsync(gate.SetResult);

        cut.WaitForAssertion(() =>
            Assert.Contains("Vis datakilden", cut.Find("[id^='munin-explorer-list-source-']").TextContent));
    }

    [Fact]
    public async Task InTheExplorer_AGroupPressedWhileTheSearchIsStillLoading_IsAppliedOnceItLands()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new OwnersClient { FirstSearchGate = gate };
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        // A held clock: the slow-load notice would re-render the buttons from another thread while the search is held.
        Services.AddSingleton<TimeProvider>(new ManualClock());
        this.SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/variabler?search=hjerte");

        // Each found and pressed on the renderer's thread, so no render replaces it in between (Fhi.Metadata-l9l2n.175).
        var cut = Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true));
        await cut.InvokeAsync(() => cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click());
        cut.WaitForElement("th[scope=row] button");
        await cut.InvokeAsync(() => cut.Find("th[scope=row] button").Click());
        GroupButton(cut); // waits until the variabelgruppe button is drawn
        await cut.InvokeAsync(() => cut.FindAll("button").Single(IsDemografi).Click());

        await cut.InvokeAsync(gate.SetResult);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(VariableFilter.None with { VariabelgruppeIds = [GroupId] }, client.Searches[^1].Filter);
            Assert.Null(client.Searches[^1].Search);
        });
    }

    // The last press wins between a held search and a list's group, which clears the search (Fhi.Metadata-8mscz.7).
    [Theory]
    [InlineData("before", null)]
    [InlineData("after", "feber")]
    [InlineData("during", "feber")]
    public async Task InTheExplorer_WhenASearchIsPressedAroundAGroup_ThenItLosesOnlyToALaterGroup(string when, string? last)
    {
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var group = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new OwnersClient { FirstSearchGate = first, GroupSearchGate = group };
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        Services.AddSingleton<TimeProvider>(new ManualClock());
        this.SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/variabler?search=hjerte");

        var cut = Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true));
        Task Search() => cut.InvokeAsync(() =>
        {
            cut.Find(".searchbox__freetext").Change("feber");
            cut.Find("form[role=search]").Submit();
        });

        if (when == "before")
        {
            await Search();
        }

        await cut.InvokeAsync(() => cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click());
        cut.WaitForElement("th[scope=row] button");
        await cut.InvokeAsync(() => cut.Find("th[scope=row] button").Click());
        GroupButton(cut);
        await cut.InvokeAsync(() => cut.FindAll("button").Single(IsDemografi).Click());

        if (when == "after")
        {
            await Search();
        }

        await cut.InvokeAsync(first.SetResult);
        cut.WaitForAssertion(() => Assert.Equal([GroupId], client.Searches[^1].Filter!.VariabelgruppeIds));

        if (when == "during")
        {
            await Search();
        }

        await cut.InvokeAsync(group.SetResult);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(last is null ? 2 : 3, client.Searches.Count);
            Assert.Equal(last, client.Searches[^1].Search);
            Assert.Equal([GroupId], client.Searches[^1].Filter!.VariabelgruppeIds);
            Assert.Equal(last ?? "", cut.Find(".searchbox__freetext").GetAttribute("value") ?? "");
            var address = (string)JSInterop.Invocations["history.replaceState"][^1].Arguments[2]!;
            Assert.Equal(last is not null, address.Contains("search=feber", StringComparison.Ordinal));
        });
    }

    // The same term again, with its own search still out and with it long finished while the group's fetch is out.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InTheExplorer_WhenTheSameTermIsPressedAfterAGroup_ThenItRunsWithTheGroup(bool searchStillOut)
    {
        var feber = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var group = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new OwnersClient { FeberGate = searchStillOut ? feber : null, GroupSearchGate = group };
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        Services.AddSingleton<TimeProvider>(new ManualClock());
        this.SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/variabler");

        var cut = Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true));
        Task Search() => cut.InvokeAsync(() =>
        {
            cut.Find(".searchbox__freetext").Change("feber");
            cut.Find("form[role=search]").Submit();
        });

        await Search();
        await cut.InvokeAsync(() => cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click());
        cut.WaitForElement("th[scope=row] button");
        await cut.InvokeAsync(() => cut.Find("th[scope=row] button").Click());
        GroupButton(cut);
        await cut.InvokeAsync(() => cut.FindAll("button").Single(IsDemografi).Click());
        await Search();
        await cut.InvokeAsync(feber.SetResult);
        await cut.InvokeAsync(group.SetResult);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("feber", client.Searches[^1].Search);
            Assert.Equal([GroupId], client.Searches[^1].Filter!.VariabelgruppeIds);
            Assert.Equal("feber", cut.Find(".searchbox__freetext").GetAttribute("value"));
        });
    }

    [Fact]
    public void InTheExplorer_AGroupPressedAgain_EmptiesTextTypedButNeverSearched()
    {
        var client = new OwnersClient();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        this.SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/variabler");

        var cut = Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true));
        void PressGroup()
        {
            cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click();
            if (!cut.FindAll("[role=region][id^='munin-explorer-list-panel-']").Any())
            {
                cut.WaitForElement("th[scope=row] button").Click();
            }

            GroupButton(cut).Click();
        }

        PressGroup();
        cut.WaitForAssertion(() => Assert.Equal([GroupId], client.Searches[^1].Filter!.VariabelgruppeIds));
        cut.Find("input.searchbox__freetext").Change("halvskrevet");

        PressGroup();

        cut.WaitForAssertion(() => Assert.Equal("", cut.Find("input.searchbox__freetext").GetAttribute("value") ?? ""));
    }

    [Fact]
    public void SigningOutAndBackIn_DoesNotBringTheViewBack()
    {
        var cut = OpenRow(new OwnersClient());
        Press(cut, "Vis datakilde");
        cut.WaitForElement("[id^='munin-explorer-list-source-']");

        cut.Render(p => p.Add(c => c.IsAuthenticated, false));
        cut.Render(p => p.Add(c => c.IsAuthenticated, true));

        AssertNoViewEvenWhenTheRowIsReopened(cut);
    }
    [Fact]
    public void InTheExplorer_AGroupWhoseSearchFails_LeavesUnsubmittedTextOutOfTheAddress()
    {
        Services.AddSingleton<IMuninExplorerClient>(new OwnersClient { GroupSearchFails = true });
        Services.AddScoped<VariableListState>();
        this.SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/variabler?search=hjerte");

        var cut = Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true));
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click();
        cut.WaitForElement("th[scope=row] button").Click();

        // Typed once the opening search has landed, so the address's own term cannot overwrite it.
        GroupButton(cut);
        cut.Find("input.searchbox__freetext").Change("halvskrevet");
        GroupButton(cut).Click();

        // The explorer writes its address with history.replaceState, after each render.
        cut.WaitForAssertion(() =>
        {
            var written = (string)JSInterop.Invocations["history.replaceState"][^1].Arguments[2]!;
            Assert.Contains("search=hjerte", written);
            Assert.DoesNotContain("halvskrevet", written);
        });
    }

    // A retried group clears the search as the first press would have (Fhi.Metadata-8mscz.10).
    [Fact]
    public void InTheExplorer_AGroupWhoseSearchFailedAndIsRetried_LeavesTheOldSearchInNeitherTheBoxNorTheAddress()
    {
        var client = new OwnersClient { GroupSearchFails = true };
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        this.SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo("/variabler?search=hjerte");

        var cut = Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true));
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click();
        cut.WaitForElement("th[scope=row] button").Click();
        GroupButton(cut).Click();
        var retry = cut.WaitForElement("button.munin-explorer-retry");
        client.GroupSearchFails = false;

        retry.Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Null(client.Searches[^1].Search);
            Assert.Equal([GroupId], client.Searches[^1].Filter!.VariabelgruppeIds);
            var written = (string)JSInterop.Invocations["history.replaceState"][^1].Arguments[2]!;
            Assert.Contains(GroupId.ToString(), written);
            Assert.Multiple(
                () => Assert.Equal("", cut.Find("input.searchbox__freetext").GetAttribute("value") ?? ""),
                () => Assert.DoesNotContain("search=hjerte", written));
        });
    }
}
