using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>A save that joined another save's read of the list's rows is not cancelled with that save.</summary>
public class VariableListStateSharedReadCancelledTest
{
    /// <summary>A Munin whose first read of the rows waits for its caller's token, and says when it started.</summary>
    private sealed class Munin : EmptyMuninExplorerClient
    {
        private int _rowReads;

        public readonly Dictionary<Guid, (string Name, HashSet<VariableDatasamlingKey> Rows)> Stored = [];

        public TaskCompletionSource FirstRowReadStarted { get; } = Held();

        public TaskCompletionSource ReleaseFirstRowRead { get; } = Held();

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
                [.. Stored.Select(l => new VariableList { Id = l.Key, Name = l.Value.Name, VariableCount = l.Value.Rows.Count })]);

        public override Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default)
        {
            var id = Guid.NewGuid();
            Stored[id] = (name, []);
            return Task.FromResult(new VariableList { Id = id, Name = name });
        }

        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            if (++_rowReads == 1)
            {
                FirstRowReadStarted.SetResult();
                await ReleaseFirstRowRead.Task.WaitAsync(cancellationToken);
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

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static TaskCompletionSource Held() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static VariableDatasamlingKey Row() => new(Guid.NewGuid(), Guid.NewGuid());

    // As a circuit runs it: one thing at a time, and a limit so a wait that never ends fails instead of hanging.
    private static Task OnCircuit(Func<Task> test) =>
        Dispatcher.CreateDefault().InvokeAsync(test).WaitAsync(TimeSpan.FromSeconds(30));

    private static async Task RunAsync(Munin munin)
    {
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        var (one, two) = (Row(), Row());
        using var cancel = new CancellationTokenSource();

        var first = state.ToggleSavedAsync(one, "Min variabelliste", cancel.Token);
        await munin.FirstRowReadStarted.Task.WaitAsync(Limit);
        var second = state.ToggleSavedAsync(two, "Min variabelliste");

        cancel.Cancel();
        munin.ReleaseFirstRowRead.SetResult();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(Limit));
        Assert.True(await second.WaitAsync(Limit));
        Assert.Contains(two, Assert.Single(munin.Stored).Value.Rows);
    }

    [Fact]
    public Task ToggleSavedAsync_WhenTheFirstSaveIsCancelledDuringTheSharedRead_ThenTheSecondSaveIsWritten() => OnCircuit(async () =>
    {
        var munin = new Munin();
        munin.Stored[Guid.NewGuid()] = ("Min liste", []);

        await RunAsync(munin);
    });

    [Fact]
    public Task ToggleSavedAsync_WhenTheFirstSaveMadeTheListAndIsCancelledDuringItsRead_ThenTheSecondSaveIsWritten() => OnCircuit(async () =>
    {
        await RunAsync(new Munin());
    });
}
