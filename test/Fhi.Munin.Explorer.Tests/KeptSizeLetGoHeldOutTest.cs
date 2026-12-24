using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;

using static Fhi.Munin.Explorer.Tests.SortHeader;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A page size kept while the counts are out, then let go by opening a row, leaves the browser's select on a size not
/// in force unless the select is drawn anew. (Fhi.Metadata-l9l2n.258)
/// </summary>
public class KeptSizeLetGoHeldOutTest : ExplorerTestContext
{
    private sealed class CountsHeldClient : EmptyMuninExplorerClient
    {
        private readonly TaskCompletionSource _filters = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Searches { get; private set; }

        public void AnswerFilters() => _filters.TrySetResult();

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Searches++;

            return Task.FromResult(new Page<VariableSummary>
            {
                Items = [new() { Id = Guid.NewGuid(), Code = "K", PreferredTerm = "Rad", KildeName = "Kilde" }],
                TotalCount = 60,
                PageNumber = page,
                Size = 20,
                TotalPages = 3,
            });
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

        public override async Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default)
        {
            await _filters.Task;

            return new FilterOptions { DataTypes = [new() { Value = "1", DisplayName = "Tekst", Count = 3 }] };
        }
    }

    private const string SizeSelect = ".munin-explorer-pagination select";

    // A new element gets a new event handler id, while bUnit re-parses nodes on every render and hides their identity.
    private static string? HandlerId(IRenderedComponent<VariableSearch> cut) =>
        cut.Find(SizeSelect).GetAttribute("blazor:onchange");

    private async Task<bool> LetGoAsync(string press)
    {
        var client = new CountsHeldClient();
        Services.AddSingleton<IMuninExplorerClient>(client);
        var cut = Render<VariableSearch>();
        cut.WaitForAssertion(() => Assert.Contains("Rad", cut.Markup, StringComparison.Ordinal));
        var before = HandlerId(cut);

        if (press == "size")
        {
            cut.Find(SizeSelect).Change("10");
        }
        else
        {
            ClickSort(cut, "Navn");
        }

        cut.Find("button.munin-explorer-dataitem-main__name").Click();
        await cut.InvokeAsync(client.AnswerFilters);
        cut.WaitForAssertion(() => Assert.Null(cut.Find(SizeSelect).GetAttribute("aria-disabled")));
        await cut.InvokeAsync(() => { });

        Assert.Equal(1, client.Searches);
        var open = cut.Find("button.munin-explorer-dataitem-main__name").GetAttribute("aria-expanded") == "true";


        Assert.True(open);

        return before == HandlerId(cut);
    }

    [Fact]
    public async Task KeptSize_WhenLetGoByOpeningARow_ThenTheSelectIsDrawnAnew()
    {
        // The browser moved the select to 10 and the component's size never changed, so only a new element puts it back.
        var sameElement = await LetGoAsync("size");

        Assert.False(sameElement, "the page size select is the same element, so it still shows the size that was let go");
    }

    [Fact]
    public async Task KeptSort_WhenLetGoByOpeningARow_ThenTheSizeSelectIsKept()
    {
        var sameElement = await LetGoAsync("sort");

        Assert.True(sameElement);
    }
}
