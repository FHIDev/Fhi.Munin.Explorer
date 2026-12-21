using System.Text.Json;
using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// Held-out test (Fhi.Metadata-ipok2.16): unticking a picked term must not remove its checkbox.
public class MeshPickerUntickHeldOutTest : ExplorerTestContext
{
    private static readonly IReadOnlyList<ConditionField> DefaultFields =
        JsonSerializer.Deserialize<IReadOnlyList<ConditionField>>(TestData.Read("vilkar.json"), MuninExplorerClient.Json)!;

    private static readonly ConditionField Mesh = new()
    {
        Field = "mesh",
        Type = ConditionField.MeshType,
        Operators = ["erEnAv", "erIkkeEnAv"]
    };

    private static readonly MeshTerm[] AllTerms =
    [
        new() { DescriptorId = "D003920", Name = "Diabetes mellitus", EnglishName = "Diabetes Mellitus", HasNorwegianName = true },
        new() { DescriptorId = "D048909", Name = "Komplikasjoner", EnglishName = "Diabetes Complications", HasNorwegianName = true }
    ];

    private sealed class Client : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(DefaultFields);

        public override Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(
            IReadOnlyCollection<string> optInFields, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConditionField>>(optInFields.Contains("mesh") ? [.. DefaultFields, Mesh] : DefaultFields);

        public override Task<IReadOnlyList<MeshTerm>> SearchMeshTermsAsync(string text, int limit = 20, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<MeshTerm>>([.. AllTerms.Where(t => string.Equals(t.DescriptorId, text, StringComparison.OrdinalIgnoreCase)
                || t.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase)).Take(limit)]);

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new Page<VariableSummary>
            {
                Items = [new VariableSummary { Id = Guid.NewGuid(), Code = "V_A", PreferredTerm = "Blodsukker" }],
                TotalCount = 1,
                PageNumber = 1,
                Size = 25,
                TotalPages = 1
            });
    }

    private IRenderedComponent<VariableSearch> OpenMeshRow()
    {
        Services.AddSingleton<IMuninExplorerClient>(new Client());
        Services.AddSingleton(new AdvancedSearchSwitch(true));
        Services.AddSingleton(new MeshSearchSwitch(true));
        var cut = Render<VariableSearch>(b => b.Add(c => c.Language, "no"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button[aria-expanded]")));
        cut.Act(() => cut.FindAll("button[aria-expanded]").First(b => b.TextContent.StartsWith("Avansert søk", StringComparison.Ordinal)).Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));
        cut.Act(() => Rows(cut)[0].QuerySelectorAll("select")[0].Change("mesh"));
        return cut;
    }

    private static IReadOnlyList<IElement> Rows(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("fieldset fieldset").Where(f => f.QuerySelector("legend")?.TextContent.StartsWith("Betingelse", StringComparison.Ordinal) == true).ToList();

    private static void Search(IRenderedComponent<VariableSearch> cut, string text)
    {
        cut.Act(() => Rows(cut)[0].QuerySelector("input[type=search]")!.Change(text));
        cut.Act(() => Rows(cut)[0].QuerySelector("form")!.Submit());
    }

    private static IElement? Box(IRenderedComponent<VariableSearch> cut, string name) =>
        Rows(cut)[0].QuerySelectorAll("label").FirstOrDefault(l => l.TextContent.Contains(name, StringComparison.Ordinal))
            ?.QuerySelector("input[type=checkbox]");

    [Fact]
    public void Untick_WhenAPickedTermIsNotInTheLatestHits_ThenItsCheckboxStaysListedUnticked()
    {
        var cut = OpenMeshRow();
        Search(cut, "Diabetes");
        cut.WaitForAssertion(() => Assert.NotNull(Box(cut, "Diabetes mellitus")));
        cut.Act(() => Box(cut, "Diabetes mellitus")!.Change(true));

        Search(cut, "Komp");
        cut.WaitForAssertion(() => Assert.NotNull(Box(cut, "Komplikasjoner")));
        Assert.NotNull(Box(cut, "Diabetes mellitus"));

        cut.Act(() => Box(cut, "Diabetes mellitus")!.Change(false));

        var box = Box(cut, "Diabetes mellitus");
        Assert.True(box is not null, "The unticked term's checkbox vanished from the list; it should stay, unticked, until the next search.");
        Assert.False(box!.HasAttribute("checked"));
    }
}
