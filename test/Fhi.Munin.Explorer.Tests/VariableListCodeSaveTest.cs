using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A codes save whose picker is no longer on the page: the row shows what it stored, the reader is told when it
/// failed, and no picker opens on older codes meanwhile (Fhi.Metadata-l9l2n.246).
/// </summary>
public class VariableListCodeSaveTest : ExplorerTestContext
{
    private const string Failed = "Kunne ikke lagre ønskede data nå. Prøv igjen om litt.";

    private const string NoteFailed = "Kunne ikke lagre notatene nå. Prøv igjen om litt.";
    private const string AlertRegion = "div[role=alert][aria-live=assertive]";

    private static readonly Guid Cancer = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Heart = new("22222222-2222-2222-2222-222222222222");

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static readonly VariableListItem Diagnosis = new()
    {
        ItemId = new Guid("83ced574-6d32-447e-ad65-c54c63327476"),
        VariableId = new Guid("bc8a6515-af36-44d0-aa10-b498813327b4"),
        VariableName = "Hoveddiagnose",
        DatasamlingId = new Guid("2b0d8a54-7f1e-4b53-8d1a-9a3f3a9f0c01"),
        DesiredDataFreeText = "tekst i Kreft",
    };

    private static readonly VariableListItem Cause = new()
    {
        ItemId = new Guid("5a1f4c52-0f0e-4c43-9f0c-2f6f0f7c9a11"),
        VariableId = new Guid("0c027ce6-2994-45bf-99ec-facad3d1703e"),
        VariableName = "Dødsårsak",
        DatasamlingId = new Guid("2b0d8a54-7f1e-4b53-8d1a-9a3f3a9f0c01"),
    };

    // Everything under E is chosen, so unticking E1 reads E's codes first and a «Lagre» meanwhile waits.
    private static readonly VariableListItem WholeE = Diagnosis with
    {
        DesiredDataCodes = [new DesiredCodeView { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = "node", Code = "E", Count = 2 }],
    };

    private static TaskCompletionSource<T> Held<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class SaveClient(params VariableListItem[] items) : EmptyMuninExplorerClient
    {
        public List<(Guid List, string? FreeText, string Codes)> Writes { get; } = [];

        public TaskCompletionSource<DesiredDataResult>? Answer { get; set; }

        public TaskCompletionSource<KodeverkCodePage?> Untick { get; } = Held<KodeverkCodePage?>();

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
                [new VariableList { Id = Cancer, Name = "Kreft", VariableCount = 1 }, new VariableList { Id = Heart, Name = "Hjerte", VariableCount = 1 }]);

        public Task Read { get; set; } = Task.CompletedTask;

        public List<VariableDatasamlingKey> Removed { get; } = [];

        public bool RemoveFails { get; set; }

