using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// <see cref="VariableSearch.OwnListId"/> mounted without <see cref="VariableExplorer"/> (Fhi.Metadata-9huq2.61): a
/// host that lays the surfaces out itself passes the id, and the search alone has to open the list tab for it.
/// </summary>
public class VariableSearchOwnListLinkTest : ExplorerTestContext
{
    private sealed class NoCallsClient : EmptyMuninExplorerClient;

    private IRenderedComponent<VariableSearch> RenderSearch()
    {
        Services.AddSingleton<IMuninExplorerClient>(new NoCallsClient());
        Services.AddScoped<VariableListState>();
        JSInterop.Mode = JSRuntimeMode.Loose;

        return Render<VariableSearch>(p => p
            .Add(c => c.IsAuthenticated, true)
            .Add(c => c.OwnListId, Guid.NewGuid())
            .Add(c => c.VariableList, builder => builder.AddContent(0, "the lists")));
    }

    private static bool ListTabSelected(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").GetAttribute("aria-selected") == "true";

    [Fact]
    public void OwnListId_WhenTheHostSetsIt_ThenTheListTabOpens()
    {
        var cut = RenderSearch();

        cut.WaitForAssertion(() => Assert.True(ListTabSelected(cut)));
    }
}
