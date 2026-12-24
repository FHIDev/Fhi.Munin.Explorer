using System.Reflection;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A text the reader wrote and Munin did not store stays in its field until it is saved or changed, and only one save
/// per row is out at a time (Fhi.Metadata-l9l2n.256).
/// </summary>
public partial class VariableListViewTest
{
    private const string NotSaved = "Kunne ikke lagre ønskede data nå. Prøv igjen om litt.";

    private class UnsavedTextClient(params VariableListItem[] items) : ListClient(items)
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string?> _sent = [];

        /// <summary>A copy: a save can go out on another thread while a test reads it.</summary>
        public List<string?> Sent => [.. _sent];

        /// <summary>What the last write that Munin accepted left behind.</summary>
        public string? Stored { get; private set; }

        public Func<string?, Task<DesiredDataResult>>? Answer { get; set; }

        public bool CreateUnauthorised { get; init; }

        public override async Task<DesiredDataResult> SetMyListDesiredDataAsync(
            Guid id, Guid variableId, string? freeText, CancellationToken cancellationToken = default)
        {
            _sent.Enqueue(freeText);
            var result = Answer is { } answer ? await answer(freeText) : new DesiredDataResult(DesiredDataOutcome.Saved);
            if (result.Outcome is DesiredDataOutcome.Saved)
            {
                Stored = freeText;
            }

            return result;
        }

