using Bunit;

namespace Fhi.Munin.Explorer.Tests;

public partial class VariableListViewTest
{
    [Fact]
    public void OwnListId_WhenTheRereadFailedAndALaterCreateIsRefused_ThenTheAlertSaysTheSaveFailure()
    {
        // The alert says the most recent failure: a refused create after the failed reread must not leave the older lists sentence.
        var client = new ListMadeLaterClient { ListCount = 2, LaterReadsFail = true };
        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);
        cut.WaitForAssertion(() => Assert.Contains(
            "Kunne ikke hente listen nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));

        client.CreateThrows = true;
        CreateField(cut).Change("Hjerte og kar");
        Press(cut, "Opprett liste");

        cut.WaitForAssertion(() => Assert.Contains(
            "Kunne ikke lagre nå. Prøv igjen om litt.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
    }
}
