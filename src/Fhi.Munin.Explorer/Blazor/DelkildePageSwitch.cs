using System.Collections.Concurrent;
using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>Whether the host offers the delkilde page (<see cref="Client.MuninExplorerFeatures.DelkildePage"/>); absent means off.</summary>
internal sealed record DelkildePageSwitch(bool On);

/// <summary>Whether this Munin serves delkilde pages, asked once per circuit: an older one answers 404 for every id.</summary>
internal sealed class DelkildePageProbe
{
    private volatile bool _served;

    // Per kilde, since a 404 can also mean one delkilde that is not published.
    private readonly ConcurrentDictionary<Guid, bool> _missing = new();

    /// <summary>Whether links to delkilde pages may be drawn under <paramref name="kilde"/>. A failed call throws and is not remembered.</summary>
    internal async Task<bool> ServedAsync(IMuninExplorerClient client, Guid kilde, Guid delkilde, CancellationToken cancellationToken)
    {
        if (_served)
        {
            return true;
        }

        if (_missing.ContainsKey(kilde))
        {
            return false;
        }

        if (await client.GetDelkildeAsync(delkilde, cancellationToken) is not null)
        {
            return _served = true;
        }

        _missing[kilde] = true;

        return false;
    }
}
