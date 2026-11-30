using System.Text.RegularExpressions;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;

namespace Fhi.Munin.Explorer.Tests;

// The state's writes and Changed land on the renderer's dispatcher, where every render reads them (Fhi.Metadata-emsc0.3.28).
public class VariableListStateDispatcherTest : ExplorerTestContext
{
    [Fact]
    public async Task SyncBrowserList_WhenTheBrowserAnswersOnAPoolThread_ThenPublishesOnTheDispatcher()
    {
        var store = new GatedStore(new FakeBrowserList());
        var state = new VariableListState(new GatedListsClient());
        state.OfferBrowserList(store);
        var raisedOnDispatcher = new List<bool>();
        state.Changed += _ => raisedOnDispatcher.Add(Renderer.Dispatcher.CheckAccess());

        // The call suspends on the pending answer before the pool thread completes it.
        var call = await Renderer.Dispatcher.InvokeAsync(() => Task.FromResult(state.SyncBrowserListAsync()));
        var answer = await new FakeBrowserList().CountAsync();
        await Task.Run(() => store.Count.SetResult(answer));
        await call;

        Assert.True(state.BrowserListRead);
        Assert.NotEmpty(raisedOnDispatcher);
        Assert.All(raisedOnDispatcher, Assert.True);
    }

    [Fact]
    public async Task EnsureLoaded_WhenMuninAnswersOnAPoolThread_ThenPublishesOnTheDispatcher()
    {
        var client = new GatedListsClient();
        var state = new VariableListState(client);
        var raisedOnDispatcher = new List<bool>();
        await Renderer.Dispatcher.InvokeAsync(() => state.SetAuthenticated(true));
        state.Changed += _ => raisedOnDispatcher.Add(Renderer.Dispatcher.CheckAccess());

        var call = await Renderer.Dispatcher.InvokeAsync(() => Task.FromResult(state.EnsureLoadedAsync()));
        await Task.Run(() => client.Lists.SetResult([]));
        await call;

        Assert.True(state.HasLoaded);
        Assert.NotEmpty(raisedOnDispatcher);
        Assert.All(raisedOnDispatcher, Assert.True);
    }

    // The two tests above reach two of the class's awaits; this keeps the rest from leaving the dispatcher.
    [Fact]
    public void ConfigureAwait_WhenSearchedForInVariableListState_ThenItIsNeverCalled()
    {
        var files = Directory.EnumerateFiles(Repo.In("src", "Fhi.Munin.Explorer", "State"), "VariableListState*.cs").ToList();
        var offenders = files
            .Where(file => LeavesTheContext().IsMatch(File.ReadAllText(file)))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Equal(4, files.Count);
        Assert.Empty(offenders);
    }

    private static Regex LeavesTheContext() => new(@"\.\s*ConfigureAwait\s*\(|\bTask\.Run\s*\(|\.\s*ContinueWith\s*\(");

    // No RunContinuationsAsynchronously: a continuation with no context runs inside SetResult, on the pool thread.
    private static TaskCompletionSource<T> Gate<T>() => new(TaskCreationOptions.None);

    private sealed class GatedListsClient : EmptyMuninExplorerClient
    {
        public TaskCompletionSource<IReadOnlyList<VariableList>> Lists { get; } = Gate<IReadOnlyList<VariableList>>();

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Lists.Task;
    }

    // Only the count waits on the test; a sync of an empty list asks for nothing else.
    private sealed class GatedStore(FakeBrowserList inner) : IBrowserListStore
    {
        public TaskCompletionSource<BrowserListStatus?> Count { get; } = Gate<BrowserListStatus?>();

        public bool Refused => inner.Refused;

        public bool Loaded => inner.Loaded;

        public Task<BrowserListStatus?> CountAsync() => Count.Task;

        public Task<BrowserListStatus?> AddAsync(VariableListItem row, int max) => inner.AddAsync(row, max);

        public Task<BrowserListStatus?> RemoveAsync(VariableDatasamlingKey key) => inner.RemoveAsync(key);

        public Task<BrowserListStatus?> ClearAsync() => inner.ClearAsync();

        public Task<BrowserListStatus?> RemoveKeysAsync(IReadOnlyCollection<VariableDatasamlingKey> keys) =>
            inner.RemoveKeysAsync(keys);

        public Task<IReadOnlyList<VariableDatasamlingKey>?> KeysAsync(int offset, int count) => inner.KeysAsync(offset, count);

        public Task<IReadOnlyList<BrowserRow>?> PageAsync(int offset, int count) => inner.PageAsync(offset, count);

        public Task<bool> WatchAsync(Func<Task> changedElsewhere) => inner.WatchAsync(changedElsewhere);

        public Task<BrowserCarryClaim?> ClaimCarryOverAsync(TimeSpan lifetime, TimeSpan settle) =>
            inner.ClaimCarryOverAsync(lifetime, settle);

        public Task ReleaseCarryOverAsync(string token) => inner.ReleaseCarryOverAsync(token);
    }
}
