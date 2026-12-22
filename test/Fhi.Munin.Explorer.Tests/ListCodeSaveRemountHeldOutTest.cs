using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A codes save still out when the reader leaves the list tab and comes back must be followed by the new view
/// (Fhi.Metadata-l9l2n.246).
/// </summary>
public class ListCodeSaveRemountHeldOutTest : ExplorerTestContext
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

        public int Writes { get; private set; }

        private VariableListItem _item = Diagnosis;

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = 1 }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(
                new Page<VariableListItem> { Items = [_item], TotalCount = 1, PageNumber = 1, Size = pageSize, TotalPages = 1 });

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail
            {
                Id = id,
                PreferredTerm = "Navn",
                DatasamlingId = DatasamlingId,
                KodeverkLinks = [new KodeverkLink { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true }],
            });

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage
            {
                Total = 1,
                CodeCount = 10,
                Codes = [new KodeverkCodeHit { Value = "Q1", Name = "Misdannelse" }],
            });

        public override async Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
            Guid id, Guid itemId, string? freeText, IReadOnlyList<DesiredCodeChoice> choices,
            CancellationToken cancellationToken = default)
        {
            Writes++;
            var result = await Answer.Task;
            if (result.Outcome == DesiredDataOutcome.Saved)
            {
                _item = Diagnosis with
                {
                    DesiredDataCodes = [new DesiredCodeView { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = "code", Code = "Q1", Count = 1 }],
                };
            }

            return result;
        }
    }

    // Stands in for the explorer's tab switch: the view is unmounted and a new one mounted in the same scope.
    private sealed class Host : ComponentBase
    {
        [Parameter] public bool Show { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (!Show)
            {
                return;
            }

            builder.OpenComponent<VariableListView>(0);
            builder.AddAttribute(1, nameof(VariableListView.IsAuthenticated), true);
            builder.AddAttribute(2, nameof(VariableListView.Language), "no");
            builder.CloseComponent();
        }
    }

    private static IElement OpenButton(IRenderedComponent<Host> cut) => cut.WaitForElement("button[aria-controls$='-picker']");

    private static void OpenRow(IRenderedComponent<Host> cut)
    {
        cut.WaitForElement("tr.munin-explorer-data-list__item");
        cut.FindAll("tr.munin-explorer-data-list__item th[scope=row] button")
            .First(b => b.TextContent.Contains("Hoveddiagnose", StringComparison.Ordinal)).Click(new MouseEventArgs { Detail = 1 });
    }

    private static string Announced(IRenderedComponent<Host> cut) =>
        string.Join(" ", cut.FindAll("[role=alert], [role=status]").Select(e => e.TextContent));

    // Save is pressed and left unanswered, the list is left, shown again, and the row opened once more.
    private (IRenderedComponent<Host> Cut, Client Client) ReturnedWhileSaving()
    {
        var client = new Client();
        Services.AddSingleton(new CodePickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<Host>(p => p.Add(c => c.Show, true));
        OpenRow(cut);
        OpenButton(cut).Click(new MouseEventArgs { Detail = 1 });
        cut.WaitForElement("[role=treeitem]");
        cut.Find("[role=treeitem] .munin-explorer-codetree__row").Click(new MouseEventArgs { Detail = 1 });
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Lagre").Click();
        cut.WaitForAssertion(() => Assert.Equal(1, client.Writes));

        cut.Render(p => p.Add(c => c.Show, false));
        Assert.Empty(cut.FindAll("tr.munin-explorer-data-list__item"));
        cut.Render(p => p.Add(c => c.Show, true));
        OpenRow(cut);
        Assert.NotNull(OpenButton(cut));
        return (cut, client);
    }

    [Fact]
    public void Save_WhenTheListIsLeftAndShownAgainWhileItIsOut_ThenTheRowsButtonIsOffAndOpensNoPicker()
    {
        var (cut, client) = ReturnedWhileSaving();

        Assert.Equal("true", OpenButton(cut).GetAttribute("aria-disabled"));
        OpenButton(cut).Click(new MouseEventArgs { Detail = 1 });
        Assert.Empty(cut.FindAll("[role=treeitem]"));
        Assert.Equal(1, client.Writes);
    }

    [Fact]
    public void Save_WhenStoredAfterTheListIsLeftAndShownAgain_ThenTheRowShowsTheStoredCode()
    {
        var (cut, client) = ReturnedWhileSaving();

        client.Answer.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));

        cut.WaitForAssertion(() =>
            Assert.Contains("Q1", cut.Find("td.munin-explorer-dataitem-main__desiredData").TextContent));
    }

    [Fact]
    public void Save_WhenItFailsAfterTheListIsLeftAndShownAgain_ThenALiveRegionSaysTheCodesWereNotSaved()
    {
        var (cut, client) = ReturnedWhileSaving();

        client.Answer.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

        cut.WaitForAssertion(() => Assert.Contains(Failed, Announced(cut)));
    }
}
