using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>Saves pressed close together, and saves to a list that is gone. (Fhi.Metadata-l9l2n.257)</summary>
public class VariableListStateFirstListTest
{
    /// <summary>A Munin that keeps lists and rows, and answers a create or a lists read only when the test says so.</summary>
    private sealed class Munin : EmptyMuninExplorerClient
    {
        public readonly Dictionary<Guid, (string Name, HashSet<VariableDatasamlingKey> Rows)> Stored = [];

        public TaskCompletionSource? HoldCreate { get; set; }

        public TaskCompletionSource? HoldLists { get; set; }

        public int Creates { get; private set; }

        public override async Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default)
        {
            if (HoldLists is { } hold)
            {
                await hold.Task.WaitAsync(cancellationToken);
            }

            return [.. Stored.Select(l => new VariableList { Id = l.Key, Name = l.Value.Name, VariableCount = l.Value.Rows.Count })];
        }

        public override async Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default)
        {
            Creates++;

            if (HoldCreate is { } hold)
            {
                await hold.Task.WaitAsync(cancellationToken);
            }

            var id = Guid.NewGuid();
            Stored[id] = (name, []);
            return new VariableList { Id = id, Name = name };
        }

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Stored.TryGetValue(id, out var list)
                ? new Page<VariableListItem>
                {
                    Items = [.. list.Rows.Select(r => new VariableListItem { VariableId = r.VariableId, DatasamlingId = r.DatasamlingId })],
                    TotalCount = list.Rows.Count,
                    PageNumber = 1,
                    Size = pageSize,
                    TotalPages = 1,
                }
                : null);

        public override Task<bool> AddItemsToMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            if (!Stored.TryGetValue(id, out var list))
            {
                return Task.FromResult(false);
            }

            list.Rows.UnionWith(items);
            return Task.FromResult(true);
        }

        public override Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            if (!Stored.TryGetValue(id, out var list))
            {
                return Task.FromResult(false);
            }

            list.Rows.ExceptWith(items);
            return Task.FromResult(true);
        }
    }

    private const string FirstName = "Min variabelliste";

    private static VariableDatasamlingKey Row() => new(Guid.NewGuid(), Guid.NewGuid());

    private static VariableListState SignedIn(Munin munin)
    {
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        return state;
    }

    [Fact]
    public async Task ToggleSaved_WhenASecondRowIsSavedWhileTheFirstListIsMade_ThenBothGoToOneList()
    {
        var munin = new Munin { HoldCreate = new() };
        var state = SignedIn(munin);
        var (one, two) = (Row(), Row());

        var first = state.ToggleSavedAsync(one, FirstName);
        var second = state.ToggleSavedAsync(two, FirstName);
        munin.HoldCreate.SetResult();

        Assert.True(await first);
        Assert.True(await second);
        Assert.Equal(1, munin.Creates);
        Assert.Equal([one, two], Assert.Single(munin.Stored).Value.Rows);
        Assert.Single(state.Lists);
    }

    [Fact]
    public async Task SaveAllItems_WhenARowIsSavedWhileTheFirstListIsMade_ThenAllGoToOneList()
    {
        var munin = new Munin { HoldCreate = new() };
        var state = SignedIn(munin);
        VariableDatasamlingKey[] rows = [Row(), Row()];
        var one = Row();

        var all = state.SaveAllItemsAsync(rows, FirstName);
        var single = state.ToggleSavedAsync(one, FirstName);
        munin.HoldCreate.SetResult();

        Assert.Equal(2, (await all)?.AddedItems?.Count);
        Assert.True(await single);
        Assert.Equal(1, munin.Creates);
        Assert.Equal([.. rows, one], Assert.Single(munin.Stored).Value.Rows);
    }

    [Fact]
    public async Task ToggleSaved_WhenTheListsAreStillBeingRead_ThenItWaitsAndSavesToTheReadersOwnList()
    {
        var munin = new Munin { HoldLists = new() };
        var mine = Guid.NewGuid();
        munin.Stored[mine] = ("Mine", []);
        var state = SignedIn(munin);
        var row = Row();

        var mount = state.EnsureActiveListAsync();
        var press = state.ToggleSavedAsync(row, FirstName);
        munin.HoldLists.SetResult();
        await mount;

        Assert.True(await press);
        Assert.Equal(0, munin.Creates);
        Assert.Equal([row], munin.Stored[mine].Rows);
    }

    [Fact]
    public async Task ToggleSaved_WhenMakingTheFirstListFails_ThenTheWaitingSaveFailsTooAndTheNextPressMakesIt()
    {
        var munin = new Munin { HoldCreate = new() };
        var state = SignedIn(munin);

        var first = state.ToggleSavedAsync(Row(), FirstName);
        var second = state.ToggleSavedAsync(Row(), FirstName);
        munin.HoldCreate.SetException(new HttpRequestException("nede"));

        await Assert.ThrowsAsync<HttpRequestException>(() => first);
        await Assert.ThrowsAsync<HttpRequestException>(() => second);
        Assert.Equal(1, munin.Creates);

        munin.HoldCreate = null;

        Assert.True(await state.ToggleSavedAsync(Row(), FirstName));
        Assert.Single(munin.Stored);
    }

    [Fact]
    public async Task ToggleSaved_WhenTheOneMakingTheListGoesAway_ThenTheWaitingSaveMakesIt()
    {
        var munin = new Munin { HoldCreate = new() };
        var state = SignedIn(munin);
        using var leaving = new CancellationTokenSource();
        var row = Row();

        var first = state.ToggleSavedAsync(Row(), FirstName, leaving.Token);
        var second = state.ToggleSavedAsync(row, FirstName);
        munin.HoldCreate = null;
        await leaving.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.True(await second);
        Assert.Equal([row], Assert.Single(munin.Stored).Value.Rows);
    }

    [Fact]
    public async Task ToggleSaved_WhenTheActiveListWasDeletedElsewhere_ThenItLeavesTheListsAndTheNextPressSavesToAnother()
    {
        var munin = new Munin();
        var (gone, left) = (Guid.NewGuid(), Guid.NewGuid());
        munin.Stored[gone] = ("Borte", []);
        munin.Stored[left] = ("Igjen", []);
        var state = SignedIn(munin);
        await state.EnsureActiveListAsync();
        await state.SetActiveListAsync(gone);
        munin.Stored.Remove(gone);
        var row = Row();

        Assert.False(await state.ToggleSavedAsync(row, FirstName));
        Assert.Equal([left], state.Lists.Select(l => l.Id));

        Assert.True(await state.ToggleSavedAsync(row, FirstName));
        Assert.Equal([row], munin.Stored[left].Rows);
    }

    [Fact]
    public async Task SaveAllItems_WhenTheActiveListWasDeletedElsewhere_ThenItLeavesTheLists()
    {
        var munin = new Munin();
        var gone = Guid.NewGuid();
        munin.Stored[gone] = ("Borte", []);
        var state = SignedIn(munin);
        await state.EnsureActiveListAsync();
        munin.Stored.Remove(gone);

        Assert.Null(await state.SaveAllItemsAsync([Row()], FirstName));
        Assert.Empty(state.Lists);
        Assert.Null(state.ActiveListId);
    }
}
