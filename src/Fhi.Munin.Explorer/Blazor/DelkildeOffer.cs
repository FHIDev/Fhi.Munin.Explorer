using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>Whether an open variable offers «Vis delkilde»: the DelkildePage flag on, and Munin serving that delkilde's page.</summary>
internal sealed class DelkildeOffer
{
    // Per delkilde and not through the tree's per-kilde probe: one unpublished delkilde must not take its kilde's links,
    // nor a served one vouch for another. A failed ask is dropped, so the next opening asks again.
    private readonly Dictionary<Guid, Task<bool?>> _answers = [];

    internal bool Shows(VariableDetail detail) =>
        VariableOwners.IdOf(detail, SourceKind.Delkilde) is { } id
        && _answers.TryGetValue(id, out var answer) && answer.IsCompletedSuccessfully && answer.Result == true;

    /// <summary>True when the answer adds the button. Off, or with no delkilde, it asks nothing.</summary>
    internal async Task<bool> AskAsync(IServiceProvider services, IMuninExplorerClient client, VariableDetail detail, ILogger? log)
    {
        if (services.GetService<DelkildePageSwitch>()?.On != true
            || VariableOwners.IdOf(detail, SourceKind.Delkilde) is not { } delkilde)
        {
            return false;
        }

        if (!_answers.TryGetValue(delkilde, out var answer))
        {
            answer = ServedAsync(services, client, delkilde, log);
            _answers[delkilde] = answer;
        }

        var served = await answer;
        if (served is null && _answers.TryGetValue(delkilde, out var current) && current == answer)
        {
            _answers.Remove(delkilde);
        }

        return served == true;
    }

    private static async Task<bool?> ServedAsync(IServiceProvider services, IMuninExplorerClient client, Guid delkilde, ILogger? log)
    {
        try
        {
            if (await client.GetDelkildeAsync(delkilde, CancellationToken.None) is null)
            {
                return false;
            }

            services.GetService<DelkildePageProbe>()?.Answered();

            return true;
        }
        catch (Exception ex)
        {
            log?.LogWarning(ex, "could not tell whether delkilde {DelkildeId} has a page, so none is linked", delkilde);

            return null;
        }
    }
}
