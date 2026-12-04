using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>Whether an open variable offers «Vis delkilde»: the DelkildePage flag on, and this Munin serving the page.</summary>
internal sealed class DelkildeOffer
{
    private readonly HashSet<Guid> _served = [];

    internal bool Shows(VariableDetail detail) =>
        VariableOwners.IdOf(detail, SourceKind.Delkilde) is { } id && _served.Contains(id);

    /// <summary>True when the answer adds the button. Off, or with no delkilde, it asks nothing.</summary>
    internal async Task<bool> AskAsync(IServiceProvider services, IMuninExplorerClient client, VariableDetail detail, ILogger? log)
    {
        if (services.GetService<DelkildePageSwitch>()?.On != true
            || VariableOwners.IdOf(detail, SourceKind.Delkilde) is not { } delkilde
            || _served.Contains(delkilde))
        {
            return false;
        }

        try
        {
            var probe = services.GetService<DelkildePageProbe>() ?? new DelkildePageProbe();

            return await probe.ServedAsync(client, detail.KildeId, delkilde, CancellationToken.None) && _served.Add(delkilde);
        }
        catch (Exception ex)
        {
            log?.LogWarning(ex, "could not tell whether delkilde {DelkildeId} has a page, so none is linked", delkilde);

            return false;
        }
    }
}
