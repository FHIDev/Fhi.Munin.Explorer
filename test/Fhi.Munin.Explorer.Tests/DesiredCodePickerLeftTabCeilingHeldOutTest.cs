using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class DesiredCodePickerLeftTabCeilingHeldOutTest : ExplorerTestContext
{
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");

    private static readonly KodeverkLink TabA =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static readonly KodeverkLink TabB =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10-ANNEN", DisplayName = "Annen", HasCodeValues = true };

    private static KodeverkCodeHit Hit(string code, int? count = null, params string[] above) =>
        new() { Value = code, Name = $"Navn {code}", HasChildren = count is not null, Count = count, Ancestors = above };

    private sealed class Client(int bHits) : EmptyMuninExplorerClient
    {
        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Unions { get; private set; }

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default)
        {
            var codes = node == "E10" ? new[] { Hit("E100", null, "E10"), Hit("E101", null, "E10") } : [Hit("E10", 2)];
            var page = new KodeverkCodePage { Total = codes.Length, CodeCount = 22141, Codes = [.. codes] };
            return node == "E10"
                ? Gate.Task.ContinueWith(_ => (KodeverkCodePage?)page, TaskScheduler.Default)
                : Task.FromResult<KodeverkCodePage?>(page);
        }

        public override Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default)
        {
            var codes = kodeverkReference == "ICD-10"
                ? new[] { Hit("E100", null, "E10"), Hit("E101", null, "E10") }
                : Enumerable.Range(1, bHits).Select(i => Hit($"F{i}")).ToArray();
            return Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage { Total = codes.Length, Codes = [.. codes] });
        }

        public override Task<int?> CountKodeverkCodesAsync(
            Guid variableId, DesiredCodeChoice choice, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choice.Code == "E10" ? 2 : 1);

        public override Task<int?> CountKodeverkCodesUnionAsync(
            Guid variableId, IReadOnlyList<DesiredCodeChoice> choices, CancellationToken cancellationToken = default)
        {
            Unions++;
            return Task.FromResult<int?>(choices.Count);
        }
    }

    private static DesiredCodeView Saved(string kind, string code, int count, params string[] above) =>
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = kind, Code = code, Count = count, Ancestors = above };

    private static string Status(IRenderedComponent<DesiredCodePicker> cut) => cut.Find("[role=status]").TextContent.Trim();

    private static void SelectTab(IRenderedComponent<DesiredCodePicker> cut, int index)
    {
        cut.FindAll("[role=tab]")[index].Click();
        cut.WaitForAssertion(() => Assert.Equal("true", cut.FindAll("[role=tab]")[index].GetAttribute("aria-selected")));
    }

    private static void SearchFor(IRenderedComponent<DesiredCodePicker> cut, string query)
    {
        cut.Find("input[type=search]").Input(query);
        cut.Find("input[type=search]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
    }

    private static IElement HitsTree(IRenderedComponent<DesiredCodePicker> cut) => cut.Find("ul[role=tree][aria-label]");

    // The status line is shared by the tabs; a refusal that ends in a tab the reader left must not wipe the shown tab's count.
    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Untick_WhenItsReadEndsInALeftTabAndIsRefusedOverTheCeiling_ThenTheAlertSaysSoAndTheShownTabKeepsItsHitCount(int bHits)
    {
        var client = new Client(bHits);
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton<TimeProvider>(new ManualClock());
        // 199 codes and E10 whole stand at 200; unticking E100 would make E10's own code plus E101 two more, so 201.
        var chosen = new List<DesiredCodeView> { Saved(DesiredCodeKinds.Node, "E10", 1, "IV", "E10-E14") };
        chosen.AddRange(Enumerable.Range(1, 199).Select(i => Saved(DesiredCodeKinds.Code, $"C{i:000}", 1)));
        var cut = Render<DesiredCodePicker>(b => b
            .Add(c => c.VariableId, Variable)
            .Add(c => c.Links, [TabA, TabB])
            .Add(c => c.Chosen, chosen)
            .Add(c => c.Save, _ => Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved)))
            .Add(c => c.Closed, () => { }));
        Assert.Contains("200 av 200 valg", cut.Find("[role=group]").TextContent);

        SelectTab(cut, 1);
        SearchFor(cut, "f");
        cut.WaitForAssertion(() => Assert.StartsWith($"{bHits} ", Status(cut)));
        SelectTab(cut, 0);
        SearchFor(cut, "koma");
        cut.WaitForAssertion(() => Assert.Equal(2, HitsTree(cut).QuerySelectorAll("[role=treeitem]").Length));
        HitsTree(cut).QuerySelectorAll("[role=treeitem]").First(r => r.QuerySelector(".munin-explorer-codetree__code")!.TextContent == "E100")
            .QuerySelector(".munin-explorer-codetree__row")!.Click(new MouseEventArgs { Detail = 1 });
        SelectTab(cut, 1);

        client.Gate.SetResult();

        cut.WaitForAssertion(() => Assert.Contains("Du har valgt 200", cut.Find("[role=alert]").TextContent));
        Assert.StartsWith($"{bHits} ", Status(cut));
    }
}
