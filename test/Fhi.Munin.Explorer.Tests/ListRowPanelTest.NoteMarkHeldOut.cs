using Bunit;
using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Tests;

public partial class ListRowPanelTest
{
    [Fact]
    public void NoteMark_WhenALaterWriteFailsAfterASaveLanded_ThenTheMarkStillShowsWhatTheApiHolds()
    {
        var client = new PanelClient(DatabaseVersion);
        var cut = RenderView(client);

        OpenNotes(cut).Change("A");
        cut.WaitForAssertion(() => Assert.NotNull(RowNoteMark(cut, "Databaseversjon")));

        client.NotesAnswer = null;
        OpenNotesField(cut).Change("B");

        cut.WaitForAssertion(() => Assert.Equal(2, client.NotesWritten.Count));
        cut.WaitForAssertion(() => Assert.StartsWith("Kunne ikke lagre", NotesStatusText(cut, OpenNotesField(cut))));
        Assert.NotNull(RowNoteMark(cut, "Databaseversjon"));
    }
}
