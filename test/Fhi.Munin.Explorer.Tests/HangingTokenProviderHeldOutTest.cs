using System.Runtime.CompilerServices;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>A host token provider that ignores cancellation and never answers must not hold a call past its limit.</summary>
public class HangingTokenProviderHeldOutTest
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    /// <summary>Fires each timer only when the test says the time has passed.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private readonly List<(TimeSpan Due, TimerCallback Callback, object? State)> _timers = [];
        private TimeSpan _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            lock (_timers)
            {
                _timers.Add((_now + dueTime, callback, state));
            }

            return new NoTimer();
        }

        public void Advance(TimeSpan by)
        {
            List<(TimeSpan Due, TimerCallback Callback, object? State)> due;
            lock (_timers)
            {
                _now += by;
                due = _timers.Where(t => t.Due <= _now).ToList();
                _timers.RemoveAll(t => t.Due <= _now);
            }

            foreach (var timer in due)
            {
                timer.Callback(timer.State);
            }
        }

        private sealed class NoTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    /// <summary>Takes the token it is given and does nothing with it: the answer comes when the test says.</summary>
    private sealed class DeafProvider : IMuninExplorerTokenProvider
    {
        private readonly TaskCompletionSource<string?> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Answer(string? token) => _answer.SetResult(token);

        public void Fail(Exception cause) => _answer.SetException(cause);

        public Task<string?> GetTokenAsync(CancellationToken cancellationToken = default) => _answer.Task;
    }

    private sealed class Rig
    {
        public ManualClock Clock { get; } = new();
        public StubHttpHandler Inner { get; } = StubHttpHandler.Ok("{}");
        public RecordingLoggerProvider Recorder { get; } = new();
        public HttpMessageInvoker Invoker { get; }

        public Rig(IMuninExplorerTokenProvider provider)
        {
            var bearer = new BearerTokenHandler(
                provider,
                LoggerFactory.Create(logging => logging.AddProvider(Recorder)).CreateLogger<BearerTokenHandler>())
            { InnerHandler = Inner };

            Invoker = new HttpMessageInvoker(new RequestTimeoutHandler(Clock) { InnerHandler = bearer });
        }

        public Task<HttpResponseMessage> Send(string route, CancellationToken cancellationToken = default) =>
            Invoker.SendAsync(
                new HttpRequestMessage(HttpMethod.Get, "https://munin.example/" + route), cancellationToken);
    }

    public static TheoryData<string> Routes() => ["api/explorer/variables", "api/explorer/my/lists"];

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Send_WhenTheProviderNeverAnswers_ThenTheCallTimesOutAndNothingIsSent(string route)
    {
        var rig = new Rig(new DeafProvider());
        var call = rig.Send(route);

        rig.Clock.Advance(RequestTimeoutHandler.Default);

        // A call that never ends fails here on the test's own limit, which is the defect itself.
        var thrown = await Assert.ThrowsAsync<TaskCanceledException>(() => call.WaitAsync(Wait));
        Assert.IsType<TimeoutException>(thrown.InnerException);
        Assert.Equal(0, rig.Inner.Calls);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Send_WhenTheProviderAnswersAfterTheTimeout_ThenItsTokenIsNotUsed(string route)
    {
        var provider = new DeafProvider();
        var rig = new Rig(provider);
        var call = rig.Send(route);

        rig.Clock.Advance(RequestTimeoutHandler.Default);
        await Assert.ThrowsAsync<TaskCanceledException>(() => call.WaitAsync(Wait));
        provider.Answer("too-late");
        await Task.Delay(300);

        Assert.Equal(0, rig.Inner.Calls);
        Assert.Null(rig.Inner.LastAuthorization);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Send_WhenTheProviderFailsAfterTheTimeout_ThenItsExceptionIsNotLeftUnobserved(string route)
    {
        var cause = new InvalidOperationException("late failure " + Guid.NewGuid());
        var unobserved = new List<Exception>();

        void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            lock (unobserved)
            {
                unobserved.AddRange(e.Exception.Flatten().InnerExceptions);
            }
        }

        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            await TimeOutThenFail(route, cause);

            for (var round = 0; round < 3; round++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Delay(50);
            }

            lock (unobserved)
            {
                Assert.DoesNotContain(unobserved, e => ReferenceEquals(e, cause));
            }
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }
    }

    // Out of line so that nothing here keeps the provider's task alive when the collector runs.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task TimeOutThenFail(string route, Exception cause)
    {
        var provider = new DeafProvider();
        var rig = new Rig(provider);
        var call = rig.Send(route);

        rig.Clock.Advance(RequestTimeoutHandler.Default);
        await Assert.ThrowsAsync<TaskCanceledException>(() => call.WaitAsync(Wait));
        provider.Fail(cause);
        await Task.Delay(300);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Send_WhenTheCallerCancelsWhileTheProviderWaits_ThenItEndsAtOnceAsACancellationAndLogsNothing(string route)
    {
        var rig = new Rig(new DeafProvider());
        using var gone = new CancellationTokenSource();
        var call = rig.Send(route, gone.Token);

        await gone.CancelAsync();

        var thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(Wait));
        Assert.IsNotType<TimeoutException>(thrown.InnerException);
        Assert.Equal(0, rig.Inner.Calls);
        Assert.Empty(rig.Recorder.Entries);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Send_WhenTheProviderAnswersInTime_ThenItsTokenIsSent(string route)
    {
        var provider = new DeafProvider();
        provider.Answer("on-time");
        var rig = new Rig(provider);

        using var response = await rig.Send(route).WaitAsync(Wait);

        Assert.Equal(1, rig.Inner.Calls);
        Assert.Equal("on-time", rig.Inner.LastAuthorization?.Parameter);
    }
}
