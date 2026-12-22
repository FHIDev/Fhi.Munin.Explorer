using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// Choosing a datasamling must not lose words or codes that reach the old row meanwhile, or that only look like
/// a part of the ticked row's own (Fhi.Metadata-l9l2n.247).
/// </summary>
public class DatasamlingChoiceLateSaveHeldOutTest : ExplorerTestContext
{
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Kreft = new("cccccccc-0000-0000-0000-000000000001");
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");
    private static readonly Guid Lungekreft = new("0c027ce6-2994-45bf-99ec-facad3d1703e");
    private static readonly Guid Livmorhals = new("4411873c-0367-4334-a7cf-8e763c8e3490");

    private static VariableListItem Item(Guid? datasamling, string? name) => new()
    {
        ItemId = Guid.NewGuid(),
        VariableId = Variable,
        VariableName = "Operasjonsdato for primærtumor",
        VariableCode = "V_KREG.S_DATOOPRPRIMAR",
        KildeId = Kreft,
        KildeName = "Kreftregisteret",
        DatasamlingId = datasamling,
        DatasamlingName = name,
    };

    private static VariableListItem Unresolved() => Item(null, null) with
    {
        CandidateDatasamlinger =
        [
            new DatasamlingCandidate { Id = Lungekreft, Name = "Lungekreft" },
            new DatasamlingCandidate { Id = Livmorhals, Name = "Livmorhals" },
        ],
    };

    private sealed class Client(params VariableListItem[] all) : EmptyMuninExplorerClient
    {
        public List<VariableListItem> Items { get; } = [.. all];
        public List<string> Calls { get; } = [];
        public Action? OnRead { get; set; }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = Items.Count }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            var hook = OnRead;
            OnRead = null;
            hook?.Invoke();
            return Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [.. Items],
                TotalCount = Items.Count,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });
        }

        public override Task<bool> AddItemsToMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            Calls.Add("add");
            Items.AddRange(items.Where(i => !Items.Exists(h => VariableDatasamlingKey.Of(h) == i)).Select(i => Item(i.DatasamlingId, null)));
            return Task.FromResult(true);
        }

        public override Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            Calls.Add("remove");
            Items.RemoveAll(i => items.Contains(VariableDatasamlingKey.Of(i)));
            return Task.FromResult(true);
        }

        public override Task<DesiredDataResult> SetMyListItemNotesAsync(
            Guid id, Guid itemId, string? text, CancellationToken cancellationToken = default)
        {
            Calls.Add("notes");
            Update(itemId, i => i with { Notes = text });
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }

        public override Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
            Guid id, Guid itemId, string? freeText, CancellationToken cancellationToken = default)
        {
            Calls.Add("desired");
            Update(itemId, i => i with { DesiredDataFreeText = freeText });
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Operasjonsdato for primærtumor" });

        private void Update(Guid itemId, Func<VariableListItem, VariableListItem> change)
        {
            var at = Items.FindIndex(i => i.ItemId == itemId);
            Items[at] = change(Items[at]);
        }
    }

    private IRenderedComponent<VariableListView> Open(Client client)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton(new CodePickerSwitch(true));
        Services.AddScoped<VariableListState>();

        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.Equal(client.Items.Count, Rows(cut).Count));
        Rows(cut).Single(r => r.TextContent.Contains("Datasamling ikke valgt"))
            .QuerySelector("th[scope=row] button")!.Click(new MouseEventArgs { Detail = 1 });
        return cut;
    }

    private static IReadOnlyList<IElement> Rows(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("table.munin-explorer-data-list tbody tr.munin-explorer-data-list__item");

    private static IElement Picker(IRenderedComponent<VariableListView> cut) =>
        cut.Find("[id^='munin-explorer-list-panel-'][role=region] fieldset");

    private static void Tick(IRenderedComponent<VariableListView> cut, string name) =>
        Picker(cut).QuerySelectorAll("label.form-control")
            .Single(l => l.TextContent.Trim() == name)
            .QuerySelector("input[type=checkbox]")!
            .Change(true);

    private static IElement SaveChoice(IRenderedComponent<VariableListView> cut) => Picker(cut).QuerySelector("button")!;

    // The early return for a row with nothing to copy skipped the check, so codes saved meanwhile went with the row.
    [Fact]
    public async Task Choice_WhenCodesAreSavedOnTheEmptyOldRowDuringTheChoice_ThenTheRowStaysAndSaysSo()
    {
        var old = Unresolved();
        var client = new Client(old);
        var cut = Open(client);
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        client.OnRead = () =>
        {
            var save = new CodeSave(ListId, VariableDatasamlingKey.Of(old), "");
            saves.Begin(save);
            saves.Stored(save, []);
        };
        Tick(cut, "Livmorhals");

        await cut.InvokeAsync(() => SaveChoice(cut).Click());

        cut.WaitForAssertion(() => Assert.True(
            client.Calls.Contains("remove") || cut.FindAll("[role=alert]").Any(a => a.TextContent.Length > 0)));
        Assert.DoesNotContain("remove", client.Calls);
        Assert.NotEmpty(Picker(cut).QuerySelector("[role=alert]")!.TextContent);
        Assert.Contains(client.Items, i => i.DatasamlingId is null);
    }

    // Containment is not sameness: the old words were dropped because the ticked row's text happened to include them.
    [Fact]
    public void Choice_WhenTheOldTextIsOnlyAPartOfTheTickedRowsOwn_ThenItIsAddedAsAnEntryOfItsOwn()
    {
        var own = Item(Livmorhals, "Livmorhals") with { DesiredDataFreeText = "C341, C342", Notes = "Spør om 2012" };
        var client = new Client(Unresolved() with { DesiredDataFreeText = "C34", Notes = "Spør" }, own);
        var cut = Open(client);
        Tick(cut, "Livmorhals");

        SaveChoice(cut).Click();

        cut.WaitForAssertion(() => Assert.Contains("remove", client.Calls));
        var kept = client.Items.Single(i => i.DatasamlingId == Livmorhals);
        Assert.StartsWith("C341, C342", kept.DesiredDataFreeText);
        Assert.True(kept.DesiredDataFreeText!.Length > "C341, C342".Length);
        Assert.EndsWith("C34", kept.DesiredDataFreeText);
        Assert.StartsWith("Spør om 2012", kept.Notes);
        Assert.True(kept.Notes!.Length > "Spør om 2012".Length);
        Assert.EndsWith("Spør", kept.Notes);
    }
}
