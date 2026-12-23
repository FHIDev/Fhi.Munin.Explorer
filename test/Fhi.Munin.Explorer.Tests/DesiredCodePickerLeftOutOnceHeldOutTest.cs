using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class DesiredCodePickerLeftOutOnceHeldOutTest : ExplorerTestContext
{
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");

    private const string LeftOut = "Det var ikke plass til alle kodene du valgte";

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static KodeverkCodeHit Hit(string code, int? count = null, params string[] above) =>
        new() { Value = code, Name = $"Navn {code}", HasChildren = count is not null, Count = count, Ancestors = above };

    private sealed class Client : EmptyMuninExplorerClient
    {
        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default)
        {
            if (node == "E10")
            {
                await Gate.Task;
                return Page(Hit("E100", null, "E10"), Hit("E101", null, "E10"));
            }

            if (node == "E15-E16")
            {
                throw new HttpRequestException("down");
            }

            return Page(Hit("E10", 3));
        }

        private static KodeverkCodePage Page(params KodeverkCodeHit[] codes) =>
            new() { Total = codes.Length, CodeCount = 22141, Codes = [.. codes] };

        public override Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(query == "koma"
                ? Page(Hit("E100", null, "IV", "E10-E14", "E10"), Hit("E150", null, "IV", "E15-E16"))
                : Page(Hit("Q1"), Hit("Q2"), Hit("C001"), Hit("C002")));

        public override Task<int?> CountKodeverkCodesAsync(
            Guid variableId, DesiredCodeChoice choice, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choice.Code == "E10" ? 3 : 1);

        public override Task<int?> CountKodeverkCodesUnionAsync(
            Guid variableId, IReadOnlyList<DesiredCodeChoice> choices, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choices.Count);
    }

    private static DesiredCodeView Saved(string kind, string code, int count, params string[] above) =>
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = kind, Code = code, Count = count, Ancestors = above };

    private static void InOneTurn(IRenderedComponent<DesiredCodePicker> cut, Action press) => cut.InvokeAsync(press).GetAwaiter().GetResult();

    private static void Press(IRenderedComponent<DesiredCodePicker> cut, string text) =>
        InOneTurn(cut, () => cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click());

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<DesiredCodePicker> cut, string code) =>
        cut.Find("ul[role=tree][aria-label]").QuerySelectorAll("[role=treeitem]")
            .First(r => r.QuerySelector(".munin-explorer-codetree__code")!.TextContent == code);

    private static void TickHit(IRenderedComponent<DesiredCodePicker> cut, string code) =>
        InOneTurn(cut, () => Row(cut, code).QuerySelector(".munin-explorer-codetree__row")!.Click(new MouseEventArgs { Detail = 1 }));

    private static void SearchFor(IRenderedComponent<DesiredCodePicker> cut, string query)
    {
        InOneTurn(cut, () => cut.Find("input[type=search]").Input(query));
        InOneTurn(cut, () => cut.Find("input[type=search]").KeyDown(new KeyboardEventArgs { Key = "Enter" }));
        cut.WaitForAssertion(() => Assert.Contains("Velg treffene", cut.Markup));
        cut.WaitForAssertion(() => Assert.Contains(query == "koma" ? "E150" : "Q1", HitCodes(cut)));
    }

    private static List<string> HitCodes(IRenderedComponent<DesiredCodePicker> cut) =>
        [.. cut.Find("ul[role=tree][aria-label]").QuerySelectorAll(".munin-explorer-codetree__code").Select(e => e.TextContent)];

    private static string Alert(IRenderedComponent<DesiredCodePicker> cut) =>
        cut.FindAll("[role=alert]").FirstOrDefault()?.TextContent.Trim() ?? "";

    private static string? Checked(IRenderedComponent<DesiredCodePicker> cut, string code) => Row(cut, code).GetAttribute("aria-checked");

    private static async Task SettleAsync(IRenderedComponent<DesiredCodePicker> cut)
    {
        for (var turn = 0; turn < 10; turn++)
        {
            await cut.InvokeAsync(() => { });
        }
    }

    private static async Task<IReadOnlyList<DesiredCodeView>?> SentAsync(List<IReadOnlyList<DesiredCodeView>> saves)
    {
        for (var i = 0; i < 100 && saves.Count == 0; i++)
        {
            await Task.Delay(20);
        }

        return saves.FirstOrDefault();
    }

    private static string Codes(IReadOnlyList<DesiredCodeView>? views) =>
        views is null ? "(no save)" : string.Join(", ", views.Select(v => v.Code).Where(c => c is "Q1" or "Q2" or "C001" or "C002").Order());

    private static string Summary(IRenderedComponent<DesiredCodePicker> cut) => cut.Find("[role=group]").TextContent;

    // 198 codes and E10 whole is 199 choices; E100's untick is held, and its read leaves E10 and E101 as two choices, which takes the last slot.
    private (IRenderedComponent<DesiredCodePicker> Cut, Client Client, List<IReadOnlyList<DesiredCodeView>> Saves) Held()
    {
        var client = new Client();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton<TimeProvider>(new ManualClock());
        var saves = new List<IReadOnlyList<DesiredCodeView>>();
        var chosen = Enumerable.Range(1, 198).Select(i => Saved(DesiredCodeKinds.Code, $"C{i:000}", 1))
            .Append(Saved(DesiredCodeKinds.Node, "E10", 3, "IV", "E10-E14")).ToList();
        var cut = Render<DesiredCodePicker>(b => b
            .Add(c => c.VariableId, Variable)
            .Add(c => c.Links, [Icd10])
            .Add(c => c.Chosen, chosen)
            .Add(c => c.Save, views =>
            {
                saves.Add(views);
                return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
            })
            .Add(c => c.Closed, () => { }));
        SearchFor(cut, "koma");
        TickHit(cut, "E100");
        SearchFor(cut, "annet");
        Assert.DoesNotContain("E100", HitCodes(cut));
        return (cut, client, saves);
    }

    private static async Task LetOnlyTheFirstSaveStopAsync(
        IRenderedComponent<DesiredCodePicker> cut, List<IReadOnlyList<DesiredCodeView>> saves, string sent = "")
    {
        Press(cut, "Lagre");
        await SettleAsync(cut);
        Assert.True(saves.Count == 0, "the first save went through: " + Codes(saves.FirstOrDefault()));
        Assert.Contains(LeftOut, Alert(cut));

        Press(cut, "Lagre");
        await SettleAsync(cut);
        Assert.True(saves.Count == 1, "the second save was stopped again: " + Alert(cut));
        Assert.Equal(sent, Codes(saves[0]));
    }

    // Two hits are refused for room before the page says so, then room is made: the reader is told once, not once per refusal.
    [Fact]
    public async Task Save_WhenTwoDifferentHitsWereRefusedForRoomUnseen_ThenTheSecondSaveSaves()
    {
        var (cut, client, saves) = Held();
        TickHit(cut, "Q1");
        TickHit(cut, "Q2");
        TickHit(cut, "C001");
        TickHit(cut, "C002");
        client.Gate.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("false", Checked(cut, "C002")));
        await SettleAsync(cut);
        Assert.Equal("false", Checked(cut, "Q1"));
        Assert.Equal("false", Checked(cut, "Q2"));
        Assert.DoesNotContain(LeftOut, Alert(cut));

        await LetOnlyTheFirstSaveStopAsync(cut, saves);
    }

    // The same hit refused twice is still one thing the reader has to be told.
    [Fact]
    public async Task Save_WhenTheSameHitWasRefusedForRoomTwiceUnseen_ThenTheSecondSaveSaves()
    {
        var (cut, client, saves) = Held();
        TickHit(cut, "Q1");
        TickHit(cut, "Q1");
        TickHit(cut, "C001");
        client.Gate.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("false", Checked(cut, "C001")));
        await SettleAsync(cut);
        Assert.Equal("false", Checked(cut, "Q1"));
        Assert.DoesNotContain(LeftOut, Alert(cut));

        await LetOnlyTheFirstSaveStopAsync(cut, saves, sent: "C002");
    }

    // A refusal hidden by a failed read, then room made by removing a range: the stop is about the codes left out, not a full list.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_WhenARefusalWasHiddenByAFailedReadAndRoomCameFromRemovingARange_ThenItStopsWithTheLeftOutSentence(bool secondSave)
    {
        var client = new Client();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton<TimeProvider>(new ManualClock());
        var saves = new List<IReadOnlyList<DesiredCodeView>>();
        var chosen = Enumerable.Range(1, 198).Select(i => Saved(DesiredCodeKinds.Code, $"C{i:000}", 1))
            .Append(Saved(DesiredCodeKinds.Node, "E10", 3, "IV", "E10-E14"))
            .Append(Saved(DesiredCodeKinds.Node, "E15-E16", 5, "IV")).ToList();
        var cut = Render<DesiredCodePicker>(b => b
            .Add(c => c.VariableId, Variable)
            .Add(c => c.Links, [Icd10])
            .Add(c => c.Chosen, chosen)
            .Add(c => c.Save, views =>
            {
                saves.Add(views);
                return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
            })
            .Add(c => c.Closed, () => { }));
        Assert.Contains("200 av 200 valg", Summary(cut));
        SearchFor(cut, "koma");
        TickHit(cut, "E100");
        SearchFor(cut, "annet");
        TickHit(cut, "Q1");
        SearchFor(cut, "koma");
        TickHit(cut, "E150");
        client.Gate.SetException(new HttpRequestException("down"));
        cut.WaitForAssertion(() => Assert.Contains("Kunne ikke hente kodelisten nå", Alert(cut)));
        await SettleAsync(cut);
        Assert.DoesNotContain("Du har valgt 200", Alert(cut));

        InOneTurn(cut, () => cut.FindAll("button").Single(b => b.GetAttribute("aria-label") == "Fjern E15–E16"
            || b.TextContent.Contains("Fjern E15")).Click());
        await SettleAsync(cut);
        Assert.Contains("199 av 200 valg", Summary(cut));

        Press(cut, "Lagre");
        await SettleAsync(cut);
        Assert.True(saves.Count == 0, "saved without Q1 and no word");
        Assert.True(!Alert(cut).Contains("Du har valgt 200"), "199 are chosen but the alert says: " + Alert(cut));
        Assert.Contains(LeftOut, Alert(cut));

        if (secondSave)
        {
            Press(cut, "Lagre");
            await SettleAsync(cut);
            Assert.True(saves.Count == 1, "the second save was stopped again: " + Alert(cut));
        }
    }
}
