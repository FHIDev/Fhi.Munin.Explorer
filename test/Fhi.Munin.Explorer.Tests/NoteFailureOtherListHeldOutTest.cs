using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class NoteFailureOtherListHeldOutTest : ExplorerTestContext
{
    private const string NoteFailed = "Kunne ikke lagre notatene nå. Prøv igjen om litt.";
    private const string AlertRegion = "div[role=alert][aria-live=assertive]";

    private static readonly Guid Cancer = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Heart = new("22222222-2222-2222-2222-222222222222");

    private static readonly VariableListItem Diagnosis = new()
    {
        ItemId = new Guid("83ced574-6d32-447e-ad65-c54c63327476"),
        VariableId = new Guid("bc8a6515-af36-44d0-aa10-b498813327b4"),
        VariableName = "Hoveddiagnose",
        DatasamlingId = new Guid("2b0d8a54-7f1e-4b53-8d1a-9a3f3a9f0c01"),
        DesiredDataFreeText = "tekst i Kreft",
    };

    private sealed class Client : EmptyMuninExplorerClient
    {
        public TaskCompletionSource<DesiredDataResult> CodeAnswer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<DesiredDataResult> NoteAnswer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
                [new VariableList { Id = Cancer, Name = "Kreft", VariableCount = 1 }, new VariableList { Id = Heart, Name = "Hjerte", VariableCount = 1 }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            var shown = new[] { id == Cancer ? Diagnosis : Diagnosis with { ItemId = Guid.NewGuid(), DesiredDataFreeText = "tekst i Hjerte" } };
            return Task.FromResult<Page<VariableListItem>?>(
                new Page<VariableListItem> { Items = shown, TotalCount = 1, PageNumber = 1, Size = pageSize, TotalPages = 1 });
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail
            {
                Id = id,
                PreferredTerm = "Navn",
                KodeverkLinks = [new KodeverkLink { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true }],
            });

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage
            {
                Total = 2,
                CodeCount = 22141,
                Codes = [new KodeverkCodeHit { Value = "Q1", Name = "Misdannelse" }, new KodeverkCodeHit { Value = "Q2", Name = "Leddfeil" }],
            });

        public override Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
            Guid id, Guid itemId, string? freeText, IReadOnlyList<DesiredCodeChoice> choices,
            CancellationToken cancellationToken = default) =>
            CodeAnswer.Task;

        public override Task<DesiredDataResult> SetMyListItemNotesAsync(
            Guid id, Guid itemId, string? notes, CancellationToken cancellationToken = default) =>
            NoteAnswer.Task;
    }

    private static void ToggleRow(IRenderedComponent<VariableListView> cut)
    {
        cut.WaitForElement("tr.munin-explorer-data-list__item");
        cut.FindAll("tr.munin-explorer-data-list__item th[scope=row] button")
            .First(b => b.TextContent.Contains("Hoveddiagnose", StringComparison.Ordinal)).Click(new MouseEventArgs { Detail = 1 });
    }

    private static string Alert(IRenderedComponent<VariableListView> cut) => cut.Find(AlertRegion).TextContent.Trim();

    private static void ChangeList(IRenderedComponent<VariableListView> cut, bool back)
    {
        cut.FindAll("select").Single(s => s.TextContent.Contains("Hjerte", StringComparison.Ordinal)).Change((back ? Cancer : Heart).ToString());
        cut.WaitForAssertion(() => Assert.Contains(back ? "tekst i Kreft" : "tekst i Hjerte", cut.Markup));
    }

    // A note failure kept behind a code failure belongs to its own list: it was said in the next list and lost here.
    [Fact]
    public async Task ChangeList_WhenAFailedNoteWaitsBehindAFailedCodeSave_ThenItIsSaidInItsOwnListAndNotInTheOther()
    {
        var client = new Client();
        Services.AddSingleton(new CodePickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        ToggleRow(cut);
        cut.WaitForElement("[role=tablist]");
        cut.WaitForElement("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 });
        cut.WaitForElement("[role=treeitem]");
        cut.FindAll("[role=treeitem]").First(r => r.QuerySelector(".munin-explorer-codetree__code")!.TextContent == "Q1")
            .QuerySelector(".munin-explorer-codetree__row")!.Click(new MouseEventArgs { Detail = 1 });
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Lagre").Click();

        cut.FindAll("[role=tab]").Single(t => t.TextContent.Contains("notater", StringComparison.OrdinalIgnoreCase)).Click();
        cut.Find("[role=tabpanel]:not([hidden]) textarea").Change("et notat");
        ToggleRow(cut);
        client.NoteAnswer.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        cut.WaitForAssertion(() => Assert.Equal(NoteFailed, Alert(cut)));
        client.CodeAnswer.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        cut.WaitForAssertion(() => Assert.Equal("Kunne ikke lagre ønskede data nå. Prøv igjen om litt.", Alert(cut)));

        ChangeList(cut, back: false);
        await Task.Delay(100);
        await cut.InvokeAsync(() => { });
        Assert.DoesNotContain("notatene", Alert(cut));

        ChangeList(cut, back: true);
        cut.WaitForAssertion(() => Assert.Equal(NoteFailed, Alert(cut)));
    }
}
