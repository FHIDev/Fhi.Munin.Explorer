using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>The bounds on the wait after a 429, which decide whether «try again» is ever let in. (Fhi.Metadata-l9l2n.258)</summary>
public class ThrottlePauseTest
{
    private readonly ManualClock _clock = new();

    private Task Start(ThrottlePause pause, TimeSpan asked)
    {
        var over = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        pause.Start(
            new MuninExplorerRateLimitedException(asked), _clock,
            run =>
            {
                run();
                return Task.CompletedTask;
            },
            over.SetResult);
        return over.Task;
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(86400, 3600)]
    public async Task Start_WhenTheWaitAskedForIsNoWaitOrADay_ThenItIsHeldToASecondAndAnHour(int asked, int held)
    {
        using var pause = new ThrottlePause();
        var over = Start(pause, TimeSpan.FromSeconds(asked));

        _clock.Advance(TimeSpan.FromSeconds(held) - TimeSpan.FromMilliseconds(1));
        Assert.True(pause.On);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        await over.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(pause.On);
    }

    [Fact]
    public void Start_WhenItsComponentHasGone_ThenNoWaitIsStarted()
    {
        // The refusal can be the answer to a call that outlived the page.
        var pause = new ThrottlePause();
        pause.Dispose();

        _ = Start(pause, TimeSpan.FromSeconds(20));

        Assert.False(pause.On);
    }
}
