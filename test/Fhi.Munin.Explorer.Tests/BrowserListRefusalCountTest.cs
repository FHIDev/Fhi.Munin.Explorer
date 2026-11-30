using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>What a refusing host costs the browser list in a mounted view (Fhi.Metadata-emsc0.3.29).</summary>
public class BrowserListRefusalCountTest : ExplorerTestContext
{
    private sealed class Client : EmptyMuninExplorerClient;

    [Fact]
    public async Task VariableListView_WhenTheHostRefusesTheModule_ThenAFailedFirstReadCostsTwoRefusals()
    {
        // The failed read changes the list to unavailable, and the render that draws it reads again: the changelog says two.
        // The second failure changes nothing, so no render follows to read a third time.
        VariableListState? state = null;
        var runtime = new RefusingJsRuntime(new Microsoft.JSInterop.JSException("404"));
        var client = new Client();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped(_ =>
        {
            state = new VariableListState(client);
            state.OfferBrowserList(new BrowserListStore(runtime));
            return state;
        });
        Services.AddSingleton(new CodePickerSwitch(true));

        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, false).Add(c => c.PageSize, 25));
        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, runtime.Imports);
            Assert.False(state!.BrowserListAvailable);
        });
        var version = state!.BrowserVersion;
        var renders = cut.RenderCount;
        await cut.InvokeAsync(() => { });

        Assert.Equal(1, version);
        Assert.Equal(renders, cut.RenderCount);
        Assert.Equal(2, runtime.Imports);
    }
}
