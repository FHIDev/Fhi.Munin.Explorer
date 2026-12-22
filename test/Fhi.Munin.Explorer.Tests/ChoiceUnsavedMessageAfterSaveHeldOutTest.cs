using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// Held out: the reader does what "Ønskede data eller notater er ikke lagret" says, and the message must then go.
public class ChoiceUnsavedMessageAfterSaveHeldOutTest : ExplorerTestContext
{
    private const string Unsaved =
        "Ønskede data eller notater er ikke lagret, på denne raden eller på en datasamling du valgte. Raden står som før. Kort ned teksten hvis den er for lang, og prøv igjen.";

    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");
    private static readonly Guid Lungekreft = new("0c027ce6-2994-45bf-99ec-facad3d1703e");
    private static readonly Guid Livmorhals = new("4411873c-0367-4334-a7cf-8e763c8e3490");

    private static readonly DesiredDataResult Stored = new(DesiredDataOutcome.Saved);
    private static readonly DesiredDataResult OverTheLimit = new(DesiredDataOutcome.Refused, MaxLength: 500);

    private static VariableListItem Unresolved() => new()
    {
        ItemId = Guid.NewGuid(),
        VariableId = Variable,
        VariableName = "Operasjonsdato for primærtumor",
        VariableCode = "V_KREG.S_DATOOPRPRIMAR",
        KildeId = Guid.NewGuid(),
        KildeName = "Kreftregisteret",
        DesiredDataFreeText = "C34",
        Notes = "Spør om 2012",
        CandidateDatasamlinger =
        [
            new DatasamlingCandidate { Id = Lungekreft, Name = "Lungekreft" },
            new DatasamlingCandidate { Id = Livmorhals, Name = "Livmorhals" },
        ],
    };

    private static VariableListItem Other() => new()
    {
        ItemId = Guid.NewGuid(),
        VariableId = Guid.NewGuid(),
        VariableName = "Annen variabel",
        VariableCode = "V_ANNEN",
        KildeId = Guid.NewGuid(),
        KildeName = "Annet register",
        DatasamlingId = Lungekreft,
        DatasamlingName = "Lungekreft",
    };

    private sealed class Client(params VariableListItem[] all) : EmptyMuninExplorerClient
    {
        public List<VariableListItem> Items { get; } = [.. all];
        public DesiredDataResult Answer { get; set; } = Stored;
        public TaskCompletionSource? Held { get; set; }
        public List<string?> TextsSaved { get; } = [];
        public List<string?> NotesSaved { get; } = [];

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

        public override Task<bool> AddItemsToMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public override Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);

