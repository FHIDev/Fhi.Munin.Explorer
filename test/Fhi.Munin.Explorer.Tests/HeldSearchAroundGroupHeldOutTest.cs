using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>A search pressed around a list's group while the first load is out must still run (Fhi.Metadata-8mscz.7).</summary>
public class HeldSearchAroundGroupHeldOutTest : ExplorerTestContext
{
    private static readonly Guid GroupId = new("eeeeeeee-0000-0000-0000-000000000001");

    private sealed class HeldClient : EmptyMuninExplorerClient
    {
        public TaskCompletionSource FirstSearchGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<(string? Search, VariableFilter? Filter)> Searches { get; } = [];

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = Guid.NewGuid(), Name = "Hjertelista", VariableCount = 1 }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [new VariableListItem { VariableId = Guid.NewGuid(), VariableName = "Alder", VariableCode = "V_HKR.ALDER" }],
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
                KildeId = Guid.Empty,
                KildeName = "Hjerte- og karregisteret",
                AllVariabelgrupper = [new VariabelgruppeReference { Id = GroupId, Name = "Demografi" }],
            });

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Searches.Add((search, filter));
            var empty = new Page<VariableSummary> { Items = [], TotalCount = 0, PageNumber = 1, Size = pageSize, TotalPages = 0 };

            return Searches.Count == 1
                ? FirstSearchGate.Task.ContinueWith(_ => empty, TaskScheduler.Default)
                : Task.FromResult(empty);
        }
    }

    private static bool IsDemografi(AngleSharp.Dom.IElement b) =>
        b.TextContent.Trim() == "Vis variablene i variabelgruppen Demografi";

    private async Task<(HeldClient Client, IRenderedComponent<VariableExplorer> Cut)> OpenWithGroupPressed(string address)
    {
        var client = new HeldClient();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        Services.AddSingleton<TimeProvider>(new ManualClock());
        this.SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo(address);

        var cut = Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true));
        await cut.InvokeAsync(() => cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click());
        cut.WaitForElement("th[scope=row] button");
        await cut.InvokeAsync(() => cut.Find("th[scope=row] button").Click());
        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button"), IsDemografi));
        await cut.InvokeAsync(() => cut.FindAll("button").Single(IsDemografi).Click());

        return (client, cut);
    }

    private static Task Search(IRenderedComponent<VariableExplorer> cut, string text) => cut.InvokeAsync(() =>
    {
        cut.Find(".searchbox__freetext").Change(text);
        cut.Find("form[role=search]").Submit();
    });

    [Fact]
    public async Task AGroupThenTheLinksOwnSearchText_WhenTheFirstLoadIsHeld_ThenTheSearchRunsWithTheGroup()
    {
        var (client, cut) = await OpenWithGroupPressed("/variabler?search=hjerte");

        await Search(cut, "hjerte");
        await cut.InvokeAsync(client.FirstSearchGate.SetResult);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("hjerte", client.Searches[^1].Search);
            Assert.Equal([GroupId], client.Searches[^1].Filter!.VariabelgruppeIds);
            Assert.Equal("hjerte", cut.Find(".searchbox__freetext").GetAttribute("value"));
        });
    }

    [Fact]
    public async Task TheSameGroupAsTheLinkThenASearch_WhenTheFirstLoadIsHeld_ThenTheFieldSaysWhatWasSearched()
    {
        var (client, cut) = await OpenWithGroupPressed($"/variabler?variabelgruppeIds={GroupId}");

        await Search(cut, "feber");
        await cut.InvokeAsync(client.FirstSearchGate.SetResult);

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("feber", cut.Find(".searchbox__freetext").GetAttribute("value"));
            Assert.Equal("feber", client.Searches[^1].Search);
        });
    }
}
