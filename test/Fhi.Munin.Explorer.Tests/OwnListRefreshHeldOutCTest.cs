using Bunit;

namespace Fhi.Munin.Explorer.Tests;

public partial class VariableListViewTest
{
    [Fact]
    public async Task OwnListId_WhenTheHostRendersAgainAfterAFailedReread_ThenTheFailureAndRetryStayAndTheIdIsNotReported()
    {
        // The host re-renders on every search or facet answer; that must not wipe a failure the link still waits on.
        var client = new ListMadeLaterClient { ListCount = 2, LaterReadsFail = true };
        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);
        cut.WaitForAssertion(() => Assert.Contains(
            "Kunne ikke hente listen nå. Prøv igjen om litt.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));

        cut.Render();
        await Task.Delay(500); // lets any work started by the render settle before judging

        Assert.Contains("Kunne ikke hente listen nå. Prøv igjen om litt.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Single(cut.FindAll("button.munin-explorer-retry"));
        Assert.Empty(_ownListReported);
    }
}
