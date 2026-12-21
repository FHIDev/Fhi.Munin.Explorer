using System.Text.Json;
using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// Held-out: when Munin cuts the hit list, the status line must not claim the shown count is the whole match (Fhi.Metadata-ipok2.16).
public class MeshHitCountCutHeldOutTest : ExplorerTestContext
{
    private static readonly IReadOnlyList<ConditionField> Fields =
        JsonSerializer.Deserialize<IReadOnlyList<ConditionField>>(TestData.Read("vilkar.json"), MuninExplorerClient.Json)!;

    private sealed class Client : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(
            IReadOnlyCollection<string> optInFields, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConditionField>>([.. Fields, new ConditionField
            {
                Field = "mesh",
                Type = ConditionField.MeshType,
                Operators = ["erEnAv", "erIkkeEnAv"]
            }]);

        // 25 terms match; the list is cut at the limit asked for.
        public override Task<IReadOnlyList<MeshTerm>> SearchMeshTermsAsync(string text, int limit = 20, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MeshTerm>>([.. Enumerable.Range(1, 25).Select(i => new MeshTerm
            {
                DescriptorId = $"D{i:000000}",
                Name = $"Term {i}",
                EnglishName = $"Term {i}",
                HasNorwegianName = true
            }).Take(limit)]);
    }

    private static IElement Row(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("fieldset fieldset").First(f => f.QuerySelector("legend")?.TextContent.StartsWith("Betingelse", StringComparison.Ordinal) == true);

    private static string Status(IRenderedComponent<VariableSearch> cut) =>
        Row(cut).QuerySelector("[role=status]")!.TextContent.Trim();

    private static void Search(IRenderedComponent<VariableSearch> cut, string text, bool chooseField)
    {
        if (chooseField)
        {
            cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button[aria-expanded]"), b => b.TextContent.StartsWith("Avansert søk", StringComparison.Ordinal)));
            cut.Act(() => cut.FindAll("button[aria-expanded]").First(b => b.TextContent.StartsWith("Avansert søk", StringComparison.Ordinal)).Click());
            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("fieldset fieldset")));
            cut.Act(() => Row(cut).QuerySelectorAll("select")[0].Change("mesh"));
        }

        cut.Act(() => Row(cut).QuerySelector("input[type=search]")!.Change(text));
        cut.Act(() => Row(cut).QuerySelector("form")!.Submit());
    }

    [Fact]
    public void SearchMeshAsync_WhenMoreTermsMatchThanAreShown_ThenTheStatusDoesNotClaimTwentyMatch()
    {
        Services.AddSingleton<IMuninExplorerClient>(new Client());
        Services.AddSingleton(new AdvancedSearchSwitch(true));
        Services.AddSingleton(new MeshSearchSwitch(true));
        var cut = Render<VariableSearch>(b => b.Add(c => c.Language, "no"));

        Search(cut, "Term", chooseField: true);

        cut.WaitForAssertion(() => Assert.NotEmpty(Row(cut).QuerySelectorAll("input[type=checkbox]")));
        Assert.NotEqual("20 emneord passer.", Status(cut));
    }
}
