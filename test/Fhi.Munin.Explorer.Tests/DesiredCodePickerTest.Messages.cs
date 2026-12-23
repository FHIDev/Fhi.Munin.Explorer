using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// What the picker says and what it lets the reader press while an untick reads or a save waits (Fhi.Metadata-l9l2n.245).
public partial class DesiredCodePickerTest
{
    private const string ReadFailed = "Kunne ikke hente kodelisten nå.";

    private static TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    // The turns already queued, for what must not happen.
    private static async Task SettleAsync(IRenderedComponent<DesiredCodePicker> cut)
    {
        for (var turn = 0; turn < 10; turn++)
        {
            await cut.InvokeAsync(() => { });
        }
    }

    // E10 and E11 are chosen whole, each with a code among the hits whose untick must read its parent's level.
    private (IRenderedComponent<DesiredCodePicker> Cut, TreeClient Client, TaskCompletionSource E10, TaskCompletionSource E11, Saves Saves) TwoWholeParents(
        int? count = 3)
    {
        var client = new TreeClient
        {
            Search = (_, _, _) => new KodeverkCodePage { Total = 3, Codes = [Icd10Tree["E10"][0], Icd10Tree["E11"][0], Hit("Q1", "Annet")] },
        };
        var (first, second) = (client.Held["E10"] = Gate(), client.Held["E11"] = Gate());
        var saves = new Saves();
        var cut = Picker(
            saves, [Icd10], [Saved(DesiredCodeKinds.Node, "E10", null, count, "IV", "E10-E14"), Saved(DesiredCodeKinds.Node, "E11", null, count, "IV", "E10-E14")], client: client);
        SearchFor(cut, "koma");
        return (cut, client, first, second, saves);
    }

    // Without a count the summary has a «Fjern» for both parents, until the level they are in is read: the one held here.
    private (IRenderedComponent<DesiredCodePicker> Cut, TaskCompletionSource Level, Saves Saves) TwoRemovableParents()
    {
        var (cut, client, _, _, saves) = TwoWholeParents(count: null);
        client.Held.Clear();
        return (cut, client.Held["E10-E14"] = Gate(), saves);
    }

    private static string? HitChecked(IRenderedComponent<DesiredCodePicker> cut, string code) => RowOf(HitsTree(cut), code)!.GetAttribute("aria-checked");

    // ------------------------------------------------------------------------------- a message goes with its reason

