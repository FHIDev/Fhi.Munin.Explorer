using System.Text.Json;
using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// Held-out: the MeSH row's status line must change between searches and show a failure at the cap (Fhi.Metadata-ipok2.16).
public class MeshStatusAnnouncesHeldOutTest : ExplorerTestContext
{
    private static readonly IReadOnlyList<ConditionField> Fields =
        JsonSerializer.Deserialize<IReadOnlyList<ConditionField>>(TestData.Read("vilkar.json"), MuninExplorerClient.Json)!;

    private sealed class Client : EmptyMuninExplorerClient
    {
        public TaskCompletionSource? Hold { get; set; }

        public bool Fail { get; set; }

        public override Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(
            IReadOnlyCollection<string> optInFields, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConditionField>>([.. Fields, new ConditionField
            {
                Field = "mesh",
                Type = ConditionField.MeshType,
                Operators = ["erEnAv", "erIkkeEnAv"]
            }]);

        public override async Task<IReadOnlyList<MeshTerm>> SearchMeshTermsAsync(string text, int limit = 20, CancellationToken cancellationToken = default)
        {
            if (Hold is { } hold)
            {
                await hold.Task;
            }

            if (Fail)
            {
                throw new HttpRequestException("503");
            }

            return [.. Enumerable.Range(1, 30).Select(i => new MeshTerm
            {
                DescriptorId = $"D{i:000000}",
                Name = $"Term {i}",
                EnglishName = $"Term {i}",
                HasNorwegianName = true
            }).Take(limit)];
        }
    }

    private IRenderedComponent<VariableSearch> RenderWith(Client client)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton(new AdvancedSearchSwitch(true));
        Services.AddSingleton(new MeshSearchSwitch(true));
        return Render<VariableSearch>(b => b.Add(c => c.Language, "no"));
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
    public void SearchMeshAsync_WhenASecondSearchIsInFlight_ThenTheStatusNoLongerShowsTheFirstResult()
    {
        var client = new Client();
        var cut = RenderWith(client);
        Search(cut, "Term", chooseField: true);
        cut.WaitForAssertion(() => Assert.Contains("emneord", Status(cut)));
        var first = Status(cut);
        client.Hold = new TaskCompletionSource();

        Search(cut, "Term", chooseField: false);

        cut.WaitForAssertion(() => Assert.NotEqual(first, Status(cut)));
        client.Hold.SetResult();
    }

    [Fact]
    public void SearchMeshAsync_WhenTwentyTermsArePickedAndTheSearchFails_ThenTheFailureTextIsShownInTheRow()
    {
        var client = new Client();
        var cut = RenderWith(client);
        Search(cut, "Term", chooseField: true);
        cut.WaitForAssertion(() => Assert.True(Row(cut).QuerySelectorAll("input[type=checkbox]").Length >= 20));
        for (var i = 0; i < 20; i++)
        {
            cut.Act(() => Row(cut).QuerySelectorAll("input[type=checkbox]")[i].Change(true));
        }

        client.Fail = true;
        Search(cut, "Term", chooseField: false);

        cut.WaitForAssertion(() => Assert.Contains("Kunne ikke søke i emneordene", Row(cut).TextContent));
    }
}
