using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Tests;

// A host that serves no module is asked a few times, then left alone: the signed-in list's watches must not import again every render (Fhi.Metadata-emsc0.3.27).
public class VariableListViewPressWatchTest : ExplorerTestContext
{
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");

    private sealed class OneListClient : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
                [new VariableList { Id = ListId, Name = "Mine hjertevariabler", VariableCount = 0 }]);

        // An empty page and not null: null is a list that is gone, and leaving it asks the module about focus as well.
        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem> { Items = [], PageNumber = page, Size = pageSize });
    }

    [Fact]
    public void VariableListView_WhenTheHostKeepsRefusingTheModule_ThenEachWatchStopsAskingAfterItsLastTry()
    {
        var (cut, runtime) = RenderSignedIn(new JSException("404"));

        for (var render = 0; render < ExplorerInterop.RefusalsBeforeGivingUp + 2; render++)
        {
            cut.Render();
        }

        // The press watch and the fold watch import apart, so each may be refused this often.
        Assert.Equal(2 * ExplorerInterop.RefusalsBeforeGivingUp, runtime.Imports);
    }

    [Fact]
    public void VariableListView_WhenTheImportFailedTheWayAReconnectDoes_ThenALaterRenderOfTheListsWatchesAsksAgain()
    {
        var (cut, runtime) = RenderSignedIn(new JSDisconnectedException("the circuit is reconnecting"));
        var asked = runtime.Imports;

        cut.Render();

        cut.WaitForAssertion(() => Assert.True(runtime.Imports > asked));
    }

    [Fact]
    public async Task VariableListView_WhenAPressAskFailsAfterARenderItAnsweredFor_ThenTheViewAsksAgainByItself()
    {
        var module = new RecordingModule();
        var runtime = new HeldImportsJsRuntime(module);
        Services.AddSingleton<IJSRuntime>(runtime);
        Services.AddSingleton<IMuninExplorerClient>(new OneListClient());
        Services.AddScoped<VariableListState>();

        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.Contains("Mine hjertevariabler", cut.Markup, StringComparison.Ordinal));
        cut.Render();

        // The press ask holds the first import and the fold ask the second; the renders between were skipped.
        cut.WaitForAssertion(() => Assert.Equal(2, runtime.Imports));
        runtime.Answer(1);
        Assert.True(await module.ReachedAsync("watchFolds"));
        runtime.Fail(0);

        Assert.True(await module.ReachedAsync("watchPresses"));
    }

    private sealed class HeldImportsJsRuntime(IJSObjectReference module) : IJSRuntime
    {
        private readonly Lock _gate = new();
        private readonly List<TaskCompletionSource<IJSObjectReference>> _held = [];

        internal int Imports
        {
            get
            {
                lock (_gate)
                {
                    return _held.Count;
                }
            }
        }

        internal void Answer(int import) => Held(import).TrySetResult(module);

        internal void Fail(int import) => Held(import).TrySetException(new JSException("Failed to fetch"));

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier != "import")
            {
                return ValueTask.FromResult(default(TValue)!);
            }

            var held = new TaskCompletionSource<IJSObjectReference>(TaskCreationOptions.RunContinuationsAsynchronously);

            lock (_gate)
            {
                // Two asks are held for the test to answer; any later one is answered at once.
                if (_held.Count >= 2)
                {
                    return ValueTask.FromResult((TValue)module);
                }

                _held.Add(held);
            }

            return new ValueTask<TValue>(Answered<TValue>(held.Task));
        }

        private TaskCompletionSource<IJSObjectReference> Held(int import)
        {
            lock (_gate)
            {
                return _held[import];
            }
        }

        private static async Task<TValue> Answered<TValue>(Task<IJSObjectReference> held) => (TValue)await held;
    }

    private (IRenderedComponent<VariableListView> Cut, RefusingJsRuntime Runtime) RenderSignedIn(Exception thrown)
    {
        var runtime = new RefusingJsRuntime(thrown);
        Services.AddSingleton<IJSRuntime>(runtime);
        Services.AddSingleton<IMuninExplorerClient>(new OneListClient());
        Services.AddScoped<VariableListState>();

        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.Contains("Mine hjertevariabler", cut.Markup, StringComparison.Ordinal));
        cut.WaitForAssertion(() => Assert.True(runtime.Imports > 0));

        return (cut, runtime);
    }
}
