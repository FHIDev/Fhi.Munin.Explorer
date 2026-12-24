using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A press kept while the counts load is dropped when the reader opened a row, the whole variable or
/// the source after it: the later press wins. (Fhi.Metadata-l9l2n.258)
/// </summary>
public class KeptPressOpenedRowHeldOutTest : ExplorerTestContext
{
    private static readonly Guid RowId = Guid.NewGuid();
    private static readonly Guid KildeId = Guid.NewGuid();
    private static readonly Guid DatasamlingId = Guid.NewGuid();

    private sealed class CountsHeldClient : EmptyMuninExplorerClient
    {
        private readonly TaskCompletionSource _filters = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<int> Pages { get; } = [];

        public bool CountsAsked { get; private set; }

        public void AnswerFilters() => _filters.TrySetResult();

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Pages.Add(page);

            return Task.FromResult(new Page<VariableSummary>
            {
                Items = [new() { Id = RowId, Code = "K", PreferredTerm = "Rad", KildeName = "Kilde" }],
                TotalCount = 60,
                PageNumber = page,
                Size = 20,
                TotalPages = 3,
            });
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail
            {
                Id = id,
                Code = "K",
                PreferredTerm = "Rad",
                KildeId = KildeId,
                KildeName = "Kilde",
                DatasamlingId = DatasamlingId,
                DatasamlingName = "Samling",
            });

        public override Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeDetail?>(new() { Id = id, Code = "KILDE", PreferredTerm = "Kilde" });

        public override async Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default)
        {
            CountsAsked = true;
            await _filters.Task;

            return new FilterOptions { DataTypes = [new() { Value = "1", DisplayName = "Tekst", Count = 3 }] };
        }
    }

    private (CountsHeldClient Client, IRenderedComponent<VariableSearch> Cut) RenderKeptNext()
    {
        var client = new CountsHeldClient();
        Services.AddSingleton<IMuninExplorerClient>(client);
        var cut = Render<VariableSearch>();
        cut.WaitForAssertion(() => Assert.Contains("Rad", cut.Markup, StringComparison.Ordinal));
        Assert.True(client.CountsAsked);
        Assert.Empty(cut.FindAll("fieldset.munin-explorer-filters"));

        cut.FindAll(".munin-explorer-pagination button").Single(b => b.TextContent.Trim() == "Neste").Click();
        Assert.Equal([1], client.Pages);

        return (client, cut);
    }

    private static void OpenRow(IRenderedComponent<VariableSearch> cut)
    {
        cut.Find("ul.munin-explorer-data-list button.munin-explorer-dataitem-main__name").Click();
        cut.WaitForElement(".munin-explorer-detail");
    }

    private static void PressInPanel(IRenderedComponent<VariableSearch> cut, string text) =>
        cut.Find(".munin-explorer-detail").QuerySelectorAll("button").First(b => b.TextContent == text).Click();

    private static async Task ArriveAndSettle(CountsHeldClient client, IRenderedComponent<VariableSearch> cut)
    {
        await cut.InvokeAsync(client.AnswerFilters);
        await Task.Delay(500);
        await cut.InvokeAsync(() => { });
    }

    [Fact]
    public async Task Next_WhenARowWasOpenedAfterIt_ThenTheCountsArrivingFetchNothingAndTheRowStaysOpen()
    {
        var (client, cut) = RenderKeptNext();
        OpenRow(cut);
        Assert.NotNull(cut.Find(".munin-explorer-detail"));

        await ArriveAndSettle(client, cut);

        Assert.Equal([1], client.Pages);
        Assert.NotNull(cut.Find(".munin-explorer-detail"));
    }

    [Fact]
    public async Task Next_WhenARowWasOpenedAndClosedAfterIt_ThenTheCountsArrivingFetchNothing()
    {
        var (client, cut) = RenderKeptNext();
        OpenRow(cut);
        cut.Find("ul.munin-explorer-data-list button.munin-explorer-dataitem-main__name").Click();
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));

        await ArriveAndSettle(client, cut);

        Assert.Equal([1], client.Pages);
    }

    [Fact]
    public async Task Next_WhenTheWholeVariableWasOpenedAfterIt_ThenTheCountsArrivingFetchNothingAndItStaysOpen()
    {
        var (client, cut) = RenderKeptNext();
        OpenRow(cut);
        PressInPanel(cut, "Vis hele variabelen");
        Assert.NotNull(cut.Find(".munin-explorer-drilldown"));

        await ArriveAndSettle(client, cut);

        Assert.Equal([1], client.Pages);
        Assert.NotNull(cut.Find(".munin-explorer-drilldown"));
    }

    [Fact]
    public async Task Next_WhenTheSourceWasOpenedAfterIt_ThenTheCountsArrivingFetchNothingAndItStaysOpen()
    {
        var (client, cut) = RenderKeptNext();
        OpenRow(cut);
        PressInPanel(cut, "Vis datakilde");
        Assert.NotNull(cut.Find(".munin-explorer-drilldown"));

        await ArriveAndSettle(client, cut);

        Assert.Equal([1], client.Pages);
        Assert.NotNull(cut.Find(".munin-explorer-drilldown"));
    }
}
