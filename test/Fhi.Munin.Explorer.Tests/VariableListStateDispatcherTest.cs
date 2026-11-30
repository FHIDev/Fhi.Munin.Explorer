using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Xunit;

namespace Fhi.Munin.Explorer.Tests;

// The state's writes and Changed land on the renderer's dispatcher, where every render reads them (Fhi.Metadata-emsc0.3.28).
public class VariableListStateDispatcherTest : ExplorerTestContext
{
    [Fact]
    public async Task SyncBrowserList_WhenTheBrowserAnswersOnAPoolThread_ThenPublishesOnTheDispatcher()
    {
        var state = new VariableListState(new ListsClient());
        state.OfferBrowserList(new OffThreadStore(new FakeBrowserList()));
        var raisedOnDispatcher = new List<bool>();
        state.Changed += _ => raisedOnDispatcher.Add(Renderer.Dispatcher.CheckAccess());

        await Renderer.Dispatcher.InvokeAsync(() => state.SyncBrowserListAsync());

        Assert.True(state.BrowserListRead);
        Assert.NotEmpty(raisedOnDispatcher);
        Assert.All(raisedOnDispatcher, Assert.True);
    }

    [Fact]
    public async Task EnsureLoaded_WhenMuninAnswersOnAPoolThread_ThenPublishesOnTheDispatcher()
    {
        var state = new VariableListState(new ListsClient());
        var raisedOnDispatcher = new List<bool>();
        await Renderer.Dispatcher.InvokeAsync(() => state.SetAuthenticated(true));
        state.Changed += _ => raisedOnDispatcher.Add(Renderer.Dispatcher.CheckAccess());

        await Renderer.Dispatcher.InvokeAsync(() => state.EnsureLoadedAsync());

        Assert.True(state.HasLoaded);
        Assert.NotEmpty(raisedOnDispatcher);
        Assert.All(raisedOnDispatcher, Assert.True);
    }

    // The two tests above reach two of the class's awaits; this keeps the rest from leaving the dispatcher.
    [Fact]
    public void VariableListState_WhenReadAsSource_ThenNoAwaitLeavesTheDispatcher()
    {
        var offenders = Directory.EnumerateFiles(Repo.In("src", "Fhi.Munin.Explorer", "State"), "VariableListState*.cs")
            .Where(file => File.ReadAllText(file).Contains("ConfigureAwait(false)", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(offenders);
    }

    // Munin's answer arrives on a pool thread, as HttpClient's does.
    private sealed class ListsClient : EmptyMuninExplorerClient
    {
        public override async Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            await Task.Run<IReadOnlyList<VariableList>>(() => [], cancellationToken).ConfigureAwait(false);
    }

    // Every answer completes on a pool thread, as a JS interop answer on Blazor Server does.
    private sealed class OffThreadStore(FakeBrowserList inner) : IBrowserListStore
    {
        public bool Refused => inner.Refused;

        private static async Task<T> Off<T>(Func<Task<T>> call) => await Task.Run(call).ConfigureAwait(false);

        public Task<BrowserListStatus?> CountAsync() => Off(inner.CountAsync);

        public Task<BrowserListStatus?> AddAsync(VariableListItem row, int max) => Off(() => inner.AddAsync(row, max));

        public Task<BrowserListStatus?> RemoveAsync(VariableDatasamlingKey key) => Off(() => inner.RemoveAsync(key));

        public Task<BrowserListStatus?> ClearAsync() => Off(inner.ClearAsync);

        public Task<BrowserListStatus?> RemoveKeysAsync(IReadOnlyCollection<VariableDatasamlingKey> keys) =>
            Off(() => inner.RemoveKeysAsync(keys));

        public Task<IReadOnlyList<VariableDatasamlingKey>?> KeysAsync(int offset, int count) =>
            Off(() => inner.KeysAsync(offset, count));

        public Task<IReadOnlyList<BrowserRow>?> PageAsync(int offset, int count) => Off(() => inner.PageAsync(offset, count));

        public Task<bool> WatchAsync(Func<Task> changedElsewhere) => Off(() => inner.WatchAsync(changedElsewhere));

        public Task<BrowserCarryClaim?> ClaimCarryOverAsync(TimeSpan lifetime, TimeSpan settle) =>
            Off(() => inner.ClaimCarryOverAsync(lifetime, settle));

        public async Task ReleaseCarryOverAsync(string token) =>
            await Task.Run(() => inner.ReleaseCarryOverAsync(token)).ConfigureAwait(false);
    }
}
