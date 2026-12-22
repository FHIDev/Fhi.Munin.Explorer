using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class DesiredCodePickerClosedWhileClearingHeldOutTest : ExplorerTestContext
{
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static KodeverkCodeHit Hit(string code, int? count = null, params string[] above) =>
        new() { Value = code, Name = $"Navn {code}", HasChildren = count is not null, Count = count, Ancestors = above };

    private sealed class Client : EmptyMuninExplorerClient
    {
        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            node switch
            {
                "E10" => HeldPage(Hit("E100", null, "E10"), Hit("E101", null, "E10")),
                "E11" => Task.FromResult<KodeverkCodePage?>(Page(Hit("E110", null, "E11"), Hit("E111", null, "E11"))),
                _ => Task.FromResult<KodeverkCodePage?>(Page(Hit("E10", 2), Hit("E11", 2))),
            };

        private static KodeverkCodePage Page(params KodeverkCodeHit[] codes) =>
            new() { Total = codes.Length, CodeCount = 22141, Codes = [.. codes] };

        private async Task<KodeverkCodePage?> HeldPage(params KodeverkCodeHit[] codes)
        {
            await Gate.Task;
            return Page(codes);
        }

        public override Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(Page(Hit("E100", null, "E10"), Hit("E110", null, "E11")));

        public override Task<int?> CountKodeverkCodesAsync(
            Guid variableId, DesiredCodeChoice choice, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choice.Code is "E10" or "E11" ? 2 : 1);

        public override Task<int?> CountKodeverkCodesUnionAsync(
            Guid variableId, IReadOnlyList<DesiredCodeChoice> choices, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choices.Count);
    }

    private static DesiredCodeView Saved(string code) =>
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = DesiredCodeKinds.Node, Code = code, Count = 2, Ancestors = ["IV", "E10-E14"] };

    private static void Press(IRenderedComponent<DesiredCodePicker> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click();

    // E10 and E11 whole, both hits searched; «Fjern treffene» then «Lagre» while the first untick's level read is out.
    private (IRenderedComponent<DesiredCodePicker> Cut, Client Client, List<IReadOnlyList<DesiredCodeView>> Saves) ClearedThenSaved()
    {
        var client = new Client();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton<TimeProvider>(new ManualClock());
        var saves = new List<IReadOnlyList<DesiredCodeView>>();
        var cut = Render<DesiredCodePicker>(b => b
            .Add(c => c.VariableId, Variable)
            .Add(c => c.Links, [Icd10])
            .Add(c => c.Chosen, [Saved("E10"), Saved("E11")])
            .Add(c => c.Save, views =>
            {
                saves.Add(views);
                return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
            })
            .Add(c => c.Closed, () => { }));
        cut.Find("input[type=search]").Input("koma");
        cut.Find("input[type=search]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        cut.WaitForAssertion(() => Assert.Contains("Fjern treffene", cut.Markup));
        Press(cut, "Fjern treffene");
        Press(cut, "Lagre");
        return (cut, client, saves);
    }

    private static async Task<IReadOnlyList<DesiredCodeView>> SentAsync(List<IReadOnlyList<DesiredCodeView>> saves)
    {
        for (var i = 0; i < 500 && saves.Count == 0; i++)
        {
            await Task.Delay(20);
        }

        return Assert.Single(saves);
    }

    private static string Sent(IReadOnlyList<DesiredCodeView> views) =>
        string.Join(", ", views.Select(v => $"{v.Code} as {v.Kind}").Order());

    private static readonly string BothCleared =
        $"E10 as {DesiredCodeKinds.Code}, E101 as {DesiredCodeKinds.Code}, E11 as {DesiredCodeKinds.Code}, E111 as {DesiredCodeKinds.Code}";

    // A close in the middle of the run must not leave a hit chosen that the reader cleared.
    [Fact]
    public async Task Save_WhenThePickerIsClosedWhileTheClearedHitsFirstUntickReads_ThenNeitherHitIsInTheDraft()
    {
        var (cut, client, saves) = ClearedThenSaved();

        await DisposeComponentsAsync();
        client.Gate.SetResult();
        var sent = await SentAsync(saves);

        Assert.Equal(BothCleared, Sent(sent));
    }

    // Set-up check: the same presses with the picker left open send both hits cleared.
    [Fact]
    public async Task Save_WhenThePickerStaysOpenWhileTheClearedHitsFirstUntickReads_ThenNeitherHitIsInTheDraft()
    {
        var (_, client, saves) = ClearedThenSaved();

        client.Gate.SetResult();
        var sent = await SentAsync(saves);

        Assert.Equal(BothCleared, Sent(sent));
    }
}
