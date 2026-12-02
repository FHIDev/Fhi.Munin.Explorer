using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Tests;

// Renders that overlap one pending import all see the same fetch fail, and that is one refusal, not several.
// One failed fetch must not use up the tries: a later render still asks and turns the press watch on.
public class VariableListViewPressWatchOverlapHeldOutTest : ExplorerTestContext
{
    // A ceiling, not a delay: each wait returns as soon as its state holds, and a busy CI runner can be slow to get there.
    private static readonly TimeSpan Ceiling = TimeSpan.FromSeconds(30);

    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");

    private sealed class OneListClient : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
                [new VariableList { Id = ListId, Name = "Mine hjertevariabler", VariableCount = 0 }]);
    }

    private sealed class PendingThenFailsJsRuntime(IJSObjectReference module) : IJSRuntime
    {
        private readonly TaskCompletionSource<IJSObjectReference> _pending =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _imports;
        private int _held;
        private int _failed;
        private int _settled;

        internal int Imports => Volatile.Read(ref _imports);

        internal int Settled => Volatile.Read(ref _settled);

        internal int Held => Volatile.Read(ref _held);

        internal void FailAllPending()
        {
            Volatile.Write(ref _failed, 1);
            _pending.TrySetException(new JSException("Failed to fetch dynamically imported module"));
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier != "import")
            {
                return ValueTask.FromResult(default(TValue)!);
            }

            Interlocked.Increment(ref _imports);

            if (Volatile.Read(ref _failed) == 1)
            {
                return ValueTask.FromResult((TValue)(object)module);
            }

            Interlocked.Increment(ref _held);

            return new ValueTask<TValue>(Convert<TValue>(_pending.Task));
        }

        private async Task<TValue> Convert<TValue>(Task<IJSObjectReference> pending)
        {
            try
            {
                return (TValue)(object)await pending;
            }
            finally
            {
                Interlocked.Increment(ref _settled);
            }
        }
    }

    // Polls, since WaitForAssertion checks again only on a render and these calls can land after the last one.
    private static void WaitUntil(Func<bool> condition, string what) =>
        Assert.True(SpinWait.SpinUntil(condition, Ceiling), $"timed out waiting for {what}");

    public static TheoryData<int> Runs() => [.. Enumerable.Range(0, 1000)];

    [Theory]
    [MemberData(nameof(Runs))]
    public void VariableListView_WhenRendersOverlapOneFailedImport_ThenALaterRenderWatchesPresses(int run)
    {
        _ = run;
        var module = new RecordingModule();
        var js = new PendingThenFailsJsRuntime(module);
        Services.AddSingleton<IJSRuntime>(js);
        Services.AddSingleton<IMuninExplorerClient>(new OneListClient());
        Services.AddScoped<VariableListState>();

        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        WaitUntil(() => js.Imports >= 1, "the first import");

        for (var i = 0; i < 5; i++)
        {
            cut.Render();
        }

        WaitUntil(() => js.Imports >= 2, "the second import");
        js.FailAllPending();

        WaitUntil(() => js.Held == js.Settled, "every held import to fail");

        // A render that lands while the refusal is still on its way to the component is skipped and owed an ask,
        // so the outcome does not hang on when these renders land.
        for (var i = 0; i < 3; i++)
        {
            cut.Render();
        }

        WaitUntil(() => module.Calls.Any(c => c.Identifier == "watchPresses"), "a later render to watch the presses");
    }
}
