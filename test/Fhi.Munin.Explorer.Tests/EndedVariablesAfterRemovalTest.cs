using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// With ended variables counted apart, a list's count and mark after a removal are Munin's, not the first read's.
public sealed class EndedVariablesAfterRemovalTest : ExplorerTestContext
{
    private static readonly Guid Mine = Guid.NewGuid();

    private sealed class RemovalClient : EmptyMuninExplorerClient
    {
        private readonly List<VariableListItem> _rows = [.. Enumerable.Range(0, 5).Select(_ => Row())];
        private int _ended = 2;

        public Guid FirstId => _rows[0].VariableId;

        private static VariableListItem Row() => new()
        {
            VariableId = Guid.NewGuid(),
            AddedAt = DateTimeOffset.UtcNow,
            VariableName = "Alder",
            VariableCode = "V_ALDER",
            KildeId = Guid.NewGuid(),
            KildeName = "Kilde",
            DataType = "2",
        };

        // Munin answers its own counts: the removed row was an ended one, so stored and ended both fall by one.
        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
            [
                new VariableList
                {
                    Id = Mine, Name = "Mine", VariableCount = _rows.Count, EndedVariableCount = _ended, HasEndedVariables = _ended > 0,
                },
                new VariableList { Id = Guid.NewGuid(), Name = "Andre", VariableCount = 4, HasEndedVariables = false, EndedVariableCount = 0 },
            ]);

        public override Task<bool> RemoveVariablesFromMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default)
        {
            _rows.RemoveAll(r => variableIds.Contains(r.VariableId));
            _ended--;
            return Task.FromResult(true);
        }

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [.. _rows],
                TotalCount = _rows.Count,
                PageNumber = page,
                Size = pageSize,
                TotalPages = 1,
            });
    }

    private static string Picker(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("option").Single(o => o.TextContent.Trim().StartsWith("Mine (", StringComparison.Ordinal)).TextContent.Trim();

    [Fact]
    public async Task VariableListView_WhenAnEndedVariableIsRemoved_ThenTheCountAndTheMarkMatchWhatMuninAnswersNow()
    {
        var client = new RemovalClient();
        Services.AddSingleton(new EndedVariablesSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        cut.WaitForAssertion(() => Assert.Equal("Mine (3 variabler) – Utgåtte variabler", Picker(cut)));
        var state = Services.GetRequiredService<VariableListState>();
        cut.WaitForAssertion(() => Assert.Equal(5, state.ActiveListCounts?.Variables));

        await cut.InvokeAsync(() => state.RemoveVariablesAsync(Mine, [client.FirstId]));

        cut.WaitForAssertion(() => Assert.Equal("Mine (3 variabler) – Utgåtte variabler", Picker(cut)));
        Assert.StartsWith("3 variabler", cut.Find("p.caption").TextContent, StringComparison.Ordinal);
    }
}
