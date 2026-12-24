using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// Held out: a choice waiting on a save outlives its view, and must not send that save again under a new sign-in.
public class ChoiceInClosedViewHeldOutTest : ExplorerTestContext
{
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");
    private static readonly Guid Lungekreft = new("0c027ce6-2994-45bf-99ec-facad3d1703e");
    private static readonly Guid Livmorhals = new("4411873c-0367-4334-a7cf-8e763c8e3490");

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

    private sealed class Client(VariableListItem item) : EmptyMuninExplorerClient
    {
        public TaskCompletionSource Held { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<string> Writes { get; } = [];
        public DesiredDataResult Answer { get; set; } = new(DesiredDataOutcome.Saved);

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = 1 }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [item],
                TotalCount = 1,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });

        public override Task<bool> AddItemsToMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            Writes.Add("add");
            return Task.FromResult(true);
        }

        public override Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            Writes.Add("remove");
            return Task.FromResult(true);
        }

        public override async Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
            Guid id, Guid itemId, string? freeText, CancellationToken cancellationToken = default)
        {
            Writes.Add($"text:{freeText}");
            await Held.Task;
            return Answer;
        }

        public override async Task<DesiredDataResult> SetMyListItemNotesAsync(
            Guid id, Guid itemId, string? text, CancellationToken cancellationToken = default)
        {
            Writes.Add($"note:{text}");
            await Held.Task;
            return Answer;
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

    private static void InOneTurn(IRenderedComponent<VariableListView> cut, Action act) => cut.InvokeAsync(act).GetAwaiter().GetResult();

    private static void OpenRow(IRenderedComponent<VariableListView> cut) =>
        InOneTurn(cut, () => Rows(cut)[0].QuerySelector("th[scope=row] button")!.Click(new MouseEventArgs { Detail = 1 }));

    private static void ShowTab(IRenderedComponent<VariableListView> cut, string name) =>
        InOneTurn(cut, () => cut.FindAll("[id^='munin-explorer-list-panel-'][role=region] [role=tab]")
            .Single(t => t.TextContent.Trim().StartsWith(name, StringComparison.Ordinal)).Click());

    private static void WriteInPanel(IRenderedComponent<VariableListView> cut, string text) =>
        InOneTurn(cut, () => cut.Find("[id^='munin-explorer-list-panel-'][role=region] textarea").Change(text));

    private static void TickAndPress(IRenderedComponent<VariableListView> cut)
    {
        InOneTurn(cut, () => Picker(cut).QuerySelectorAll("label.form-control")
            .Single(l => l.TextContent.Trim() == "Livmorhals").QuerySelector("input[type=checkbox]")!.Change(true));
        InOneTurn(cut, () => Picker(cut).QuerySelector("button")!.Click());
    }

    private async Task CloseSignInAgainAndAnswerNotFoundAsync(Client client)
    {
        var state = Services.GetRequiredService<VariableListState>();
        await DisposeComponentsAsync();
        state.SetAuthenticated(false);
        state.SetAuthenticated(true);
        client.Answer = new DesiredDataResult(DesiredDataOutcome.NotFound);
        client.Held.SetResult();

        for (var i = 0; i < 100 && client.Writes.Count < 2; i++)
        {
            await Task.Delay(20);
        }
    }

    // What breaks if deleted: the waiting choice sends a text a second time with a sign-in its reader never wrote it under.
    [Fact]
    public async Task Choice_WhenTheViewClosesAndTheSignInChangesWhileTheTextSaveIsOut_ThenTheTextIsNotSentAgain()
    {
        var client = new Client(Unresolved());
        var cut = Render(client);
        OpenRow(cut);
        WriteInPanel(cut, "ny tekst");
        TickAndPress(cut);
        cut.WaitForAssertion(() => Assert.Equal(["text:ny tekst"], client.Writes));

        await CloseSignInAgainAndAnswerNotFoundAsync(client);

        Assert.Equal(["text:ny tekst"], client.Writes);
    }

    // Same for a note: the second send is the defect, and nothing else is written either.
    [Fact]
    public async Task Choice_WhenTheViewClosesAndTheSignInChangesWhileTheNoteSaveIsOut_ThenTheNoteIsNotSentAgain()
    {
        var client = new Client(Unresolved());
        var cut = Render(client);
        OpenRow(cut);
        ShowTab(cut, "Mine notater");
        WriteInPanel(cut, "ny merknad");
        ShowTab(cut, "Data");
        TickAndPress(cut);
        cut.WaitForAssertion(() => Assert.Equal(["note:ny merknad"], client.Writes));

        await CloseSignInAgainAndAnswerNotFoundAsync(client);

        Assert.Equal(["note:ny merknad"], client.Writes);
    }
}
