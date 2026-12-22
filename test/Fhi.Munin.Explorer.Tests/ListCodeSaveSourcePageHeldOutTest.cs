using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A codes save that fails after the reader opened the variable's source page must still be said on that page,
/// since the row's own status line is not drawn there (Fhi.Metadata-l9l2n.246).
/// </summary>
public class ListCodeSaveSourcePageHeldOutTest : ExplorerTestContext
{
    private const string Failed = "Kunne ikke lagre ønskede data nå. Prøv igjen om litt.";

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

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = 1 }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(
                new Page<VariableListItem> { Items = [Diagnosis], TotalCount = 1, PageNumber = 1, Size = pageSize, TotalPages = 1 });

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
            CancellationToken cancellationToken = default) => Answer.Task;
    }

    // The picker's save is out, and the datasamling's page has taken the table's place.
    private IRenderedComponent<VariableListView> SavingWhileSourcePageIsShown(Client client)
    {
        Services.AddSingleton(new CodePickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        cut.WaitForElement("tr.munin-explorer-data-list__item");
        cut.FindAll("tr.munin-explorer-data-list__item th[scope=row] button")
            .First(b => b.TextContent.Contains("Hoveddiagnose", StringComparison.Ordinal)).Click(new MouseEventArgs { Detail = 1 });
        cut.WaitForElement("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 });
        cut.WaitForElement("[role=treeitem]");
        cut.Find("[role=treeitem] .munin-explorer-codetree__row").Click(new MouseEventArgs { Detail = 1 });
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Lagre").Click();

        cut.WaitForElement("button.hd-button-square", TimeSpan.FromSeconds(5));
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Vis datasamling").Click(new MouseEventArgs { Detail = 1 });
        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(cut.Find(".munin-explorer-drilldown"));
            Assert.Empty(cut.FindAll("tr.munin-explorer-data-list__item"));
        });
        return cut;
    }

    private static string Announced(IRenderedComponent<VariableListView> cut) =>
        string.Join(" ", cut.FindAll("[role=alert], [role=status]").Select(e => e.TextContent));

    [Fact]
    public void Save_WhenAnsweredNotFoundWhileASourcePageIsShown_ThenTheSourcePageSaysTheCodesWereNotSaved()
    {
        var client = new Client();
        var cut = SavingWhileSourcePageIsShown(client);

        client.Answer.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

        cut.WaitForAssertion(() => Assert.Contains(Failed, Announced(cut)));
    }

    [Fact]
    public void Save_WhenItThrowsWhileASourcePageIsShown_ThenTheSourcePageSaysTheCodesWereNotSaved()
    {
        var client = new Client();
        var cut = SavingWhileSourcePageIsShown(client);

        client.Answer.SetException(new HttpRequestException("boom"));

        cut.WaitForAssertion(() => Assert.Contains(Failed, Announced(cut)));
    }
}
