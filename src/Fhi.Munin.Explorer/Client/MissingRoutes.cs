using System.Collections.Concurrent;

namespace Fhi.Munin.Explorer.Client;

/// <summary>The routes this host has already been told that Munin does not answer.</summary>
/// <remarks>One for the host: the client is made anew for each scope, and every search would else write the line again.</remarks>
internal sealed class MissingRoutes
{
    private readonly ConcurrentDictionary<string, byte> _told = new(StringComparer.Ordinal);

    /// <summary>Whether <paramref name="route"/> is missing for the first time.</summary>
    internal bool IsNew(string route) => _told.TryAdd(route, 0);
}
