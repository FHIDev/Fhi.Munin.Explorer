using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// Held-out tests for «Ønskede data» that was not saved: a failed text is never taken for saved, and a page read
/// that began before a save never brings the older text back (Fhi.Metadata-l9l2n.256).
/// </summary>
public class UnsavedDesiredDataHeldOutTest : ExplorerTestContext
{
    private const string FailureRegion = "[role=alert][id*='-desired-data-failure-']";
    private const string Field = "td.munin-explorer-dataitem-main__desiredData textarea";

    private static readonly Guid Cancer = new("11111111-1111-1111-1111-111111111111");

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static readonly VariableListItem Diagnosis = new()
    {
        ItemId = new Guid("83ced574-6d32-447e-ad65-c54c63327476"),
        VariableId = new Guid("bc8a6515-af36-44d0-aa10-b498813327b4"),
        VariableName = "Hoveddiagnose",
        DatasamlingId = new Guid("2b0d8a54-7f1e-4b53-8d1a-9a3f3a9f0c01"),
        DesiredDataFreeText = "gammel tekst",
    };

    private static TaskCompletionSource<T> Held<T>() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class Client : EmptyMuninExplorerClient
    {
        public List<string?> CodeWrites { get; } = [];

        public TaskCompletionSource<DesiredDataResult> CodesAnswer { get; } = Held<DesiredDataResult>();

        public Exception? TextFails { get; set; }

        public TaskCompletionSource<DesiredDataResult>? TextAnswer { get; set; }

        public TaskCompletionSource<Page<VariableListItem>?>? LaterRead { get; set; }

        public int Reads { get; private set; }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = Cancer, Name = "Kreft", VariableCount = 1 }]);

        public static Page<VariableListItem> PageOf(VariableListItem item) =>
            new() { Items = [item], TotalCount = 1, PageNumber = 1, Size = 100, TotalPages = 1 };

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            Reads++;
            return Reads > 1 && LaterRead is { } later ? later.Task : Task.FromResult<Page<VariableListItem>?>(PageOf(Diagnosis));
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Navn", KodeverkLinks = [Icd10] });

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
            CodeWrites.Add(freeText);
            return CodesAnswer.Task;
        }

        public override Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
            Guid id, Guid itemId, string? desiredData, CancellationToken cancellationToken = default) =>
            TextFails is { } failure ? throw failure : TextAnswer?.Task ?? Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
    }

    private IRenderedComponent<VariableListView> Mounted(Client client)
    {
        Services.AddSingleton(new CodePickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        ToggleRow(cut);
        cut.WaitForElement("[role=tablist]");
        return cut;
    }

    private static void ToggleRow(IRenderedComponent<VariableListView> cut)
    {
        cut.WaitForElement("tr.munin-explorer-data-list__item");
        cut.FindAll("tr.munin-explorer-data-list__item th[scope=row] button")
            .First(b => b.TextContent.Contains("Hoveddiagnose", StringComparison.Ordinal)).Click(new MouseEventArgs { Detail = 1 });
    }

    private static void Press(IRenderedComponent<VariableListView> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click();

    // The text the reader sees in the row's column field.
    private static string Words(IRenderedComponent<VariableListView> cut) => cut.Find(Field).GetAttribute("value") ?? "";

    // A text whose own save failed stays unsaved, whatever a codes save sent before it is answered.
    [Fact]
    public async Task Save_WhenTheCodesSaveSentTheOlderTextAndTheNewTextFailed_ThenTheFailureStandsAndTheFieldPointsAtIt()
    {
        var client = new Client();
        var cut = Mounted(client);
        cut.WaitForElement("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 });
        cut.WaitForElement("[role=treeitem]");
        cut.FindAll("[role=treeitem]").First().QuerySelector(".munin-explorer-codetree__row")!.Click(new MouseEventArgs { Detail = 1 });
        Press(cut, "Lagre");
        cut.WaitForAssertion(() => Assert.Equal(["gammel tekst"], client.CodeWrites));

        ToggleRow(cut);
        client.TextFails = new HttpRequestException("down");
        cut.Find(Field).Change("ny tekst");
        cut.WaitForAssertion(() => Assert.NotEqual("", cut.Find(FailureRegion).TextContent.Trim()));

        client.CodesAnswer.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        await Task.Delay(100);
        await cut.InvokeAsync(() => { });

        Assert.Equal("ny tekst", Words(cut));
        Assert.NotEqual("", cut.Find(FailureRegion).TextContent.Trim());
        Assert.Equal(cut.Find(FailureRegion).Id, cut.Find(Field).GetAttribute("aria-describedby"));
    }

    // The API holds the new text once its save is answered, so an older page read must not draw the old one.
    [Fact]
    public async Task Save_WhenAPageReadBeganBeforeTheSaveAndIsAnsweredAfterIt_ThenTheFieldShowsTheNewText()
    {
        var client = new Client { TextAnswer = Held<DesiredDataResult>() };
        var cut = Mounted(client);
        ToggleRow(cut);
        // Held only from here: opening the view can read the page more than once.
        client.LaterRead = Held<Page<VariableListItem>?>();
        var before = client.Reads;

        cut.Find(Field).Change("ny tekst");
        await cut.InvokeAsync(() => cut.Services.GetRequiredService<VariableListState>().ToggleKildeFilter(Guid.NewGuid()));
        cut.WaitForAssertion(() => Assert.True(client.Reads > before));

        client.TextAnswer.SetResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        await Task.Delay(100);
        client.LaterRead.SetResult(Client.PageOf(Diagnosis));
        await Task.Delay(100);
        await cut.InvokeAsync(() => { });

        cut.WaitForAssertion(() => Assert.Equal("ny tekst", Words(cut)));
    }
}
