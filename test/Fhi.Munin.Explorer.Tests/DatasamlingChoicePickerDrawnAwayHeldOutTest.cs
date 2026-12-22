using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class DatasamlingChoicePickerDrawnAwayHeldOutTest : ExplorerTestContext
{
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");
    private static readonly Guid Lungekreft = new("0c027ce6-2994-45bf-99ec-facad3d1703e");
    private static readonly Guid Livmorhals = new("4411873c-0367-4334-a7cf-8e763c8e3490");

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static readonly VariableListItem Old = new()
    {
        ItemId = Guid.NewGuid(),
        VariableId = Variable,
        VariableName = "Operasjonsdato",
        VariableCode = "V_KREG.S_DATOOPRPRIMAR",
        KildeId = Guid.NewGuid(),
        DesiredDataFreeText = "C34",
        Notes = "Spør om 2012",
        CandidateDatasamlinger =
        [
            new DatasamlingCandidate { Id = Lungekreft, Name = "Lungekreft" },
            new DatasamlingCandidate { Id = Livmorhals, Name = "Livmorhals" },
        ],
    };

    // Every answer yields, so continuations run after the render the press itself caused.
    private sealed class YieldingClient : EmptyMuninExplorerClient
    {
        private readonly List<VariableListItem> _items = [Old];
        public TaskCompletionSource HoldPage { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource HoldRemoval { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource RemovalAsked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool HoldPageNow { get; set; }
        public bool PageRequested { get; private set; }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = 1 }]);

        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            if (pageSize != 1000 && HoldPageNow)
            {
                PageRequested = true;
                await HoldPage.Task;
            }

            await Task.Yield();
            return new Page<VariableListItem>
            {
                Items = [.. _items],
                TotalCount = _items.Count,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            };
        }

        public override async Task<bool> AddItemsToMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            _items.AddRange(items.Select(i => Old with { ItemId = Guid.NewGuid(), DatasamlingId = i.DatasamlingId, DesiredDataFreeText = null, Notes = null }));
            return true;
        }

        public override async Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            RemovalAsked.TrySetResult();
            await HoldRemoval.Task;
            _items.RemoveAll(i => items.Contains(VariableDatasamlingKey.Of(i)));
            return true;
        }

        public override async Task<DesiredDataResult> SetMyListItemNotesAsync(
            Guid id, Guid itemId, string? text, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            return new(DesiredDataOutcome.Saved);
        }

        public override async Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
            Guid id, Guid itemId, string? freeText, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            return new(DesiredDataOutcome.Saved);
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Operasjonsdato", KodeverkLinks = [Icd10] });

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            GetVariableAsync(id, includeHistorical, null, cancellationToken);
    }

    // The press's own render comes before the late continuations, so only the component's own render can draw the picker away.
    [Fact]
    public async Task Resolve_WhenTheRemovalIsAskedWithTheCodePickerOpenAndTheClientYields_ThenThePickerIsNoLongerOnThePage()
    {
        var client = new YieldingClient();
        Services.AddSingleton(new CodePickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));

        cut.WaitForElement("table.munin-explorer-data-list tbody tr.munin-explorer-data-list__item th[scope=row] button")
            .Click(new MouseEventArgs { Detail = 1 });
        const string Fieldset = "[id^='munin-explorer-list-panel-'][role=region] fieldset";
        cut.WaitForElement(Fieldset);
        foreach (var name in new[] { "Lungekreft", "Livmorhals" })
        {
            cut.Find(Fieldset).QuerySelectorAll("label.form-control")
                .Single(l => l.TextContent.Trim() == name).QuerySelector("input[type=checkbox]")!.Change(true);
        }

        cut.WaitForElement("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 });
        Assert.Equal("true", cut.Find("button[aria-controls$='-picker']").GetAttribute("aria-expanded"));
        Assert.Contains(cut.FindAll("button"), b => b.TextContent.Trim() == "Lagre");

        client.HoldPageNow = true;
        cut.Find(Fieldset + " button").Click();
        await client.RemovalAsked.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(client.PageRequested);
        Assert.False(client.HoldRemoval.Task.IsCompleted);
        Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Trim() == "Lagre");

        client.HoldPage.SetResult();
        client.HoldRemoval.SetResult();
    }
}
