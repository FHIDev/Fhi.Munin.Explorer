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
        private TaskCompletionSource _filters = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource _rows = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool HoldFilters { get; set; } = true;

        public bool HoldRows { get; set; }

        public List<(string? Search, VariableFilter? Filter, int Page)> Searches { get; } = [];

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

            if (HoldRows)
            {
                await _rows.Task;
            }

            return new Page<VariableSummary>
            {
                Items = [new() { Id = Guid.NewGuid(), Code = "K", PreferredTerm = $"treff for «{search}»", KildeName = "Kilde" }],
                TotalCount = 60,
                PageNumber = page,
                Size = 20,
                TotalPages = 3,
            };
        }

        /// <summary>Holds the fields a link's conditions are checked against, which come before the first rows.</summary>
        public TaskCompletionSource? FieldsGate { get; init; }

        public override async Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(
            CancellationToken cancellationToken = default)
        {
            await (FieldsGate?.Task ?? Task.CompletedTask);

            return [];
        }

        public override async Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default)
        {
            if (HoldFilters)
            {
                await _filters.Task;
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

    // These stay dropped in the window: the control, the list and the host all keep saying the old state.
    [Theory]
    [InlineData("page")]
    [InlineData("size")]
    [InlineData("sort")]
    public async Task Press_WhenItIsNotASearchAndTheFirstFiltersAreOut_ThenNothingMovesAndNothingIsTold(string press)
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

        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal(["page 1"], moved));
        Assert.Single(client.Searches);
        Assert.Equal("1", cut.Find("div.munin-explorer-pagination-pages > button[aria-current=page]").TextContent.Trim());
        Assert.Equal("20", cut.Find(".munin-explorer-pagination-size option[selected]").GetAttribute("value"));
        Assert.Empty(cut.FindAll("[aria-sort]"));
    }
}
