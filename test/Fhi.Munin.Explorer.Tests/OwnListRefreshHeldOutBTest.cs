using Bunit;
using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Tests;

public partial class VariableListViewTest
{
    private sealed class CountsAtRefreshClient : ListClient
    {
        public int? VariablesCallsAtRefresh { get; private set; }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default)
        {
            if (ListsCalls >= 1)
            {
                VariablesCallsAtRefresh ??= VariablesCalls;
            }

            return base.GetMyListsAsync(cancellationToken);
        }
    }

    [Fact]
    public void OwnListLink_WhenTheIdIsMissing_ThenOnlyTheListsAreReadAgainAndNoMembershipIsWalked()
    {
        // The refresh is for the lists; walking the membership of the list being left costs calls in the mount burst.
        var client = new CountsAtRefreshClient { ListCount = 2 };
        var cut = RenderOwnListLink(client, Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains(
            "Fant ikke variabellisten lenken viser til.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));

        Assert.Equal(client.VariablesCallsAtRefresh, client.VariablesCalls);
    }
}
