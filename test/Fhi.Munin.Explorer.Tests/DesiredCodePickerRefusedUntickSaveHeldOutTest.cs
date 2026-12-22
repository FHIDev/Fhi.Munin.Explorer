using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class DesiredCodePickerRefusedUntickSaveHeldOutTest : ExplorerTestContext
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
            CancellationToken cancellationToken = default)
        {
            var codes = node == "E10" ? new[] { Hit("E100", null, "E10"), Hit("E101", null, "E10") } : [Hit("E10", 2)];
            var page = new KodeverkCodePage { Total = codes.Length, CodeCount = 22141, Codes = [.. codes] };
            return node == "E10" ? AfterGate(page) : Task.FromResult<KodeverkCodePage?>(page);
        }

        // Awaiting rethrows a faulted gate, which ContinueWith with a plain lambda would swallow.
        private async Task<KodeverkCodePage?> AfterGate(KodeverkCodePage page)
        {
            await Gate.Task;
            return page;
        }

        public override Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage { Total = 2, Codes = [Hit("E100", null, "E10"), Hit("E101", null, "E10")] });

        public override Task<int?> CountKodeverkCodesAsync(
            Guid variableId, DesiredCodeChoice choice, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choice.Code == "E10" ? 2 : 1);

        public override Task<int?> CountKodeverkCodesUnionAsync(
            Guid variableId, IReadOnlyList<DesiredCodeChoice> choices, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choices.Count);
    }

    private static DesiredCodeView Saved(string kind, string code, int count, params string[] above) =>
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = kind, Code = code, Count = count, Ancestors = above };

    private static string Alert(IRenderedComponent<DesiredCodePicker> cut) => cut.Find("[role=alert]").TextContent;

    // E10 chosen whole, E100 unticked while E10's level reads, «Lagre» pressed before the read ends.
    private (IRenderedComponent<DesiredCodePicker> Cut, Client Client, List<IReadOnlyList<DesiredCodeView>> Saves, List<bool> Closes)
        PressedSaveDuringUntick(int otherChoices)
    {
        var client = new Client();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton<TimeProvider>(new ManualClock());
        var chosen = new List<DesiredCodeView> { Saved(DesiredCodeKinds.Node, "E10", 2, "IV", "E10-E14") };
        chosen.AddRange(Enumerable.Range(1, otherChoices).Select(i => Saved(DesiredCodeKinds.Code, $"C{i:000}", 1)));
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
        cut.WaitForAssertion(() => Assert.Equal(2, cut.Find("ul[role=tree][aria-label]").QuerySelectorAll("[role=treeitem]").Length));
        cut.Find("ul[role=tree][aria-label]").QuerySelectorAll("[role=treeitem]")
            .First(r => r.QuerySelector(".munin-explorer-codetree__code")!.TextContent == "E100")
            .QuerySelector(".munin-explorer-codetree__row")!.Click(new MouseEventArgs { Detail = 1 });
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Lagre").Click();
        return (cut, client, saves, closes);
    }

    private static async Task Drain(IRenderedComponent<DesiredCodePicker> cut)
    {
        for (var i = 0; i < 10; i++)
        {
            await cut.InvokeAsync(() => { });
        }
    }

    // The save that waited for the untick must not send the old choices when that untick is refused.
    [Theory]
    [InlineData("the read fails", 0, "Kunne ikke hente kodelisten nå.")]
    [InlineData("the split passes 200", 199, "Du har valgt 200")]
    public async Task Save_WhenTheUntickItWaitedForIsRefused_ThenNothingIsSavedThePickerStaysOpenAndTheMessageStays(
        string cause, int otherChoices, string message)
    {
        var (cut, client, saves, closes) = PressedSaveDuringUntick(otherChoices);
        Assert.Empty(saves);

        if (cause == "the read fails")
        {
            client.Gate.SetException(new HttpRequestException("down"));
        }
        else
        {
            client.Gate.SetResult();
        }

        await Drain(cut);

        Assert.True(saves.Count == 0, "the save callback was called with: "
            + string.Join(", ", saves.SelectMany(v => v).Select(v => $"{v.Code} as {v.Kind}")));
        Assert.Empty(closes);
        Assert.Contains(message, Alert(cut));
    }

    // Set-up check: the same presses with an untick that succeeds do save, with the split instead of the whole parent.
    [Fact]
    public async Task Save_WhenTheUntickItWaitedForSucceeds_ThenTheSplitIsSavedAndThePickerCloses()
    {
        var (cut, client, saves, closes) = PressedSaveDuringUntick(otherChoices: 0);

        client.Gate.SetResult();
        cut.WaitForState(() => saves.Count > 0);
        await Drain(cut);

        Assert.Equal([(DesiredCodeKinds.Code, "E10"), (DesiredCodeKinds.Code, "E101")], Assert.Single(saves).Select(v => (v.Kind, v.Code)));
        Assert.Single(closes);
    }
}
