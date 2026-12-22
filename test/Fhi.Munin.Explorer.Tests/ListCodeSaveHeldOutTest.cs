using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>A save answered after the reader closed the picker still counts (Fhi.Metadata-l9l2n.246).</summary>
public class ListCodeSaveHeldOutTest : ExplorerTestContext
{
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");
    private static readonly Guid ItemId = new("83ced574-6d32-447e-ad65-c54c63327476");

    private static readonly KodeverkLink Sivilstand =
        new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2336", DisplayName = "Sivilstand", HasCodeValues = true };

    private sealed class Client : EmptyMuninExplorerClient
    {
        public List<IReadOnlyList<DesiredCodeChoice>> Writes { get; } = [];
        public TaskCompletionSource<DesiredDataResult>? Pending { get; set; }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = 1 }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [new VariableListItem
                {
                    ItemId = ItemId,
                    VariableId = Variable,
                    VariableName = "Sivilstand",
                    DatasamlingId = new Guid("0c027ce6-2994-45bf-99ec-facad3d1703e"),
                    DatasamlingName = "Lungekreft",
                }],
                TotalCount = 1,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Sivilstand", KodeverkLinks = [Sivilstand] });

        public override Task<KodeverkCodes?> GetKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodes?>(new KodeverkCodes
            {
                Codes = [new KodeverkCode { Value = "1", Name = "Ugift" }, new KodeverkCode { Value = "2", Name = "Gift" }],
            });

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage
            {
                Total = 2,
                CodeCount = 2,
                Codes = [new KodeverkCodeHit { Value = "1", Name = "Ugift" }, new KodeverkCodeHit { Value = "2", Name = "Gift" }],
            });

        public override Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
            Guid id, Guid itemId, string? freeText, IReadOnlyList<DesiredCodeChoice> choices,
            CancellationToken cancellationToken = default)
        {
            Writes.Add(choices);
            return Pending?.Task ?? Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }
    }

    private IRenderedComponent<VariableListView> Open(Client client)
    {
        Services.AddSingleton(new CodePickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        cut.WaitForElement("table.munin-explorer-data-list tbody tr.munin-explorer-data-list__item th[scope=row] button")
            .Click(new MouseEventArgs { Detail = 1 });
        cut.WaitForElement("[role=tablist]");
        return cut;
    }

    private static IElement PickerButton(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("button[aria-controls$='-picker']").Single();

    private static void Toggle(IRenderedComponent<VariableListView> cut) =>
        PickerButton(cut).Click(new MouseEventArgs { Detail = 1 });

    private static IElement CodeRow(IRenderedComponent<VariableListView> cut, string name) =>
        cut.FindAll("[role=treeitem]").First(r => r.TextContent.Contains(name, StringComparison.Ordinal));

    private static void Tick(IRenderedComponent<VariableListView> cut, string name) =>
        CodeRow(cut, name).QuerySelector(".munin-explorer-codetree__row")!.Click(new MouseEventArgs { Detail = 1 });

    private static void Save(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Lagre").Click();

    private static async Task Settle(IRenderedComponent<VariableListView> cut)
    {
        await Task.Delay(100);
        await cut.InvokeAsync(() => { });
    }

    private static async Task<Client> SaveThenClosePicker(IRenderedComponent<VariableListView> cut, Client client)
    {
        Toggle(cut);
        cut.WaitForAssertion(() => Assert.Contains("Ugift", cut.Markup));
        Tick(cut, "Ugift");
        Save(cut);
        Toggle(cut);
        await Settle(cut);
        return client;
    }

    [Fact]
    public async Task SaveCodes_WhenThePickerIsClosedBeforeTheAnswerAndItIsSaved_ThenTheCodeIsShownKeptAndSentWithTheNext()
    {
        var client = new Client { Pending = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously) };
        var cut = Open(client);
        await SaveThenClosePicker(cut, client);

        client.Pending.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        client.Pending = null;
        await Settle(cut);

        var cell = cut.Find("td.munin-explorer-dataitem-main__desiredData");
        Assert.Contains("Ugift", cell.TextContent);

        Toggle(cut);
        cut.WaitForAssertion(() => Assert.Contains("Gift", cut.Markup));
        Assert.Equal("true", CodeRow(cut, "Ugift").GetAttribute("aria-checked"));
        Tick(cut, "Gift");
        Save(cut);

        Assert.Equal(2, client.Writes.Count);
        Assert.Equal(["1", "2"], client.Writes[1].Select(c => c.Code).Order());
    }

    [Fact]
    public async Task SaveCodes_WhenThePickerIsClosedBeforeTheAnswerAndItFails_ThenALiveRegionSaysItWasNotSaved()
    {
        var client = new Client { Pending = new TaskCompletionSource<DesiredDataResult>(TaskCreationOptions.RunContinuationsAsynchronously) };
        var cut = Open(client);
        await SaveThenClosePicker(cut, client);

        client.Pending.SetResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
        await Settle(cut);

        var live = cut.FindAll("[role=status], [role=alert]").Select(e => e.TextContent.Trim()).Where(t => t.Length > 0).ToList();
        Assert.NotEmpty(live);
        Assert.DoesNotContain(live, t => t.Contains("Lagret", StringComparison.Ordinal));
    }
}