        public override Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default) =>
            CreateUnauthorised ? throw new MuninExplorerUnauthorizedException() : base.CreateMyListAsync(name, cancellationToken);
    }

    private static Task<DesiredDataResult> Down(string? text) => throw new InvalidOperationException("the API is gone");

    private static Task<DesiredDataResult> Accepted(string? text) =>
        Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));

    private static Task<DesiredDataResult> TooLong(string? text) =>
        Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Refused, 500, 612));

    private static Task WriteAsync(IRenderedComponent<VariableListView> cut, int row, string text) =>
        cut.InvokeAsync(() => DesiredDataFields(cut)[row].Change(text));

    private static string? Described(IRenderedComponent<VariableListView> cut, int row) =>
        DesiredDataFields(cut)[row].GetAttribute("aria-describedby") is { } id ? cut.Find($"#{id}").TextContent.Trim() : null;

    [Theory]
    [InlineData("another row is removed")]
    [InlineData("the page is turned and turned back")]
    [InlineData("the filter is used")]
    public async Task DesiredData_WhenItCouldNotBeSavedAndTheListIsReadAgain_ThenTheTextAndTheSentenceStand(string then)
    {
        var kilde = Guid.NewGuid();
        VariableListItem[] rows = [.. Enumerable.Range(1, 30).Select(i => Item($"Variabel {i}", $"V_{i}") with { KildeId = kilde })];
        var cut = RenderView(new UnsavedTextClient(rows) { Answer = Down });
        await WriteAsync(cut, 0, "C36.2");

        if (then.Contains("removed", StringComparison.Ordinal))
        {
            await cut.InvokeAsync(() => cut.FindAll("tbody tr td:last-child button")[1].Click());
        }
        else if (then.Contains("turned", StringComparison.Ordinal))
        {
            await cut.InvokeAsync(() => cut.FindAll(".munin-explorer-pagination-content button")[^1].Click());
            Assert.DoesNotContain(NotSaved, cut.Markup, StringComparison.Ordinal);
            await cut.InvokeAsync(() => cut.FindAll(".munin-explorer-pagination-content button")[0].Click());
        }
        else
        {
            var state = Services.GetRequiredService<VariableListState>();
            await cut.InvokeAsync(() => state.ToggleKildeFilter(kilde));
        }

        Assert.Equal("C36.2", DesiredDataFields(cut)[0].GetAttribute("value"));
        Assert.Equal(NotSaved, Described(cut, 0));
        Assert.Null(Described(cut, 1));
    }

    [Fact]
    public async Task DesiredData_WhenTwoRowsAreRefusedForLength_ThenBothKeepTheirTextAndTheirMark()
    {
        var cut = RenderView(new UnsavedTextClient(Item("Alder", "V_1"), Item("Kjønn", "V_2"), Item("Bosted", "V_3")) { Answer = TooLong });
        await WriteAsync(cut, 0, "første");
        await WriteAsync(cut, 1, "andre");

        await cut.InvokeAsync(() => cut.FindAll("tbody tr td:last-child button")[2].Click());

        Assert.Equal(["første", "andre"], DesiredDataFields(cut).Select(f => f.GetAttribute("value")));
        Assert.All(DesiredDataFields(cut), f => Assert.Equal("true", f.GetAttribute("aria-invalid")));
        Assert.Contains("500 tegn", Described(cut, 1), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DesiredData_WhenAFailedTextIsWrittenAgainAndSaved_ThenTheSentenceGoesAndTheNewTextStands()
    {
        var client = new UnsavedTextClient(Item("Alder", "V_1")) { Answer = Down };
        var cut = RenderView(client);
        await WriteAsync(cut, 0, "C36.2");

        client.Answer = null;
        await WriteAsync(cut, 0, "C36.4");

        Assert.DoesNotContain(NotSaved, cut.Markup, StringComparison.Ordinal);
        Assert.Null(Described(cut, 0));
        Assert.Equal("C36.4", DesiredDataFields(cut)[0].GetAttribute("value"));
        Assert.Equal("C36.4", client.Stored);
    }

    /// <summary>The page is read while the save is out, and brings what Munin had before it.</summary>
    [Fact]
    public async Task DesiredData_WhenTheListIsReadWhileTheSaveIsOut_ThenTheFieldShowsTheTextBeforeAndAfterTheAnswer()
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = RenderView(new UnsavedTextClient(Item("Alder", "V_1"), Item("Kjønn", "V_2")) { Answer = _ => gate.Task });
        var writing = WriteAsync(cut, 0, "C36.2");

        await cut.InvokeAsync(() => cut.FindAll("tbody tr td:last-child button")[1].Click());
        Assert.Equal("C36.2", DesiredDataFields(cut)[0].GetAttribute("value"));

        gate.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        await writing;
        await cut.InvokeAsync(() => { });
        Assert.Equal("C36.2", DesiredDataFields(cut)[0].GetAttribute("value"));
    }

    [Fact]
    public async Task DesiredData_WhenThreeTextsAreWrittenQuickly_ThenOneIsOutAtATimeAndTheLastIsStoredLast()
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new UnsavedTextClient(Item("Alder", "V_1")) { Answer = _ => gate.Task };
        var cut = RenderView(client);

        var first = WriteAsync(cut, 0, "første");
        await WriteAsync(cut, 0, "andre");
        await WriteAsync(cut, 0, "tredje");
        Assert.Equal(["første"], client.Sent);

        gate.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        await first;

        cut.WaitForAssertion(() => Assert.Equal(["første", "tredje"], client.Sent));
        cut.WaitForAssertion(() => Assert.Equal("tredje", client.Stored));
        Assert.Equal("tredje", DesiredDataFields(cut)[0].GetAttribute("value"));
    }

    [Fact]
    public async Task DesiredData_WhenItsRowIsRemovedWhileTheSaveIsOut_ThenTheAnswerSaysNothingAndAWaitingTextIsNotSent()
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new UnsavedTextClient(Item("Alder", "V_1"), Item("Kjønn", "V_2")) { Answer = _ => gate.Task };
        var cut = RenderView(client);
        var first = WriteAsync(cut, 0, "første");
        await WriteAsync(cut, 0, "andre");

        await cut.InvokeAsync(() => cut.FindAll("tbody tr td:last-child button")[0].Click());
        gate.SetException(new InvalidOperationException("the API is gone"));
        await first;
        await cut.InvokeAsync(() => { });

        Assert.Equal(["første"], client.Sent);
        Assert.DoesNotContain(NotSaved, cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>A save of the row's codes stores its text too, so nothing is left to say about it.</summary>
    [Theory]
    [InlineData("C36.2", null)]
    [InlineData("en annen tekst", NotSaved)]
    public async Task DesiredData_WhenItFailedAndTheRowsCodesAreStored_ThenItIsUnsavedOnlyIfTheCodesTookAnotherText(string withCodes, string? said)
    {
        var item = Item("Alder", "V_1");
        var cut = RenderView(new UnsavedTextClient(item) { Answer = Down });
        await WriteAsync(cut, 0, "C36.2");

        await CodesStoredAsync(cut, item, withCodes);

        Assert.Equal(said, Described(cut, 0));
        Assert.Equal("C36.2", DesiredDataFields(cut)[0].GetAttribute("value"));
    }

    /// <summary>The codes request carries the text from before, and Munin can finish it after the new text's own save.</summary>
    [Fact]
    public async Task DesiredData_WhenItIsSavedWhileTheRowsCodesAreOutWithAnOlderText_ThenItIsSentOnceMoreAfterThem()
    {
        var item = Item("Alder", "V_1");
        var client = new UnsavedTextClient(item);
        var cut = RenderView(client);
        var (saves, save) = await CodesSentAsync(cut, item, "eldre");

        var writing = WriteAsync(cut, 0, "nyere");
        await cut.InvokeAsync(() => { });
        Assert.Equal(["nyere"], client.Sent);

        await CodesAnsweredAsync(cut, saves, save);
        await writing;

        cut.WaitForAssertion(() => Assert.Equal(["nyere", "nyere"], client.Sent));
        Assert.Equal("nyere", DesiredDataFields(cut)[0].GetAttribute("value"));
        Assert.Null(Described(cut, 0));
    }

    /// <summary>The codes and the new text were both stored, and nobody knows which last: the text changed back is sent too.</summary>
    [Fact]
    public async Task DesiredData_WhenItIsChangedBackToTheCodesTextWhileTheyAreOut_ThenItIsSent()
    {
        var item = Item("Alder", "V_1");
        var client = new UnsavedTextClient(item);
        var cut = RenderView(client);
        var (saves, save) = await CodesSentAsync(cut, item, "eldre");
        await WriteAsync(cut, 0, "nyere");
        await WriteAsync(cut, 0, "eldre");
        Assert.Equal(["nyere"], client.Sent);

        await CodesAnsweredAsync(cut, saves, save);

        cut.WaitForAssertion(() => Assert.Equal(["nyere", "eldre"], client.Sent));
        Assert.Equal("eldre", DesiredDataFields(cut)[0].GetAttribute("value"));
    }

    /// <summary>What counts is whether the codes were out when the text was sent, not when it was answered.</summary>
    [Fact]
    public async Task DesiredData_WhenTheCodesAreAnsweredWhileItIsOut_ThenItIsSentOnceMore()
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var item = Item("Alder", "V_1");
        var client = new UnsavedTextClient(item) { Answer = _ => gate.Task };
        var cut = RenderView(client);
        var (saves, save) = await CodesSentAsync(cut, item, "eldre");
        await WriteAsync(cut, 0, "nyere");

        await CodesAnsweredAsync(cut, saves, save);
        gate.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));

        cut.WaitForAssertion(() => Assert.Equal(["nyere", "nyere"], client.Sent));
    }

    private async Task<(CodeSaves Saves, CodeSave Save)> CodesSentAsync(
        IRenderedComponent<VariableListView> cut, VariableListItem item, string text)
    {
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        var save = new CodeSave(ListId, VariableDatasamlingKey.Of(item), text) { SentText = text };
        await cut.InvokeAsync(() =>
        {
            saves.Begin(save);
            saves.BeginRequest(save);
        });
        return (saves, save);
    }

    private static Task CodesAnsweredAsync(IRenderedComponent<VariableListView> cut, CodeSaves saves, CodeSave save) =>
        cut.InvokeAsync(() =>
        {
            saves.Stored(save, []);
            saves.EndRequest(save);
        });

    /// <summary>Munin has the text from the codes, so the sentence that it was not saved would be untrue.</summary>
    [Fact]
    public async Task DesiredData_WhenItsOwnSaveFailsAfterTheCodesStoredTheSameText_ThenNothingIsSaid()
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var item = Item("Alder", "V_1");
        var cut = RenderView(new UnsavedTextClient(item) { Answer = _ => gate.Task });
        var writing = WriteAsync(cut, 0, "C36.2");
        await CodesStoredAsync(cut, item, "C36.2");

        gate.SetException(new InvalidOperationException("the API is gone"));
        await writing;
        await cut.InvokeAsync(() => { });

        Assert.Null(Described(cut, 0));
        Assert.Equal("C36.2", DesiredDataFields(cut)[0].GetAttribute("value"));
    }

    /// <summary>The older text is still out and can be stored after the codes.</summary>
    [Fact]
    public async Task DesiredData_WhenTheCodesStoreATextThatWaitsBehindAnOlderOne_ThenItIsStillSent()
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var item = Item("Alder", "V_1");
        var client = new UnsavedTextClient(item) { Answer = _ => gate.Task };
        var cut = RenderView(client);
        var first = WriteAsync(cut, 0, "første");
        await WriteAsync(cut, 0, "andre");
        await CodesStoredAsync(cut, item, "andre");

        gate.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        await first;

        cut.WaitForAssertion(() => Assert.Equal("andre", client.Stored));
        Assert.Equal(["første", "andre"], client.Sent);
    }

    /// <summary>The same variable is in both lists, with a text of its own in each.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DesiredData_WhenItIsSavedAndTheReaderOpensAnotherList_ThenThatListsOwnTextIsShown(bool answeredFirst)
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var item = Item("Alder", "V_1") with { DesiredDataFreeText = "tekst i første liste" };
        var cut = RenderView(new TwoTextsClient(item) { ListCount = 2, Answer = _ => gate.Task });
        var writing = WriteAsync(cut, 0, "ny tekst");
        if (answeredFirst)
        {
            gate.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
            await writing;
            Assert.Equal("ny tekst", DesiredDataFields(cut)[0].GetAttribute("value"));
        }

        await cut.InvokeAsync(() => cut.Find("select").Change(ListClient.SecondListId.ToString()));
        cut.WaitForAssertion(() => Assert.Equal(TwoTextsClient.InSecond, DesiredDataFields(cut)[0].GetAttribute("value")));
        if (!answeredFirst)
        {
            gate.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
            await writing;
            await cut.InvokeAsync(() => { });
        }

        Assert.Equal(TwoTextsClient.InSecond, DesiredDataFields(cut)[0].GetAttribute("value"));
    }

    /// <summary>A saved text is kept over a read asked for before it, not over every later one.</summary>
    [Fact]
    public async Task DesiredData_WhenItIsSavedAndThenChangedElsewhere_ThenTheNextReadShowsTheNewText()
    {
        var client = new TwoTextsClient(Item("Alder", "V_1"), Item("Kjønn", "V_2"));
        var cut = RenderView(client);
        await WriteAsync(cut, 0, "skrevet her");
        client.InFirst = "skrevet et annet sted";

        await cut.InvokeAsync(() => cut.FindAll("tbody tr td:last-child button")[1].Click());

        cut.WaitForAssertion(() => Assert.Equal("skrevet et annet sted", DesiredDataFields(cut)[0].GetAttribute("value")));
    }

    private sealed class TwoTextsClient(params VariableListItem[] items) : UnsavedTextClient(items)
    {
        public const string InSecond = "tekst i andre liste";

        /// <summary>What another window has stored in the first list since, or null.</summary>
        public string? InFirst { get; set; }

        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            var read = await base.GetMyListVariablesAsync(id, page, pageSize, kildeIds, cancellationToken);
            return (id == SecondListId ? InSecond : InFirst) is { } text && read is not null
                ? read with { Items = [.. read.Items.Select(i => i with { DesiredDataFreeText = text })] }
                : read;
        }
    }

    /// <summary>A text that waits would otherwise go out with whatever sign-in the page has by then.</summary>
    [Fact]
    public async Task DesiredData_WhenTheReaderSignsOutWhileATextWaits_ThenItIsNotSent()
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new UnsavedTextClient(Item("Alder", "V_1")) { Answer = _ => gate.Task };
        var cut = RenderView(client);
        var first = WriteAsync(cut, 0, "første");
        await WriteAsync(cut, 0, "andre");

        cut.Render(p => p.Add(c => c.IsAuthenticated, false));
        gate.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        await first;
        await cut.InvokeAsync(() => { });
        Assert.Equal(["første"], client.Sent);
    }

    /// <summary>The next reader may be another person: the last one's text is neither theirs to see nor to send.</summary>
    [Fact]
    public async Task DesiredData_WhenAnotherReaderSignsIn_ThenTheUnsavedTextIsGone()
    {
        var client = new UnsavedTextClient(Item("Alder", "V_1") with { DesiredDataFreeText = "lagret" }) { Answer = Down };
        var cut = RenderView(client);
        await WriteAsync(cut, 0, "ikke lagret");
        Assert.Equal(NotSaved, Described(cut, 0));

        cut.Render(p => p.Add(c => c.IsAuthenticated, false));
        cut.Render(p => p.Add(c => c.IsAuthenticated, true));

        cut.WaitForAssertion(() => Assert.Equal("lagret", DesiredDataFields(cut)[0].GetAttribute("value")));
        Assert.Null(Described(cut, 0));
        Assert.Equal(["ikke lagret"], client.Sent);
    }

    /// <summary>The explorer's search has told the shared state who is signed in before this view is opened.</summary>
    [Fact]
    public async Task DesiredData_WhenTheReaderSignedInBeforeTheViewOpened_ThenTheTextStandsOverTheNextChange()
    {
        var client = new UnsavedTextClient(Item("Alder", "V_1"), Item("Kjønn", "V_2")) { Answer = Down };
        Services.AddSingleton<IMuninExplorerClient>(client);
        var state = new VariableListState(client);
        state.SetAuthenticated(true);
        Services.AddSingleton(state);
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        cut.WaitForAssertion(() => Assert.Equal(2, DesiredDataFields(cut).Count));
        await WriteAsync(cut, 0, "ikke lagret");

        await cut.InvokeAsync(() => cut.FindAll("tbody tr td:last-child button")[1].Click());

        cut.WaitForAssertion(() => Assert.Single(DesiredDataFields(cut)));
        Assert.Equal("ikke lagret", DesiredDataFields(cut)[0].GetAttribute("value"));
    }

    /// <summary>The next reader's own text is sent, also while the last one's save is out, and shown whatever that one is answered.</summary>
    [Fact]
    public async Task DesiredData_WhenTheNextReaderWritesWhileTheLastOnesSaveIsOut_ThenTheirTextIsSentAlone()
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new UnsavedTextClient(Item("Alder", "V_1")) { Answer = text => text == "første" ? gate.Task : Accepted(text) };
        var cut = RenderView(client);
        var first = WriteAsync(cut, 0, "første");
        await WriteAsync(cut, 0, "andre");
        cut.Render(p => p.Add(c => c.IsAuthenticated, false));
        cut.Render(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.Single(DesiredDataFields(cut)));
        await WriteAsync(cut, 0, "den nestes");

        gate.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        await first;

        cut.WaitForAssertion(() => Assert.Equal(["første", "den nestes"], client.Sent));
        cut.WaitForAssertion(() => Assert.Equal("den nestes", DesiredDataFields(cut)[0].GetAttribute("value")));
        Assert.Null(Described(cut, 0));
    }

    /// <summary>The save loop goes on after the view is closed, and the view hears of no sign-out then.</summary>
    [Fact]
    public async Task DesiredData_WhenTheViewIsClosedAndAnotherReaderSignsIn_ThenTheWaitingTextIsNotSent()
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new UnsavedTextClient(Item("Alder", "V_1")) { Answer = _ => gate.Task };
        var cut = RenderView(client);
        var state = Services.GetRequiredService<VariableListState>();
        var first = WriteAsync(cut, 0, "første");
        await WriteAsync(cut, 0, "andre");

        await DisposeComponentsAsync();
        state.SetAuthenticated(false);
        state.SetAuthenticated(true);
        gate.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        await first;

        Assert.Equal(["første"], client.Sent);
    }

    /// <summary>Two changes while the codes are out, and the codes answered before or after the first of them.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DesiredData_WhenItIsChangedTwiceWhileTheCodesAreOut_ThenTheLastTextIsSentLast(bool codesFirst)
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var item = Item("Alder", "V_1");
        var client = new UnsavedTextClient(item) { Answer = text => text == "første" ? gate.Task : Accepted(text) };
        var cut = RenderView(client);
        var first = WriteAsync(cut, 0, "første");
        var (saves, save) = await CodesSentAsync(cut, item, "første");
        await WriteAsync(cut, 0, "andre");
        await WriteAsync(cut, 0, "tredje");

        if (codesFirst)
        {
            await CodesAnsweredAsync(cut, saves, save);
            gate.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }
        else
        {
            gate.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
            cut.WaitForAssertion(() => Assert.Contains("tredje", client.Sent));
            await CodesAnsweredAsync(cut, saves, save);
        }

        await first;
        cut.WaitForAssertion(() => Assert.Equal(codesFirst ? ["første", "tredje"] : ["første", "tredje", "tredje"], client.Sent));
        Assert.Equal("tredje", DesiredDataFields(cut)[0].GetAttribute("value"));
        Assert.Null(Described(cut, 0));
    }

    /// <summary>The first text can have been stored after the codes, so the second is not saved until its own save says so.</summary>
    [Fact]
    public async Task DesiredData_WhenTheCodesCarryAWaitingTextAndItsOwnSaveFails_ThenItStandsWithTheReason()
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var item = Item("Alder", "V_1");
        var client = new UnsavedTextClient(item) { Answer = text => text == "første" ? gate.Task : Down(text) };
        var cut = RenderView(client);
        var writing = WriteAsync(cut, 0, "første");
        await WriteAsync(cut, 0, "andre");
        var (saves, save) = await CodesSentAsync(cut, item, "andre");

        gate.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        await Task.Delay(100);
        Assert.Equal(["første"], client.Sent);
        await CodesAnsweredAsync(cut, saves, save);
        await writing;

        cut.WaitForAssertion(() => Assert.Equal(NotSaved, Described(cut, 0)));
        Assert.Equal(["første", "andre"], client.Sent);
        Assert.Equal("andre", DesiredDataFields(cut)[0].GetAttribute("value"));
    }

    /// <summary>Neither save stored the text, so it stands with the reason, whichever is answered first.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DesiredData_WhenItsOwnSaveAndTheCodesBothFail_ThenItStandsWithTheReason(bool codesFirst)
    {
        var gate = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var item = Item("Alder", "V_1");
        var client = new UnsavedTextClient(item) { Answer = _ => gate.Task };
        var cut = RenderView(client);
        var writing = WriteAsync(cut, 0, "samme tekst");
        var (saves, save) = await CodesSentAsync(cut, item, "samme tekst");
        Task CodesFail() => cut.InvokeAsync(() =>
        {
            saves.End(save, null);
            saves.EndRequest(save);
        });

        if (codesFirst)
        {
            await CodesFail();
        }

        gate.SetException(new HttpRequestException("down"));
        await writing;
        if (!codesFirst)
        {
            await CodesFail();
        }

        cut.WaitForAssertion(() => Assert.Equal(NotSaved, Described(cut, 0)));
        Assert.Equal("samme tekst", DesiredDataFields(cut)[0].GetAttribute("value"));
        Assert.Equal(["samme tekst"], client.Sent);
    }

    private Task CodesStoredAsync(IRenderedComponent<VariableListView> cut, VariableListItem item, string text)
    {
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        var save = new CodeSave(ListId, VariableDatasamlingKey.Of(item), text) { SentText = text };
        return cut.InvokeAsync(() =>
        {
            saves.Begin(save);
            saves.Stored(save, []);
        });
    }

    /// <summary>One sentence for the whole page would tell one of the readers' rows another row's reason.</summary>
    [Fact]
    public async Task DesiredData_WhenThreeRowsFailForThreeReasons_ThenEachFieldPointsAtItsOwn()
    {
        var client = new UnsavedTextClient(Item("Alder", "V_1"), Item("Kjønn", "V_2"), Item("Bosted", "V_3"))
        {
            Answer = text => text switch
            {
                "nede" => Down(text),
                "for mange" => throw new MuninExplorerRateLimitedException(),
                _ => throw new MuninExplorerUnauthorizedException(),
            },
        };
        var cut = RenderView(client);

        await WriteAsync(cut, 0, "nede");
        await WriteAsync(cut, 1, "for mange");
        await WriteAsync(cut, 2, "ikke logget inn");

        Assert.Equal(NotSaved, Described(cut, 0));
        Assert.Contains("for mange forespørsler", Described(cut, 1), StringComparison.Ordinal);
        Assert.Contains("ikke logget inn", Described(cut, 2), StringComparison.Ordinal);
    }

    /// <summary>A live region says only what changes in it, so the same sentence for a second row needs a new element.</summary>
    [Fact]
    public async Task DesiredData_WhenASecondRowFailsForTheSameReason_ThenItsSentenceIsDrawnAnewAndTheOtherIsNot()
    {
        var client = new UnsavedTextClient(Item("Alder", "V_1"), Item("Kjønn", "V_2"), Item("Bosted", "V_3")) { Answer = TooLong };
        var cut = RenderView(client);
        await WriteAsync(cut, 0, "for lang");
        client.Answer = Down;
        await WriteAsync(cut, 1, "andre");
        object Key(int row) => KeyOf(Described(cut, row)!);
        var (refusal, failure) = (Key(0), Key(1));

        await WriteAsync(cut, 2, "tredje");

        Assert.NotEqual(failure, Key(1));
        Assert.Equal(refusal, Key(0));
    }

    // A new @key is what makes Blazor draw a sentence anew. bUnit parses all the markup again, so its elements cannot tell.
