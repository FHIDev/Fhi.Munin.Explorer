using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// Choosing datasamlinger for a row that names none must carry its chosen codes to the new items; held out
/// from the fix (Fhi.Metadata-l9l2n.247) so it asserts the end state, not the calls that got there.
/// </summary>
public class DatasamlingChoiceKeepsCodesHeldOutTest : ExplorerTestContext
{
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Kreft = new("cccccccc-0000-0000-0000-000000000001");
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");
    private static readonly Guid Lungekreft = new("0c027ce6-2994-45bf-99ec-facad3d1703e");
    private static readonly Guid Livmorhals = new("4411873c-0367-4334-a7cf-8e763c8e3490");

    private static readonly DesiredCodeView CodeC34 = new() { KodeverkType = "ICD10", KodeverkReference = "icd10", Kind = DesiredCodeKinds.Code, Code = "C34" };
    private static readonly DesiredCodeView CodeC53 = new() { KodeverkType = "ICD10", KodeverkReference = "icd10", Kind = DesiredCodeKinds.Code, Code = "C53" };

    private static VariableListItem Old(string? freeText, string? notes) => new()
    {
        ItemId = Guid.NewGuid(),
        VariableId = Variable,
        VariableName = "Operasjonsdato for primærtumor",
        VariableCode = "V_KREG.S_DATOOPRPRIMAR",
        KildeId = Kreft,
        KildeName = "Kreftregisteret",
        DesiredDataFreeText = freeText,
        Notes = notes,
        DesiredDataCodes = [CodeC34, CodeC53],
        CandidateDatasamlinger =
        [
            new DatasamlingCandidate { Id = Lungekreft, Name = "Lungekreft" },
            new DatasamlingCandidate { Id = Livmorhals, Name = "Livmorhals" },
        ],
    };

    private sealed class FakeClient(VariableListItem old, DesiredDataOutcome codeOutcome) : EmptyMuninExplorerClient
    {
        public List<VariableListItem> Items { get; } = [old];
        public int CodeWriteAttempts { get; private set; }
        public List<IReadOnlyList<VariableListItem>> HeldAtRemoval { get; } = [];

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
            Items.AddRange(items.Select(i => old with
            {
                ItemId = Guid.NewGuid(),
                DatasamlingId = i.DatasamlingId,
                CandidateDatasamlinger = [],
                DesiredDataFreeText = null,
                Notes = null,
                DesiredDataCodes = [],
            }));
            return Task.FromResult(true);
        }

        public override Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            HeldAtRemoval.Add([.. Items]);
            Items.RemoveAll(i => items.Contains(VariableDatasamlingKey.Of(i)));
            return Task.FromResult(true);
        }

        public override Task<DesiredDataResult> SetMyListItemNotesAsync(
            Guid id, Guid itemId, string? text, CancellationToken cancellationToken = default)
        {
            Replace(itemId, i => i with { Notes = text });
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }

        // Free text only: the chosen codes stay, as the API's contract says.
        public override Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
            Guid id, Guid itemId, string? freeText, CancellationToken cancellationToken = default)
        {
            Replace(itemId, i => i with { DesiredDataFreeText = freeText });
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }

        public override Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
            Guid id, Guid itemId, string? freeText, IReadOnlyList<DesiredCodeChoice> choices,
            CancellationToken cancellationToken = default)
        {
            CodeWriteAttempts++;

            if (codeOutcome != DesiredDataOutcome.Saved)
            {
                return Task.FromResult(new DesiredDataResult(codeOutcome));
            }

            Replace(itemId, i => i with
            {
                DesiredDataFreeText = freeText,
                DesiredDataCodes =
                [
                    .. choices.Select(c => new DesiredCodeView
                    {
                        KodeverkType = c.KodeverkType,
                        KodeverkReference = c.KodeverkReference,
                        Kind = c.Kind,
                        Code = c.Code,
                        To = c.To,
                    }),
                ],
            });
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }

        private void Replace(Guid itemId, Func<VariableListItem, VariableListItem> change)
        {
            var at = Items.FindIndex(i => i.ItemId == itemId);

            if (at >= 0)
            {
                Items[at] = change(Items[at]);
            }
        }
    }

    private IRenderedComponent<VariableListView> Choose(FakeClient client)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));

        cut.WaitForAssertion(() => cut.FindAll("table.munin-explorer-data-list tbody tr.munin-explorer-data-list__item"));
        cut.Find("table.munin-explorer-data-list tbody tr.munin-explorer-data-list__item th[scope=row] button")
            .Click(new MouseEventArgs { Detail = 1 });

        var picker = cut.Find("[id^='munin-explorer-list-panel-'][role=region] fieldset");

        foreach (var name in new[] { "Lungekreft", "Livmorhals" })
        {
            picker.QuerySelectorAll("label.form-control")
                .Single(l => l.TextContent.Trim() == name)
                .QuerySelector("input[type=checkbox]")!
                .Change(true);
        }

        picker.QuerySelector("button")!.Click();

        // Settled: the old item is gone, or the codes were tried and the choice stopped there.
        cut.WaitForState(() => client.Items.All(i => i.DatasamlingId is not null) || client.CodeWriteAttempts > 0);
        return cut;
    }

    private static void AssertEveryNewItemHoldsTheCodes(FakeClient client)
    {
        var added = client.Items.Where(i => i.DatasamlingId is not null).ToList();

        Assert.Equal([Lungekreft, Livmorhals], added.Select(i => i.DatasamlingId!.Value).Order());
        Assert.All(added, i => Assert.Equal(["C34", "C53"], i.DesiredDataCodes.Select(c => c.Code)));
    }

    private static void AssertTheCodesWereThereBeforeTheOldItemWentAway(FakeClient client)
    {
        Assert.DoesNotContain(client.Items, i => i.DatasamlingId is null);
        var held = Assert.Single(client.HeldAtRemoval);
        Assert.All(
            held.Where(i => i.DatasamlingId is not null),
            i => Assert.Equal(["C34", "C53"], i.DesiredDataCodes.Select(c => c.Code)));
    }

    [Fact]
    public void Resolve_WhenTheRowHasCodesAndFreeText_ThenEachNewItemHoldsTheCodesAndTheTextBeforeTheOldOneGoes()
    {
        var client = new FakeClient(Old("C34", null), DesiredDataOutcome.Saved);
        Choose(client);

        AssertEveryNewItemHoldsTheCodes(client);
        Assert.All(client.Items, i => Assert.Equal("C34", i.DesiredDataFreeText));
        AssertTheCodesWereThereBeforeTheOldItemWentAway(client);
    }

    [Fact]
    public void Resolve_WhenTheRowHasCodesAndNeitherFreeTextNorNotes_ThenEachNewItemHoldsTheCodes()
    {
        var client = new FakeClient(Old(null, null), DesiredDataOutcome.Saved);
        Choose(client);

        AssertEveryNewItemHoldsTheCodes(client);
        AssertTheCodesWereThereBeforeTheOldItemWentAway(client);
    }

    [Fact]
    public void Resolve_WhenTheApiDoesNotStoreTheCodes_ThenTheOldItemStaysAndTheRowSaysSo()
    {
        var client = new FakeClient(Old("C34", "Spør om 2012"), DesiredDataOutcome.ListUnavailable);
        var cut = Choose(client);

        Assert.Contains(client.Items, i => i.DatasamlingId is null && i.DesiredDataCodes.Count == 2);
        cut.WaitForAssertion(() => Assert.False(
            string.IsNullOrWhiteSpace(cut.Find("[id^='munin-explorer-list-panel-'][role=region] fieldset p[role=alert]").TextContent)));
    }
}
