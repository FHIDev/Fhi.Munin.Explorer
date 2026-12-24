using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// Holds a «try again» inert after a 429, and lets it in again. Nothing is asked by itself: the press stays the reader's.
/// </summary>
internal sealed class ThrottlePause : IDisposable
{
    // For an answer that names no wait: the header is optional, and a proxy can drop it.
    private static readonly TimeSpan Unsaid = TimeSpan.FromSeconds(30);

    // The wait asked for is kept, since a press inside it is refused again; one longer than this is no answer to a reader.
    private static readonly TimeSpan Longest = TimeSpan.FromHours(1);

    private CancellationTokenSource? _wait;

    private bool _disposed;

    /// <summary>Whether the reader has been asked to wait, and the wait is not over.</summary>
    public bool On => _wait is not null;

    /// <summary>
    /// Start the wait <paramref name="refusal"/> asks for, in place of one already running. <paramref name="over"/> runs on
    /// the renderer when the wait has ended by itself, to draw the button anew.
    /// </summary>
    public void Start(
        MuninExplorerRateLimitedException refusal, TimeProvider clock, Func<Action, Task> onRenderer, Action over)
    {
        End();

        // A refusal can arrive after its component has gone, and nothing would end the wait then.
        if (_disposed)
        {
            return;
        }

        var wait = _wait = new CancellationTokenSource();
        _ = EndAfterAsync(Length(refusal.RetryAfter), clock, wait, onRenderer, over);
    }

    /// <summary>End the wait, for a new question.</summary>
    public void End()
    {
        _wait?.Cancel();
        _wait?.Dispose();
        _wait = null;
    }

    public void Dispose()
    {
        _disposed = true;
        End();
    }

    private static TimeSpan Length(TimeSpan? asked) =>
        asked is not { } wait ? Unsaid
        : wait < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1)
        : wait > Longest ? Longest
        : wait;

    private async Task EndAfterAsync(
        TimeSpan length, TimeProvider clock, CancellationTokenSource wait, Func<Action, Task> onRenderer, Action over)
    {
        try
        {
            await Task.Delay(length, clock, wait.Token).ConfigureAwait(false);
            await onRenderer(() =>
            {
                if (ReferenceEquals(_wait, wait))
                {
                    End();
                    over();
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Ended by a new question, or with its component.
        }
        catch (ObjectDisposedException)
        {
            // The renderer went with the page; there is no button left to let in.
        }
    }
}
