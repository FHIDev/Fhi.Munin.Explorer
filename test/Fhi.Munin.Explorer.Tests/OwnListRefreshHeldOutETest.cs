using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public partial class VariableListViewTest
{
    [Fact]
    public void OwnListId_WhenANewLinkFollowsADroppedOneWhoseFailingReadLanded_ThenTheFailureAndRetryAreShown()
    {
        // The failed read answered for link A, dropped meanwhile; link B must not be left with nothing said or opened.
        var client = new ListMadeLaterClient { ListCount = 2, HoldLaterReads = true, LaterReadsFail = true };
        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);
        cut.WaitForAssertion(() => Assert.True(client.LaterReadAsked));
        cut.Render(p => p.Add(c => c.OwnListId, (Guid?)null));
        client.ReleaseLaterReads();
        cut.WaitForState(() => Services.GetRequiredService<VariableListState>().ListsReadFailed);

        cut.Render(p => p.Add(c => c.OwnListId, Guid.NewGuid()));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Kunne ikke hente listen nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
            Assert.NotNull(cut.Find("button.munin-explorer-retry"));
        }, TimeSpan.FromSeconds(3));
    }
}
