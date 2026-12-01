using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class VariableExplorerUsedListLinkSameViewTest : ExplorerTestContext
{
    private static readonly Guid List = new("22222222-2222-2222-2222-222222222222");

    private sealed class CountingClient : EmptyMuninExplorerClient
    {
        public int Searches;

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = List, Name = "Til søknaden" }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [],
                TotalCount = 0,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref Searches);
            return base.SearchVariablesAsync(search, filter, page, pageSize, sort, direction, cancellationToken);
        }
    }

    private static bool IsHistoryWrite(Bunit.JSRuntimeInvocation i) =>
        i.Identifier is "history.replaceState" or "history.pushState";

    [Fact]
    public void Arrive_WhenTheSameViewIsNamedAgainWhileAUsedListeIdStaysInTheAddress_ThenItIsNotRemountedOrWritten()
    {
        // After Back leaves a used listeId in the address bar, the same address plus a fragment is still the view on screen.
        var client = new CountingClient();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddScoped<VariableListState>();
        SetRendererInfo(new RendererInfo("Server", true));
        JSInterop.Mode = JSRuntimeMode.Loose;
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"http://localhost/?listeId={List}");
        var cut = Render<VariableExplorer>(p => p
            .Add(c => c.IsAuthenticated, true)
            .Add(c => c.Language, "no"));
        cut.WaitForAssertion(() => Assert.Contains("Til søknaden", cut.Find("[id^='munin-explorer-list-heading-']").TextContent, StringComparison.Ordinal));

        navigation.NavigateTo($"http://localhost/?search=alder&listeId={List}");
        cut.WaitForAssertion(() => Assert.Contains("alder", cut.Find("input[type=search], input[type=text]").GetAttribute("value") ?? "", StringComparison.Ordinal));
        var searches = client.Searches;
        var writes = JSInterop.Invocations.Count(IsHistoryWrite);

        navigation.NavigateTo($"http://localhost/?search=alder&listeId={List}#seksjon");
        cut.Render();

        Assert.Equal(searches, client.Searches);
        Assert.Equal(writes, JSInterop.Invocations.Count(IsHistoryWrite));
    }
}
