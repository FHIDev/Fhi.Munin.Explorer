using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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

        internal System.Collections.Concurrent.ConcurrentQueue<string> Trace { get; } = new();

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
            Trace.Enqueue($"import#{Volatile.Read(ref _imports)} t{Environment.CurrentManagedThreadId} ctx={SynchronizationContext.Current?.GetType().Name ?? "null"} failed={Volatile.Read(ref _failed)}");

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
                Trace.Enqueue($"settled t{Environment.CurrentManagedThreadId} ctx={SynchronizationContext.Current?.GetType().Name ?? "null"}");
            }
        }
    }

    public static TheoryData<int> Runs()
    {
        var d = new TheoryData<int>();
        for (var i = 0; i < 200; i++)
        {
            d.Add(i);
        }

        return d;
    }

    private static string Fields(object component)
    {
        string[] names = ["_watchingPresses", "_pressesWatched", "_pressesAskSkipped", "_pressRefusals",
            "_watchingFolds", "_foldsWatched", "_foldsAskSkipped", "_foldRefusals"];
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

        return string.Join(" ", names.Select(n => $"{n}={component.GetType().GetField(n, flags)?.GetValue(component) ?? "?"}"));
    }

    [Theory]
    [MemberData(nameof(Runs))]
    public void VariableListView_WhenRendersOverlapOneFailedImport_ThenALaterRenderWatchesPresses(int run)
    {
        _ = run;
        var logs = new RecordingLoggerProvider();
        Services.AddLogging(b => b.AddProvider(logs).SetMinimumLevel(LogLevel.Trace));
        var module = new RecordingModule();
        var js = new PendingThenFailsJsRuntime(module);
        Services.AddSingleton<IJSRuntime>(js);
        Services.AddSingleton<IMuninExplorerClient>(new OneListClient());
        Services.AddScoped<VariableListState>();

        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.True(js.Imports >= 1), Ceiling);

        for (var i = 0; i < 5; i++)
        {
            cut.Render();
        }

        cut.WaitForAssertion(() => Assert.True(js.Imports >= 2), Ceiling);
        js.Trace.Enqueue($"before fail: {Fields(cut.Instance)} renders={cut.RenderCount}");
        js.FailAllPending();

        cut.WaitForAssertion(() => Assert.Equal(js.Held, js.Settled), Ceiling);

        // A render that lands while the refusal is still on its way to the component is skipped and owed an ask,
        // so the outcome does not hang on when these renders land.
        for (var i = 0; i < 3; i++)
        {
            cut.Render();
        }

        js.Trace.Enqueue($"after settle: {Fields(cut.Instance)} renders={cut.RenderCount}");

        for (var i = 0; i < 3; i++)
        {
            cut.Render();
        }

        try
        {
            cut.WaitForAssertion(() => Assert.Contains("watchPresses", module.Calls.Select(c => c.Identifier)), TimeSpan.FromSeconds(10));
        }
        catch (Exception ex)
        {
            var dump = string.Join("\n", js.Trace)
                + $"\nend: {Fields(cut.Instance)} renders={cut.RenderCount} imports={js.Imports} held={js.Held} settled={js.Settled}"
                + $"\ncalls: {string.Join(",", module.Calls.Select(c => c.Identifier))}"
                + "\nlogs:\n" + string.Join("\n", logs.Entries.Select(e => $"{e.Level} {e.Category} {e.Message} {e.Exception?.GetType().Name}: {e.Exception?.Message}"));
            throw new Xunit.Sdk.XunitException("DIAG\n" + dump, ex);
        }
    }
}
