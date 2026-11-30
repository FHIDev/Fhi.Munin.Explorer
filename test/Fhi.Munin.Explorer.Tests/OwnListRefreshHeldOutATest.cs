using Bunit;
using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Tests;

public partial class VariableListViewTest
{
    private sealed class SecondListsReadFailsClient : ListClient
    {
        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default)
        {
            if (ListsCalls >= 1)
            {
                // The failed refresh raises Changed; its page read must still be out when the failure is handled.
                StallPageReads = true;
                _ = base.GetMyListsAsync(cancellationToken);
                throw new InvalidOperationException("too many requests");
            }

            return base.GetMyListsAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task OwnListLink_WhenAPageReadLandsAfterTheFailedRefresh_ThenTheFailureAndRetryStayShown()
    {
        // A page read started by the failed refresh's Changed must not wipe the failure the link is waiting on.
        var client = new SecondListsReadFailsClient { ListCount = 2 };
        var cut = RenderOwnListLink(client, Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains(
            "Kunne ikke hente listen nå. Prøv igjen om litt.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));

        client.ReleaseVariables();
        await Task.Delay(500);

        Assert.Contains("Kunne ikke hente listen nå. Prøv igjen om litt.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Single(cut.FindAll("button.munin-explorer-retry"));
    }
}
