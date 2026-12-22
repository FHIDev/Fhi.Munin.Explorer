using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// Choosing a datasamling the variable is in the list from already: the ticked datasamling's own row is a row of
/// its own, with saves, words and notes the choice must not overwrite (Fhi.Metadata-l9l2n.247).
/// </summary>
public class DatasamlingChoiceOwnRowHeldOutTest : ExplorerTestContext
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
        DesiredDataFreeText = "C34",
        Notes = "Spør om 2012",
        CandidateDatasamlinger =
        [
            new DatasamlingCandidate { Id = Lungekreft, Name = "Lungekreft" },
            new DatasamlingCandidate { Id = Livmorhals, Name = "Livmorhals" },
        ],
    };

    private static DesiredCodeView Code(string code) =>
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = "code", Code = code, Name = $"navn på {code}" };

    private sealed class Client(params VariableListItem[] all) : EmptyMuninExplorerClient
    {
        public List<VariableListItem> Items { get; } = [.. all];
        public List<string> Calls { get; } = [];
        public DesiredDataResult CodesAnswer { get; init; } = new(DesiredDataOutcome.Saved);

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Kreft", VariableCount = Items.Count }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [.. Items],
                TotalCount = Items.Count,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });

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

        public override Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
            Guid id, Guid itemId, string? freeText, IReadOnlyList<DesiredCodeChoice> choices,
            CancellationToken cancellationToken = default)
        {
            Calls.Add("codes");
            if (CodesAnswer.Outcome == DesiredDataOutcome.Saved)
            {
                Update(itemId, i => i with { DesiredDataFreeText = freeText });
            }

            return Task.FromResult(CodesAnswer);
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

    private IRenderedComponent<VariableListView> Open(Client client, bool picker = false)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton(new CodePickerSwitch(picker));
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

    // The copy reads the ticked row before its own code save has landed, and the two writes replace each other.
    [Fact]
    public async Task Choice_WhenCodesAreBeingSavedOnTheTickedDatasamlingsOwnRow_ThenItWaitsForThem()
    {
        var own = Item(Livmorhals, "Livmorhals");
        var client = new Client(Unresolved(), own);
        var cut = Open(client);
        Tick(cut, "Livmorhals");
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        var save = new CodeSave(ListId, new VariableDatasamlingKey(Variable, Livmorhals), "");
        await cut.InvokeAsync(() => saves.Begin(save));
        cut.Render();

        Assert.Equal("true", SaveChoice(cut).GetAttribute("aria-disabled"));
        SaveChoice(cut).Click();
        Assert.Empty(client.Calls);

        await cut.InvokeAsync(() => saves.Stored(save, [Code("C53")]));
        cut.WaitForAssertion(() => Assert.False(SaveChoice(cut).HasAttribute("aria-disabled")));
        SaveChoice(cut).Click();
        cut.WaitForAssertion(() => Assert.Contains("remove", client.Calls));
    }

    // With the picker off the reader has no way to remove a code, so the sentence that tells them to is wrong.
    [Theory]
    [InlineData(1, null)]
    [InlineData(null, 200)]
    public void Choice_WhenTheCodePickerIsOffAndTheApiRefusesTheCopiedCodes_ThenNoCodeIsToldToBeRemoved(int? invalidIndex, int? maxSelections)
    {
        var client = new Client(Unresolved() with { DesiredDataCodes = [Code("C50"), Code("C61")] })
        {
            CodesAnswer = new(DesiredDataOutcome.Refused, MaxSelections: maxSelections, InvalidIndex: invalidIndex),
        };
        var cut = Open(client, picker: false);
        Tick(cut, "Livmorhals");

        SaveChoice(cut).Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(Picker(cut).QuerySelector("[role=alert]")!.TextContent));
        var said = Picker(cut).QuerySelector("[role=alert]")!.TextContent;
        Assert.DoesNotContain("finnes ikke i kodelisten", said);
        Assert.DoesNotContain("valg per variabel", said);
        Assert.DoesNotContain("remove", client.Calls);
        Assert.Contains(client.Items, i => i.DatasamlingId is null);
    }

    // The ticked row's own words were overwritten by the old row's, and lost.
    [Fact]
    public void Choice_WhenTheTickedDatasamlingIsInTheListWithTextAndNotes_ThenItKeepsThemBesideTheOldRows()
    {
        var own = Item(Livmorhals, "Livmorhals") with { DesiredDataFreeText = "egen tekst", Notes = "egne notater" };
        var client = new Client(Unresolved(), own);
        var cut = Open(client);
        Tick(cut, "Livmorhals");

        SaveChoice(cut).Click();

        cut.WaitForAssertion(() => Assert.Contains("remove", client.Calls));
        var kept = client.Items.Single(i => i.DatasamlingId == Livmorhals);
        Assert.Contains("egen tekst", kept.DesiredDataFreeText);
        Assert.Contains("C34", kept.DesiredDataFreeText);
        Assert.Contains("egne notater", kept.Notes);
        Assert.Contains("Spør om 2012", kept.Notes);
    }
}
