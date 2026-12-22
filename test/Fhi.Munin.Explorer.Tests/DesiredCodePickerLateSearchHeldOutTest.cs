using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class DesiredCodePickerLateSearchHeldOutTest : ExplorerTestContext
{
    private const string Refusal = "Kunne ikke hente kodelisten nå.";

    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static readonly KodeverkLink Sivilstand =
        new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2336", DisplayName = "Sivilstand", HasCodeValues = true };

    private static KodeverkCodeHit Hit(string code, int? count = null, params string[] above) =>
        new() { Value = code, Name = $"Navn {code}", HasChildren = count is not null, Count = count, Ancestors = above };

    private static KodeverkCodePage Page(params KodeverkCodeHit[] codes) =>
        new() { Total = codes.Length, CodeCount = 22141, Codes = [.. codes] };

    private sealed class Client : EmptyMuninExplorerClient
    {
        public TaskCompletionSource LevelGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource SearchGate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default)
        {
            if (node == "E10")
            {
                // Awaiting rethrows a faulted gate, which the picker must see as a failed read.
                await LevelGate.Task;
                return Page(Hit("E100", null, "E10"), Hit("E101", null, "E10"));
            }

            return Page(Hit("E10", 2), Hit("E11", 2));
        }

        public override async Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default)
        {
            if (query == "diabetes")
            {
                await SearchGate.Task;
                return Page(Hit("S1"), Hit("S2"), Hit("S3"));
            }

            return Page(Hit("E100", null, "E10"), Hit("E101", null, "E10"));
        }

        public override Task<int?> CountKodeverkCodesAsync(
            Guid variableId, DesiredCodeChoice choice, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(2);

        public override Task<int?> CountKodeverkCodesUnionAsync(
            Guid variableId, IReadOnlyList<DesiredCodeChoice> choices, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choices.Count);
    }

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<DesiredCodePicker> cut, string code) =>
        cut.Find("ul[role=tree][aria-label]").QuerySelectorAll("[role=treeitem]")
            .First(r => r.QuerySelector(".munin-explorer-codetree__code")!.TextContent == code);

    private static async Task Drain(IRenderedComponent<DesiredCodePicker> cut)
    {
        for (var i = 0; i < 10; i++)
        {
            await cut.InvokeAsync(() => { });
        }
    }

    private static void Search(IRenderedComponent<DesiredCodePicker> cut, string query)
    {
        cut.Find("input[type=search]").Input(query);
        cut.Find("input[type=search]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
    }

    // E10 chosen whole; E100 unticked (level read held); then a held search, in the same tab or the next; «Lagre» pressed.
    private (IRenderedComponent<DesiredCodePicker> Cut, Client Client, List<IReadOnlyList<DesiredCodeView>> Saves, List<bool> Closes)
        PressedUntickSearchAndSave(bool searchInOtherTab)
    {
        var client = new Client();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton<TimeProvider>(new ManualClock());
        var chosen = new List<DesiredCodeView>
        {
            new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = DesiredCodeKinds.Node, Code = "E10", Count = 2, Ancestors = ["IV", "E10-E14"] },
        };
        var saves = new List<IReadOnlyList<DesiredCodeView>>();
        var closes = new List<bool>();
        var cut = Render<DesiredCodePicker>(b => b
            .Add(c => c.VariableId, Variable)
            .Add(c => c.Links, [Icd10, Sivilstand])
            .Add(c => c.Chosen, chosen)
            .Add(c => c.Save, views =>
            {
                saves.Add(views);
                return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
            })
            .Add(c => c.Closed, () => closes.Add(true)));

        Search(cut, "koma");
        cut.WaitForAssertion(() => Assert.Equal(2, cut.Find("ul[role=tree][aria-label]").QuerySelectorAll("[role=treeitem]").Length));
        Row(cut, "E100").QuerySelector(".munin-explorer-codetree__row")!.Click(new MouseEventArgs { Detail = 1 });

        if (searchInOtherTab)
        {
            cut.FindAll("[role=tab]")[1].Click();
            cut.WaitForAssertion(() => Assert.Equal("true", cut.FindAll("[role=tab]")[1].GetAttribute("aria-selected")));
            cut.WaitForAssertion(() => Assert.NotNull(cut.Find("input[type=search]")));
        }

        Search(cut, "diabetes");
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Lagre").Click();
        return (cut, client, saves, closes);
    }

    private async Task AssertRefusalSurvivesTheSearch(bool searchInOtherTab)
    {
        var (cut, client, saves, closes) = PressedUntickSearchAndSave(searchInOtherTab);

        client.LevelGate.SetException(new HttpRequestException("down"));
        cut.WaitForAssertion(() => Assert.Contains(Refusal, cut.Find("[role=alert]").TextContent));
        await Drain(cut);

        client.SearchGate.SetResult();
        cut.WaitForAssertion(() => Assert.StartsWith("3 ", cut.Find("[role=status]").TextContent.Trim()));
        await Drain(cut);

        Assert.True(saves.Count == 0, "the save callback was called with: "
            + string.Join(", ", saves.SelectMany(v => v).Select(v => $"{v.Code} as {v.Kind}")));
        Assert.Empty(closes);
        Assert.StartsWith("3 ", cut.Find("[role=status]").TextContent.Trim());
        Assert.Contains(Refusal, cut.Find("[role=alert]").TextContent);
    }

    // The search's hit count must not wipe the alert the refused untick wrote for the save that stopped.
    [Fact]
    public Task Save_WhenAnUntickIsRefusedAndASearchInTheSameTabAnswersAfterwards_ThenTheRefusalStaysInTheAlert() =>
        AssertRefusalSurvivesTheSearch(searchInOtherTab: false);

    [Fact]
    public Task Save_WhenAnUntickIsRefusedAndASearchInAnotherTabAnswersAfterwards_ThenTheRefusalStaysInTheAlert() =>
        AssertRefusalSurvivesTheSearch(searchInOtherTab: true);

    // Set-up check: with a level read that succeeds the same presses save the draft and the picker closes.
    [Fact]
    public async Task Save_WhenTheLevelReadSucceedsWhileASearchIsHeld_ThenTheDraftIsSavedAndThePickerCloses()
    {
        var (cut, client, saves, closes) = PressedUntickSearchAndSave(searchInOtherTab: false);

        client.LevelGate.SetResult();
        cut.WaitForState(() => saves.Count > 0);
        client.SearchGate.SetResult();
        await Drain(cut);

        Assert.Equal(
            [(DesiredCodeKinds.Code, "E101")],
            Assert.Single(saves).Select(v => (v.Kind, v.Code)).Where(v => v.Item2 == "E101"));
        Assert.DoesNotContain(Assert.Single(saves), v => v.Code == "E100");
        Assert.Single(closes);
    }
}
