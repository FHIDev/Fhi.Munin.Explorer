using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class PickerRefusalWhileCountOutHeldOutTest : ExplorerTestContext
{
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static KodeverkCodeHit Hit(string code, int? count = null, params string[] above) =>
        new() { Value = code, Name = $"Navn {code}", HasChildren = count is not null, Count = count, Ancestors = above };

    private sealed class Client : EmptyMuninExplorerClient
    {
        public bool HoldUnion { get; set; }

        public TaskCompletionSource<KodeverkCodePage?> ReadGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<int?> UnionGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            node == "E10"
                ? ReadGate.Task
                : Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage { Total = 1, CodeCount = 22141, Codes = [Hit("E10", 2)] });

        public override Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage { Total = 2, Codes = [Hit("E100", null, "E10"), Hit("E101", null, "E10")] });

        public override Task<int?> CountKodeverkCodesAsync(
            Guid variableId, DesiredCodeChoice choice, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choice.Code == "E10" ? 2 : 1);

        public bool UnionAsked { get; private set; }

        private Task<int?> Asked(Task<int?> held)
        {
            UnionAsked = true;
            return held;
        }

        public override Task<int?> CountKodeverkCodesUnionAsync(
            Guid variableId, IReadOnlyList<DesiredCodeChoice> choices, CancellationToken cancellationToken = default) =>
            HoldUnion ? Asked(UnionGate.Task) : Task.FromResult<int?>(choices.Count);
    }

    // Without the refusal on the page a reader presses «Lagre» blind, and E10 is stored whole despite the untick.
    [Fact]
    public async Task Untick_WhenTheParentsLevelCannotBeReadAndTheCountIsStillOut_ThenTheRefusalIsInTheAlert()
    {
        var client = new Client();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton<TimeProvider>(new ManualClock());
        var chosen = new List<DesiredCodeView>
        {
            new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = DesiredCodeKinds.Node, Code = "E10", Count = 2, Ancestors = ["IV", "E10-E14"] },
        };
        var cut = Render<DesiredCodePicker>(b => b
            .Add(c => c.VariableId, Variable)
            .Add(c => c.Links, [Icd10])
            .Add(c => c.Chosen, chosen)
            .Add(c => c.Save, _ => Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved))));
        cut.Find("input[type=search]").Input("koma");
        cut.Find("input[type=search]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        cut.WaitForAssertion(() => Assert.Equal(2, cut.Find("ul[role=tree][aria-label]").QuerySelectorAll("[role=treeitem]").Length));
        await cut.InvokeAsync(() => Task.Delay(100));

        client.HoldUnion = true;
        cut.Find("ul[role=tree][aria-label]").QuerySelectorAll("[role=treeitem]")
            .First(r => r.QuerySelector(".munin-explorer-codetree__code")!.TextContent == "E100")
            .QuerySelector(".munin-explorer-codetree__row")!.Click(new MouseEventArgs { Detail = 1 });
        client.ReadGate.SetException(new HttpRequestException("down"));
        await cut.InvokeAsync(() => Task.Delay(200));

        Assert.True(client.UnionAsked);
        Assert.Contains("Kunne ikke hente kodelisten nå.", cut.Find("[role=alert]").TextContent);
    }
}