        public override Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> removed, CancellationToken cancellationToken = default)
        {
            if (RemoveFails)
            {
                throw new HttpRequestException("down");
            }

            Removed.AddRange(removed);
            return Task.FromResult(true);
        }

        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            var shown = id == Cancer ? items : new[] { Diagnosis with { ItemId = Guid.NewGuid(), DesiredDataFreeText = "tekst i Hjerte" } };
            await Read;
            shown = [.. shown.Where(item => !Removed.Contains(VariableDatasamlingKey.Of(item)))];
            return new Page<VariableListItem> { Items = shown, TotalCount = shown.Length, PageNumber = 1, Size = pageSize, TotalPages = 1 };
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Navn", KodeverkLinks = [Icd10] });

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            node == "E" ? Untick.Task : Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage
            {
                Total = 3,
                CodeCount = 22141,
                Codes =
                [
                    new KodeverkCodeHit { Value = "E", Name = "Endokrine", HasChildren = true, Count = 2 },
                    new KodeverkCodeHit { Value = "Q1", Name = "Misdannelse" },
                    new KodeverkCodeHit { Value = "Q2", Name = "Leddfeil" },
                ],
            });

        public KodeverkCodePage UnderE { get; } = new()
        {
            Total = 2,
            Codes =
            [
                new KodeverkCodeHit { Value = "E1", Name = "Diabetes", Ancestors = ["E"] },
                new KodeverkCodeHit { Value = "E2", Name = "Struma", Ancestors = ["E"] },
            ],
        };

        public override Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(UnderE);

        public override Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
            Guid id, Guid itemId, string? freeText, IReadOnlyList<DesiredCodeChoice> choices,
            CancellationToken cancellationToken = default)
        {
            Writes.Add((id, freeText, string.Join(",", choices.Select(c => c.Code))));
            return Answer?.Task ?? Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }

        public override Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
            Guid id, Guid itemId, string? desiredData, CancellationToken cancellationToken = default) =>
            FreeTextFails is { } failure ? throw failure : Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));

        public TaskCompletionSource<DesiredDataResult> NoteAnswer { get; set; } = Held<DesiredDataResult>();

        public override Task<DesiredDataResult> SetMyListItemNotesAsync(
            Guid id, Guid itemId, string? notes, CancellationToken cancellationToken = default) =>
            NoteAnswer.Task;

        public override Task<SharedList?> GetSharedListAsync(string? code, CancellationToken cancellationToken = default) =>
            Task.FromResult<SharedList?>(new SharedList("Delt liste", []));

        public override Task<bool> DeleteMyListAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Exception? FreeTextFails { get; set; }

        public override Task<bool> RemoveVariablesFromMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private IRenderedComponent<VariableListView> List(SaveClient client)
    {
        Services.AddSingleton(new CodePickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        return Mounted();
    }

    private IRenderedComponent<VariableListView> Mounted()
    {
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        ToggleRow(cut, "Hoveddiagnose");
        cut.WaitForElement("[role=tablist]");
        return cut;
    }

    private static void ToggleRow(IRenderedComponent<VariableListView> cut, string name)
    {
        cut.WaitForElement("tr.munin-explorer-data-list__item");
        cut.FindAll("tr.munin-explorer-data-list__item th[scope=row] button")
            .First(b => b.TextContent.Contains(name, StringComparison.Ordinal)).Click(new MouseEventArgs { Detail = 1 });
    }

    private static IElement OpenButton(IRenderedComponent<VariableListView> cut) => cut.WaitForElement("button[aria-controls$='-picker']");

    private static void PressOpen(IRenderedComponent<VariableListView> cut) => OpenButton(cut).Click(new MouseEventArgs { Detail = 1 });

    private static void Press(IRenderedComponent<VariableListView> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click();

    private static void Tick(IRenderedComponent<VariableListView> cut, string code)
    {
        cut.WaitForElement("[role=treeitem]");
        cut.FindAll("[role=treeitem]").First(r => r.QuerySelector(".munin-explorer-codetree__code")!.TextContent == code)
            .QuerySelector(".munin-explorer-codetree__row")!.Click(new MouseEventArgs { Detail = 1 });
    }

    // The picker opened, Q1 ticked and «Lagre» pressed, with the answer still out.
    private (IRenderedComponent<VariableListView> Cut, SaveClient Client) WhileSaving(params VariableListItem[] items) =>
        WhileSaving(new SaveClient(items));

    private (IRenderedComponent<VariableListView> Cut, SaveClient Client) WhileSaving(SaveClient client)
    {
        client.Answer = Held<DesiredDataResult>();
        var cut = List(client);
        PressOpen(cut);
        Tick(cut, "Q1");
        Press(cut, "Lagre");
        return (cut, client);
    }

    // E1 unticked and «Lagre» pressed, with the read the untick needs still out: nothing is sent yet.
    private (IRenderedComponent<VariableListView> Cut, SaveClient Client) WhileWaiting()
    {
        var client = new SaveClient(WholeE);
        var cut = List(client);
        PressOpen(cut);
        cut.WaitForElement("input[type=search]").Input("diabetes");
        cut.Find("input[type=search]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        cut.WaitForAssertion(() => Assert.Contains("Diabetes", cut.Markup));
        Tick(cut, "E1");
        Press(cut, "Lagre");
        Assert.Empty(client.Writes);
        return (cut, client);
    }

    private static void Remove(IRenderedComponent<VariableListView> cut, string name)
    {
        cut.FindAll("tr.munin-explorer-data-list__item").Single(r => r.TextContent.Contains(name, StringComparison.Ordinal))
            .QuerySelectorAll("button").Last(b => b.TextContent.Contains("Fjern", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(((SaveClient)cut.Services.GetRequiredService<IMuninExplorerClient>()).Removed));
    }

    // For what must not happen: an answer held above continues on the thread pool, so it gets time to land first.
    private static async Task SettleAsync(IRenderedComponent<VariableListView> cut)
    {
        await Task.Delay(100);
        await cut.InvokeAsync(() => { });
    }

    private static void ChangeList(IRenderedComponent<VariableListView> cut, bool back = false)
    {
        cut.FindAll("select").Single(s => s.TextContent.Contains("Hjerte", StringComparison.Ordinal)).Change((back ? Cancer : Heart).ToString());
        cut.WaitForAssertion(() => Assert.Contains(back ? "tekst i Kreft" : "tekst i Hjerte", cut.Markup));
    }

    private static string RowStatus(IRenderedComponent<VariableListView> cut) =>
        OpenButton(cut).ParentElement!.QuerySelector("p[role=status]")!.TextContent;

    private static string Cell(IRenderedComponent<VariableListView> cut) =>
        cut.Find("td.munin-explorer-dataitem-main__desiredData").TextContent;

    // Focus stays on the pressed button, so it is aria-disabled and not disabled, and the row says why a press opens nothing.
    [Fact]
    public void Save_WhenTheRowsButtonClosedThePickerBeforeTheAnswer_ThenNoPickerOpensUntilTheRowHasTheStoredCodes()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        Assert.Null(OpenButton(cut).GetAttribute("aria-disabled"));
        Assert.Equal("", RowStatus(cut));
        PressOpen(cut);

        Assert.Equal("true", OpenButton(cut).GetAttribute("aria-disabled"));
        Assert.False(OpenButton(cut).HasAttribute("disabled"));
        Assert.Equal("Lagrer …", RowStatus(cut));
        PressOpen(cut);
        Assert.Equal("false", OpenButton(cut).GetAttribute("aria-expanded"));
        Assert.Equal("Lagrer …", RowStatus(cut));

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        cut.WaitForAssertion(() => Assert.StartsWith("Lagret", RowStatus(cut)));
        Assert.Null(OpenButton(cut).GetAttribute("aria-disabled"));
        Assert.Contains("Q1", Cell(cut));

        client.Answer = null;
        PressOpen(cut);
        Tick(cut, "Q2");
        Press(cut, "Lagre");
        cut.WaitForAssertion(() => Assert.Equal(["Q1", "Q1,Q2"], client.Writes.Select(w => w.Codes)));
    }

    // The client gives up after 30 seconds with this exception, so the row's button never stays off.
    [Fact]
    public void Save_WhenItTimesOutAfterThePickerIsClosed_ThenTheRowSaysSoAndTheButtonIsBack()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        PressOpen(cut);

        client.Answer!.SetException(new TaskCanceledException("timed out"));

        cut.WaitForAssertion(() => Assert.Equal(Failed, RowStatus(cut)));
        Assert.Contains("infobox", OpenButton(cut).ParentElement!.QuerySelector("p[role=status]")!.ClassList);
        Assert.Null(OpenButton(cut).GetAttribute("aria-disabled"));
        Assert.DoesNotContain("Q1", Cell(cut));

        PressOpen(cut);
        Assert.Equal("", RowStatus(cut));
    }

    [Fact]
    public void Save_WhenItFailsAfterAvbryt_ThenTheRowSaysSo()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        Press(cut, "Avbryt");

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

        cut.WaitForAssertion(() => Assert.Equal(Failed, RowStatus(cut)));
    }

    // A request that never ends would keep the row's next «Ønskede data» waiting for as long as the page is open.
    [Fact]
    public void Save_WhenItsRequestThrows_ThenNoRequestIsOutForTheRow()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        Assert.True(saves.RequestOut(Cancer, VariableDatasamlingKey.Of(Diagnosis)));

        client.Answer!.SetException(new HttpRequestException("down"));

        cut.WaitForAssertion(() => Assert.False(saves.RequestOut(Cancer, VariableDatasamlingKey.Of(Diagnosis))));
    }

    [Fact]
    public void Save_WhenItFailsWhileThePickerIsOpen_ThenOnlyThePickerSaysSo()
    {
        var (cut, client) = WhileSaving(Diagnosis);

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]"), a => a.TextContent.Contains(Failed, StringComparison.Ordinal)));
        Assert.Equal("", RowStatus(cut));
        Assert.Equal("true", OpenButton(cut).GetAttribute("aria-expanded"));
    }

    // The row's own line is not on the page then.
    [Fact]
    public void Save_WhenItFailsAfterTheRowIsClosed_ThenTheListsAlertSaysSo()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        ToggleRow(cut, "Hoveddiagnose");

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]"), a => a.TextContent.Contains(Failed, StringComparison.Ordinal)));
    }

    // The row is open then, but its line is in the Data tab.
    [Fact]
    public void Save_WhenItFailsWhileAnotherTabOfTheRowIsShown_ThenTheListsAlertSaysSo()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        PressOpen(cut);
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Contains("Mine notater", StringComparison.Ordinal)).Click();

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]"), a => a.TextContent.Contains(Failed, StringComparison.Ordinal)));
    }

    [Fact]
    public void Save_WhenPressedAgainWhileItIsOut_ThenItIsSentOnce()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        Press(cut, "Lagre");

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));

        cut.WaitForAssertion(() => Assert.StartsWith("Lagret", RowStatus(cut)));
        Assert.Single(client.Writes);
    }

    // The same variable is in both lists, so an answer kept by row alone would show in the list the reader went to.
    [Theory]
    [InlineData(DesiredDataOutcome.Saved)]
    [InlineData(DesiredDataOutcome.NotFound)]
    public async Task Save_WhenAnsweredAfterTheReaderChangedList_ThenTheNewListShowsAndSaysNothing(DesiredDataOutcome outcome)
    {
        var (cut, client) = WhileSaving(Diagnosis);
        ChangeList(cut);

        client.Answer!.SetResult(new DesiredDataResult(outcome));
        await SettleAsync(cut);
        Assert.DoesNotContain(Failed, cut.Markup);

        ToggleRow(cut, "Hoveddiagnose");
        Assert.Null(OpenButton(cut).GetAttribute("aria-disabled"));
        Assert.Equal("", RowStatus(cut));
        Assert.DoesNotContain("Q1", Cell(cut));
        Assert.DoesNotContain(Failed, cut.Markup);

        ChangeList(cut, back: true);
        if (cut.FindAll("button[aria-controls$='-picker']").Count == 0)
        {
            ToggleRow(cut, "Hoveddiagnose");
        }

        Assert.Null(OpenButton(cut).GetAttribute("aria-disabled"));
        Assert.DoesNotContain("Lagrer …", cut.Markup);
        Assert.Equal(outcome != DesiredDataOutcome.Saved, cut.Markup.Contains(Failed, StringComparison.Ordinal));
    }

    // The picker is open until the answer is there, so a «Lagrer …» read aloud then is about a save that is over.
    [Fact]
    public void Save_WhenThePickerIsOpenUntilTheAnswer_ThenTheRowNeverSaysLagrer()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        var said = new List<string>();
        cut.OnMarkupUpdated += (_, _) => said.Add(RowStatus(cut));

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));

        cut.WaitForAssertion(() => Assert.StartsWith("Lagret", RowStatus(cut)));
        Assert.NotEmpty(said);
        Assert.DoesNotContain("Lagrer …", said);
    }

    // Its rows are older than the codes, and a picker opened on them would store the old ones over the new.
    [Fact]
    public async Task Save_WhenStoredWhileTheRowsAreReadAgain_ThenTheRowKeepsTheStoredCodes()
    {
        var (cut, client) = WhileSaving(Diagnosis, Cause);
        ToggleRow(cut, "Hoveddiagnose");
        var read = Held<bool>();
        client.Read = read.Task;
        Remove(cut, "Dødsårsak");

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        cut.WaitForAssertion(() => Assert.Contains("Q1", Cell(cut)));
        read.SetResult(true);
        await SettleAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("tr.munin-explorer-data-list__item")));
        Assert.Contains("Q1", Cell(cut));
    }

    // A read asked for after the save is newer than it, and may hold what the reader chose in another window.
    [Fact]
    public void Save_WhenTheRowsAreReadAfterIt_ThenTheRowShowsWhatTheReadBrings()
    {
        VariableListItem[] items = [Diagnosis, Cause];
        var (cut, client) = WhileSaving(items);
        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        cut.WaitForAssertion(() => Assert.Contains("Q1", Cell(cut)));

        items[0] = Diagnosis with { DesiredDataCodes = [new DesiredCodeView { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = "code", Code = "Q2" }] };
        Remove(cut, "Dødsårsak");

        cut.WaitForAssertion(() => Assert.Contains("Q2", Cell(cut)));
        Assert.DoesNotContain("Q1", Cell(cut));
    }

    // The alert has one message at a time, so a failure behind another one is not gone with it.
    [Fact]
    public void Save_WhenItsFailureStandsBehindAnotherMessage_ThenItIsSaidWhenThatOneGoes()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        ToggleRow(cut, "Hoveddiagnose");
        client.RemoveFails = true;
        cut.Find("tr.munin-explorer-data-list__item")
            .QuerySelectorAll("button").Last(b => b.TextContent.Contains("Fjern", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.NotEqual("", Alert(cut)));
        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.Services.GetRequiredService<VariableListState>().CodeSaves.Failures(Cancer)));
        Assert.NotEqual(Failed, Alert(cut));

        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("ny tekst");

        cut.WaitForAssertion(() => Assert.Equal(Failed, Alert(cut)));
    }

    // The text's failure has a region of its own, so neither sentence waits for the other, also with the same words.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Save_WhenTheTextOnTheRowHasFailedToo_ThenBothAreSaidAtOnce(bool sameWords)
    {
        var (cut, client) = WhileSaving(Diagnosis);
        ToggleRow(cut, "Hoveddiagnose");
        client.FreeTextFails = sameWords ? new HttpRequestException("down") : new MuninExplorerRateLimitedException(null);
        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("en tekst");
        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

        cut.WaitForAssertion(() => Assert.Equal(Failed, Alert(cut)));
        var text = Assert.Single(
            cut.FindAll("[role=alert][id*='-desired-data-failure-']").Select(region => region.TextContent.Trim()), said => said != "");
        Assert.Equal(sameWords, text == Failed);
    }

    // Through the picker itself: what its request carried decides whether the text is saved.
    [Fact]
    public void Save_WhenTheTextOnTheRowHadFailedAndTheCodesStoreIt_ThenItsSentenceGoes()
    {
        var client = new SaveClient(Diagnosis) { Answer = Held<DesiredDataResult>(), FreeTextFails = new HttpRequestException("down") };
        var cut = List(client);
        IEnumerable<string> Said() => cut.FindAll("[role=alert][id*='-desired-data-failure-']").Select(region => region.TextContent.Trim());
        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("en tekst");
        cut.WaitForAssertion(() => Assert.Contains(Said(), said => said != ""));

        PressOpen(cut);
        Tick(cut, "Q1");
        Press(cut, "Lagre");
        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));

        cut.WaitForAssertion(() => Assert.All(Said(), Assert.Empty));
        Assert.Equal("en tekst", Assert.Single(client.Writes).FreeText);
        Assert.Equal("en tekst", cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").GetAttribute("value"));
    }

    private static string Alert(IRenderedComponent<VariableListView> cut) =>
        cut.Find(AlertRegion).TextContent.Trim();

    private static void SelectNotes(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("[role=tab]").Single(tab => tab.TextContent.Contains("notater", StringComparison.OrdinalIgnoreCase)).Click();

    private static void WriteNote(IRenderedComponent<VariableListView> cut, string text)
    {
        SelectNotes(cut);
        cut.Find("[role=tabpanel]:not([hidden]) textarea").Change(text);
    }

    // The note's and the codes' saves have both failed with their row closed, and the codes' failure stands in front.
    private (IRenderedComponent<VariableListView> Cut, SaveClient Client) WithAFailedNoteBehindTheCodes()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        WriteNote(cut, "et notat");
        ToggleRow(cut, "Hoveddiagnose");
        client.NoteAnswer.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        cut.WaitForAssertion(() => Assert.Equal(NoteFailed, Alert(cut)));
        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        cut.WaitForAssertion(() => Assert.Equal(Failed, Alert(cut)));
        return (cut, client);
    }

    [Fact]
    public void Save_WhenItsFailureStandsBeforeANotes_ThenTheNotesIsSaidWhenTheCodesHasGone()
    {
        var (cut, _) = WithAFailedNoteBehindTheCodes();

        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("ny tekst");
        cut.WaitForAssertion(() => Assert.Equal(NoteFailed, Alert(cut)));

        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("enda en tekst");
        cut.WaitForAssertion(() => Assert.Equal("", Alert(cut)));
    }

    // The field said it, so the next change is after it was read, and the row closed after that has nothing to add.
    [Fact]
    public void Save_WhenTheNotesFailureBehindItHasBeenSaidUnderItsField_ThenTheAlertDoesNotSayItAgain()
    {
        var (cut, _) = WithAFailedNoteBehindTheCodes();
        ToggleRow(cut, "Hoveddiagnose");
        SelectNotes(cut);
        Assert.Contains(NoteFailed, cut.Find("[role=tabpanel]:not([hidden])").TextContent);

        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("ny tekst");
        ToggleRow(cut, "Hoveddiagnose");

        cut.WaitForAssertion(() => Assert.Equal("", Alert(cut)));
    }

    // Kept past the note it was about, it would say that a note stored since, or a row gone since, was not saved.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Save_WhenTheNoteBehindItIsStoredOrItsRowRemoved_ThenTheNotesFailureIsNotSaid(bool stored)
    {
        var (cut, client) = WithAFailedNoteBehindTheCodes();
        if (stored)
        {
            client.NoteAnswer = Held<DesiredDataResult>();
            ToggleRow(cut, "Hoveddiagnose");
            WriteNote(cut, "et nytt notat");
            ToggleRow(cut, "Hoveddiagnose");
            client.NoteAnswer.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }
        else
        {
            Remove(cut, "Hoveddiagnose");
        }

        await SettleAsync(cut);

        Assert.DoesNotContain(NoteFailed, cut.Markup);
    }

    // The host's link to another list is followed while the view is being mounted, before the first list has said anything.
    [Fact]
    public async Task Render_WhenASaveFailedMeanwhileAndALinkOpensAnotherList_ThenItIsSaidWhenTheReaderComesBack()
    {
        var (_, client) = WhileSaving(Diagnosis);
        await DisposeComponentsAsync();
        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        var state = Services.GetRequiredService<VariableListState>();
        SpinWait.SpinUntil(() => state.CodeSaves.Failures(Cancer).Any(), TimeSpan.FromSeconds(5));

        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no").Add(c => c.OwnListId, Heart));
        cut.WaitForAssertion(() => Assert.Contains("tekst i Hjerte", cut.Markup));
        ChangeList(cut, back: true);

        cut.WaitForAssertion(() => Assert.Equal(Failed, Alert(cut)));
    }

    // Stands in for the explorer's tabs: the list view goes with its tab, and a new one is mounted in the same scope.
    private sealed class Tabs : ComponentBase
    {
        [Parameter] public bool ListShown { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (ListShown)
            {
                builder.OpenComponent<VariableListView>(0);
                builder.AddAttribute(1, nameof(VariableListView.IsAuthenticated), true);
                builder.AddAttribute(2, nameof(VariableListView.Language), "no");
                builder.CloseComponent();
            }
        }
    }

    // A screen reader reads a change in the region, and not reliably a region that comes with its text in it.
    [Fact]
    public async Task Render_WhenASaveFailedWhileNoViewWasMounted_ThenTheAlertIsDrawnEmptyBeforeItSaysSo()
    {
        var (_, client) = WhileSaving(Diagnosis);
        await DisposeComponentsAsync();
        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        var state = Services.GetRequiredService<VariableListState>();
        SpinWait.SpinUntil(() => state.CodeSaves.Failures(Cancer).Any(), TimeSpan.FromSeconds(5));
        var cut = Render<Tabs>(p => p.Add(c => c.ListShown, false));
        var said = new List<string>();
        cut.OnMarkupUpdated += (_, _) => said.AddRange(cut.FindAll(AlertRegion).Select(region => region.TextContent.Trim()));

        cut.Render(p => p.Add(c => c.ListShown, true));

        cut.WaitForAssertion(() => Assert.Contains(Failed, said));
        Assert.Equal("", said[0]);
        Assert.Equal(Failed, cut.Find(AlertRegion).TextContent.Trim());
    }

    // In the explorer the list view goes when the reader opens the search tab, and a new one is mounted when they come back.
    [Fact]
    public async Task Save_WhenTheFreeTextIsChangedInAViewMountedMeanwhile_ThenItCarriesTheNewText()
    {
        var (_, client) = WhileWaiting();
        await DisposeComponentsAsync();
        var cut = Mounted();
        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("ny tekst");

        client.Untick.SetResult(client.UnderE);

        cut.WaitForAssertion(() => Assert.Equal("ny tekst", Assert.Single(client.Writes).FreeText));
        cut.WaitForAssertion(() => Assert.StartsWith("Lagret", RowStatus(cut)));
    }

    // The explorer passes the shared list's code again to the view it mounts, before that one has said anything.
    [Fact]
    public async Task Save_WhenItFailedWhileNoViewWasMountedAndASharedListIsShownFirst_ThenItIsSaidWhenThatIsClosed()
    {
        var (_, client) = WhileSaving(Diagnosis);
        await DisposeComponentsAsync();
        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        var state = Services.GetRequiredService<VariableListState>();
        SpinWait.SpinUntil(() => state.CodeSaves.Failures(Cancer).Any(), TimeSpan.FromSeconds(5));
        Assert.Single(state.CodeSaves.Failures(Cancer));

        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no").Add(c => c.ShareCode, "AB12CD"));
        cut.WaitForAssertion(() => Assert.Contains("Delt liste", cut.Markup));
        Assert.DoesNotContain(Failed, cut.Markup);
        Press(cut, "Lukk delt liste");

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]"), a => a.TextContent.Contains(Failed, StringComparison.Ordinal)));
    }

    // The shared list has an alert of its own, and the list's comes back with the list.
    [Fact]
    public async Task Save_WhenItsFailureAndANotesStandAsASharedListIsOpened_ThenTheNotesIsSaidInAnEmptyRegionWhenThatIsClosed()
    {
        var (cut, _) = WithAFailedNoteBehindTheCodes();
        cut.Render(p => p.Add(c => c.ShareCode, "AB12CD"));
        cut.WaitForAssertion(() => Assert.Contains("Delt liste", cut.Markup));
        Assert.DoesNotContain(NoteFailed, cut.Markup);
        await SettleAsync(cut);
        await cut.InvokeAsync(() => Services.GetRequiredService<VariableListState>().CodeSaves.ForgetFailures(Cancer));
        var said = new List<string>();
        cut.OnMarkupUpdated += (_, _) => said.AddRange(cut.FindAll(AlertRegion).Select(region => region.TextContent.Trim()));

        Press(cut, "Lukk delt liste");

        cut.WaitForAssertion(() => Assert.Contains(NoteFailed, said));
        Assert.Equal("", said[0]);
        Assert.Equal(NoteFailed, Alert(cut));
    }

    // The next reader may be another person, and the note is not theirs.
    [Fact]
    public async Task SetAuthenticated_WhenANoteHadFailedBeforeTheSignOut_ThenTheNextReaderIsNotToldOfIt()
    {
        var (cut, _) = WithAFailedNoteBehindTheCodes();
        var said = new List<string>();
        cut.OnMarkupUpdated += (_, _) => said.AddRange(cut.FindAll(AlertRegion).Select(region => region.TextContent.Trim()));

        cut.Render(p => p.Add(c => c.IsAuthenticated, false));
        cut.WaitForAssertion(() => Assert.DoesNotContain("Hoveddiagnose", cut.Markup));
        Assert.DoesNotContain(NoteFailed, cut.Markup);
        said.Clear();
        cut.Render(p => p.Add(c => c.IsAuthenticated, true));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("tr.munin-explorer-data-list__item")));
        await SettleAsync(cut);
        Assert.NotEmpty(said);
        Assert.All(said, Assert.Empty);
    }

    [Fact]
    public async Task Save_WhenItsListIsDeletedWhileItWaits_ThenItIsNotSent()
    {
        var (cut, client) = WhileWaiting();
        await cut.InvokeAsync(() => cut.Services.GetRequiredService<VariableListState>().DeleteAsync(Cancer));

        client.Untick.SetResult(client.UnderE);
        await SettleAsync(cut);

        Assert.Empty(client.Writes);
        Assert.DoesNotContain(Failed, cut.Markup);
    }

    // The next reader at the screen is another one, and neither sends nor hears of the first one's codes.
    [Fact]
    public async Task Save_WhenTheReaderSignsOutWhileItWaits_ThenItIsNotSentAndNothingIsSaid()
    {
        var (cut, client) = WhileWaiting();
        var state = cut.Services.GetRequiredService<VariableListState>();
        await cut.InvokeAsync(() => state.SetAuthenticated(false));
        await cut.InvokeAsync(() => state.SetAuthenticated(true));

        client.Untick.SetResult(client.UnderE);
        await SettleAsync(cut);

        Assert.Empty(client.Writes);
        Assert.DoesNotContain(Failed, cut.Markup);
        Assert.Empty(state.CodeSaves.Failures(Cancer));
    }

    // A live region is read again when its text changes, so a press or a new drawing must leave the line as it is.
    [Fact]
    public void Save_WhenTheListIsDrawnAgainWhileItIsOut_ThenTheRowsLineIsLeftAsItIs()
    {
        var (cut, _) = WhileSaving(Diagnosis);
        PressOpen(cut);
        var line = OpenButton(cut).ParentElement!.QuerySelector("p[role=status]")!.OuterHtml;
        Assert.Contains("Lagrer …", line);

        PressOpen(cut);
        cut.Render();

        Assert.Equal(line, OpenButton(cut).ParentElement!.QuerySelector("p[role=status]")!.OuterHtml);
        Assert.Single(cut.FindAll("[role=status], [role=alert]"), e => e.TextContent.Contains("Lagrer …", StringComparison.Ordinal));
    }

    [Fact]
    public void Save_WhenOneRowFailsAndThenAnotherIsStored_ThenTheFailureIsStillSaid()
    {
        var (cut, client) = WhileSaving(Diagnosis, Cause);
        var first = client.Answer!;
        ToggleRow(cut, "Dødsårsak");
        PressOpen(cut);
        Tick(cut, "Q2");
        var second = client.Answer = Held<DesiredDataResult>();
        Press(cut, "Lagre");

        first.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        cut.WaitForAssertion(() => Assert.Contains(Failed, cut.Markup));
        second.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));

        cut.WaitForAssertion(() => Assert.StartsWith("Lagret", RowStatus(cut)));
        Assert.Single(cut.FindAll("[role=alert]"), a => a.TextContent.Contains(Failed, StringComparison.Ordinal));
    }

    // Each row says its own: the first row's failure moves to the list's alert when the reader opens another row.
    [Fact]
    public void Save_WhenItFailsAndTheReaderOpensAnotherRow_ThenThatRowSaysNothingAndTheAlertDoes()
    {
        var (cut, client) = WhileSaving(Diagnosis, Cause);
        PressOpen(cut);
        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        cut.WaitForAssertion(() => Assert.Equal(Failed, RowStatus(cut)));
        Assert.DoesNotContain(cut.FindAll("[role=alert]"), a => a.TextContent.Contains(Failed, StringComparison.Ordinal));

        ToggleRow(cut, "Dødsårsak");

        Assert.Equal("", RowStatus(cut));
        Assert.Single(cut.FindAll("[role=alert]"), a => a.TextContent.Contains(Failed, StringComparison.Ordinal));
    }

    [Fact]
    public void Save_WhenTwoRowsFailForTwoReasons_ThenBothAreSaid()
    {
        var (cut, client) = WhileSaving(Diagnosis, Cause);
        var first = client.Answer!;
        ToggleRow(cut, "Dødsårsak");
        PressOpen(cut);
        Tick(cut, "Q2");
        var second = client.Answer = Held<DesiredDataResult>();
        Press(cut, "Lagre");
        ToggleRow(cut, "Dødsårsak");

        first.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        cut.WaitForAssertion(() => Assert.Contains(Failed, cut.Markup));
        second.SetResult(new DesiredDataResult(DesiredDataOutcome.Refused, 4000));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]"),
            a => a.TextContent.Contains(Failed, StringComparison.Ordinal) && a.TextContent.Contains("4000", StringComparison.Ordinal)));
    }

    [Fact]
    public void Save_WhenTwoRowsFailForTheSameReason_ThenItIsSaidOnce()
    {
        var (cut, client) = WhileSaving(Diagnosis, Cause);
        ToggleRow(cut, "Dødsårsak");
        PressOpen(cut);
        Tick(cut, "Q2");
        Press(cut, "Lagre");
        ToggleRow(cut, "Dødsårsak");

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

        cut.WaitForAssertion(() => Assert.Equal(2, cut.Services.GetRequiredService<VariableListState>().CodeSaves.Failures(Cancer).Count()));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]"), a => a.TextContent.Trim() == Failed));
    }

    // Kept until it has been said, and no longer: a change of list is the reader's next step, as any other.
    [Fact]
    public void Save_WhenItsFailureWasSaidBeforeTheReaderChangedList_ThenItIsNotSaidAgainOnReturn()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        ToggleRow(cut, "Hoveddiagnose");
        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        cut.WaitForAssertion(() => Assert.Contains(Failed, cut.Markup));

        ChangeList(cut);
        ChangeList(cut, back: true);

        Assert.DoesNotContain(Failed, cut.Markup);
    }

    // The read was asked for before the failure came, so the rows that land after it are no answer to it.
    [Fact]
    public async Task Save_WhenItFailsWhileTheRowsAreReadAgain_ThenTheReadDoesNotTakeTheFailureAway()
    {
        var (cut, client) = WhileSaving(Diagnosis, Cause);
        ToggleRow(cut, "Hoveddiagnose");
        var read = Held<bool>();
        client.Read = read.Task;
        Remove(cut, "Dødsårsak");

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        cut.WaitForAssertion(() => Assert.Contains(Failed, cut.Markup));
        read.SetResult(true);
        await SettleAsync(cut);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("tr.munin-explorer-data-list__item")));
        Assert.Single(cut.FindAll("[role=alert]"), a => a.TextContent.Contains(Failed, StringComparison.Ordinal));
    }

    // Its save is answered as not found, which is what the reader asked for and no failure to tell of, on a row added
    // again either. Both ways out of a list, since the list, the search and «Tøm liste» use one or the other.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Save_WhenTheRowIsRemovedAndAddedAgainWhileItIsOut_ThenNoFailureIsSaid(bool byItem)
    {
        var (cut, client) = WhileSaving(Diagnosis, Cause);
        var state = cut.Services.GetRequiredService<VariableListState>();
        await cut.InvokeAsync(() => byItem
            ? state.RemoveItemsAsync(Cancer, [VariableDatasamlingKey.Of(Diagnosis)])
            : state.RemoveVariablesAsync(Cancer, [Diagnosis.VariableId]));
        client.Removed.Clear();
        await cut.InvokeAsync(() => state.AddItemsAsync(Cancer, [VariableDatasamlingKey.Of(Diagnosis)]));

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        await SettleAsync(cut);

        Assert.DoesNotContain(Failed, cut.Markup);
    }

    // As every other failure in the list's alert: the reader's next change takes it away.
    [Fact]
    public void Save_WhenItsFailureIsInTheListsAlert_ThenTheNextChangeInTheListTakesItAway()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        ToggleRow(cut, "Hoveddiagnose");
        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        cut.WaitForAssertion(() => Assert.Contains(Failed, cut.Markup));

        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("ny tekst");

        cut.WaitForAssertion(() => Assert.DoesNotContain(Failed, cut.Markup));
    }

    // A picker mounted anew when the row opens would start from the old codes and store them over the new.
    [Fact]
    public void Row_WhenClosedAndOpenedAgainWhileASaveIsOut_ThenThePickerIsNotBackOnTheOldCodes()
    {
        var (cut, client) = WhileSaving(Diagnosis);
        ToggleRow(cut, "Hoveddiagnose");
        ToggleRow(cut, "Hoveddiagnose");

        Assert.Equal("false", OpenButton(cut).GetAttribute("aria-expanded"));
        Assert.Equal("true", OpenButton(cut).GetAttribute("aria-disabled"));

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        cut.WaitForAssertion(() => Assert.Contains("Q1", Cell(cut)));
    }

    [Fact]
    public void Save_WhenItLandsUnderAnotherRowsPicker_ThenThatPickerStaysAndTheFirstRowShowsItsCodes()
    {
        var (cut, client) = WhileSaving(Diagnosis, Cause);
        ToggleRow(cut, "Dødsårsak");
        Assert.Null(OpenButton(cut).GetAttribute("aria-disabled"));
        PressOpen(cut);

        client.Answer!.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));

        cut.WaitForAssertion(() => Assert.Contains("Q1", Cell(cut)));
        Assert.Equal("true", OpenButton(cut).GetAttribute("aria-expanded"));
        Assert.Equal("", RowStatus(cut));
    }

    [Fact]
    public void Save_WhenItStillWaitsAndTheRowsButtonClosesThePicker_ThenItIsSentAndTheButtonIsOffMeanwhile()
    {
        var (cut, client) = WhileWaiting();
        PressOpen(cut);
        Assert.Equal("true", OpenButton(cut).GetAttribute("aria-disabled"));

        client.Untick.SetResult(client.UnderE);

        cut.WaitForAssertion(() => Assert.StartsWith("Lagret", RowStatus(cut)));
        Assert.Equal("E,E2", Assert.Single(client.Writes).Codes);
    }

    [Fact]
    public async Task Save_WhenAvbrytTakesBackOneThatWaits_ThenTheRowsButtonIsUsableAtOnceAndNothingIsSaid()
    {
        var (cut, client) = WhileWaiting();
        Press(cut, "Avbryt");
        Assert.Null(OpenButton(cut).GetAttribute("aria-disabled"));
        PressOpen(cut);

        client.Untick.SetResult(client.UnderE);
        await SettleAsync(cut);

        Assert.Equal("true", OpenButton(cut).GetAttribute("aria-expanded"));
        Assert.Equal("", RowStatus(cut));
        Assert.Empty(client.Writes);
    }

    // The untick was refused, so the save it held up sends nothing: with the picker gone, only the row can say so.
    [Fact]
    public void Save_WhenARefusedUntickStopsItAfterThePickerIsClosed_ThenTheRowSaysWhy()
    {
        var (cut, client) = WhileWaiting();
        PressOpen(cut);

        client.Untick.SetException(new HttpRequestException("down"));

        cut.WaitForAssertion(() => Assert.Contains("Kunne ikke hente kodelisten nå.", RowStatus(cut)));
        Assert.Null(OpenButton(cut).GetAttribute("aria-disabled"));
        Assert.Empty(client.Writes);
    }

    // The list and the text are those of the picker's list, not of the one the reader has gone to.
    [Fact]
    public void Save_WhenItStillWaitsAndTheReaderChangesList_ThenItGoesToItsOwnListWithItsOwnText()
    {
        var (cut, client) = WhileWaiting();
        ChangeList(cut);

        client.Untick.SetResult(client.UnderE);

        cut.WaitForAssertion(() => Assert.Equal((Cancer, "tekst i Kreft", "E,E2"), Assert.Single(client.Writes)));
        Assert.DoesNotContain("E2", Cell(cut));
    }

    [Fact]
    public void Save_WhenTheFreeTextIsChangedWhileItWaits_ThenItCarriesTheNewText()
    {
        var (cut, client) = WhileWaiting();
        PressOpen(cut);
        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("ny tekst");

        client.Untick.SetResult(client.UnderE);

        cut.WaitForAssertion(() => Assert.Equal("ny tekst", Assert.Single(client.Writes).FreeText));
    }
}
