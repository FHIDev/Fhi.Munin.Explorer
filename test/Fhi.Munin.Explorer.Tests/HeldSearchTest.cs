using System.Reflection;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using static Fhi.Munin.Explorer.Tests.SortHeader;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A search pressed while a fetch is out, the first load's filters above all, is run when it ends
/// rather than dropped behind a box and an address that say it ran. (Fhi.Metadata-8mscz.7)
/// </summary>
public class HeldSearchTest : ExplorerTestContext
{
    /// <summary>Rows named after the search that asked for them; the filters, and the rows on request, are held.</summary>
    private sealed class HeldClient : EmptyMuninExplorerClient
    {
        private readonly TaskCompletionSource _filters = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _rows = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool HoldFilters { get; set; } = true;

        public bool HoldRows { get; set; }

        public bool FailRows { get; set; }

        public bool FailFilters { get; set; }

        public VariableSummary? LinkedRow { get; init; }

        public IReadOnlyList<ConditionField> Fields { get; init; } = [];

        public List<(string? Search, VariableFilter? Filter, int Page)> Searches { get; } = [];

        public List<(SortField Sort, SortDirection Direction, int Page, int Size)> Turns { get; } = [];

        public void AnswerFilters()
        {
            HoldFilters = false;
            _filters.TrySetResult();
        }

        public void AnswerRows()
        {
            HoldRows = false;
            _rows.TrySetResult();
        }

        public override async Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Searches.Add((search, filter, page));
            Turns.Add((sort, direction, page, pageSize));

            if (HoldRows)
            {
                await _rows.Task;
            }

            if (FailRows)
            {
                throw new HttpRequestException("nede");
            }

            return new Page<VariableSummary>
            {
                Items = [.. LinkedRow is null ? [] : new[] { LinkedRow }, new() { Id = Guid.NewGuid(), Code = "K", PreferredTerm = $"treff for «{search}»", KildeName = "Kilde" }],
                TotalCount = 60,
                PageNumber = page,
                Size = 20,
                TotalPages = 3,
            };
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new()
            {
                Id = id,
                Code = "K",
                PreferredTerm = "Rad",
                KildeId = Guid.NewGuid(),
                KildeName = "Kilde",
            });

        public override Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeDetail?>(new() { Id = id, Code = "KILDE", PreferredTerm = "Kilde" });

        /// <summary>Holds the fields a link's conditions are checked against, which come before the first rows.</summary>
        public TaskCompletionSource? FieldsGate { get; init; }

        public override async Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(
            CancellationToken cancellationToken = default)
        {
            await (FieldsGate?.Task ?? Task.CompletedTask);

            return Fields;
        }

