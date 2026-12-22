// Held out: written from the behaviour, not the code (Fhi.Metadata-l9l2n.236).
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class DesiredCodePickerZeroHitsHeldOutTest : ExplorerTestContext
{
    private static readonly KodeverkLink Sivilstand =
        new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2336", DisplayName = "Sivilstand", HasCodeValues = true };

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private sealed class EmptySearchClient : EmptyMuninExplorerClient
    {
        public override Task<KodeverkCodes?> GetKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodes?>(null);

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage
            {
                Total = 1,
                CodeCount = 1000,
                Codes = [new KodeverkCodeHit { Value = "K0", Name = "Kode", Ancestors = [] }],
            });

        public override Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage { Total = 0, Codes = [] });
    }

    private static string Status(IRenderedComponent<DesiredCodePicker> cut) =>
        string.Join(" ", cut.FindAll("[role=status]").Select(e => e.TextContent.Trim()));

    private static void SelectTab(IRenderedComponent<DesiredCodePicker> cut, string key, string name)
    {
        cut.Find("[role=tablist]").KeyDown(new KeyboardEventArgs { Key = key });
        cut.WaitForAssertion(() => Assert.Equal("true",
            cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == name).GetAttribute("aria-selected")));
    }

    [Fact]
    public void SelectTab_WhenReturningToATabWhoseSearchFoundNothing_ThenTheStatusSaysZeroHitsAgain()
    {
        Services.AddSingleton<IMuninExplorerClient>(new EmptySearchClient());
        Services.AddSingleton<TimeProvider>(new ManualClock());
        var cut = Render<DesiredCodePicker>(b => b
            .Add(c => c.VariableId, Guid.NewGuid())
            .Add(c => c.Links, [Sivilstand, Icd10])
            .Add(c => c.Chosen, [])
            .Add(c => c.Save, _ => Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved)))
            .Add(c => c.Closed, () => { }));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("input[type=search]")));

        cut.Find("input[type=search]").Input("zzz");
        cut.Find("input[type=search]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        cut.WaitForAssertion(() => Assert.Contains("0 treff", Status(cut)));

        SelectTab(cut, "ArrowRight", "ICD-10");
        Assert.DoesNotContain("0 treff", Status(cut));

        SelectTab(cut, "ArrowLeft", "Sivilstand");
        Assert.Equal("zzz", cut.Find("input[type=search]").GetAttribute("value"));
        cut.WaitForAssertion(() => Assert.Contains("0 treff", Status(cut)));
    }
}
