using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class DesiredCodePickerLateTickHeldOutTest : ExplorerTestContext
{
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static KodeverkCodeHit Hit(string code, int? count = null, params string[] above) =>
        new() { Value = code, Name = $"Navn {code}", HasChildren = count is not null, Count = count, Ancestors = above };

    private sealed class Client : EmptyMuninExplorerClient
    {
        public TaskCompletionSource FirstGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource SecondGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource SecondStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default)
        {
            switch (node)
            {
                case "E10":
                    return AfterGate(FirstGate, null, Page(Hit("E100", null, "E10"), Hit("E101", null, "E10")));
                case "E11":
                    return AfterGate(SecondGate, SecondStarted, Page(Hit("E110", null, "E11"), Hit("E111", null, "E11")));
                default:
                    return Task.FromResult<KodeverkCodePage?>(Page(Hit("E10", 2), Hit("E11", 2)));
            }
        }

        private static KodeverkCodePage Page(params KodeverkCodeHit[] codes) =>
            new() { Total = codes.Length, CodeCount = 22141, Codes = [.. codes] };

        // Awaiting rethrows a faulted gate, which ContinueWith with a plain lambda would swallow.
        private static async Task<KodeverkCodePage?> AfterGate(TaskCompletionSource gate, TaskCompletionSource? started, KodeverkCodePage page)
        {
            started?.TrySetResult();
            await gate.Task;
            return page;
        }

        public override Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(Page(
                Hit("E100", null, "E10"), Hit("E101", null, "E10"), Hit("E110", null, "E11"), Hit("E111", null, "E11"), Hit("F00")));

        public override Task<int?> CountKodeverkCodesAsync(
            Guid variableId, DesiredCodeChoice choice, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choice.Code is "E10" or "E11" ? 2 : 1);

        public override Task<int?> CountKodeverkCodesUnionAsync(
            Guid variableId, IReadOnlyList<DesiredCodeChoice> choices, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choices.Count);
    }

    private static DesiredCodeView Saved(string code, params string[] above) =>
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = DesiredCodeKinds.Node, Code = code, Count = 2, Ancestors = above };

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<DesiredCodePicker> cut, string code) =>
        cut.Find("ul[role=tree][aria-label]").QuerySelectorAll("[role=treeitem]")
            .First(r => r.QuerySelector(".munin-explorer-codetree__code")!.TextContent == code);

    private static void Press(IRenderedComponent<DesiredCodePicker> cut, string code) =>
        Row(cut, code).QuerySelector(".munin-explorer-codetree__row")!.Click(new MouseEventArgs { Detail = 1 });

    private static async Task Drain(IRenderedComponent<DesiredCodePicker> cut)
    {
        for (var i = 0; i < 10; i++)
        {
            await cut.InvokeAsync(() => { });
        }
    }

    // E10 and E11 chosen whole; E100 then E110 unticked (two level reads, one after the other); «Lagre» pressed.
    private (IRenderedComponent<DesiredCodePicker> Cut, Client Client, List<IReadOnlyList<DesiredCodeView>> Saves, List<bool> Closes)
        PressedTwoUnticksAndSave(bool tickThirdBeforeSave)
    {
        var client = new Client();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton<TimeProvider>(new ManualClock());
        var chosen = new List<DesiredCodeView> { Saved("E10", "IV", "E10-E14"), Saved("E11", "IV", "E10-E14") };
        var saves = new List<IReadOnlyList<DesiredCodeView>>();
        var closes = new List<bool>();
        var cut = Render<DesiredCodePicker>(b => b
            .Add(c => c.VariableId, Variable)
            .Add(c => c.Links, [Icd10])
            .Add(c => c.Chosen, chosen)
            .Add(c => c.Save, views =>
            {
                saves.Add(views);
                return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
            })
            .Add(c => c.Closed, () => closes.Add(true)));

        cut.Find("input[type=search]").Input("koma");
        cut.Find("input[type=search]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        cut.WaitForAssertion(() => Assert.Equal(5, cut.Find("ul[role=tree][aria-label]").QuerySelectorAll("[role=treeitem]").Length));
        Press(cut, "E100");
        Press(cut, "E110");
        if (tickThirdBeforeSave)
        {
            Press(cut, "F00");
        }

        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Lagre").Click();
        return (cut, client, saves, closes);
    }

    // The tick that waited for the second read must not wipe the alert the first refusal wrote.
    [Fact]
    public async Task Save_WhenAFirstUntickIsRefusedAndAThirdHitIsTickedBeforeTheSecondReadEnds_ThenNothingIsSavedAndTheRefusalStaysInTheAlert()
    {
        var (cut, client, saves, closes) = PressedTwoUnticksAndSave(tickThirdBeforeSave: false);

        client.FirstGate.SetException(new HttpRequestException("down"));
        await client.SecondStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await Drain(cut);
        Assert.Contains("Kunne ikke hente kodelisten nå.", cut.Find("[role=alert]").TextContent);

        Press(cut, "F00");
        client.SecondGate.SetResult();
        await Drain(cut);
        cut.WaitForAssertion(() => Assert.Equal("false", Row(cut, "E110").GetAttribute("aria-checked")));
        await Drain(cut);

        Assert.True(saves.Count == 0, "the save callback was called with: "
            + string.Join(", ", saves.SelectMany(v => v).Select(v => $"{v.Code} as {v.Kind}")));
        Assert.Empty(closes);
        Assert.Equal("true", Row(cut, "F00").GetAttribute("aria-checked"));
        Assert.Contains("Kunne ikke hente kodelisten nå.", cut.Find("[role=alert]").TextContent);
    }

    // Set-up check: with both reads succeeding the same presses save the draft and the picker closes.
    [Fact]
    public async Task Save_WhenBothUntickReadsSucceedAndAThirdHitIsTicked_ThenTheDraftIsSavedAndThePickerCloses()
    {
        var (cut, client, saves, closes) = PressedTwoUnticksAndSave(tickThirdBeforeSave: true);

        client.FirstGate.SetResult();
        client.SecondGate.SetResult();
        cut.WaitForState(() => saves.Count > 0);
        await Drain(cut);

        Assert.Equal(
            [(DesiredCodeKinds.Code, "E10"), (DesiredCodeKinds.Code, "E101"), (DesiredCodeKinds.Code, "E11"), (DesiredCodeKinds.Code, "E111"), (DesiredCodeKinds.Code, "F00")],
            Assert.Single(saves).Select(v => (v.Kind, v.Code)).OrderBy(v => v.Item2));
        Assert.Single(closes);
    }
}