#pragma warning disable BL0006 // Only the render tree holds the key.
    private object KeyOf(string sentence)
    {
        var method = typeof(Renderer).GetMethod("GetCurrentRenderTreeFrames", BindingFlags.Instance | BindingFlags.NonPublic)!;
        for (var id = 0; id < 500; id++)
        {
            ArrayRange<RenderTreeFrame> frames;
            try
            {
                frames = (ArrayRange<RenderTreeFrame>)method.Invoke(Renderer, [id])!;
            }
            catch (TargetInvocationException)
            {
                continue;
            }

            for (var i = 1; i < frames.Count; i++)
            {
                if (frames.Array[i].FrameType == RenderTreeFrameType.Text && frames.Array[i].TextContent == sentence
                    && frames.Array[i - 1] is { FrameType: RenderTreeFrameType.Element, ElementKey: { } key })
                {
                    return key;
                }
            }
        }

        throw new InvalidOperationException(sentence);
    }
#pragma warning restore BL0006

    [Theory]
    [InlineData("no", "Du er ikke logget inn. Logg inn for å lagre i listen.")]
    [InlineData("en", "You are not signed in. Sign in to save to the list.")]
    public async Task DesiredData_WhenTheSignInIsRefused_ThenTheReaderIsToldToSignInAndTheTextStands(string language, string sentence)
    {
        var client = new UnsavedTextClient(Item("Alder", "V_1")) { Answer = _ => throw new MuninExplorerUnauthorizedException() };
        var cut = RenderView(client, language: language);

        await WriteAsync(cut, 0, "C36.2");

        Assert.Equal(sentence, Described(cut, 0));
        Assert.Equal("C36.2", DesiredDataFields(cut)[0].GetAttribute("value"));
    }

    [Theory]
    [InlineData("no", "Du er ikke logget inn. Logg inn for å lagre i listen.")]
    [InlineData("en", "You are not signed in. Sign in to save to the list.")]
    public async Task Create_WhenTheSignInIsRefused_ThenTheReaderIsToldToSignIn(string language, string sentence)
    {
        var cut = RenderView(new UnsavedTextClient(Item("Alder", "V_1")) { CreateUnauthorised = true }, language: language);
        CreateField(cut).Change("Ny liste");

        await cut.InvokeAsync(() => cut.Find("form.munin-explorer-list-create").Submit());

        Assert.Equal(sentence, cut.Find("[role=alert] p").TextContent.Trim());
    }

    [Fact]
    public void Rename_WhenItsFieldIsDrawn_ThenItStopsAtTheLengthANewListsFieldStopsAt()
    {
        var cut = RenderView(new ListClient(Item("Alder", "V_1")));
        var created = CreateField(cut).GetAttribute("maxlength");

        Assert.Equal("200", created);
        Assert.Equal(created, RenameField(cut).GetAttribute("maxlength"));
    }
}
