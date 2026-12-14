using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A speech bubble after a row's name says the reader has notes on it (ADO 118719): read with the row header in
/// words, there from the first saved note and gone once the notes are cleared, without reloading the list.
/// </summary>
public partial class ListRowPanelTest
{
    private const string NoteMark = ".munin-explorer-list-note";

    private static AngleSharp.Dom.IElement? RowNoteMark(IRenderedComponent<VariableListView> cut, string name) =>
        cut.FindAll("tbody th[scope=row]")
            .Single(header => header.QuerySelector(".munin-explorer-dataitem-main__column__text")!.TextContent.Trim() == name)
            .QuerySelector(NoteMark);

    private static string RowNoteWords(IRenderedComponent<VariableListView> cut, string name) =>
        string.Join(" ", cut.FindAll("tbody th[scope=row]")
            .Single(header => header.QuerySelector(".munin-explorer-dataitem-main__column__text")!.TextContent.Trim() == name)
            .QuerySelectorAll(".screenreader-only")
            .Select(words => words.TextContent));

    [Fact]
    public void NoteMark_WhenARowHasNotes_ThenOnlyThatRowsHeaderSaysHarNotat()
    {
        var cut = RenderView(new PanelClient(DatabaseVersion with { Notes = "Spør om 2012" }, Age));

        var mark = RowNoteMark(cut, "Databaseversjon")!;
        Assert.Equal("true", mark.GetAttribute("aria-hidden"));
        Assert.Equal("Har notat", mark.GetAttribute("title"));
        Assert.Contains("Har notat", RowNoteWords(cut, "Databaseversjon"));
        Assert.Null(RowNoteMark(cut, "Alder"));
        Assert.DoesNotContain("Har notat", RowNoteWords(cut, "Alder"));
    }

    [Fact]
    public void NoteMark_WhenARowHasNotes_ThenTheBubbleIsHeldToTheNamesLastWordAndLeftOutOfTheNamesLabel()
    {
        var cut = RenderView(new PanelClient(DatabaseVersion with { Notes = "Spør om 2012" }));

        var mark = RowNoteMark(cut, "Databaseversjon")!;
        var name = mark.ParentElement!;
        Assert.Contains("munin-explorer-dataitem-main__column__text", name.ClassList);
        Assert.Equal("Databaseversjon\u00A0", name.TextContent);
        Assert.Empty(name.QuerySelectorAll(".screenreader-only"));
        Assert.Equal("BUTTON", name.ParentElement!.TagName);
        Assert.Equal("Har notat", name.ParentElement.QuerySelector(".screenreader-only")!.TextContent);
    }

