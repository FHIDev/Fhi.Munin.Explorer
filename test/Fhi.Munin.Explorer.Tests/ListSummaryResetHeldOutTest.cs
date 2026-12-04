using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;

namespace Fhi.Munin.Explorer.Tests;

public sealed class ListSummaryResetHeldOutTest
{
    private sealed class TwoListsClient(Guid first, Guid second) : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
            [
                Make(first, "A"),
                Make(second, "B"),
            ]);

        private static VariableList Make(Guid id, string name) => new()
        {
            Id = id,
            Name = name,
            HasEndedVariables = true,
            EndedVariableCount = 1,
            KildeCodes = ["K_A"],
        };

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [],
                TotalCount = 0,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });

        public override Task<bool> AddVariablesToMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }

    // A write changes what any list holds, not only the active one; deleting this lets a stale summary through.
    [Fact]
    public async Task AddVariablesAsync_WhenTheListIsNotTheActiveOne_ThenItsSummaryFieldsReadAsUnknown()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var state = new VariableListState(new TwoListsClient(first, second));
        state.SetAuthenticated(true);
        await state.EnsureLoadedAsync();
        await state.EnsureActiveListAsync();

        var other = state.Lists.Single(l => l.Id != state.ActiveListId);

        var accepted = await state.AddVariablesAsync(other.Id, [Guid.NewGuid()]);

        Assert.True(accepted);
        var after = state.Lists.Single(l => l.Id == other.Id);
        Assert.Null(after.HasEndedVariables);
        Assert.Null(after.EndedVariableCount);
        Assert.Empty(after.KildeCodes);
    }
}