    [Fact]
    public async Task Untick_WhenTheParentIsUntickedAfterTheRefusedRead_ThenTheRefusalGoes()
    {
        var (cut, _, read, _, _) = WhileUnticking();
        Open(cut, "IV");
        Open(cut, "E10-E14");
        Tick(cut, "E10");
        read.SetException(new HttpRequestException("down"));

        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "E100")));
        await SettleAsync(cut);
        Assert.Equal("", Alert(cut));
    }

    [Fact]
    public async Task Untick_WhenTwoReadsFailAndTheThirdSucceeds_ThenNoRefusalIsLeft()
    {
        var (cut, client, read, _, _) = WhileUnticking();
        TickHit(cut, "E100");
        TickHit(cut, "E100");
        var second = client.Held["E10"] = Gate();
        read.SetException(new HttpRequestException("down"));
        await RefusedAsync(cut, ReadFailed);
        client.Held.Remove("E10");
        second.SetException(new HttpRequestException("down"));

        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "E100")));
        await SettleAsync(cut);
        Assert.Equal("", Alert(cut));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Remove_WhenTheParentsCodesAreBeingReadAndTheReadFails_ThenNothingIsSaidAndAWaitingSaveGoesOn(bool saving)
    {
        var (cut, level, saves) = TwoRemovableParents();
        TickHit(cut, "E100");
        Press(cut, "Fjern E10 med alt under");
        if (saving)
        {
            Press(cut, "Lagre");
        }

        level.SetException(new HttpRequestException("down"));
        await Task.Delay(50);
        await SettleAsync(cut);

        if (saving)
        {
            cut.WaitForAssertion(() => Assert.Equal(["E11"], Assert.Single(saves.Calls).Select(v => v.Code)));
        }

        Assert.Equal("", Alert(cut));
    }

    [Fact]
    public async Task ClearHits_WhenOneOfTheHitsIsRetriedAndOthersAreStillChosen_ThenItsRefusalStands()
    {
        var (cut, client, first, _, _) = TwoWholeParents();
        Press(cut, "Fjern treffene");
        TickHit(cut, "E100");
        client.Held.Remove("E10");
        first.SetException(new HttpRequestException("down"));

        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "E100")));
        await RefusedAsync(cut, ReadFailed);
        Assert.Equal("true", HitChecked(cut, "E110"));
    }

    // The presses queued behind a read that fails: one finds no room, and the next one makes it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Tick_WhenALaterPressMakesTheRoomItLacked_ThenItsRefusalGoes(bool byTheHits)
    {
        var client = new TreeClient
        {
            Search = (_, _, _) => new KodeverkCodePage { Total = 3, Codes = [Icd10Tree["E10"][0], Hit("Q1", "Annet"), Hit("C001", "Et")] },
        };
        var read = client.Held["E10"] = Gate();
        var cut = Picker(new Saves(), [Icd10], [.. ManyCodes(199), Saved(DesiredCodeKinds.Node, "E10", null, 3, "IV", "E10-E14")], client: client);
        SearchFor(cut, "koma");
        TickHit(cut, "E100");
        if (byTheHits)
        {
            Press(cut, "Velg treffene");
        }
        else
        {
            TickHit(cut, "Q1");
        }

        TickHit(cut, "C001");
        read.SetException(new HttpRequestException("down"));

        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "C001")));
        await RefusedAsync(cut, ReadFailed);
        Assert.Equal("false", HitChecked(cut, "Q1"));
    }

    // A half-ticked hit is some of what the press was to clear.
    [Fact]
    public async Task ClearHits_WhenAHitWithCodesChosenUnderItIsLeft_ThenItsRefusalStands()
    {
        var client = new TreeClient
        {
            Search = (_, _, _) => new KodeverkCodePage { Total = 2, Codes = [Icd10Tree["E10"][0], Hit("Q0-Q9", "Blokk", 10, group: true)] },
        };
        var read = client.Held["E10"] = Gate();
        var cut = Picker(new Saves(), [Icd10],
            [Saved(DesiredCodeKinds.Node, "E10", null, 3, "IV", "E10-E14"), Saved(DesiredCodeKinds.Code, "Q1", null, 1, "Q0-Q9")], client: client);
        SearchFor(cut, "koma");
        Press(cut, "Fjern treffene");
        TickHit(cut, "E100");
        client.Held.Clear();
        read.SetException(new HttpRequestException("down"));

        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "E100")));
        await RefusedAsync(cut, ReadFailed);
        Assert.Equal("mixed", HitChecked(cut, "Q0-Q9"));
    }

    // An older pick of E10 as one code half-ticks it, and is the press's to take away.
    [Fact]
    public async Task ClearHits_WhenAHitChosenAsOneCodeIsLeft_ThenItsRefusalStands()
    {
        var client = new TreeClient
        {
            Search = (_, _, _) => new KodeverkCodePage { Total = 2, Codes = [Icd10Tree["E11"][0], Icd10Tree["E10-E14"][0]] },
        };
        var read = client.Held["E11"] = Gate();
        var cut = Picker(new Saves(), [Icd10],
            [Saved(DesiredCodeKinds.Node, "E11", null, 3, "IV", "E10-E14"), Saved(DesiredCodeKinds.Code, "E10", null, 1, "IV", "E10-E14")], client: client);
        SearchFor(cut, "koma");
        Assert.Equal("mixed", HitChecked(cut, "E10"));
        Press(cut, "Fjern treffene");
        TickHit(cut, "E110");
        client.Held.Clear();
        read.SetException(new HttpRequestException("down"));

        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "E110")));
        await RefusedAsync(cut, ReadFailed);
        Assert.Equal("mixed", HitChecked(cut, "E10"));
    }

    // The range is not something «Fjern treffene» takes away, so it does not keep the press's error standing.
    [Fact]
    public async Task ClearHits_WhenOnlyAnOlderRangeIsLeftUnderAHit_ThenItsRefusalGoes()
    {
        var client = new TreeClient
        {
            Search = (_, _, _) => new KodeverkCodePage { Total = 2, Codes = [Icd10Tree["E10"][0], Hit("Q0-Q9", "Blokk", 10, group: true)] },
        };
        var level = client.Held["E10-E14"] = Gate();
        var cut = Picker(new Saves(), [Icd10],
            [Saved(DesiredCodeKinds.Node, "E10", null, null, "IV", "E10-E14"), Saved(DesiredCodeKinds.Range, "Q1", "Q3", 3, "Q0-Q9")], client: client);
        SearchFor(cut, "koma");
        Assert.Equal("mixed", HitChecked(cut, "Q0-Q9"));
        Press(cut, "Fjern treffene");
        Press(cut, "Fjern E10 med alt under");

        level.SetException(new HttpRequestException("down"));
        await Task.Delay(50);
        await SettleAsync(cut);

        Assert.Equal("", Alert(cut));
        Assert.Equal("mixed", HitChecked(cut, "Q0-Q9"));
    }

    // Nothing is left to show the count to.
    [Fact]
    public async Task Untick_WhenThePickerIsGoneBeforeTheReadAnswers_ThenNothingIsCounted()
    {
        var (cut, client, first, _, _) = TwoWholeParents();
        TickHit(cut, "E100");
        var counts = client.Unions.Count;
        await DisposeComponentsAsync();

        first.SetResult();
        await Task.Delay(50);

        Assert.Equal(counts, client.Unions.Count);
    }

    [Fact]
    public async Task ClearHits_WhenItIsPressedAgainAndSucceeds_ThenTheFirstPressesErrorGoes()
    {
        var (cut, client, first, second, _) = TwoWholeParents();
        Press(cut, "Fjern treffene");
        first.SetException(new HttpRequestException("down"));
        await RefusedAsync(cut, ReadFailed);
        client.Held.Clear();
        second.SetResult();

        Press(cut, "Fjern treffene");

        cut.WaitForAssertion(() => Assert.Equal(("false", "false"), (HitChecked(cut, "E100"), HitChecked(cut, "E110"))));
        Assert.Equal("", Alert(cut));
    }

    [Fact]
    public void ChooseHits_WhenThereIsRoomAtTheSecondPress_ThenTheFirstPressesRefusalGoes()
    {
        var client = new TreeClient { Search = (_, _, _) => new KodeverkCodePage { Total = 1, Codes = [Hit("Q1", "Annet")] } };
        var cut = Picker(new Saves(), [Icd10], ManyCodes(200, each: null), client: client);
        SearchFor(cut, "annet");
        Press(cut, "Velg treffene");
        Assert.Contains("Du har valgt 200", Alert(cut));
        Press(cut, "Fjern C001");
        Assert.Equal("", Alert(cut));

        Press(cut, "Velg treffene");

        Assert.Equal("true", HitChecked(cut, "Q1"));
        Assert.Equal("", Alert(cut));
    }

    [Fact]
    public async Task ClearHits_WhenAHitsParentIsRemovedDuringTheRead_ThenTheHitsAfterItAreStillCleared()
    {
        var (cut, level, saves) = TwoRemovableParents();
        Press(cut, "Fjern treffene");
        Press(cut, "Fjern E10 med alt under");
        Press(cut, "Lagre");

        level.SetResult();

        cut.WaitForAssertion(() => Assert.Equal(["E11"], Assert.Single(saves.Calls).Select(v => v.Code)));
        Assert.Equal(DesiredCodeKinds.Code, saves.Calls[0][0].Kind);
        await SettleAsync(cut);
        Assert.Equal("", Alert(cut));
    }

    // Saved picks can nest: with the outer parent removed, the inner one still holds the code.
    [Fact]
    public async Task Untick_WhenTheOuterOfTwoWholeParentsIsRemovedDuringTheRead_ThenTheInnerIsSplitBeforeTheSave()
    {
        var client = new TreeClient { Search = (_, _, _) => new KodeverkCodePage { Total = 1, Codes = [Icd10Tree["E10"][0]] } };
        var level = client.Held["IV"] = Gate();
        var saves = new Saves();
        var cut = Picker(saves, [Icd10],
            [Saved(DesiredCodeKinds.Node, "E10-E14", null, null, "IV"), Saved(DesiredCodeKinds.Node, "E10", null, 3, "IV", "E10-E14")], client: client);
        SearchFor(cut, "koma");
        TickHit(cut, "E100");
        Press(cut, "Fjern E10-E14 med alt under");
        Press(cut, "Lagre");

        level.SetResult();

        cut.WaitForAssertion(() => Assert.Single(saves.Calls));
        await SettleAsync(cut);
        Assert.DoesNotContain(saves.Calls[0], c => c.Code == "E100" || (c.Code == "E10" && c.Kind == DesiredCodeKinds.Node));
        Assert.Contains(saves.Calls[0], c => c.Code == "E101");
    }

    // Its own keystroke's search says what the field holds, so an older one's failure is about nothing on the page.
    [Fact]
    public async Task Search_WhenTheFieldIsBackAtTheLastAnsweredQuery_ThenAnOlderSearchsFailureIsNotSaid()
    {
        var client = new TreeClient();
        var cut = Picker(new Saves(), [Icd10], client: client);
        SearchFor(cut, "diabetes");
        cut.WaitForAssertion(() => Assert.StartsWith("3 ", Status(cut)));
        var late = client.SearchHeld = Gate();
        InOneTurn(cut, () => cut.Find("input[type=search]").KeyDown(new KeyboardEventArgs { Key = "Enter" }));
        InOneTurn(cut, () => cut.Find("input[type=search]").Input("diabetes "));

        late.SetException(new HttpRequestException("down"));
        await Task.Delay(50);
        await SettleAsync(cut);

        Assert.Equal("", Alert(cut));
        Assert.StartsWith("3 ", Status(cut));
    }

    // ------------------------------------------------------------------------------- from «Lagre» until its answer

    // The range is sent as it was saved, and becomes its block the next time the picker is opened.
    [Fact]
    public async Task Save_WhenARangesBlockIsCountedWhileItWaits_ThenTheRangeIsSentAsItWas()
    {
        var count = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new TreeClient
        {
            Count = _ => count.Task,
            Search = (_, _, _) => new KodeverkCodePage { Total = 1, Codes = [Icd10Tree["E10"][0]] },
        };
        var read = client.Held["E10"] = Gate();
        var saves = new Saves();
        var cut = Picker(saves, [Icd10],
            [Saved(DesiredCodeKinds.Node, "E10", null, 3, "IV", "E10-E14"), Saved(DesiredCodeKinds.Range, "E15", "E16", 2, "IV", "E15-E16")], client: client);
        SearchFor(cut, "koma");
        TickHit(cut, "E100");
        Press(cut, "Lagre");
        count.SetResult(2);
        await SettleAsync(cut);

        read.SetResult();

        cut.WaitForAssertion(() => Assert.Single(saves.Calls));
        Assert.Contains(saves.Calls[0], c => c.Kind == DesiredCodeKinds.Range);
    }

    // The message is off the page when the save's turn comes, and the reason for it is not gone.
    [Fact]
    public async Task Save_WhenTheReaderTypesAfterTheRefusalAndTheNextUntickSucceeds_ThenItStopsAndSaysTheRefusalAgain()
    {
        var (cut, _, first, second, saves) = TwoWholeParents();
        TickHit(cut, "E100");
        TickHit(cut, "E110");
        Press(cut, "Lagre");
        first.SetException(new HttpRequestException("down"));
        await RefusedAsync(cut, ReadFailed);
        InOneTurn(cut, () => cut.Find("input[type=search]").Input("kom"));
        Assert.Equal("", Alert(cut));

        second.SetResult();

        await RefusedAsync(cut, ReadFailed);
        await SettleAsync(cut);
        Assert.Empty(saves.Calls);
    }

    // A search that failed after the refusal is newer, but does not say why «Lagre» stopped.
    [Fact]
    public async Task Save_WhenASearchFailsAfterTheRefusal_ThenTheRefusalIsWhatIsSaidWhenItStops()
    {
        var (cut, client, first, second, saves) = TwoWholeParents();
        TickHit(cut, "E100");
        TickHit(cut, "E110");
        Press(cut, "Lagre");
        first.SetException(new HttpRequestException("down"));
        await RefusedAsync(cut, ReadFailed);
        client.SearchFails = true;
        SearchFor(cut, "koma");
        cut.WaitForAssertion(() => Assert.DoesNotContain(Alert(cut), new[] { "", ReadFailed }));

        second.SetResult();

        await RefusedAsync(cut, ReadFailed);
        Assert.Empty(saves.Calls);
    }

    private const string LeftOut = "Det var ikke plass til alle kodene du valgte, og ingenting er lagret.";

    // One slot free, and an untick that takes it when its read ends; C001 among the hits makes room for one again.
    private (IRenderedComponent<DesiredCodePicker> Cut, TaskCompletionSource Read, Saves Saves) OneSlotLeft(
        Func<DesiredCodeChoice, Task<int?>>? count = null, params DesiredCodeView[] others)
    {
        var client = new TreeClient
        {
            Count = count,
            Search = (_, _, _) => new KodeverkCodePage
            {
                Total = 5,
                Codes = [Hit("Q1", "Annet"), Hit("Q2", "Annet"), Icd10Tree["E10"][0], Icd10Tree["E11"][0], Hit("C001", "Annet")],
            },
        };
        var read = client.Held["E10"] = Gate();
        var saves = new Saves();
        var cut = Picker(saves, [Icd10], [.. ManyCodes(198 - others.Length), .. others, Saved(DesiredCodeKinds.Node, "E10", null, 3, "IV", "E10-E14")], client: client);
        SearchFor(cut, "annet");
        TickHit(cut, "E100");
        return (cut, read, saves);
    }

    // Sent, the draft would lack a code the reader chose, and nothing would have said so.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_WhenAHitWasRefusedForRoomAndALaterUntickMadeRoom_ThenItStopsAndSaysThatCodesAreLeftOut(bool allHits)
    {
        var (cut, read, saves) = OneSlotLeft();
        if (allHits)
        {
            Press(cut, "Velg treffene");
        }
        else
        {
            TickHit(cut, "Q1");
        }

        TickHit(cut, "C001");
        Press(cut, "Lagre");

        read.SetResult();

        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);
        Assert.Equal("false", HitChecked(cut, "C001"));

        // What it says to do works.
        TickHit(cut, "Q1");
        Press(cut, "Lagre");
        cut.WaitForAssertion(() => Assert.Contains("Q1", Assert.Single(saves.Calls).Select(v => v.Code)));
    }

    private static void ClickSave(IRenderedComponent<DesiredCodePicker> cut, params long[] clicks)
    {
        foreach (var detail in clicks)
        {
            InOneTurn(cut, () => cut.FindAll("button").Single(b => b.TextContent.Trim() == "Lagre").Click(new MouseEventArgs { Detail = detail }));
        }
    }

    // The second click comes before anyone can read what the first one stopped for. 0 is a press from the keyboard.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Save_WhenADoubleClickStopsForRoom_ThenOnlyTheNextPressSaves(long next)
    {
        var (cut, read, saves) = OneSlotLeft();
        TickHit(cut, "Q1");
        TickHit(cut, "C001");
        read.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "C001")));
        await SettleAsync(cut);
        Assert.Equal("", Alert(cut));

        ClickSave(cut, 1, 2);

        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);
        ClickSave(cut, next);
        cut.WaitForAssertion(() => Assert.DoesNotContain("Q1", Assert.Single(saves.Calls).Select(v => v.Code)));
    }

    // An answer that comes at once and leaves the picker open is over before the second click, which would send it again.
    [Fact]
    public async Task Save_WhenADoubleClickIsAnsweredWithARefusal_ThenItIsSentOnceAndTheRefusalStands()
    {
        var saves = new Saves { Answer = new DesiredDataResult(DesiredDataOutcome.ListUnavailable) };
        var cut = Picker(saves, [Icd10], [Saved(DesiredCodeKinds.Code, "C001", null, 1)]);

        ClickSave(cut, 1, 2);

        await SettleAsync(cut);
        Assert.Single(saves.Calls);
        Assert.NotEqual("", Alert(cut));
    }

    [Fact]
    public async Task Save_WhenADoubleClickHasNothingLeftOut_ThenItIsSavedOnce()
    {
        var saves = new Saves();
        var cut = Picker(saves, [Icd10], [Saved(DesiredCodeKinds.Code, "C001", null, 1)]);

        ClickSave(cut, 1, 2);

        await SettleAsync(cut);
        Assert.Single(saves.Calls);
        Assert.Equal("", Alert(cut));
    }

    // The save has not been sent, and what is still being read decides whether there is anything to say.
    [Fact]
    public async Task Save_WhenRoomIsMadeWhileItStillWaits_ThenNothingIsSaidUntilItStops()
    {
        var (cut, read, saves) = OneSlotLeft(null, Saved(DesiredCodeKinds.Node, "E11", null, 3, "IV", "E10-E14"));
        var second = ((TreeClient)Services.GetRequiredService<IMuninExplorerClient>()).Held["E11"] = Gate();
        TickHit(cut, "Q1");
        TickHit(cut, "C001");
        TickHit(cut, "E110");
        Press(cut, "Lagre");

        read.SetResult();

        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "C001")));
        await SettleAsync(cut);
        Assert.Equal("", Alert(cut));
        second.SetResult();
        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);
    }

    // Another code list can have a code of the same name, and that is not the one the reader wanted.
    [Fact]
    public async Task Save_WhenTheRefusedCodeIsTakenAwayInAnotherListOnly_ThenItStops()
    {
        var (cut, read, saves) = OneSlotLeft();
        cut.Render(b => b.Add(c => c.Links, [Icd10, Icd10 with { KodeverkReference = "ICD-10-ANNEN", DisplayName = "Annen" }]));
        TickHit(cut, "Q1");
        SelectTab(cut, 1);
        SearchFor(cut, "annet");
        Press(cut, "Fjern treffene");
        Press(cut, "Lagre");

        read.SetResult();

        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);
    }

    // The choices went with the picker, so the row says what is to be done from there.
    [Fact]
    public async Task Save_WhenThePickerIsClosedAndItStopsForRoom_ThenTheRowIsToldWhatIsMissing()
    {
        var told = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new CodePickerSession(Guid.NewGuid(), new VariableListItem { VariableId = Variable })
        {
            SaveAsked = _ => { },
            SaveOver = (_, failure) => told.SetResult(failure),
            PickerGone = _ => { },
        };
        RenderTree.Add<CascadingValue<CodePickerSession>>(p => p.Add(c => c.Value, session));
        var (cut, read, saves) = OneSlotLeft();
        TickHit(cut, "Q1");
        TickHit(cut, "C001");
        Press(cut, "Lagre");
        await DisposeComponentsAsync();

        read.SetResult();

        Assert.Equal($"{LeftOut} Én variabel kan ha høyst 200. Velg de kodene du vil ha, og lagre på nytt.", await told.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Empty(saves.Calls);
    }

    // The range's count is answered with no press in between, and it can make the room there was none of.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Save_WhenARangesBlockIsCountedAfterItStoppedForRoom_ThenTheMessageStays(bool roomMade)
    {
        var count = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (cut, read, _) = OneSlotLeft(_ => count.Task,
            Saved(DesiredCodeKinds.Range, "E15", "E16", 2, "IV", "E15-E16"), Saved(DesiredCodeKinds.Node, "E15-E16", null, 5, "IV"));
        TickHit(cut, "Q1");
        if (roomMade)
        {
            TickHit(cut, "C001");
        }

        Press(cut, "Lagre");
        read.SetResult();
        await RefusedAsync(cut, LeftOut);
        Assert.Contains("E15–E16", Text(cut));

        count.SetResult(2);

        cut.WaitForAssertion(() => Assert.DoesNotContain("E15–E16", Text(cut)));
        await SettleAsync(cut);
        Assert.Contains(LeftOut, Alert(cut));
    }

    // The page no longer says that it is full once the block has taken in the range, with no press in between.
    [Fact]
    public async Task Tick_WhenARangesBlockIsCountedAfterItWasRefusedForRoom_ThenTheRefusalGoes()
    {
        var count = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (cut, read, _) = OneSlotLeft(_ => count.Task,
            Saved(DesiredCodeKinds.Range, "E15", "E16", 2, "IV", "E15-E16"), Saved(DesiredCodeKinds.Node, "E15-E16", null, 5, "IV"));
        TickHit(cut, "Q1");
        read.SetResult();
        await RefusedAsync(cut, "Du har valgt 200");

        count.SetResult(2);

        cut.WaitForAssertion(() => Assert.Equal("", Alert(cut)));
        Assert.DoesNotContain("E15–E16", Text(cut));
    }

    // The code there was no room for came with the block the saved range turned out to be.
    [Fact]
    public async Task Save_WhenARangesBlockTakesInTheRefusedHit_ThenTheDraftIsSaved()
    {
        var count = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (cut, read, saves) = OneSlotLeft(_ => count.Task, Saved(DesiredCodeKinds.Range, "E15", "E16", 2, "IV", "E15-E16"));
        ((TreeClient)Services.GetRequiredService<IMuninExplorerClient>()).Search = (_, _, _) => new KodeverkCodePage
        {
            Total = 2,
            Codes = [Hit("E150", "Med koma", null, false, false, null, "IV", "E15-E16"), Hit("C001", "Annet")],
        };
        SearchFor(cut, "koma");
        TickHit(cut, "E150");
        TickHit(cut, "C001");
        read.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "C001")));
        await SettleAsync(cut);
        Assert.Equal("false", HitChecked(cut, "E150"));

        count.SetResult(2);
        cut.WaitForAssertion(() => Assert.Equal("true", HitChecked(cut, "E150")));
        Press(cut, "Lagre");

        cut.WaitForAssertion(() => Assert.Single(saves.Calls));
    }

    // Taking a block away takes away what the reader wanted under it, so nothing is missing from what is saved.
    [Fact]
    public async Task ClearHits_WhenAHitIsOverTheCodeRefusedForRoom_ThenTheDraftIsSaved()
    {
        var (cut, read, saves) = OneSlotLeft();
        var client = (TreeClient)Services.GetRequiredService<IMuninExplorerClient>();
        client.Search = (_, _, _) => new KodeverkCodePage
        {
            Total = 2,
            Codes = [Hit("E150", "Med koma", null, false, false, null, "IV", "E15-E16"), Hit("C001", "Annet")],
        };
        SearchFor(cut, "koma");
        TickHit(cut, "E150");
        TickHit(cut, "C001");
        client.Search = (_, _, _) => new KodeverkCodePage { Total = 1, Codes = [Hit("E15-E16", "Andre", 5, true, false, null, "IV")] };
        SearchFor(cut, "andre");
        Press(cut, "Fjern treffene");
        Press(cut, "Lagre");

        read.SetResult();

        cut.WaitForAssertion(() => Assert.DoesNotContain("E150", Assert.Single(saves.Calls).Select(v => v.Code)));
        await SettleAsync(cut);
        Assert.Equal("", Alert(cut));
    }

    // One press makes the room and goes on reading, and meanwhile the page must not say 200 over 199.
    [Fact]
    public async Task ClearHits_WhenItMadeRoomAndIsStillReading_ThenThePageDoesNotSayThatItIsFull()
    {
        var (cut, read, _) = OneSlotLeft(null, Saved(DesiredCodeKinds.Node, "E11", null, 3, "IV", "E10-E14"));
        var client = (TreeClient)Services.GetRequiredService<IMuninExplorerClient>();
        var second = client.Held["E11"] = Gate();
        var reached = client.Reached["E11"] = Gate();
        TickHit(cut, "Q1");
        client.Search = (_, _, _) => new KodeverkCodePage { Total = 2, Codes = [Hit("C001", "Annet"), Icd10Tree["E11"][0]] };
        SearchFor(cut, "andre");
        cut.WaitForAssertion(() => Assert.Null(RowOf(HitsTree(cut), "Q2")));
        Press(cut, "Fjern treffene");

        read.SetResult();

        // The answer to a count, or the row around it, draws the page while the press still reads.
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cut.Render();
        Assert.Equal(("false", "true"), (HitChecked(cut, "C001"), HitChecked(cut, "E110")));
        Assert.Contains("199 av 200 valg", Text(cut));
        Assert.Equal("", Alert(cut));
        second.SetResult();
    }

    // The page was silent about the first refusal and not about the second, so the code has been named.
    [Fact]
    public async Task Save_WhenAHitRefusedUnseenIsRefusedAgainOnThePage_ThenTheDraftIsSaved()
    {
        var (cut, read, saves) = OneSlotLeft();
        TickHit(cut, "Q1");
        TickHit(cut, "C001");
        read.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "C001")));
        await SettleAsync(cut);
        TickHit(cut, "Q2");
        cut.WaitForAssertion(() => Assert.Equal("true", HitChecked(cut, "Q2")));
        TickHit(cut, "Q1");
        await RefusedAsync(cut, "Du har valgt 200");
        TickHit(cut, "Q2");
        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "Q2")));

        Press(cut, "Lagre");

        cut.WaitForAssertion(() => Assert.Single(saves.Calls));
    }

    // The page has named the code of the other list, not this one.
    [Fact]
    public async Task Save_WhenACodeOfTheSameNameInAnotherListIsRefusedOnThePage_ThenItStopsForTheFirst()
    {
        var (cut, read, saves) = OneSlotLeft();
        cut.Render(b => b.Add(c => c.Links, [Icd10, Icd10 with { KodeverkReference = "ICD-10-ANNEN", DisplayName = "Annen" }]));
        TickHit(cut, "Q1");
        TickHit(cut, "C001");
        read.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "C001")));
        await SettleAsync(cut);
        TickHit(cut, "Q2");
        cut.WaitForAssertion(() => Assert.Equal("true", HitChecked(cut, "Q2")));
        SelectTab(cut, 1);
        SearchFor(cut, "annet");
        TickHit(cut, "Q1");
        await RefusedAsync(cut, "Du har valgt 200");

        SelectTab(cut, 0);
        Press(cut, "Lagre");

        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);
    }

    // The reader changed their mind about a code that got its place.
    [Fact]
    public async Task Save_WhenARefusedHitIsChosenAndThenUntickedByLaterPresses_ThenTheDraftIsSaved()
    {
        var (cut, read, saves) = OneSlotLeft();
        Press(cut, "Velg treffene");
        foreach (var code in new[] { "C001", "Q1", "Q1", "Q2", "Q2", "E100", "E100", "E110", "E110" })
        {
            TickHit(cut, code);
        }

        Press(cut, "Lagre");

        read.SetResult();

        cut.WaitForAssertion(() => Assert.Single(saves.Calls));
        Assert.DoesNotContain("Q1", saves.Calls[0].Select(v => v.Code));
    }

    // Only one can be said at a time, and the other must not be forgotten.
    [Fact]
    public async Task Save_WhenAReadFailsAfterAHitWasRefusedForRoom_ThenTheNextOneStopsForTheHit()
    {
        var (cut, read, saves) = OneSlotLeft(null, Saved(DesiredCodeKinds.Node, "E11", null, 3, "IV", "E10-E14"));
        var client = (TreeClient)Services.GetRequiredService<IMuninExplorerClient>();
        client.Failing.Add("E11");
        TickHit(cut, "Q1");
        TickHit(cut, "C001");
        TickHit(cut, "E110");
        Press(cut, "Lagre");
        read.SetResult();
        await RefusedAsync(cut, ReadFailed);

        Press(cut, "Lagre");
        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);

        Press(cut, "Lagre");
        cut.WaitForAssertion(() => Assert.Single(saves.Calls));
    }

    // The room was taken by another code since, so the page can be full without having said that this one is missing.
    [Fact]
    public async Task Save_WhenTheRoomMadeForARefusedHitIsTakenAndMorePressesFollow_ThenItStopsForTheHit()
    {
        var (cut, read, saves) = OneSlotLeft();
        TickHit(cut, "Q1");
        TickHit(cut, "C001");
        read.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "C001")));
        await SettleAsync(cut);
        TickHit(cut, "Q2");
        cut.WaitForAssertion(() => Assert.Contains("200 av 200 valg", Text(cut)));
        TickHit(cut, "Q2");
        TickHit(cut, "Q2");
        Assert.Equal("", Alert(cut));

        Press(cut, "Lagre");

        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);
    }

    // The block takes in the code chosen under it, so it alone would fit, but there has been no room for the other hit.
    [Fact]
    public void ChooseHits_WhenOnlyOneOfTheHitsLeftOutWouldFit_ThenItSaysThatItIsFull()
    {
        var client = new TreeClient
        {
            Search = (_, _, _) => new KodeverkCodePage { Total = 2, Codes = [Hit("Q1", "Annet"), Icd10Tree["E10-E14"][0]] },
        };
        var cut = Picker(new Saves(), [Icd10],
            [.. ManyCodes(199), Saved(DesiredCodeKinds.Code, "E100", null, null, "IV", "E10-E14", "E10")], client: client);
        SearchFor(cut, "annet");

        Press(cut, "Velg treffene");

        Assert.Contains("Du har valgt 200", Alert(cut));
    }

    // The alert says one thing at a time, so the refusal under it has not been said.
    [Fact]
    public async Task Save_WhenAnotherMessageHidTheRefusalForRoom_ThenItStopsForTheHit()
    {
        var (cut, read, saves) = OneSlotLeft(null, Saved(DesiredCodeKinds.Node, "E11", null, 3, "IV", "E10-E14"));
        ((TreeClient)Services.GetRequiredService<IMuninExplorerClient>()).Failing.Add("E11");
        TickHit(cut, "Q1");
        TickHit(cut, "E110");
        read.SetResult();
        await RefusedAsync(cut, ReadFailed);
        TickHit(cut, "C001");

        Press(cut, "Lagre");

        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);
    }

    // A refusal that has nothing to say now must not take the place of what another press was told.
    [Fact]
    public async Task Search_WhenItFailedBeforeAHitWasRefusedForRoomAndRoomWasMade_ThenItsErrorIsStillSaid()
    {
        var (cut, read, _) = OneSlotLeft();
        TickHit(cut, "Q1");
        TickHit(cut, "C001");
        ((TreeClient)Services.GetRequiredService<IMuninExplorerClient>()).SearchFails = true;
        SearchFor(cut, "koma");
        cut.WaitForAssertion(() => Assert.NotEqual("", Alert(cut)));
        var said = Alert(cut);

        read.SetResult();

        cut.WaitForAssertion(() => Assert.Contains("199 av 200 valg", Text(cut)));
        await SettleAsync(cut);
        Assert.Equal(said, Alert(cut));
    }

    [Fact]
    public async Task Save_WhenAHitWasRefusedForRoomAndThereIsStillNone_ThenItStopsAndSaysThatCodesAreLeftOut()
    {
        var (cut, read, saves) = OneSlotLeft();
        TickHit(cut, "Q1");
        Press(cut, "Lagre");

        read.SetResult();

        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);
    }

    // However many times and codes there was no room for, the reader is told once and can then save.
    [Theory]
    [InlineData("Q1", "Q1", "C001")]
    [InlineData("Q1", "C001", "Q2", "C001", "Q2")]
    [InlineData("Q1", "Q2", "C001", "Velg treffene", "Q1")]
    public async Task Save_WhenMoreThanOnePressWasRefusedForRoom_ThenItStopsOnce(params string[] presses)
    {
        var (cut, read, saves) = OneSlotLeft();
        foreach (var press in presses)
        {
            if (press == "Velg treffene")
            {
                Press(cut, press);
            }
            else
            {
                TickHit(cut, press);
            }
        }

        Press(cut, "Lagre");
        read.SetResult();
        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);

        Press(cut, "Lagre");

        cut.WaitForAssertion(() => Assert.Single(saves.Calls));
    }

    // «Fjern» acts at once and beside the queue, and the page never said that Q1 is missing.
    [Fact]
    public async Task Save_WhenFjernInTheSummaryMadeRoomAfterAHiddenRefusal_ThenItStopsOnceAndSaysThatCodesAreLeftOut()
    {
        var (cut, read, saves) = OneSlotLeft(null,
            Saved(DesiredCodeKinds.Range, "E15", "E16", 2), Saved(DesiredCodeKinds.Node, "E11", null, 3, "IV", "E10-E14"));
        ((TreeClient)Services.GetRequiredService<IMuninExplorerClient>()).Failing.Add("E11");
        TickHit(cut, "Q1");
        TickHit(cut, "E110");
        read.SetResult();
        await RefusedAsync(cut, ReadFailed);
        Press(cut, "Fjern E15–E16");
        Assert.Contains("199 av 200 valg", Text(cut));

        Press(cut, "Lagre");
        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);

        Press(cut, "Lagre");
        cut.WaitForAssertion(() => Assert.Single(saves.Calls));
    }

    // A search takes the message off the page, but «Lagre» was pressed before the reader could know that Q1 is missing.
    [Fact]
    public async Task Save_WhenASearchTookTheRefusalForRoomOffThePageWhileItWaited_ThenTheNextOneStopsForTheHit()
    {
        var (cut, read, saves) = OneSlotLeft(null, Saved(DesiredCodeKinds.Node, "E11", null, 3, "IV", "E10-E14"));
        var second = ((TreeClient)Services.GetRequiredService<IMuninExplorerClient>()).Held["E11"] = Gate();
        TickHit(cut, "Q1");
        TickHit(cut, "E110");
        Press(cut, "Lagre");
        read.SetResult();
        cut.WaitForAssertion(() => Assert.Contains("Du har valgt 200", Alert(cut)));
        SearchFor(cut, "annet");
        Assert.Equal("", Alert(cut));
        second.SetException(new HttpRequestException("down"));
        await RefusedAsync(cut, ReadFailed);

        Press(cut, "Lagre");

        await RefusedAsync(cut, LeftOut);
        Assert.Empty(saves.Calls);
    }

    // Read on the page and left behind by the next press, the refusal is the reader's own choice.
    [Fact]
    public async Task Save_WhenThePageSaidThatItIsFullBeforeTheNextPress_ThenTheDraftIsSaved()
    {
        var (cut, read, saves) = OneSlotLeft();
        Press(cut, "Velg treffene");
        read.SetResult();
        await RefusedAsync(cut, "Du har valgt 200");

        Press(cut, "Lagre");

        cut.WaitForAssertion(() => Assert.Single(saves.Calls));
    }

    // One of the hits left out is chosen after all, and the others are not.
    [Fact]
    public async Task Save_WhenOnlyOneOfTheRefusedHitsIsChosenByALaterPress_ThenItStops()
    {
        var (cut, read, saves) = OneSlotLeft();
        Press(cut, "Velg treffene");
        TickHit(cut, "C001");
        TickHit(cut, "Q1");
        Press(cut, "Lagre");

        read.SetResult();

        await RefusedAsync(cut, LeftOut);
        Assert.Equal(("true", "false"), (HitChecked(cut, "Q1"), HitChecked(cut, "Q2")));
        Assert.Empty(saves.Calls);
    }

    [Fact]
    public async Task Save_WhenTheRefusedHitIsChosenByALaterPress_ThenTheDraftIsSaved()
    {
        var (cut, read, saves) = OneSlotLeft();
        TickHit(cut, "Q1");
        TickHit(cut, "C001");
        TickHit(cut, "Q1");
        Press(cut, "Lagre");

        read.SetResult();

        cut.WaitForAssertion(() => Assert.Contains("Q1", Assert.Single(saves.Calls).Select(v => v.Code)));
        await SettleAsync(cut);
        Assert.Equal("", Alert(cut));
    }

    [Fact]
    public async Task Tick_WhenItWasRefusedForRoomAndALaterUntickMadeRoom_ThenTheRefusalGoesWhenNoSaveWaits()
    {
        var (cut, read, _) = OneSlotLeft();
        TickHit(cut, "Q1");
        TickHit(cut, "C001");

        read.SetResult();

        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "C001")));
        await SettleAsync(cut);
        Assert.Equal("", Alert(cut));
    }

    // Disabled the way a save on its way does it: a real «disabled» would drop the focus.
    [Theory]
    [InlineData("a tick")]
    [InlineData("choose the hits")]
    [InlineData("clear the hits")]
    [InlineData("the summary's remove")]
    public async Task Save_WhileItWaitsForAnUntick_ThenAPressThatChangesTheChoicesDoesNothing(string press)
    {
        var (cut, level, saves) = TwoRemovableParents();
        TickHit(cut, "E100");
        Press(cut, "Lagre");

        var row = RowOf(HitsTree(cut), "Q1")!;
        Assert.Equal("true", row.GetAttribute("aria-disabled"));
        foreach (var name in (string[])["Velg treffene", "Fjern treffene", "Fjern E11 med alt under", "Lagre"])
        {
            var button = cut.FindAll("button").Single(b => b.TextContent.Trim() == name);
            Assert.Equal("true", button.GetAttribute("aria-disabled"));
            Assert.False(button.HasAttribute("disabled"));
        }

        switch (press)
        {
            case "a tick":
                TickHit(cut, "Q1");
                break;
            case "choose the hits":
                Press(cut, "Velg treffene");
                break;
            case "clear the hits":
                Press(cut, "Fjern treffene");
                break;
            default:
                Press(cut, "Fjern E11 med alt under");
                break;
        }

        level.SetResult();

        cut.WaitForAssertion(() => Assert.Equal(["E10", "E101", "E11"], Assert.Single(saves.Calls).Select(v => v.Code).Order()));
        await SettleAsync(cut);
        Assert.Equal("false", HitChecked(cut, "Q1"));
        Assert.Equal("true", HitChecked(cut, "E110"));
    }

    private static void AssertUnlocked(IRenderedComponent<DesiredCodePicker> cut)
    {
        cut.WaitForAssertion(() => Assert.Null(RowOf(HitsTree(cut), "Q1")!.GetAttribute("aria-disabled")));
        Assert.Equal("false", cut.FindAll("button").Single(b => b.TextContent.Trim() == "Lagre").GetAttribute("aria-disabled"));
        TickHit(cut, "Q1");
        cut.WaitForAssertion(() => Assert.Equal("true", HitChecked(cut, "Q1")));
    }

    [Fact]
    public void Save_WhenItWaitedAndTheAnswerIsARefusal_ThenTheChoicesCanBeChangedAgain()
    {
        var (cut, _, first, _, saves) = TwoWholeParents();
        saves.Answer = new DesiredDataResult(DesiredDataOutcome.ListUnavailable);
        TickHit(cut, "E100");
        Press(cut, "Lagre");

        first.SetResult();

        cut.WaitForAssertion(() => Assert.Single(saves.Calls));
        AssertUnlocked(cut);
    }

    [Fact]
    public async Task Save_WhenItWaitedAndARefusalStoppedIt_ThenTheChoicesCanBeChangedAgain()
    {
        var (cut, _, first, _, saves) = TwoWholeParents();
        TickHit(cut, "E100");
        Press(cut, "Lagre");

        first.SetException(new HttpRequestException("down"));

        await RefusedAsync(cut, ReadFailed);
        AssertUnlocked(cut);
        Assert.Empty(saves.Calls);
    }

    [Fact]
    public async Task Save_WhenItWaitedAndTheReaderPressedCancelInAPickerThatStays_ThenTheChoicesCanBeChangedAgain()
    {
        var (cut, _, first, _, saves) = TwoWholeParents();
        TickHit(cut, "E100");
        Press(cut, "Lagre");

        Press(cut, "Avbryt");

        Assert.Null(RowOf(HitsTree(cut), "Q1")!.GetAttribute("aria-disabled"));
        first.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("false", HitChecked(cut, "E100")));
        await SettleAsync(cut);
        AssertUnlocked(cut);
        Assert.Empty(saves.Calls);
    }

    // A code without its parents, which the contract does not allow, throws where the untick uses what it read.
    [Fact]
    public async Task Save_WhenItWaitedAndTheUntickThrew_ThenTheChoicesCanBeChangedAgain()
    {
        var tree = new Dictionary<string, KodeverkCodeHit[]>(Icd10Tree)
        {
            ["E10"] = [Icd10Tree["E10"][0], Icd10Tree["E10"][1] with { Ancestors = null! }],
        };
        var (cut, _, read, saves, _) = WhileUnticking(tree: tree);
        Press(cut, "Lagre");

        read.SetResult();

        Assert.IsType<NullReferenceException>(await Renderer.UnhandledException.WaitAsync(TimeSpan.FromSeconds(5)));

        // bUnit throws it again at every event, after the event has run.
        _ = await Record.ExceptionAsync(() => SettleAsync(cut));
        Assert.Empty(saves.Calls);
        _ = Record.Exception(() => TickHit(cut, "Q1"));
        _ = Record.Exception(() => Press(cut, "Lagre"));
        Assert.Equal(["E10", "Q1"], Assert.Single(saves.Calls).Select(v => v.Code));
    }

    // ------------------------------------------------------------------------------- the draft the save sends

    // Cut short, the save would send a code the reader has cleared.
    [Fact]
    public async Task ClearHits_WhenThePickerClosesWhileASaveWaitsForIt_ThenTheRunIsFinishedBeforeTheDraftIsSent()
    {
        var (cut, client, first, _, saves) = TwoWholeParents();
        client.Held.Remove("E11");
        Press(cut, "Fjern treffene");
        Press(cut, "Lagre");
        await DisposeComponentsAsync();

        first.SetResult();

        SpinWait.SpinUntil(() => saves.Calls.Count > 0, TimeSpan.FromSeconds(5));
        Assert.Equal(
            [(DesiredCodeKinds.Code, "E10"), (DesiredCodeKinds.Code, "E101"), (DesiredCodeKinds.Code, "E11")],
            Assert.Single(saves.Calls).Select(v => (v.Kind, v.Code)).OrderBy(v => v.Code));
    }

    // The hits are the ones the reader saw at the press; a key takes them off the page before the press gets its turn.
    [Theory]
    [InlineData("Velg treffene", "code E10, code E100, code E101, code Q1, node E11")]
    [InlineData("Fjern treffene", "code E10, code E101, code E11")]
    public void Search_WhenTheReaderTypesBeforeAHitsPressHasItsTurn_ThenItStillActsOnTheHitsItWasPressedFor(string press, string sent)
    {
        var (cut, client, first, _, saves) = TwoWholeParents();
        client.Held.Remove("E11");
        TickHit(cut, "E100");
        Press(cut, press);
        InOneTurn(cut, () => cut.Find("input[type=search]").Input("noe annet"));
        Press(cut, "Lagre");

        first.SetResult();

        cut.WaitForAssertion(() => Assert.Equal(
            sent, string.Join(", ", Assert.Single(saves.Calls).Select(v => $"{(v.Kind == DesiredCodeKinds.Node ? "node" : "code")} {v.Code}").Order(StringComparer.Ordinal))));
    }
}