    [Fact]
    public void NoteMark_WhenARowWhoseVariableHasLeftTheCatalogueHasNotes_ThenItsTextNameCarriesTheMarkAndTheWords()
    {
        var orphan = new VariableListItem { VariableId = Guid.NewGuid(), Notes = "Spør om 2012" };
        var cut = RenderView(new PanelClient(DatabaseVersion, orphan));

        var mark = RowNoteMark(cut, "Variabelen er ikke tilgjengelig lenger")!;
        Assert.Equal("SPAN", mark.ParentElement!.TagName);
        Assert.Equal("TH", mark.ParentElement.ParentElement!.TagName);
        Assert.Contains("Har notat", RowNoteWords(cut, "Variabelen er ikke tilgjengelig lenger"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void NoteMark_WhenTheNotesAreBlank_ThenTheRowHasNoMark(string notes)
    {
        var cut = RenderView(new PanelClient(DatabaseVersion with { Notes = notes }));

        Assert.Empty(cut.FindAll(NoteMark));
    }

    [Fact]
    public void NoteMark_WhenTheReaderReadsInEnglish_ThenTheMarkSaysHasNotes()
    {
        var cut = RenderView(new PanelClient(DatabaseVersion with { Notes = "Ask about 2012" }), language: "en");

        Assert.Equal("Has notes", RowNoteMark(cut, "Databaseversjon")!.GetAttribute("title"));
        Assert.Contains("Has notes", RowNoteWords(cut, "Databaseversjon"));
    }

    [Fact]
    public void NoteMark_WhenAFirstNoteIsSaved_ThenTheMarkAppears()
    {
        var client = new PanelClient(DatabaseVersion);
        var cut = RenderView(client);
        Assert.Null(RowNoteMark(cut, "Databaseversjon"));

        OpenNotes(cut).Change("Spør om 2012");

        cut.WaitForAssertion(() => Assert.NotNull(RowNoteMark(cut, "Databaseversjon")));
    }

    [Fact]
    public async Task NoteMark_WhenTheReadNotesAreCleared_ThenTheMarkStaysWhileTheWriteIsOutAndGoesWhenItLands()
    {
        var gate = new TaskCompletionSource();
        var client = new PanelClient(DatabaseVersion with { Notes = "Spør om 2012" }) { NotesGate = gate };
        var cut = RenderView(client);

        OpenNotes(cut).Change("");
        cut.WaitForAssertion(() => Assert.Single(client.NotesWritten));
        Assert.NotNull(RowNoteMark(cut, "Databaseversjon"));

        await cut.InvokeAsync(gate.SetResult);
        cut.WaitForAssertion(() => Assert.Null(RowNoteMark(cut, "Databaseversjon")));
    }

    [Theory]
    [InlineData("refused")]
    [InlineData("failed")]
    [InlineData("throttled")]
    public void NoteMark_WhenALaterWriteDoesNotLand_ThenTheMarkFollowsTheSaveThatDid(string outcome)
    {
        var client = new PanelClient(DatabaseVersion);
        var cut = RenderView(client);
        OpenNotes(cut).Change("Spør om 2012");
        cut.WaitForAssertion(() => Assert.NotNull(RowNoteMark(cut, "Databaseversjon")));

        client.NotesAnswer = outcome switch
        {
            "refused" => new(DesiredDataOutcome.Refused, 1500, 1600),
            "failed" => null,
            _ => client.NotesAnswer,
        };
        client.NotesThrottled = outcome == "throttled";
        OpenNotesField(cut).Change("Spør om 2012 og 2013");

        cut.WaitForAssertion(() => Assert.Equal(2, client.NotesWritten.Count));
        cut.WaitForAssertion(() => Assert.NotEqual("", NotesStatusText(cut, OpenNotesField(cut))));
        Assert.NotNull(RowNoteMark(cut, "Databaseversjon"));
    }

    [Fact]
    public void NoteMark_WhenSavedNotesAreClearedAndALaterWriteFails_ThenNoMarkComesBackFromTheOldRead()
    {
        var client = new PanelClient(DatabaseVersion with { Notes = "Spør om 2012" });
        var cut = RenderView(client);
        OpenNotes(cut).Change("");
        cut.WaitForAssertion(() => Assert.Null(RowNoteMark(cut, "Databaseversjon")));

        client.NotesAnswer = null;
        OpenNotesField(cut).Change("Ny tekst");

        cut.WaitForAssertion(() => Assert.Equal(2, client.NotesWritten.Count));
        cut.WaitForAssertion(() => Assert.NotEqual("", NotesStatusText(cut, OpenNotesField(cut))));
        Assert.Null(RowNoteMark(cut, "Databaseversjon"));
    }

    [Fact]
    public void NoteMark_WhenTheApiRefusesTheNotes_ThenNoMarkIsShownForTextThatWasNotSaved()
    {
        var client = new PanelClient(DatabaseVersion) { NotesAnswer = new(DesiredDataOutcome.Refused, 1500, 1600) };
        var cut = RenderView(client);

        OpenNotes(cut).Change("Spør om 2012");

        cut.WaitForAssertion(() => Assert.Equal("true", OpenNotesField(cut).GetAttribute("aria-invalid")));
        Assert.Null(RowNoteMark(cut, "Databaseversjon"));
    }

    [Fact]
    public void NoteMark_WhenTheSaveFails_ThenTheNotesTheListReadStillShowTheMark()
    {
        // A failed save keeps the text on screen as unsaved; the API still holds the old notes.
        var client = new PanelClient(DatabaseVersion with { Notes = "Spør om 2012" }) { NotesAnswer = null };
        var cut = RenderView(client);

        OpenNotes(cut).Change("");

        cut.WaitForAssertion(() => Assert.Equal("Kunne ikke lagre notatene nå. Prøv igjen om litt.", NotesStatusText(cut, OpenNotesField(cut))));
        Assert.NotNull(RowNoteMark(cut, "Databaseversjon"));
    }

    [Fact]
    public async Task NoteMark_WhenASaveLandsWithANewerTextQueuedThatIsRefused_ThenTheMarkFollowsTheLandedSave()
    {
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        var client = new PanelClient(DatabaseVersion);
        client.NotesGates.Enqueue((first, new DesiredDataResult(DesiredDataOutcome.Saved)));
        client.NotesGates.Enqueue((second, new DesiredDataResult(DesiredDataOutcome.Refused, 1500, 1600)));
        var cut = RenderView(client);

        OpenNotes(cut).Change("Spør om 2012");
        OpenNotesField(cut).Change(new string('x', 1600));
        await cut.InvokeAsync(first.SetResult);
        cut.WaitForAssertion(() => Assert.Equal(2, client.NotesWritten.Count));
        await cut.InvokeAsync(second.SetResult);

        cut.WaitForAssertion(() => Assert.Equal("true", OpenNotesField(cut).GetAttribute("aria-invalid")));
        Assert.NotNull(RowNoteMark(cut, "Databaseversjon"));
    }
}
