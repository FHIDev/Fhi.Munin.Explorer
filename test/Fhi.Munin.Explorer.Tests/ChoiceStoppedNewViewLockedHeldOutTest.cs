using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class ChoiceStoppedNewViewLockedHeldOutTest : ExplorerTestContext
{
    private const string Picker = "button[aria-controls$='-picker']";
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");
    private static readonly Guid Lungekreft = new("0c027ce6-2994-45bf-99ec-facad3d1703e");
    private static readonly Guid Livmorhals = new("4411873c-0367-4334-a7cf-8e763c8e3490");

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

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
        public TaskCompletionSource? HeldAdd { get; set; }
        public TaskCompletionSource? HeldRemoval { get; set; }
        public TaskCompletionSource? HeldPage { get; set; }
        public int PageReads { get; private set; }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = Items.Count }]);

        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            var read = new Page<VariableListItem> { Items = [.. Items], TotalCount = Items.Count, PageNumber = 1, Size = pageSize, TotalPages = 1 };
            if (pageSize != 1000)
            {
                PageReads++;
                await (HeldPage?.Task ?? Task.CompletedTask);
            }

            return read;
        }

        public override async Task<bool> AddItemsToMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            Calls.Add("add");
            await (HeldAdd?.Task ?? Task.CompletedTask);
            Items.AddRange(items.Where(i => !Items.Exists(held => VariableDatasamlingKey.Of(held) == i)).Select(i => Row(i.DatasamlingId, null)));
            return true;
        }

        public override async Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            Calls.Add("remove");
            await (HeldRemoval?.Task ?? Task.CompletedTask);
            return false;
        }

        public override Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
            Guid id, Guid itemId, string? freeText, IReadOnlyList<DesiredCodeChoice> choices,
            CancellationToken cancellationToken = default)
        {
            Items.FindAll(i => i.ItemId == itemId).ForEach(i => Items[Items.IndexOf(i)] = i with
            {
                DesiredDataFreeText = freeText,
                DesiredDataCodes = [.. choices.Select(c => new DesiredCodeView { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = "code", Code = c.Code, Name = c.Code })],
            });
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Operasjonsdato for primærtumor", KodeverkLinks = [Icd10] });

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            GetVariableAsync(id, includeHistorical, null, cancellationToken);
    }

    // Without it the reader types or picks codes on a row from before the copy, and the next save would overwrite the copy.
    [Fact]
    public async Task Choice_WhenItStopsHalfWayInAViewThatIsGone_ThenTheNewViewsFieldsStayLockedUntilItsPageIsRead()
    {
        var unresolved = Row(null, null) with
        {
            DesiredDataFreeText = "C34",
            DesiredDataCodes = [new DesiredCodeView { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = "code", Code = "C50", Name = "C50" }],
            CandidateDatasamlinger = [new DatasamlingCandidate { Id = Lungekreft, Name = "Lungekreft" }, new DatasamlingCandidate { Id = Livmorhals, Name = "Livmorhals" }],
        };
        var client = new Client(unresolved) { HeldAdd = Gate(), HeldRemoval = Gate() };
        Services.AddSingleton(new CodePickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var first = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        first.WaitForAssertion(() => Assert.Single(Rows(first)));
        Open(first, 0);
        Turn(first, () =>
        {
            Region(first).QuerySelectorAll("label.form-control").Single(l => l.TextContent.Trim() == "Livmorhals")
                .QuerySelector("input[type=checkbox]")!.Change(true);
        });
        Turn(first, () => Region(first).QuerySelector("fieldset button")!.Click());
        await first.InvokeAsync(first.Instance.Dispose);
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.Single(Rows(cut)));
        client.HeldAdd!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));
        cut.WaitForAssertion(() => Assert.Equal("remove", client.Calls[^1]));
        client.HeldPage = Gate();
        var reads = client.PageReads;

        client.HeldRemoval!.SetResult();

        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);
        cut.WaitForAssertion(() => Assert.True(client.PageReads > reads));
        Assert.Equal(2, Rows(cut).Count);
        Open(cut, 1);
        cut.WaitForElement(Picker);
        Assert.True(Rows(cut)[1].QuerySelector("textarea")!.HasAttribute("readonly"));
        Assert.Equal("true", cut.Find(Picker).GetAttribute("aria-disabled"));
        client.HeldPage.SetResult();
        cut.WaitForAssertion(() => Assert.False(Rows(cut)[1].QuerySelector("textarea")!.HasAttribute("readonly")));
        cut.WaitForAssertion(() => Assert.Null(cut.Find(Picker).GetAttribute("aria-disabled")));
    }

    private static TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static IReadOnlyList<IElement> Rows(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("table.munin-explorer-data-list tbody tr.munin-explorer-data-list__item");

    private static void Open(IRenderedComponent<VariableListView> cut, int row) =>
        Turn(cut, () => Rows(cut)[row].QuerySelector("th[scope=row] button")!.Click(new MouseEventArgs { Detail = 1 }));

    private static IElement Region(IRenderedComponent<VariableListView> cut) =>
        cut.Find("[id^='munin-explorer-list-panel-'][role=region]");

    // Found and pressed in one turn of the renderer: a render between the two would leave the element's handler behind.
    private static void Turn(IRenderedComponent<VariableListView> cut, Action act) => cut.InvokeAsync(act).GetAwaiter().GetResult();
}
