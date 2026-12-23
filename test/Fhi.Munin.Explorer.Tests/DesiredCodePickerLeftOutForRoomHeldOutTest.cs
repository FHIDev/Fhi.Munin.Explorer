using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class DesiredCodePickerLeftOutForRoomHeldOutTest : ExplorerTestContext
{
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");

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

            return Page(Hit("E10", 2));
        }

        private static KodeverkCodePage Page(params KodeverkCodeHit[] codes) =>
            new() { Total = codes.Length, CodeCount = 22141, Codes = [.. codes] };

        public override Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(query == "koma"
                ? Page(Hit("E100", null, "E10"))
                : Page(Hit("Q1"), Hit("C001"), Hit("C002")));

        public override Task<int?> CountKodeverkCodesAsync(
            Guid variableId, DesiredCodeChoice choice, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choice.Code == "E10" ? 2 : 1);

        public override Task<int?> CountKodeverkCodesUnionAsync(
            Guid variableId, IReadOnlyList<DesiredCodeChoice> choices, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choices.Count);
    }

    private static DesiredCodeView Saved(string kind, string code, int count, params string[] above) =>
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = kind, Code = code, Count = count, Ancestors = above };

    private static void InOneTurn(IRenderedComponent<DesiredCodePicker> cut, Action press) => cut.InvokeAsync(press).GetAwaiter().GetResult();

    private static void Press(IRenderedComponent<DesiredCodePicker> cut, string text) =>
        InOneTurn(cut, () => cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click());

    private static void TickHit(IRenderedComponent<DesiredCodePicker> cut, string code) =>
        InOneTurn(cut, () => cut.Find("ul[role=tree][aria-label]").QuerySelectorAll("[role=treeitem]")
            .First(r => r.QuerySelector(".munin-explorer-codetree__code")!.TextContent == code)
            .QuerySelector(".munin-explorer-codetree__row")!.Click(new MouseEventArgs { Detail = 1 }));

    private static void SearchFor(IRenderedComponent<DesiredCodePicker> cut, string query)
    {
        InOneTurn(cut, () => cut.Find("input[type=search]").Input(query));
        InOneTurn(cut, () => cut.Find("input[type=search]").KeyDown(new KeyboardEventArgs { Key = "Enter" }));
        cut.WaitForAssertion(() => Assert.Contains("Velg treffene", cut.Markup));
        cut.WaitForAssertion(() => Assert.Contains(query == "koma" ? "E100" : "Q1", HitCodes(cut)));
    }

    private static List<string> HitCodes(IRenderedComponent<DesiredCodePicker> cut) =>
        [.. cut.Find("ul[role=tree][aria-label]").QuerySelectorAll(".munin-explorer-codetree__code").Select(e => e.TextContent)];

    private static string Alert(IRenderedComponent<DesiredCodePicker> cut) => cut.Find("[role=alert]").TextContent.Trim();

    // 198 codes and E10 whole is 199 choices; E100's untick is held, and its read takes the last slot when it ends.
    private (IRenderedComponent<DesiredCodePicker> Cut, Client Client, List<IReadOnlyList<DesiredCodeView>> Saves) Held()
    {
        var client = new Client();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton<TimeProvider>(new ManualClock());
        var saves = new List<IReadOnlyList<DesiredCodeView>>();
        var chosen = Enumerable.Range(1, 198).Select(i => Saved(DesiredCodeKinds.Code, $"C{i:000}", 1))
            .Append(Saved(DesiredCodeKinds.Node, "E10", 2, "IV", "E10-E14")).ToList();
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

    private static async Task<IReadOnlyList<DesiredCodeView>?> SentAsync(List<IReadOnlyList<DesiredCodeView>> saves)
    {
        for (var i = 0; i < 100 && saves.Count == 0; i++)
        {
            await Task.Delay(20);
        }

        return saves.SingleOrDefault();
    }

    private static string Codes(IReadOnlyList<DesiredCodeView>? views) =>
        views is null ? "(no save)" : string.Join(", ", views.Select(v => v.Code).Where(c => c is "Q1" or "C001" or "C002").Order());

    // Q1 is the only code that was left out for room, and the reader chose it after all while the others went.
    [Fact]
    public async Task Save_WhenTheOnlyCodeLeftOutForRoomIsChosenAfterAllByALaterPress_ThenItIsSavedWithoutTheUntickedOnes()
    {
        var (cut, client, saves) = Held();
        Press(cut, "Velg treffene");
        TickHit(cut, "C001");
        TickHit(cut, "C002");
        TickHit(cut, "Q1");
        Press(cut, "Lagre");

        client.Gate.SetResult();
        var sent = await SentAsync(saves);

        Assert.Equal("Q1", Codes(sent));
    }

    // Nothing the reader wants is missing once the refused hits are cleared, so the save has nothing to stop for.
    [Fact]
    public async Task Save_WhenTheRefusedHitsAreClearedBeforeItWaits_ThenTheDraftIsSaved()
    {
        var (cut, client, saves) = Held();
        Press(cut, "Velg treffene");
        Press(cut, "Fjern treffene");
        Press(cut, "Lagre");

        client.Gate.SetResult();
        var sent = await SentAsync(saves);

        Assert.True(sent is not null, "no save; alert: " + Alert(cut));
    }

    // A close while the save waits must not drop what the reader chose.
    [Fact]
    public async Task Save_WhenThePickerIsClosedWhileItWaitsAfterTheRefusedHitsWereCleared_ThenTheDraftIsStillSaved()
    {
        var (cut, client, saves) = Held();
        Press(cut, "Velg treffene");
        Press(cut, "Fjern treffene");
        Press(cut, "Lagre");

        await DisposeComponentsAsync();
        client.Gate.SetResult();
        var sent = await SentAsync(saves);

        Assert.True(sent is not null, "no save after the close");
    }
}
