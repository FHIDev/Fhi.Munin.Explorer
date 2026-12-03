using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

using static Fhi.Munin.Explorer.Tests.SortHeader;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// After a failed search or a failed «Vis variabelgruppe», the next press leaves the list, the box and
/// what the host was told on one search. (Fhi.Metadata-8mscz.10)
/// </summary>
public class FailedSearchTest : ExplorerTestContext
{
    private static readonly Guid GroupId = Guid.NewGuid();
    private static readonly Guid KildeId = Guid.NewGuid();

    private sealed class FailingClient : EmptyMuninExplorerClient
    {
        public bool Fail { get; set; }

        public int TotalPages { get; init; } = 1;

        public TaskCompletionSource? RowsGate { get; set; }

        public List<(string? Search, VariableFilter Filter)> Searches { get; } = [];

        public override async Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Searches.Add((search, filter ?? VariableFilter.None));
            await (RowsGate?.Task ?? Task.CompletedTask);

            return Fail
                ? throw new HttpRequestException("nede")
                : new Page<VariableSummary>
                {
                    Items = [new() { Id = Guid.NewGuid(), Code = "K", PreferredTerm = $"treff for «{search}»", KildeName = "Kilde" }],
                    TotalCount = 1,
                    PageNumber = 1,
                    Size = 20,
                    TotalPages = TotalPages,
                };
        }

        public override Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConditionField>>([new() { Field = "navn", Type = "tekst", Operators = ["inneholder"] }]);

        /// <summary>The searches the filters' counts were asked for.</summary>
        public List<string?> Counts { get; } = [];

