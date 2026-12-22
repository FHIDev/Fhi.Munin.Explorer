using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class ChoiceFailedNoteOtherPageHeldOutTest : ExplorerTestContext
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
        public List<string> Calls { get; } = [];
        public List<(Guid ItemId, string? Text)> Notes { get; } = [];
        public DesiredDataOutcome NotesOutcome { get; set; } = DesiredDataOutcome.NotFound;

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = Items.Count }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [.. Items.Skip((page - 1) * pageSize).Take(pageSize)],
                TotalCount = Items.Count,
                PageNumber = page,
                Size = pageSize,
                TotalPages = (Items.Count + pageSize - 1) / pageSize,
            });

        public override Task<DesiredDataResult> SetMyListItemNotesAsync(
            Guid id, Guid itemId, string? text, CancellationToken cancellationToken = default)
        {
            Calls.Add("notes");
            Notes.Add((itemId, text));
            if (NotesOutcome == DesiredDataOutcome.Saved)
            {
                Items.FindAll(i => i.ItemId == itemId).ForEach(i => Items[Items.IndexOf(i)] = i with { Notes = text });
            }

            return Task.FromResult(new DesiredDataResult(NotesOutcome));
        }

        // The ticked datasamling is in the list already, so nothing is added.
        public override Task<bool> AddItemsToMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            Calls.Add("add");
            return Task.FromResult(true);
        }

        public override Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            Calls.Add($"remove {string.Join(",", items.Select(i => i.DatasamlingId?.ToString() ?? "none"))}");
            Items.RemoveAll(i => items.Contains(VariableDatasamlingKey.Of(i)));
            return Task.FromResult(true);
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Operasjonsdato for primærtumor" });

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            GetVariableAsync(id, includeHistorical, null, cancellationToken);
    }

    // Without it the reader could never get this choice through while the failed note stays on another page.
    [Fact]
    public void Choice_WhenAFailedNoteIsOnAnotherPageAndTheApiTakesItNow_ThenItIsSentAgainAndTheOldRowIsRemoved()
    {
        var livmorhals = Row(Livmorhals, "Livmorhals");
        var unresolved = Row(null, null) with
        {
            CandidateDatasamlinger = [new DatasamlingCandidate { Id = Lungekreft, Name = "Lungekreft" }, new DatasamlingCandidate { Id = Livmorhals, Name = "Livmorhals" }],
        };
        var client = new Client(livmorhals, unresolved);
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.PageSize, 1));
        cut.WaitForAssertion(() => Assert.Single(Rows(cut)));
        Assert.Equal("Livmorhals", Rows(cut)[0].QuerySelector(".munin-explorer-dataitem-main__dataCollection .munin-explorer-dataitem-main__column__text")!.TextContent);

        Open(cut, 0);
        Turn(cut, () => Region(cut).QuerySelectorAll("[role=tab]").Single(t => t.TextContent.Trim().StartsWith("Mine notater", StringComparison.Ordinal)).Click());
        Turn(cut, () => Region(cut).QuerySelector("textarea")!.Change("Bare 2010"));
        cut.WaitForAssertion(() => Assert.Single(client.Notes));
        Turn(cut, () => cut.FindAll(".munin-explorer-pagination-pages > button").Single(b => b.TextContent.Trim() == "2").Click());
        cut.WaitForAssertion(() => Assert.Equal("Datasamling ikke valgt", Rows(cut)[0].QuerySelector(".munin-explorer-dataitem-main__dataCollection .munin-explorer-dataitem-main__column__text")!.TextContent));
        Open(cut, 0);
        Turn(cut, () =>
        {
            Region(cut).QuerySelectorAll("label.form-control").Single(l => l.TextContent.Trim() == "Livmorhals")
                .QuerySelector("input[type=checkbox]")!.Change(true);
        });
        client.NotesOutcome = DesiredDataOutcome.Saved;
        client.Calls.Clear();

        Turn(cut, () => Region(cut).QuerySelector("fieldset button")!.Click());

        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);
        Assert.DoesNotContain("ikke lagret", cut.Markup);
        Assert.Equal(["notes", "add", "remove none"], client.Calls);
        Assert.Equal((livmorhals.ItemId!.Value, (string?)"Bare 2010"), client.Notes[^1]);
    }

    private static IReadOnlyList<IElement> Rows(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("table.munin-explorer-data-list tbody tr.munin-explorer-data-list__item");

    private static void Open(IRenderedComponent<VariableListView> cut, int row) =>
        Turn(cut, () => Rows(cut)[row].QuerySelector("th[scope=row] button")!.Click(new MouseEventArgs { Detail = 1 }));

    private static IElement Region(IRenderedComponent<VariableListView> cut) =>
        cut.Find("[id^='munin-explorer-list-panel-'][role=region]");

    // Found and pressed in one turn of the renderer: a render between the two would leave the element's handler behind.
    private static void Turn(IRenderedComponent<VariableListView> cut, Action act) => cut.InvokeAsync(act).GetAwaiter().GetResult();
}
