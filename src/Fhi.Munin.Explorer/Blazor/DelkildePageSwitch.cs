using System.Collections.Concurrent;
using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>Whether the host offers the delkilde page (<see cref="Client.MuninExplorerFeatures.DelkildePage"/>); absent means off.</summary>
internal sealed record DelkildePageSwitch(bool On);

/// <summary>Whether this Munin serves delkilde pages: a yes is kept for the circuit, a 404 for its kilde only.</summary>
internal sealed class DelkildePageProbe
{
    private volatile bool _served;

    // Per kilde, since a 404 can also mean one delkilde that is not published.
    private readonly ConcurrentDictionary<Guid, bool> _missing = new();

    /// <summary>A delkilde's own page has arrived, so no tree needs to ask.</summary>
    internal void Answered() => _served = true;

    /// <summary>Whether links to delkilde pages may be drawn under <paramref name="kilde"/>. A failed call throws and is not remembered.</summary>
    internal async Task<bool> ServedAsync(IMuninExplorerClient client, Guid kilde, Guid delkilde, CancellationToken cancellationToken)
    {
        if (_missing.ContainsKey(kilde))
        {
            return false;
        }

        if (_served)
        {
            return true;
        }

        if (await client.GetDelkildeAsync(delkilde, cancellationToken) is not null)
        {
            return _served = true;
        }

        _missing[kilde] = true;

        return false;
    }
}
