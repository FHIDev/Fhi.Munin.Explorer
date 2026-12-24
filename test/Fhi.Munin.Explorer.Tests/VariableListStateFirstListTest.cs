using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>Saves pressed close together, or before the lists are read, make one list at most. (Fhi.Metadata-l9l2n.257)</summary>
public class VariableListStateFirstListTest
{
    /// <summary>A Munin that keeps lists and rows, and answers a create or a read only when the test says so.</summary>
    private sealed class Munin : EmptyMuninExplorerClient
    {
        public readonly Dictionary<Guid, (string Name, HashSet<VariableDatasamlingKey> Rows)> Stored = [];

        public TaskCompletionSource? HoldCreate { get; set; }

        public TaskCompletionSource? HoldLists { get; set; }

        public TaskCompletionSource? HoldRows { get; set; }

        public TaskCompletionSource RowsAsked { get; } = Held();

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

        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            RowsAsked.TrySetResult();

            if (HoldRows is { } hold)
            {
                await hold.Task.WaitAsync(cancellationToken);
            }

            return Stored.TryGetValue(id, out var list)
                ? new Page<VariableListItem>
                {
                    Items = [.. list.Rows.Select(r => new VariableListItem { VariableId = r.VariableId, DatasamlingId = r.DatasamlingId })],
                    TotalCount = list.Rows.Count,
                    PageNumber = 1,
                    Size = pageSize,
                    TotalPages = 1,
                }
                : null;
        }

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
    }

    private const string FirstName = "Min variabelliste";

    private static VariableDatasamlingKey Row() => new(Guid.NewGuid(), Guid.NewGuid());

    private static TaskCompletionSource Held() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static VariableListState SignedIn(Munin munin)
    {
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        return state;
    }

    // As a circuit runs it: one thing at a time. The limit makes a save that waits for ever fail here, not hang the run.
    private static Task OnCircuit(Func<Task> test) =>
        Dispatcher.CreateDefault().InvokeAsync(test).WaitAsync(TimeSpan.FromSeconds(30));

    private static void AssertRows(IEnumerable<VariableDatasamlingKey> expected, Munin munin) =>
        Assert.Equal(expected.ToHashSet(), Assert.Single(munin.Stored).Value.Rows);

    [Fact]
    public Task ToggleSavedAsync_WhenASecondRowIsSavedWhileTheFirstListIsMade_ThenBothGoToOneList() => OnCircuit(async () =>
    {
        var munin = new Munin { HoldCreate = Held() };
        var state = SignedIn(munin);
        var (one, two) = (Row(), Row());

        var first = state.ToggleSavedAsync(one, FirstName);
        var second = state.ToggleSavedAsync(two, FirstName);
        munin.HoldCreate.SetResult();

        Assert.True(await first);
        Assert.True(await second);
        Assert.Equal(1, munin.Creates);
        AssertRows([one, two], munin);
        Assert.Single(state.Lists);
    });

    [Fact]
    public Task SaveAllItemsAsync_WhenARowIsSavedWhileTheFirstListIsMade_ThenAllGoToOneList() => OnCircuit(async () =>
    {
        var munin = new Munin { HoldCreate = Held() };
        var state = SignedIn(munin);
        VariableDatasamlingKey[] rows = [Row(), Row()];
        var one = Row();

        var all = state.SaveAllItemsAsync(rows, FirstName);
        var single = state.ToggleSavedAsync(one, FirstName);
        munin.HoldCreate.SetResult();

        Assert.Equal(2, (await all)?.AddedItems?.Count);
        Assert.True(await single);
        Assert.Equal(1, munin.Creates);
        AssertRows([.. rows, one], munin);
    });

    [Fact]
    public Task ToggleSavedAsync_WhenMakingTheFirstListFails_ThenTheWaitingSaveFailsTooAndTheNextPressMakesIt() => OnCircuit(async () =>
    {
        var munin = new Munin { HoldCreate = Held() };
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
    });

    [Fact]
    public Task ToggleSavedAsync_WhenTheNewListsRowsCannotBeRead_ThenTheRowIsSavedAllTheSame() => OnCircuit(async () =>
    {
        var munin = new Munin { HoldRows = Held() };
        munin.HoldRows.SetException(new HttpRequestException("nede"));
        var state = SignedIn(munin);
        var row = Row();

        Assert.True(await state.ToggleSavedAsync(row, FirstName));
        AssertRows([row], munin);
    });

    [Fact]
    public Task ToggleSavedAsync_WhenTheOneMakingTheListGivesUp_ThenTheWaitingSavesMakeOneList() => OnCircuit(async () =>
    {
        var munin = new Munin { HoldCreate = Held() };
        var state = SignedIn(munin);
        using var leaving = new CancellationTokenSource();
        var (one, two) = (Row(), Row());

        var first = state.ToggleSavedAsync(Row(), FirstName, leaving.Token);
        var second = state.ToggleSavedAsync(one, FirstName);
        var third = state.ToggleSavedAsync(two, FirstName);
        var next = munin.HoldCreate = Held();
        await leaving.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        next.SetResult();

        Assert.True(await second);
        Assert.True(await third);
        AssertRows([one, two], munin);
    });

    // One save waits for the create, the other for the new list's rows; the one they wait for gives up during the rows.
    [Fact]
    public Task ToggleSavedAsync_WhenTheOneMakingTheListGivesUpAfterItIsMade_ThenTheWaitingSavesGoToIt() => OnCircuit(async () =>
    {
        var munin = new Munin { HoldCreate = Held(), HoldRows = Held() };
        var state = SignedIn(munin);
        using var leaving = new CancellationTokenSource();
        var (one, two) = (Row(), Row());

        var first = state.ToggleSavedAsync(Row(), FirstName, leaving.Token);
        var second = state.ToggleSavedAsync(one, FirstName);
        munin.HoldCreate.SetResult();
        await munin.RowsAsked.Task;
        var third = state.ToggleSavedAsync(two, FirstName);
        munin.HoldRows = null;
        await leaving.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.True(await second);
        Assert.True(await third);
        Assert.Equal(1, munin.Creates);
        AssertRows([one, two], munin);
    });

    [Fact]
    public Task ToggleSavedAsync_WhenAnotherReaderSignsInWhileAListIsMade_ThenTheirSaveDoesNotWaitForIt() => OnCircuit(async () =>
    {
        var munin = new Munin { HoldCreate = Held() };
        var state = SignedIn(munin);
        var before = state.ToggleSavedAsync(Row(), FirstName);
        var held = munin.HoldCreate;
        munin.HoldCreate = null;

        state.SetAuthenticated(false);
        state.SetAuthenticated(true);
        var row = Row();

        Assert.True(await state.ToggleSavedAsync(row, FirstName));
        AssertRows([row], munin);

        held.SetResult();
        Assert.False(await before);
        Assert.Single(state.Lists);
    });

    [Fact]
    public Task ToggleSavedAsync_WhenTheListsAreStillBeingRead_ThenItWaitsAndSavesToTheReadersOwnList() => OnCircuit(async () =>
    {
        var munin = new Munin { HoldLists = Held() };
        munin.Stored[Guid.NewGuid()] = ("Mine", []);
        var state = SignedIn(munin);
        var row = Row();

        var mount = state.EnsureActiveListAsync();
        var press = state.ToggleSavedAsync(row, FirstName);
        munin.HoldLists.SetResult();
        await mount;

        Assert.True(await press);
        Assert.Equal(0, munin.Creates);
        AssertRows([row], munin);
    });

    [Fact]
    public Task ToggleSavedAsync_WhenTheListsReadItWaitsForFails_ThenItFailsAndTheNextPressSavesToTheReadersOwnList() => OnCircuit(async () =>
    {
        var munin = new Munin { HoldLists = Held() };
        munin.Stored[Guid.NewGuid()] = ("Mine", []);
        var state = SignedIn(munin);
        var row = Row();

        var mount = state.EnsureActiveListAsync();
        var press = state.ToggleSavedAsync(row, FirstName);
        munin.HoldLists.SetException(new HttpRequestException("nede"));

        await Assert.ThrowsAsync<HttpRequestException>(() => mount);
        await Assert.ThrowsAsync<HttpRequestException>(() => press);
        Assert.Equal(0, munin.Creates);

        munin.HoldLists = null;

        Assert.True(await state.ToggleSavedAsync(row, FirstName));
        AssertRows([row], munin);
    });

    [Fact]
    public Task ToggleSavedAsync_WhenTheListsReadIsGivenUp_ThenEveryWaitingSaveGoesToTheReadersOwnList() => OnCircuit(async () =>
    {
        var munin = new Munin { HoldLists = Held() };
        munin.Stored[Guid.NewGuid()] = ("Mine", []);
        var state = SignedIn(munin);
        using var leaving = new CancellationTokenSource();
        var (one, two) = (Row(), Row());

        var mount = state.EnsureActiveListAsync(leaving.Token);
        var first = state.ToggleSavedAsync(one, FirstName);
        var second = state.ToggleSavedAsync(two, FirstName);
        var next = munin.HoldLists = Held();
        await leaving.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => mount);
        next.SetResult();

        Assert.True(await first);
        Assert.True(await second);
        Assert.Equal(0, munin.Creates);
        AssertRows([one, two], munin);
    });

    [Fact]
    public Task EnsureActiveListAsync_WhenAListIsChosenWhileTheListsAreRead_ThenItStaysChosen() => OnCircuit(async () =>
    {
        var munin = new Munin { HoldLists = Held() };
        var chosen = Guid.NewGuid();
        munin.Stored[Guid.NewGuid()] = ("Den første", []);
        munin.Stored[chosen] = ("Den valgte", []);
        var state = SignedIn(munin);
        var row = Row();

        var mount = state.EnsureActiveListAsync();
        await state.SetActiveListAsync(chosen);
        munin.HoldLists.SetResult();
        await mount;

        Assert.Equal(chosen, state.ActiveListId);
        Assert.True(await state.ToggleSavedAsync(row, FirstName));
        Assert.Equal([row], munin.Stored[chosen].Rows);
    });
}
