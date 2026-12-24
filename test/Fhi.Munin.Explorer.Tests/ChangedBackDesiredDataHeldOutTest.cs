using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class ChangedBackDesiredDataHeldOutTest : ExplorerTestContext
{
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static readonly VariableListItem Row = new()
    {
        ItemId = new Guid("83ced574-6d32-447e-ad65-c54c63327476"),
        VariableId = new Guid("bc8a6515-af36-44d0-aa10-b498813327b4"),
        VariableName = "Hoveddiagnose",
        DatasamlingId = new Guid("2b0d8a54-7f1e-4b53-8d1a-9a3f3a9f0c01"),
        DesiredDataFreeText = "tekst X",
    };

    private class StoringClient : EmptyMuninExplorerClient
    {
        public string? Stored { get; protected set; } = Row.DesiredDataFreeText;

        public TaskCompletionSource<DesiredDataResult> CodesAnswer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool CodesSent { get; private set; }

        public volatile bool CodesAnswered;

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = 1 }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [Row with { DesiredDataFreeText = Stored }],
                TotalCount = 1,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Navn", KodeverkLinks = [Icd10] });

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage
            {
                Total = 1,
                CodeCount = 1,
                Codes = [new KodeverkCodeHit { Value = "Q1", Name = "Misdannelse" }],
            });

        public override async Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
            Guid id, Guid itemId, string? freeText, IReadOnlyList<DesiredCodeChoice> choices,
            CancellationToken cancellationToken = default)
        {
            CodesSent = true;
            Stored = freeText;
            var result = await CodesAnswer.Task;
            CodesAnswered = true;
            return result;
        }

        public override Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
            Guid id, Guid itemId, string? desiredData, CancellationToken cancellationToken = default)
        {
            Stored = desiredData;
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }

        public override Task<DesiredDataResult> SetMyListDesiredDataAsync(
            Guid id, Guid variableId, string? desiredData, CancellationToken cancellationToken = default)
        {
            Stored = desiredData;
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }
    }

    private sealed class GatedClient : StoringClient
    {
        public TaskCompletionSource FirstOwnSaveAnswer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int OwnSaves;

        public override async Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
            Guid id, Guid itemId, string? desiredData, CancellationToken cancellationToken = default)
        {
            var first = Interlocked.Increment(ref OwnSaves) == 1;
            Stored = desiredData;
            if (first)
            {
                await FirstOwnSaveAnswer.Task;
            }

            return new DesiredDataResult(DesiredDataOutcome.Saved);
        }

        public override async Task<DesiredDataResult> SetMyListDesiredDataAsync(
            Guid id, Guid variableId, string? desiredData, CancellationToken cancellationToken = default) =>
            await SetMyListItemDesiredDataAsync(id, variableId, desiredData, cancellationToken);
    }

    private static void ToggleRow(IRenderedComponent<VariableListView> cut)
    {
        cut.WaitForElement("tr.munin-explorer-data-list__item");
        cut.FindAll("tr.munin-explorer-data-list__item th[scope=row] button")
            .First(b => b.TextContent.Contains("Hoveddiagnose", StringComparison.Ordinal)).Click(new MouseEventArgs { Detail = 1 });
    }

    // Without it a text changed back to the one the codes request carried is lost to the text saved between.
    [Fact]
    public void DesiredData_WhenTheTextIsChangedBackWhileTheCodesRequestIsOut_ThenTheLastTextWrittenIsTheOneStored()
    {
        var client = new StoringClient();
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
        cut.WaitForAssertion(() => Assert.True(client.CodesSent));

        ToggleRow(cut);
        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("tekst Y");
        cut.WaitForAssertion(() => Assert.Equal("tekst Y", client.Stored));
        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("tekst X");
        client.CodesAnswer.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        cut.WaitForAssertion(() => Assert.True(client.CodesAnswered));

        cut.WaitForAssertion(() => Assert.Equal("tekst X", client.Stored));
    }

    // Pins that answers arriving in the opposite order of sending leave the last text written stored.
    [Fact]
    public void DesiredData_WhenTheCodesAnswerComesBeforeAnEarlierTextSave_ThenTheLastTextWrittenIsTheOneStored()
    {
        var client = new GatedClient();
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
        cut.WaitForAssertion(() => Assert.True(client.CodesSent));

        ToggleRow(cut);
        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("tekst B");
        cut.WaitForAssertion(() => Assert.Equal(1, Volatile.Read(ref client.OwnSaves)));
        cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").Change("tekst C");
        client.CodesAnswer.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        cut.WaitForAssertion(() => Assert.True(client.CodesAnswered));
        client.FirstOwnSaveAnswer.SetResult();

        cut.WaitForAssertion(() => Assert.Equal("tekst C", client.Stored));
        cut.WaitForAssertion(() => Assert.Equal(
            "tekst C", cut.Find("td.munin-explorer-dataitem-main__desiredData textarea").GetAttribute("value")));
    }
}