        public override async Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
            Guid id, Guid itemId, string? freeText, CancellationToken cancellationToken = default)
        {
            TextsSaved.Add(freeText);
            await (Held?.Task ?? Task.CompletedTask);
            Items.FindAll(i => i.ItemId == itemId && Answer.Outcome == DesiredDataOutcome.Saved)
                .ForEach(i => Items[Items.IndexOf(i)] = i with { DesiredDataFreeText = freeText });
            return Answer;
        }

        public override Task<DesiredDataResult> SetMyListItemNotesAsync(
            Guid id, Guid itemId, string? text, CancellationToken cancellationToken = default)
        {
            NotesSaved.Add(text);
            Items.FindAll(i => i.ItemId == itemId && Answer.Outcome == DesiredDataOutcome.Saved)
                .ForEach(i => Items[Items.IndexOf(i)] = i with { Notes = text });
            return Task.FromResult(Answer);
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Operasjonsdato for primærtumor" });

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            GetVariableAsync(id, includeHistorical, cancellationToken);
    }

    private IRenderedComponent<VariableListView> Render(Client client)
    {
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));
        return cut;
    }

    private static IReadOnlyList<IElement> Rows(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("table.munin-explorer-data-list tbody tr.munin-explorer-data-list__item");

    private static IElement Picker(IRenderedComponent<VariableListView> cut) =>
        cut.Find("[id^='munin-explorer-list-panel-'][role=region] fieldset");

    private static string? Said(IRenderedComponent<VariableListView> cut) =>
        Picker(cut).QuerySelector("[role=alert]")?.TextContent;

    private static void InOneTurn(IRenderedComponent<VariableListView> cut, Action act) => cut.InvokeAsync(act).GetAwaiter().GetResult();

    private static void OpenRow(IRenderedComponent<VariableListView> cut, int row) =>
        InOneTurn(cut, () => Rows(cut)[row].QuerySelector("th[scope=row] button")!.Click(new MouseEventArgs { Detail = 1 }));

    private static void ShowTab(IRenderedComponent<VariableListView> cut, string name) =>
        InOneTurn(cut, () => cut.FindAll("[id^='munin-explorer-list-panel-'][role=region] [role=tab]")
            .Single(t => t.TextContent.Trim().StartsWith(name, StringComparison.Ordinal)).Click());

    private static void WriteInPanel(IRenderedComponent<VariableListView> cut, string text) =>
        InOneTurn(cut, () => cut.Find("[id^='munin-explorer-list-panel-'][role=region] textarea").Change(text));

    private static void TickAndSave(IRenderedComponent<VariableListView> cut)
    {
        InOneTurn(cut, () => Picker(cut).QuerySelectorAll("label.form-control")
            .Single(l => l.TextContent.Trim() == "Livmorhals").QuerySelector("input[type=checkbox]")!.Change(true));
        InOneTurn(cut, () => Picker(cut).QuerySelector("button")!.Click());
    }

    // The message was true when shown; once the words are saved it is not, and the reader has nothing left to do.
    [Fact]
    public void Choice_WhenTheReaderSavesAShorterTextInTheOpenRow_ThenTheUnsavedMessageGoes()
    {
        var client = new Client(Unresolved()) { Answer = OverTheLimit };
        var cut = Render(client);
        OpenRow(cut, 0);
        WriteInPanel(cut, "for lang");
        TickAndSave(cut);
        cut.WaitForAssertion(() => Assert.Equal(Unsaved, Said(cut)));

        client.Answer = Stored;
        WriteInPanel(cut, "kort");

        cut.WaitForAssertion(() => Assert.Equal("kort", client.Items[0].DesiredDataFreeText));
        cut.WaitForAssertion(() => Assert.DoesNotContain("ikke lagret", Said(cut) ?? ""));
    }

    // Same as the text: a note is one of the two words the message names.
    [Fact]
    public void Choice_WhenTheReaderSavesAShorterNoteInTheOpenRow_ThenTheUnsavedMessageGoes()
    {
        var client = new Client(Unresolved()) { Answer = OverTheLimit };
        var cut = Render(client);
        OpenRow(cut, 0);
        ShowTab(cut, "Mine notater");
        WriteInPanel(cut, "for lang");
        ShowTab(cut, "Data");
        TickAndSave(cut);
        cut.WaitForAssertion(() => Assert.Equal(Unsaved, Said(cut)));

        client.Answer = Stored;
        ShowTab(cut, "Mine notater");
        WriteInPanel(cut, "kort");
        ShowTab(cut, "Data");

        cut.WaitForAssertion(() => Assert.Equal("kort", client.Items[0].Notes));
        cut.WaitForAssertion(() => Assert.DoesNotContain("ikke lagret", Said(cut) ?? ""));
    }

    // The kept message belongs to the row; a text saved in the column is the same correction, made elsewhere.
    [Fact]
    public void Choice_WhenTheKeptMessageIsFollowedByAShorterTextSavedInTheColumn_ThenOpeningTheRowDoesNotShowIt()
    {
        var client = new Client(Unresolved(), Other()) { Answer = OverTheLimit, Held = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var cut = Render(client);
        OpenRow(cut, 0);
        WriteInPanel(cut, "for lang");
        var held = client.Held;
        client.Held = null;
        TickAndSave(cut);
        client.Held = null;
        OpenRow(cut, 1);
        held!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(["for lang"], client.TextsSaved));

        client.Answer = Stored;
        InOneTurn(cut, () => Rows(cut)[0].QuerySelector("td.munin-explorer-dataitem-main__desiredData textarea")!.Change("kort"));
        cut.WaitForAssertion(() => Assert.Equal("kort", client.Items[0].DesiredDataFreeText));
        OpenRow(cut, 0);

        cut.WaitForAssertion(() => Assert.DoesNotContain("ikke lagret", Said(cut) ?? ""));
    }
}