        public override async Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default)
        {
            if (HoldFilters)
            {
                await _filters.Task;
            }

            if (FailFilters)
            {
                throw new HttpRequestException("nede");
            }

            return new FilterOptions { DataTypes = [new() { Value = "1", DisplayName = "Tekst", Count = 3 }] };
        }
    }

    private readonly List<string?> _told = [];

    private IRenderedComponent<VariableSearch> RenderWith(
        HeldClient client, Action<ComponentParameterCollectionBuilder<VariableSearch>>? p = null)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        return Render<VariableSearch>(b =>
        {
            b.Add(c => c.SearchChanged, EventCallback.Factory.Create<string?>(this, _told.Add));
            p?.Invoke(b);
        });
    }

    private static void Submit(IRenderedComponent<VariableSearch> cut, string text)
    {
        cut.Find(".searchbox__freetext").Change(text);
        cut.Find("form[role=search]").Submit();
    }

    private static string? Box(IRenderedComponent<VariableSearch> cut) =>
        cut.Find(".searchbox__freetext").GetAttribute("value");

    [Fact]
    public async Task Search_WhenPressedWhileTheFirstFiltersAreOut_ThenItRunsWhenTheyArriveAndAllAgree()
    {
        var client = new HeldClient();
        var cut = RenderWith(client);

        Submit(cut, "hodepine");
        Assert.Single(client.Searches);

        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Contains("treff for «hodepine»", cut.Markup, StringComparison.Ordinal));
        cut.WaitForAssertion(() => Assert.Equal([null, "hodepine"], _told));
        Assert.Equal("hodepine", Box(cut));
        Assert.Equal(2, client.Searches.Count);
        cut.WaitForAssertion(() =>
            Assert.Equal("false", cut.Find("fieldset.munin-explorer-filters").GetAttribute("aria-busy")));
    }

    private static void PressNext(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll(".munin-explorer-pagination button").Single(b => b.TextContent.Trim() == "Neste").Click();

    private static void ChooseSize(IRenderedComponent<VariableSearch> cut, int size) =>
        cut.Find(".munin-explorer-pagination select").Change(size.ToString(System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("page", 2, 20)]
    [InlineData("size", 1, 50)]
    [InlineData("sort", 1, 20)]
    public async Task Turn_WhenPressedWhileOnlyTheCountsAreOut_ThenItIsDoneWhenTheyArrive(string press, int page, int size)
    {
        // The counts can take half a minute, and the rows they are for are there to be used (Fhi.Metadata-l9l2n.258).
        var client = new HeldClient();
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));
        var first = Assert.Single(client.Turns);

        switch (press)
        {
            case "page": PressNext(cut); break;
            case "size": ChooseSize(cut, 50); break;
            default: ClickSort(cut, "Navn"); break;
        }

        Assert.Single(client.Turns);
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal(2, client.Turns.Count));
        Assert.Equal((page, size), (client.Turns[1].Page, client.Turns[1].Size));
        Assert.Equal(press == "sort", first.Sort != client.Turns[1].Sort || first.Direction != client.Turns[1].Direction);
    }

    [Fact]
    public async Task Turn_WhenAllThreeArePressedWhileTheCountsAreOut_ThenTheSizeAndTheOrderAreTakenAndThePageIsTheFirst()
    {
        // «Neste» was pressed in the old numbering, which the size and the order replace.
        var client = new HeldClient();
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));

        ChooseSize(cut, 10);
        ClickSort(cut, "Navn");
        PressNext(cut);
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal(3, client.Turns.Count));
        await cut.InvokeAsync(() => { });
        Assert.Equal([(1, 20), (1, 10), (1, 10)], client.Turns.Select(t => (t.Page, t.Size)));
        Assert.NotEqual(client.Turns[1].Sort, client.Turns[2].Sort);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Turn_WhenASearchIsPressedToo_ThenThePageOfTheOldHitsIsNotTurnedIn(bool searchLast)
    {
        var client = new HeldClient();
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));

        if (searchLast)
        {
            PressNext(cut);
            Submit(cut, "hodepine");
        }
        else
        {
            Submit(cut, "hodepine");
            PressNext(cut);
        }

        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal([null, "hodepine"], _told));
        await cut.InvokeAsync(() => { });
        Assert.Equal([1, 1], client.Searches.Select(s => s.Page));
    }

    [Fact]
    public async Task Turn_WhenTheSearchPressedTooFails_ThenItDoesNotBringBackTheRowsBeforeTheSearch()
    {
        // The new size would be fetched for the search before, over the sentence that says the new one failed.
        var client = new HeldClient();
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));

        ChooseSize(cut, 10);
        Submit(cut, "hodepine");
        client.FailRows = true;
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Contains("Prøv søket på nytt", cut.Markup, StringComparison.Ordinal));
        await cut.InvokeAsync(() => { });
        Assert.Equal([null, "hodepine"], client.Searches.Select(s => s.Search));
        Assert.DoesNotContain("treff for", cut.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("size")]
    [InlineData("sort")]
    public async Task Turn_WhenARowIsOpenedAfterIt_ThenTheRowStaysOpenAndTheTurnIsLetGo(string press)
    {
        // The row is not on the page the kept press would fetch, and would close under the reader.
        var client = new HeldClient();
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));
        if (press == "size")
        {
            ChooseSize(cut, 10);
        }
        else
        {
            ClickSort(cut, "Navn");
        }

        cut.Find("button.munin-explorer-dataitem-main__name").Click();
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() =>
            Assert.Null(cut.Find(".munin-explorer-pagination select").GetAttribute("aria-disabled")));
        await cut.InvokeAsync(() => { });
        Assert.Single(client.Turns);
        Assert.Equal("true", cut.Find("button.munin-explorer-dataitem-main__name").GetAttribute("aria-expanded"));
    }

    [Fact]
    public async Task Turn_WhenARowOpenedAfterItLetsTheSizeGo_ThenTheSelectIsDrawnAnew()
    {
        // The browser moved the select at the press; only a new element says the size in force again.
        var client = new HeldClient();
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));
        var select = cut.Instance;
        var refusals = typeof(VariableSearch).GetField("_sizeRefusals", BindingFlags.NonPublic | BindingFlags.Instance)!;

        ClickSort(cut, "Navn");
        cut.Find("button.munin-explorer-dataitem-main__name").Click();
        Assert.Equal(0, refusals.GetValue(select));
        ChooseSize(cut, 10);
        cut.Find("button.munin-explorer-dataitem-main__name").Click();

        Assert.Equal(1, refusals.GetValue(select));
        await cut.InvokeAsync(client.AnswerFilters);
        Assert.Single(client.Turns);
    }

    [Theory]
    [InlineData("row")]
    [InlineData("sort")]
    public async Task Turn_WhenTheHostIsStillToldOfTheKeptSize_ThenALaterPressReplacesTheKeptOrder(string later)
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient();
        var cut = RenderWith(client, b => b.Add(c => c.PageSizeChanged, _ => told.Task));
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));
        ChooseSize(cut, 10);
        ClickSort(cut, "Navn");
        await cut.InvokeAsync(client.AnswerFilters);
        cut.WaitForAssertion(() => Assert.Equal(2, client.Turns.Count));
        await cut.InvokeAsync(() => { });

        if (later == "row")
        {
            cut.Find("button.munin-explorer-dataitem-main__name").Click();
        }
        else
        {
            ClickSort(cut, "Kilde");
            cut.WaitForAssertion(() => Assert.Equal(3, client.Turns.Count));
        }

        var turns = client.Turns.Count;
        await cut.InvokeAsync(told.SetResult);
        await cut.InvokeAsync(() => { });

        Assert.Equal(turns, client.Turns.Count);
        Assert.Equal(later == "row" ? "true" : "false",
            cut.Find("button.munin-explorer-dataitem-main__name").GetAttribute("aria-expanded"));
    }

    [Theory]
    [InlineData("Vis hele variabelen")]
    [InlineData("Vis datakilde")]
    public async Task Turn_WhenTheReaderGoesOnFromARowThatWasOpenBeforeIt_ThenTheTurnIsLetGo(string button)
    {
        var client = new HeldClient();
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));
        cut.Find("button.munin-explorer-dataitem-main__name").Click();
        cut.WaitForElement(".munin-explorer-detail");
        PressNext(cut);

        cut.Find(".munin-explorer-detail").QuerySelectorAll("button").First(b => b.TextContent == button).Click();
        cut.WaitForElement(".munin-explorer-drilldown");
        await cut.InvokeAsync(client.AnswerFilters);
        await cut.InvokeAsync(() => { });

        Assert.Single(client.Turns);
        Assert.NotNull(cut.Find(".munin-explorer-drilldown"));
    }

    [Theory]
    [InlineData("page")]
    [InlineData("size")]
    [InlineData("sort")]
    public async Task Turn_WhenALaterOneOfItsKindRunsAtOnce_ThenTheKeptOneIsLetGo(string press)
    {
        // The counts are in and the host is still being told: a press then runs, and the older one must not follow it.
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient();
        var cut = RenderWith(client, b => b.Add(c => c.PageChanged, _ => told.Task));
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));
        Press(first: true);
        await cut.InvokeAsync(client.AnswerFilters);
        cut.WaitForAssertion(() =>
            Assert.Null(cut.Find(".munin-explorer-pagination select").GetAttribute("aria-disabled")));
        Assert.Single(client.Turns);

        Press(first: false);
        cut.WaitForAssertion(() => Assert.Equal(2, client.Turns.Count));
        await cut.InvokeAsync(told.SetResult);
        await cut.InvokeAsync(() => { });

        Assert.Equal(2, client.Turns.Count);
        Assert.Equal((press == "page" ? 3 : 1, press == "size" ? 50 : 20), (client.Turns[1].Page, client.Turns[1].Size));

        void Press(bool first)
        {
            switch (press)
            {
                case "page" when first: PressNext(cut); break;
                case "page": cut.FindAll("div.munin-explorer-pagination-pages > button")[2].Click(); break;
                case "size": ChooseSize(cut, first ? 10 : 50); break;
                default: ClickSort(cut, first ? "Navn" : "Kilde"); break;
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Turn_WhenOneOfTheOtherKindRunsAtOnce_ThenTheKeptOneIsStillDone(bool sizeKept)
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient();
        var cut = RenderWith(client, b => b.Add(c => c.PageChanged, _ => told.Task));
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));
        Press(size: sizeKept);
        await cut.InvokeAsync(client.AnswerFilters);
        cut.WaitForAssertion(() =>
            Assert.Null(cut.Find(".munin-explorer-pagination select").GetAttribute("aria-disabled")));

        Press(size: !sizeKept);
        cut.WaitForAssertion(() => Assert.Equal(2, client.Turns.Count));
        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Equal(3, client.Turns.Count));
        Assert.Equal(10, client.Turns[2].Size);
        Assert.NotEqual(client.Turns[0].Sort, client.Turns[2].Sort);

        void Press(bool size)
        {
            if (size)
            {
                ChooseSize(cut, 10);
            }
            else
            {
                ClickSort(cut, "Kilde");
            }
        }
    }

    [Fact]
    public async Task Turn_WhenTheSizeFails_ThenTheOrderKeptWithItIsNotFetchedOverTheError()
    {
        var client = new HeldClient();
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));

        ChooseSize(cut, 10);
        ClickSort(cut, "Navn");
        client.FailRows = true;
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Contains("Prøv søket på nytt", cut.Markup, StringComparison.Ordinal));
        await cut.InvokeAsync(() => { });
        Assert.Equal([20, 10], client.Turns.Select(t => t.Size));
    }

    [Fact]
    public async Task Turn_WhenThePageFailsWhileTheSizeWaitsForTheHost_ThenTheSelectIsDrawnAnew()
    {
        // The failed page keeps the rows and the pager, so the size let go would stand in the select.
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient();
        var cut = RenderWith(client, b => b.Add(c => c.PageChanged, _ => told.Task));
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));
        ChooseSize(cut, 10);
        await cut.InvokeAsync(client.AnswerFilters);
        cut.WaitForAssertion(() =>
            Assert.Null(cut.Find(".munin-explorer-pagination select").GetAttribute("aria-disabled")));
        client.FailRows = true;
        PressNext(cut);
        cut.WaitForAssertion(() => Assert.Contains("Prøv søket på nytt", cut.Markup, StringComparison.Ordinal));
        var before = HandlerId();

        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.NotEqual(before, HandlerId()));
        Assert.Equal([20, 20], client.Turns.Select(t => t.Size));

        // A new element gets a new handler id.
        string? HandlerId() => cut.Find(".munin-explorer-pagination select").GetAttribute("blazor:onchange");
    }

    [Fact]
    public async Task Turn_WhenTheRowsErrorStandsWhileTheCountsAreTriedAgain_ThenThePagerSaysItDoesNothing()
    {
        // What was kept would be dropped with the error, and the browser's select would stay on a size not in force.
        var client = new HeldClient { HoldFilters = false, FailFilters = true };
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));
        client.FailRows = true;
        PressNext(cut);
        cut.WaitForAssertion(() => Assert.Contains("Prøv søket på nytt", cut.Markup, StringComparison.Ordinal));
        (client.FailRows, client.FailFilters, client.HoldFilters) = (false, false, true);

        cut.FindAll("[role=alert] button").Single(b => b.TextContent.Trim() == Texts.For("nb").RetryFilters).Click();

        Assert.Equal("true", cut.Find(".munin-explorer-pagination select").GetAttribute("aria-disabled"));
        ChooseSize(cut, 50);
        await cut.InvokeAsync(client.AnswerFilters);
        cut.WaitForAssertion(() =>
            Assert.Null(cut.Find(".munin-explorer-pagination select").GetAttribute("aria-disabled")));
        Assert.Equal([20, 20], client.Turns.Select(t => t.Size));
    }

    [Fact]
    public async Task Turn_WhenAFilterIsPressedToo_ThenThePageOfTheOldHitsIsNotTurnedIn()
    {
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));
        client.HoldFilters = true;
        Submit(cut, "hodepine");
        cut.WaitForAssertion(() => Assert.Contains("treff for «hodepine»", cut.Markup, StringComparison.Ordinal));

        PressNext(cut);
        cut.FindAll("fieldset.munin-explorer-filters label")
            .Single(l => l.TextContent.Contains("Tekst", StringComparison.Ordinal))
            .QuerySelector("input")!.Change(true);
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal(3, client.Searches.Count));
        await cut.InvokeAsync(() => { });
        Assert.Equal(["1"], client.Searches[^1].Filter!.DataTypes);
        Assert.Equal([1, 1, 1], client.Searches.Select(s => s.Page));
    }

    [Fact]
    public async Task Turn_WhenThePageIsPressedBeforeTheSize_ThenTheSizeStartsOnTheFirstPage()
    {
        var client = new HeldClient();
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));

        PressNext(cut);
        ChooseSize(cut, 10);
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal(2, client.Turns.Count));
        await cut.InvokeAsync(() => { });
        Assert.Equal([(1, 20), (1, 10)], client.Turns.Select(t => (t.Page, t.Size)));
    }

    [Fact]
    public async Task Turn_WhenPressedWhileTheRowsAreOut_ThenItIsDroppedAsBefore()
    {
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));
        client.HoldRows = true;
        PressNext(cut);
        PressNext(cut);

        await cut.InvokeAsync(client.AnswerRows);

        cut.WaitForAssertion(() => Assert.Equal("2", cut.Find(".munin-explorer-pagination [aria-current=page]").TextContent.Trim()));
        Assert.Equal(2, client.Searches.Count);
    }

    [Fact]
    public async Task Search_WhenTextIsTypedButNotSubmittedDuringTheFirstLoad_ThenTheHostIsNotToldItWasSearched()
    {
        var client = new HeldClient();
        var cut = RenderWith(client, b => b.Add(c => c.Search, "alder"));

        cut.Find(".searchbox__freetext").Change("hodepine");
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal(["alder"], _told));
        Assert.Equal("hodepine", Box(cut));
        Assert.Single(client.Searches);
    }

    [Fact]
    public async Task Search_WhenClearedWhileTheLinksConditionsAreChecked_ThenTheLinkLoadsAndTheClearedSearchFollows()
    {
        var fields = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient { HoldFilters = false, FieldsGate = fields };
        Services.AddSingleton(new AdvancedSearchSwitch(true));
        var cut = RenderWith(client, b => b
            .Add(c => c.Search, "alder")
            .Add(c => c.Filter, VariableFilter.Parse("vilkar=navn%3Ainneholder%3Ablod")));

        Submit(cut, "");
        Assert.Empty(client.Searches);
        await cut.InvokeAsync(fields.SetResult);

        cut.WaitForAssertion(() => Assert.Equal(["alder", ""], _told.Select(told => told ?? "")));
        Assert.Equal(["alder", ""], client.Searches.Select(s => s.Search ?? ""));
    }

    [Fact]
    public async Task Search_WhenPressedTwiceInTheWindow_ThenOnlyTheLastOneRuns()
    {
        var client = new HeldClient();
        var cut = RenderWith(client);

        Submit(cut, "hodepine");
        Submit(cut, "feber");
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Contains("treff for «feber»", cut.Markup, StringComparison.Ordinal));
        cut.WaitForAssertion(() => Assert.Equal([null, "feber"], _told));
        Assert.Equal([null, "feber"], client.Searches.Select(s => s.Search));
    }

    [Fact]
    public async Task Search_WhenPressedWhileAnEarlierSearchesRowsAreOut_ThenTheLastOneIsWhatStands()
    {
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderWith(client);
        client.HoldRows = true;

        Submit(cut, "hodepine");
        Submit(cut, "feber");
        await cut.InvokeAsync(client.AnswerRows);

        cut.WaitForAssertion(() => Assert.Contains("treff for «feber»", cut.Markup, StringComparison.Ordinal));
        cut.WaitForAssertion(() => Assert.Equal("feber", _told[^1]));
        Assert.Equal([null, "hodepine", "feber"], client.Searches.Select(s => s.Search));
    }

    [Fact]
    public async Task Search_WhenTheFirstTermIsPressedAgainAfterAnother_ThenTheHeldOneIsLetGo()
    {
        // The request already out is the last one asked for, so nothing more is sent.
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderWith(client);
        client.HoldRows = true;

        Submit(cut, "hodepine");
        Submit(cut, "feber");
        Submit(cut, "hodepine");
        await cut.InvokeAsync(client.AnswerRows);

        cut.WaitForAssertion(() => Assert.Equal("hodepine", _told[^1]));
        Assert.Contains("treff for «hodepine»", cut.Markup, StringComparison.Ordinal);
        Assert.Equal([null, "hodepine"], client.Searches.Select(s => s.Search));
    }

    [Fact]
    public async Task Search_WhenItIsRepeatedWithASpaceAfterIt_ThenNothingMoreIsSent()
    {
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderWith(client);
        client.HoldRows = true;

        Submit(cut, "hodepine");
        Submit(cut, "hodepine ");
        await cut.InvokeAsync(client.AnswerRows);

        cut.WaitForAssertion(() => Assert.Equal("hodepine", _told[^1]));
        Assert.Equal([null, "hodepine"], client.Searches.Select(s => s.Search));
    }

    [Fact]
    public async Task Search_WhenAFilterIsHeldToo_ThenTheListEndsWithBoth()
    {
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderWith(client);
        client.HoldRows = true;

        Submit(cut, "hodepine");
        cut.FindAll("fieldset.munin-explorer-filters label")
            .Single(l => l.TextContent.Contains("Tekst", StringComparison.Ordinal))
            .QuerySelector("input")!.Change(true);
        Submit(cut, "feber");
        await cut.InvokeAsync(client.AnswerRows);

        cut.WaitForAssertion(() => Assert.Equal("feber", _told[^1]));
        Assert.Equal("feber", client.Searches[^1].Search);
        Assert.Equal(["1"], client.Searches[^1].Filter!.DataTypes);
    }

    [Fact]
    public async Task Search_WhenPressedWhileTheHostIsStillBeingTold_ThenItWaitsAndThenRuns()
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderWith(client, b => b.Add(c => c.PageChanged, _ => told.Task));

        Submit(cut, "hodepine");
        Assert.Single(client.Searches);

        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Contains("treff for «hodepine»", cut.Markup, StringComparison.Ordinal));
        cut.WaitForAssertion(() => Assert.Equal([null, "hodepine"], _told));
    }

    [Fact]
    public async Task Search_WhenTheFieldIsTypedInAgainAfterThePress_ThenTheListAndTheHostGetThePressedText()
    {
        var client = new HeldClient();
        var cut = RenderWith(client);

        Submit(cut, "hodepine");
        cut.Find(".searchbox__freetext").Change("feber");
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal([null, "hodepine"], _told));
        Assert.Equal([null, "hodepine"], client.Searches.Select(s => s.Search));
        Assert.Equal("feber", Box(cut));
    }

    [Fact]
    public async Task Search_WhenTheFieldIsTypedInWhileItsOwnRowsAreOut_ThenTheHostGetsTheSearchedText()
    {
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderWith(client);
        client.HoldRows = true;

        Submit(cut, "hodepine");
        cut.Find(".searchbox__freetext").Change("feber");
        await cut.InvokeAsync(client.AnswerRows);

        cut.WaitForAssertion(() => Assert.Equal([null, "hodepine"], _told));
    }

    [Fact]
    public async Task Search_WhenTheBoxWasNeverTypedIn_ThenTheHostIsToldNullAsOutsideTheWindow()
    {
        var client = new HeldClient();
        var cut = RenderWith(client);

        cut.Find("form[role=search]").Submit();
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal([null, null], _told));
    }

    [Fact]
    public async Task Search_WhenAPageTurnIsOutAndTheSameTermIsPressed_ThenTheListGoesToPageOne()
    {
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderWith(client);
        client.HoldRows = true;

        cut.FindAll("div.munin-explorer-pagination-pages > button")[1].Click();
        cut.Find("form[role=search]").Submit();
        await cut.InvokeAsync(client.AnswerRows);

        cut.WaitForAssertion(() => Assert.Equal([1, 2, 1], client.Searches.Select(s => s.Page)));
    }

    [Fact]
    public async Task Search_WhenTheLinksOwnTermIsPressedDuringTheFirstLoad_ThenItRunsAndEndsThePin()
    {
        var linked = new VariableSummary
        {
            Id = Guid.NewGuid(),
            DatasamlingId = Guid.NewGuid(),
            RowKey = "lenket",
            Code = "L",
            PreferredTerm = "Lenket",
            KildeName = "Kilde"
        };
        var client = new HeldClient { LinkedRow = linked };
        var cut = RenderWith(client, b => b
            .Add(c => c.Search, "alder")
            .Add(c => c.SelectedVariableId, linked.Id)
            .Add(c => c.SelectedDatasamlingId, linked.DatasamlingId));
        Assert.DoesNotContain("treff for «alder»", cut.Markup, StringComparison.Ordinal);

        cut.Find("form[role=search]").Submit();
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Contains("treff for «alder»", cut.Markup, StringComparison.Ordinal));

        cut.WaitForAssertion(() => Assert.Equal(["alder", "alder"], client.Searches.Select(s => s.Search)));
    }

    private IRenderedComponent<VariableSearch> RenderTelling(HeldClient client, Task told)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        return Render<VariableSearch>(b => b.Add(c => c.SearchChanged, async (string? text) =>
        {
            _told.Add(text);
            if (text == "hodepine" && _told.Count == 2)
            {
                await told;
            }
        }));
    }

    [Fact]
    public async Task Search_WhenPressedWhileTheHostIsToldOfALaterSearch_ThenItWaitsForThatToEnd()
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderTelling(client, told.Task);

        Submit(cut, "hodepine");
        cut.WaitForAssertion(() => Assert.Equal(2, _told.Count));
        Submit(cut, "feber");
        Assert.Equal(2, client.Searches.Count);
        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Equal([null, "hodepine", "feber"], _told));
    }

    [Fact]
    public async Task Search_WhenItFailedAndIsPressedAgainWhileTheHostIsTold_ThenItIsSentAgain()
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderTelling(client, told.Task);
        client.FailRows = true;

        Submit(cut, "hodepine");
        cut.WaitForAssertion(() => Assert.Equal(2, _told.Count));
        client.FailRows = false;
        Submit(cut, "hodepine");
        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Contains("treff for «hodepine»", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(3, client.Searches.Count);
    }

    [Fact]
    public async Task Search_WhenASortFailedWhileTheHostWasTold_ThenTheSameTermIsSentAgain()
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderTelling(client, told.Task);

        Submit(cut, "hodepine");
        cut.WaitForAssertion(() => Assert.Equal(2, _told.Count));
        client.FailRows = true;
        ClickSort(cut, "Kilde");
        cut.WaitForAssertion(() => Assert.Equal(3, client.Searches.Count));
        client.FailRows = false;
        Submit(cut, "hodepine");
        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Contains("treff for «hodepine»", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Search_WhenOneIsHeldBehindASortAndAnotherIsPressedWhileTheHostIsTold_ThenTheLaterOneStands()
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient { HoldFilters = false };
        var sortTold = false;
        var cut = RenderWith(client, b => b.Add(c => c.SortChanged, _ =>
        {
            sortTold = true;
            return told.Task;
        }));
        client.HoldRows = true;

        // Typed before the rows land: a render after that would run the held search first.
        ClickSort(cut, "Kilde");
        Submit(cut, "hodepine");
        cut.Find(".searchbox__freetext").Change("feber");
        var form = cut.Find("form[role=search]");
        await cut.InvokeAsync(client.AnswerRows);
        Assert.True(SpinWait.SpinUntil(() => sortTold, TimeSpan.FromSeconds(5)));
        form.Submit();
        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Equal("feber", _told[^1]));
        cut.WaitForAssertion(() => Assert.Contains("treff for «feber»", cut.Markup, StringComparison.Ordinal));
        Assert.Equal("feber", client.Searches[^1].Search);
    }

    [Fact]
    public async Task Search_WhenAPageWasTurnedWhileTheHostWasTold_ThenTheSameTermGoesToPageOne()
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient { HoldFilters = false };
        var cut = RenderTelling(client, told.Task);

        Submit(cut, "hodepine");
        cut.WaitForAssertion(() => Assert.Equal(2, _told.Count));
        cut.FindAll("div.munin-explorer-pagination-pages > button")[1].Click();
        cut.WaitForAssertion(() => Assert.Equal(3, client.Searches.Count));
        Submit(cut, "hodepine");
        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Equal([1, 1, 2, 1], client.Searches.Select(s => s.Page)));
    }

    [Fact]
    public async Task ShowHits_WhenPressedWhileTheFirstFiltersAreOut_ThenItIsAppliedWhenTheyArrive()
    {
        var client = new HeldClient { Fields = [new() { Field = "navn", Type = "tekst", Operators = ["inneholder"] }] };
        Services.AddSingleton(new AdvancedSearchSwitch(true));
        var cut = RenderWith(client);

        cut.FindAll("button[aria-expanded]").First(b => b.TextContent.StartsWith("Avansert søk", StringComparison.Ordinal)).Click();
        cut.WaitForElement(".munin-explorer-advanced-search input").Change("blod");
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Vis treff").Click();
        Assert.Single(client.Searches);
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal(2, client.Searches.Count));
        Assert.Equal("blod", Assert.Single(client.Searches[1].Filter!.Conditions).Value);
    }

    private static void ToggleAdvanced(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("button[aria-expanded]").First(b => b.TextContent.StartsWith("Avansert søk", StringComparison.Ordinal)).Click();

    private static IEnumerable<string?> RowTexts(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll(".munin-explorer-advanced-search input[type=text]").Select(i => i.GetAttribute("value"));

    private static void Press(IRenderedComponent<VariableSearch> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click();

    [Fact]
    public async Task ShowHits_WhenItWaitedForTheCountsAndThenFailed_ThenTheRowsAreThereAgain()
    {
        // The press only waits at first, and the rows were thrown away as if their search had landed.
        var client = new HeldClient { Fields = [new() { Field = "navn", Type = "tekst", Operators = ["inneholder"] }] };
        Services.AddSingleton(new AdvancedSearchSwitch(true));
        var cut = RenderWith(client);
        ToggleAdvanced(cut);
        cut.WaitForElement(".munin-explorer-advanced-search input").Change("blod");
        Press(cut, "Vis treff");
        client.FailRows = true;
        await cut.InvokeAsync(client.AnswerFilters);
        cut.WaitForAssertion(() => Assert.Contains("Prøv søket på nytt", cut.Markup, StringComparison.Ordinal));

        ToggleAdvanced(cut);

        cut.WaitForAssertion(() => Assert.Equal(["blod"], RowTexts(cut)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ShowHits_WhenARowIsAddedWhileItsSearchIsOut_ThenTheNewRowIsThereAgain(bool fails)
    {
        var client = new HeldClient
        {
            HoldFilters = false,
            Fields = [new() { Field = "navn", Type = "tekst", Operators = ["inneholder"] }]
        };
        Services.AddSingleton(new AdvancedSearchSwitch(true));
        var cut = RenderWith(client);
        client.HoldRows = true;
        ToggleAdvanced(cut);
        cut.WaitForElement(".munin-explorer-advanced-search input").Change("blod");
        Press(cut, "Vis treff");
        ToggleAdvanced(cut);
        Press(cut, "Legg til betingelse");
        cut.FindAll(".munin-explorer-advanced-search input[type=text]")[1].Change("puls");
        ToggleAdvanced(cut);
        client.FailRows = fails;
        await cut.InvokeAsync(client.AnswerRows);
        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find("fieldset.munin-explorer-filters").GetAttribute("aria-busy")));

        ToggleAdvanced(cut);

        cut.WaitForAssertion(() => Assert.Equal(["blod", "puls"], RowTexts(cut)));
    }

    [Fact]
    public async Task RemoveChip_WhenPressedWhileTheLinksConditionsAreChecked_ThenARefusedConditionDoesNotComeBack()
    {
        var fields = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new HeldClient
        {
            HoldFilters = false,
            FieldsGate = fields,
            Fields = [new() { Field = "navn", Type = "tekst", Operators = ["inneholder"] }]
        };
        Services.AddSingleton(new AdvancedSearchSwitch(true));
        var cut = RenderWith(client, b => b.Add(c => c.Filter,
            VariableFilter.Parse("vilkar=navn%3Ainneholder%3Ablod&vilkar=ukjent%3Ainneholder%3Ax") with { IncludeHistorical = true }));

        cut.FindAll("button[aria-label]")
            .First(b => b.GetAttribute("aria-label")!.Contains("«blod»", StringComparison.Ordinal)).Click();
        await cut.InvokeAsync(fields.SetResult);

        cut.WaitForAssertion(() => Assert.Equal(2, client.Searches.Count));
        Assert.All(client.Searches, s => Assert.DoesNotContain(s.Filter!.Conditions, c => c.Field == "ukjent"));
    }

    // Nothing moves in the window: the control, the list and the host say the old state until the press is done.
    [Theory]
    [InlineData("page", "page 2")]
    [InlineData("size", "size 50", "page 1")]
    [InlineData("sort", "sort Kilde", "page 1")]
    public async Task Press_WhenItIsNotASearchAndTheFirstFiltersAreOut_ThenTheHostIsToldWhenItIsDone(string press, params string[] told)
    {
        var moved = new List<string>();
        var client = new HeldClient();
        var cut = RenderWith(client, b => b
            .Add(c => c.PageChanged, (int page) => moved.Add($"page {page}"))
            .Add(c => c.PageSizeChanged, (int size) => moved.Add($"size {size}"))
            .Add(c => c.SortChanged, (SortField sort) => moved.Add($"sort {sort}")));

        switch (press)
        {
            case "page":
                cut.FindAll("div.munin-explorer-pagination-pages > button")[1].Click();
                break;
            case "size":
                cut.Find(".munin-explorer-pagination-size select").Change("50");
                break;
            default:
                ClickSort(cut, "Kilde");
                break;
        }

        Assert.Empty(moved);
        Assert.Single(client.Searches);
        Assert.Equal("1", cut.Find("div.munin-explorer-pagination-pages > button[aria-current=page]").TextContent.Trim());
        Assert.Empty(cut.FindAll("[aria-sort]"));

        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal(["page 1", .. told], moved));
        Assert.Equal(2, client.Searches.Count);
    }
}
