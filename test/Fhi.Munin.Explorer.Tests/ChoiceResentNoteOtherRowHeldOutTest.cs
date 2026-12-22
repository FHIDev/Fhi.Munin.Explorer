using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class ChoiceResentNoteOtherRowHeldOutTest : ExplorerTestContext
{
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");
    private static readonly Guid Lungekreft = new("0c027ce6-2994-45bf-99ec-facad3d1703e");
    private static readonly Guid Livmorhals = new("4411873c-0367-4334-a7cf-8e763c8e3490");

    private static VariableListItem Row(Guid? datasamling, string? name) => new()
    {
        ItemId = Guid.NewGuid(),
        VariableId = Variable,
        VariableName = "Operasjonsdato for primærtumor",
        VariableCode = "V_KREG.S_DATOOPRPRIMAR",
        KildeName = "Kreftregisteret",
        DatasamlingId = datasamling,
        DatasamlingName = name,
    };

    private sealed class Client(params VariableListItem[] all) : EmptyMuninExplorerClient
    {
        public List<VariableListItem> Items { get; } = [.. all];
        public List<(Guid ItemId, string? Text)> Notes { get; } = [];

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = Items.Count }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [.. Items],
                TotalCount = Items.Count,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });

        public override Task<DesiredDataResult> SetMyListItemNotesAsync(
            Guid id, Guid itemId, string? text, CancellationToken cancellationToken = default)
        {
            Notes.Add((itemId, text));
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Operasjonsdato for primærtumor" });

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            GetVariableAsync(id, includeHistorical, null, cancellationToken);
    }

    // Without it the reader's next edit of the open row would silently replace its own note with another row's.
    [Fact]
    public void Choice_WhenAnotherRowsFailedNoteIsSentAgainAndFailsAgain_ThenTheOpenRowsNotesFieldKeepsItsOwnNote()
    {
        var unresolved = Row(null, null) with
        {
            Notes = "Spør om 2012",
            CandidateDatasamlinger = [new DatasamlingCandidate { Id = Lungekreft, Name = "Lungekreft" }, new DatasamlingCandidate { Id = Livmorhals, Name = "Livmorhals" }],
        };
        var livmorhals = Row(Livmorhals, "Livmorhals");
        var client = new Client(unresolved, livmorhals);
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));

        Open(cut, 1);
        ShowNotes(cut);
        Turn(cut, () => Field(cut).Change("Bare 2010"));
        cut.WaitForAssertion(() => Assert.Single(client.Notes));
        Open(cut, 0);
        Turn(cut, () =>
        {
            Region(cut).QuerySelectorAll("label.form-control").Single(l => l.TextContent.Trim() == "Livmorhals")
                .QuerySelector("input[type=checkbox]")!.Change(true);
        });
        ShowNotes(cut);
        Assert.Equal("Spør om 2012", Field(cut).GetAttribute("value"));

        Turn(cut, () => Region(cut).QuerySelector("fieldset button")!.Click());

        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);
        Assert.Equal(2, client.Notes.Count);
        Assert.All(client.Notes, note => Assert.Equal((livmorhals.ItemId!.Value, (string?)"Bare 2010"), note));
        Assert.Equal("Spør om 2012", Field(cut).GetAttribute("value"));
    }

    private static IReadOnlyList<IElement> Rows(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("table.munin-explorer-data-list tbody tr.munin-explorer-data-list__item");

    private static void Open(IRenderedComponent<VariableListView> cut, int row) =>
        Turn(cut, () => Rows(cut)[row].QuerySelector("th[scope=row] button")!.Click(new MouseEventArgs { Detail = 1 }));

    private static IElement Region(IRenderedComponent<VariableListView> cut) =>
        cut.Find("[id^='munin-explorer-list-panel-'][role=region]");

    private static IElement Field(IRenderedComponent<VariableListView> cut) => Region(cut).QuerySelector("textarea")!;

    private static void ShowNotes(IRenderedComponent<VariableListView> cut) =>
        Turn(cut, () => Region(cut).QuerySelectorAll("[role=tab]").Single(t => t.TextContent.Trim().StartsWith("Mine notater", StringComparison.Ordinal)).Click());

    // Found and pressed in one turn of the renderer: a render between the two would leave the element's handler behind.
    private static void Turn(IRenderedComponent<VariableListView> cut, Action act) => cut.InvokeAsync(act).GetAwaiter().GetResult();
}