        public override Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default)
        {
            Counts.Add(search);
            return Task.FromResult(new FilterOptions { DataTypes = [new() { Value = "1", DisplayName = "Tekst", Count = 3 }] });
        }
    }

    /// <summary>Stands in for the list tab's «Vis variabelgruppe».</summary>
    private sealed class GroupPress : ComponentBase
    {
        [CascadingParameter] private ShowSearchTab? Tab { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "button");
            builder.AddAttribute(1, "id", "group-press");
            builder.AddAttribute(2, "onclick", EventCallback.Factory.Create(this, () => Tab!.ShowVariabelgruppeAsync(GroupId)));
            builder.CloseElement();
        }
    }

    private readonly FailingClient _client = new() { TotalPages = 2 };
    private readonly List<string?> _told = [];

    private IRenderedComponent<VariableSearch> RenderSearch(
        string? search = null, Action<ComponentParameterCollectionBuilder<VariableSearch>>? p = null)
    {
        Services.AddSingleton<IMuninExplorerClient>(_client);
        return Render<VariableSearch>(b =>
        {
            b.Add(c => c.Search, search)
                .Add(c => c.IsAuthenticated, true)
                .Add(c => c.SearchChanged, EventCallback.Factory.Create<string?>(this, _told.Add))
                .Add(c => c.VariableList, builder =>
                {
                    builder.OpenComponent<GroupPress>(0);
                    builder.CloseComponent();
                });
            p?.Invoke(b);
        });
    }

    private static void Submit(IRenderedComponent<VariableSearch> cut, string text)
    {
        cut.Find(".searchbox__freetext").Change(text);
        cut.Find("form[role=search]").Submit();
    }

    private static void Tick(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("fieldset.munin-explorer-filters label")
            .Single(l => l.TextContent.Contains("Tekst", StringComparison.Ordinal))
            .QuerySelector("input")!.Change(true);

    private static void PressGroup(IRenderedComponent<VariableSearch> cut)
    {
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click();
        cut.WaitForElement("#group-press").Click();
    }

    private void AssertAllSay(IRenderedComponent<VariableSearch> cut, string? search) =>
        cut.WaitForAssertion(() => Assert.Multiple(
            () => Assert.Contains($"treff for «{search}»", cut.Markup, StringComparison.Ordinal),
            () => Assert.Equal(search ?? "", cut.Find(".searchbox__freetext").GetAttribute("value") ?? ""),
            () => Assert.Equal(search ?? "", _told[^1] ?? "")));

    [Fact]
    public void Filter_WhenTickedAfterASearchThatFailed_ThenThatSearchRunsWithIt()
    {
        var cut = RenderSearch("alder");
        _client.Fail = true;
        Submit(cut, "hodepine");
        _client.Fail = false;

        Tick(cut);

        AssertAllSay(cut, "hodepine");
        Assert.Equal(["1"], _client.Searches[^1].Filter.DataTypes);
    }

    [Fact]
    public void Filter_WhenTickedAfterASearchThatWorked_ThenUnsubmittedTextIsNotSearched()
    {
        var cut = RenderSearch();
        Submit(cut, "alder");
        cut.Find(".searchbox__freetext").Change("halvskrevet");

        Tick(cut);

        Assert.Equal("alder", _client.Searches[^1].Search);
        Assert.Equal("alder", _told[^1]);
    }

    [Fact]
    public void Filter_WhenItFailsTooAfterAFailedSearch_ThenRetryRunsBoth()
    {
        var cut = RenderSearch("alder");
        _client.Fail = true;
        Submit(cut, "hodepine");
        Tick(cut);
        _client.Fail = false;

        cut.Find("button.munin-explorer-retry").Click();

        AssertAllSay(cut, "hodepine");
        Assert.Equal(["1"], _client.Searches[^1].Filter.DataTypes);
    }

    [Fact]
    public void Filter_WhenTickedAfterAClearedSearchFailed_ThenTheOldSearchStaysGone()
    {
        var cut = RenderSearch("alder");
        _client.Fail = true;
        Submit(cut, "");
        _client.Fail = false;

        Tick(cut);

        AssertAllSay(cut, null);
    }

    [Fact]
    public async Task Filter_WhenTickedAfterAHeldSearchFailed_ThenTheHeldOneRuns()
    {
        var cut = RenderSearch();
        _client.RowsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Submit(cut, "hodepine");
        Submit(cut, "feber");
        _client.Fail = true;
        await cut.InvokeAsync(_client.RowsGate.SetResult);
        cut.WaitForAssertion(() => Assert.Equal("feber", _told[^1]));
        _client.Fail = false;

        Tick(cut);

        AssertAllSay(cut, "feber");
    }

    [Fact]
    public void Chip_WhenRemovedAfterTheFirstLoadFailed_ThenTheSearchInTheAddressRuns()
    {
        _client.Fail = true;
        var cut = RenderSearch("alder", b => b.Add(c => c.Filter, VariableFilter.None with { KildeIds = [KildeId] }));
        _client.Fail = false;

        cut.FindAll("button[aria-label]").First(b => b.GetAttribute("aria-label")!.StartsWith("Fjern", StringComparison.Ordinal)).Click();

        AssertAllSay(cut, "alder");
        Assert.Empty(_client.Searches[^1].Filter.KildeIds);
    }

    [Fact]
    public void HostSort_WhenChangedAfterAFailedGroup_ThenTheSearchInTheBoxRuns()
    {
        var cut = RenderSearch("alder");
        _client.Fail = true;
        PressGroup(cut);
        cut.WaitForElement("button.munin-explorer-retry");
        _client.Fail = false;

        cut.Render(b => b.Add(c => c.Sort, SortField.Code));

        AssertAllSay(cut, "alder");
    }

    [Fact]
    public void Group_WhenAlreadyInForceAndASearchFailed_ThenItsRowsComeAndTheHostIsToldOnce()
    {
        var cut = RenderSearch();
        PressGroup(cut);
        cut.WaitForAssertion(() => Assert.Equal([GroupId], _client.Searches[^1].Filter.VariabelgruppeIds));
        _client.Fail = true;
        Submit(cut, "hodepine");
        cut.WaitForAssertion(() => Assert.Equal("hodepine", _told[^1]));
        _client.Fail = false;
        _told.Clear();

        PressGroup(cut);

        AssertAllSay(cut, null);
        Assert.Equal([GroupId], _client.Searches[^1].Filter.VariabelgruppeIds);
        Assert.Single(_told);
    }

    [Fact]
    public void Group_WhenAlreadyInForceAndNoSearchFailed_ThenNothingIsSentOrTold()
    {
        var cut = RenderSearch();
        PressGroup(cut);
        cut.WaitForAssertion(() => Assert.Equal([GroupId], _client.Searches[^1].Filter.VariabelgruppeIds));
        var (searches, told) = (_client.Searches.Count, _told.Count);

        PressGroup(cut);

        cut.WaitForAssertion(() => Assert.Equal("true", cut.FindAll("[role=tab]")
            .Single(t => t.TextContent.Trim() == "Søkeresultat").GetAttribute("aria-selected")));
        Assert.Equal((searches, told), (_client.Searches.Count, _told.Count));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Retry_WhenAFailedGroupIsRetried_ThenTheSearchIsGoneAndTheHostIsToldOnce(bool failsOnceMore)
    {
        var cut = RenderSearch("alder");
        _client.Fail = true;
        PressGroup(cut);
        cut.WaitForElement("button.munin-explorer-retry");
        _told.Clear();

        if (failsOnceMore)
        {
            cut.Find("button.munin-explorer-retry").Click();
            Assert.Empty(_told);
            Assert.Equal("alder", cut.Find(".searchbox__freetext").GetAttribute("value"));
        }

        _client.Fail = false;
        cut.Find("button.munin-explorer-retry").Click();

        AssertAllSay(cut, null);
        Assert.Equal([GroupId], _client.Searches[^1].Filter.VariabelgruppeIds);
        Assert.Null(Assert.Single(_told));
    }

    [Fact]
    public async Task Retry_WhenASearchIsHeldBehindTheRetriedGroup_ThenTheBoxKeepsItAndItRuns()
    {
        var cut = RenderSearch("alder");
        _client.Fail = true;
        PressGroup(cut);
        cut.WaitForElement("button.munin-explorer-retry");
        _client.Fail = false;
        _client.RowsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cut.Find("button.munin-explorer-retry").Click();

        Submit(cut, "feber");
        await cut.InvokeAsync(_client.RowsGate.SetResult);

        AssertAllSay(cut, "feber");
        Assert.Equal([GroupId], _client.Searches[^1].Filter.VariabelgruppeIds);
    }

    [Fact]
    public async Task Retry_WhenASearchIsPressedWhileTheHostIsToldOfTheGroup_ThenTheSearchStands()
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hold = false;
        var cut = RenderSearch("alder", b => b.Add(c => c.FilterChanged, _ => hold ? told.Task : Task.CompletedTask));
        _client.Fail = true;
        PressGroup(cut);
        cut.WaitForElement("button.munin-explorer-retry");
        (_client.Fail, hold) = (false, true);
        cut.Find("button.munin-explorer-retry").Click();

        Submit(cut, "feber");
        cut.WaitForAssertion(() => Assert.Equal("feber", _told[^1]));
        await cut.InvokeAsync(told.SetResult);

        AssertAllSay(cut, "feber");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Filter_WhenTheSearchHadASpaceAfterIt_ThenItIsSentWithoutIt(bool fromTheAddress)
    {
        var cut = RenderSearch(fromTheAddress ? "alder " : null);
        if (!fromTheAddress)
        {
            Submit(cut, "alder ");
        }

        Tick(cut);

        Assert.Equal("alder", _client.Searches[^1].Search);
        Assert.Equal(["1"], _client.Searches[^1].Filter.DataTypes);
    }

    [Fact]
    public void Group_WhenAlreadyInForceAndAClearedSearchFailed_ThenItsRowsCome()
    {
        var cut = RenderSearch();
        PressGroup(cut);
        Submit(cut, "alder");
        cut.WaitForAssertion(() => Assert.Equal("alder", _told[^1]));
        _client.Fail = true;
        Submit(cut, "");
        _client.Fail = false;

        PressGroup(cut);

        AssertAllSay(cut, null);
        Assert.Equal([GroupId], _client.Searches[^1].Filter.VariabelgruppeIds);
    }

    [Fact]
    public void Retry_WhenAFailedFilterIsRetried_ThenTheHostIsNotToldOfASearch()
    {
        var cut = RenderSearch();
        _client.Fail = true;
        Tick(cut);
        _client.Fail = false;
        _told.Clear();

        cut.Find("button.munin-explorer-retry").Click();

        Assert.Equal(["1"], _client.Searches[^1].Filter.DataTypes);
        Assert.Contains("treff for «»", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(_told);
    }

    [Fact]
    public void Sort_WhenPressedAfterASearchThatFailed_ThenTheListTheCountsTheBoxAndTheHostAgree()
    {
        var cut = RenderSearch("alder");
        Assert.NotEmpty(cut.FindAll("div.munin-explorer-pagination-pages"));
        _client.Fail = true;
        Submit(cut, "hodepine");
        Assert.Empty(cut.FindAll("div.munin-explorer-pagination-pages"));
        _client.Fail = false;

        ClickSort(cut, "Kilde");

        AssertAllSay(cut, "hodepine");
        Assert.Equal("hodepine", _client.Counts[^1]);
    }

    [Fact]
    public void Sort_WhenPressedWithNoFailedSearch_ThenTheCountsAreNotAskedForAgain()
    {
        var cut = RenderSearch("alder");
        var counts = _client.Counts.Count;

        ClickSort(cut, "Kilde");

        AssertAllSay(cut, "alder");
        Assert.Equal(counts, _client.Counts.Count);
    }

    [Fact]
    public void Sort_WhenPressedAfterAFailedFirstLoadWithNoSearch_ThenTheCountsComeOnceAndTheFilterPanelIsDrawn()
    {
        _client.Fail = true;
        var cut = RenderSearch();
        Assert.Empty(_client.Counts);
        _client.Fail = false;

        ClickSort(cut, "Kilde");

        AssertAllSay(cut, null);
        Assert.Single(_client.Counts);
        Assert.Contains(cut.FindAll("fieldset.munin-explorer-filters label"), l => l.TextContent.Contains("Tekst", StringComparison.Ordinal));
    }

    [Fact]
    public void Sort_WhenItFailsTooAfterAFailedSearch_ThenTheOldOrderAndTheFailedSearchStand()
    {
        var cut = RenderSearch("alder");
        _client.Fail = true;
        Submit(cut, "hodepine");

        ClickSort(cut, "Kilde");

        Assert.Empty(cut.FindAll("[aria-sort]"));
        Assert.Equal("hodepine", cut.Find(".searchbox__freetext").GetAttribute("value"));
        Assert.Equal("hodepine", _told[^1]);
        _client.Fail = false;
        cut.Find("button.munin-explorer-retry").Click();
        AssertAllSay(cut, "hodepine");
        Assert.NotEmpty(cut.FindAll("[aria-sort]"));
    }

    [Fact]
    public void TrailStep_WhenPressedAfterASearchThatFailed_ThenThatSearchRunsWithIt()
    {
        var cut = RenderSearch("alder", b => b.Add(c => c.Filter,
            VariableFilter.None with { KildeIds = [KildeId], DatasamlingIds = [Guid.NewGuid()] }));
        _client.Fail = true;
        Submit(cut, "hodepine");
        _client.Fail = false;

        cut.FindAll(".munin-explorer-breadcrumb ol li button")[0].Click();

        AssertAllSay(cut, "hodepine");
        Assert.Empty(_client.Searches[^1].Filter.DatasamlingIds);
    }

    [Fact]
    public void ShowHits_WhenPressedAfterASearchThatFailed_ThenThatSearchRunsWithTheCondition()
    {
        Services.AddSingleton(new AdvancedSearchSwitch(true));
        var cut = RenderSearch("alder");
        _client.Fail = true;
        Submit(cut, "hodepine");
        _client.Fail = false;

        cut.FindAll("button[aria-expanded]").First(b => b.TextContent.StartsWith("Avansert søk", StringComparison.Ordinal)).Click();
        cut.WaitForElement(".munin-explorer-advanced-search input").Change("blod");
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Vis treff").Click();

        AssertAllSay(cut, "hodepine");
        Assert.Equal("blod", Assert.Single(_client.Searches[^1].Filter.Conditions).Value);
    }
}
