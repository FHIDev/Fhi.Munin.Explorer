using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A codes save that fails while a shared list was open must still be said once the reader is back
/// on their own list (Fhi.Metadata-l9l2n.246).
/// </summary>
public class ListCodeSaveSharedListHeldOutTest : ExplorerTestContext
{
    private const string Failed = "Kunne ikke lagre ønskede data nå. Prøv igjen om litt.";
    private const string ShareCode = "ABC234";

    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid DatasamlingId = new("2b0d8a54-7f1e-4b53-8d1a-9a3f3a9f0c01");

    private static readonly VariableListItem Diagnosis = new()
    {
        ItemId = new Guid("83ced574-6d32-447e-ad65-c54c63327476"),
        VariableId = new Guid("bc8a6515-af36-44d0-aa10-b498813327b4"),
        VariableName = "Hoveddiagnose",
        DatasamlingId = DatasamlingId,
    };

    private sealed class Client : EmptyMuninExplorerClient
    {
        public TaskCompletionSource<DesiredDataResult> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int SaveCalls { get; private set; }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = 1 }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(
                new Page<VariableListItem> { Items = [Diagnosis], TotalCount = 1, PageNumber = 1, Size = pageSize, TotalPages = 1 });

        public override Task<SharedList?> GetSharedListAsync(string? code, CancellationToken cancellationToken = default) =>
            Task.FromResult<SharedList?>(new SharedList("Delt liste", [new VariableListItem
            {
                VariableId = Guid.NewGuid(),
                VariableName = "Delt variabel",
            }]));

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail
            {
                Id = id,
                PreferredTerm = "Navn",
                DatasamlingId = DatasamlingId,
                KodeverkLinks = [new KodeverkLink { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true }],
            });

        public override Task<DatasamlingDetail?> GetDatasamlingAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<DatasamlingDetail?>(new DatasamlingDetail { Id = DatasamlingId, Code = "D_ALS", PreferredTerm = "Inklusjon" });

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage
            {
                Total = 1,
                CodeCount = 10,
                Codes = [new KodeverkCodeHit { Value = "Q1", Name = "Misdannelse" }],
            });

        public override Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
            Guid id, Guid itemId, string? freeText, IReadOnlyList<DesiredCodeChoice> choices,
            CancellationToken cancellationToken = default)
        {
            SaveCalls++;
            return Answer.Task;
        }
    }

    private static AngleSharp.Dom.IElement Button(IRenderedComponent<VariableListView> cut, string text) =>
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == text);

    private static string Announced(IRenderedComponent<VariableListView> cut) =>
        string.Join(" ", cut.FindAll("[role=alert], [role=status]").Select(e => e.TextContent));

    private void ToggleRow(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("tr.munin-explorer-data-list__item th[scope=row] button")
            .First(b => b.TextContent.Contains("Hoveddiagnose", StringComparison.Ordinal)).Click(new MouseEventArgs { Detail = 1 });

    // The save is out; closeRowFirst says whether the row is collapsed before the shared list is opened.
    private IRenderedComponent<VariableListView> SavingWhileSharedListIsShown(Client client, bool closeRowFirst)
    {
        Services.AddSingleton(new CodePickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        cut.WaitForElement("tr.munin-explorer-data-list__item");
        ToggleRow(cut);
        cut.WaitForElement("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 });
        cut.WaitForElement("[role=treeitem]");
        cut.Find("[role=treeitem] .munin-explorer-codetree__row").Click(new MouseEventArgs { Detail = 1 });
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Lagre").Click();
        cut.WaitForAssertion(() => Assert.Equal(1, client.SaveCalls));

        if (closeRowFirst)
        {
            ToggleRow(cut);
        }

        Button(cut, "Åpne delt liste").Click();
        var label = cut.FindAll("label").Single(l => l.TextContent.Trim() == "Delekode for listen du vil åpne");
        cut.Find($"#{label.GetAttribute("for")}").Change(ShareCode);
        Button(cut, "Åpne listen").Click();
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Delt variabel", cut.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("Hoveddiagnose", cut.Markup, StringComparison.Ordinal);
        });

        return cut;
    }

    private static void FailAndCloseSharedList(IRenderedComponent<VariableListView> cut, Client client)
    {
        client.Answer.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        Button(cut, "Lukk delt liste").Click();
        cut.WaitForAssertion(() => Assert.Contains("Hoveddiagnose", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void Save_WhenItFailsWhileASharedListIsShownOverTheOpenRow_ThenTheOwnListSaysTheCodesWereNotSaved()
    {
        var client = new Client();
        var cut = SavingWhileSharedListIsShown(client, closeRowFirst: false);

        FailAndCloseSharedList(cut, client);

        cut.WaitForAssertion(() => Assert.Contains(Failed, Announced(cut)));
    }

    [Fact]
    public void Save_WhenItFailsWhileASharedListIsShownAfterTheRowWasClosed_ThenTheOwnListSaysTheCodesWereNotSaved()
    {
        var client = new Client();
        var cut = SavingWhileSharedListIsShown(client, closeRowFirst: true);

        FailAndCloseSharedList(cut, client);

        cut.WaitForAssertion(() => Assert.Contains(Failed, Announced(cut)));
    }
}
