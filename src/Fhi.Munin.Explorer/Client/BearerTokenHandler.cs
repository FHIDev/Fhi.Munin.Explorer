using System.Net.Http.Headers;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Logging;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Client;

/// <summary>
/// Attaches the host's access token to outgoing Munin API calls, when there is one.
/// </summary>
/// <remarks>
/// <para>
/// Deliberately depends on nothing scoped: <see cref="IMuninExplorerTokenProvider"/> and the
/// logger are singletons. <c>IHttpClientFactory</c> builds this pipeline in its own
/// scope and caches it across every caller for as long as the host runs, so anything scoped
/// captured here would leak between users — in the worst case handing one person's token
/// to another. The provider is asked per request instead.
/// </para>
/// <para>
/// An existing <c>Authorization</c> header is never overwritten: if a host has wired its
/// own handler that already authenticated the request, that decision wins.
/// </para>
/// </remarks>
internal sealed class BearerTokenHandler(
    IMuninExplorerTokenProvider tokenProvider, ILogger<BearerTokenHandler>? logger = null) : DelegatingHandler
{
    private readonly ILogger? _logger = ExplorerLog.Guard(logger);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.Headers.Authorization is null)
        {
            var token = await TokenAsync(request, cancellationToken);

            if (!string.IsNullOrWhiteSpace(token))
            {
                // Trimmed because a provider that reads the token from configuration, a file
                // or an environment variable easily returns a trailing newline, and that would
                // travel into the header verbatim.
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
            }
        }

        return await base.SendAsync(request, cancellationToken);
    }

    // The catalogue is public, so a sign-in service that is down must not take the search with it. The reader's own
    // lists need the token: there the failure goes on, or it would be told as a sign-in that ran out.
    private async Task<string?> TokenAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            var asked = tokenProvider.GetTokenAsync(cancellationToken);

            // Not every provider listens to the token, so the wait stops without it. What it fails with after that is
            // observed here, since nobody awaits it any longer.
            _ = asked.ContinueWith(
                static late => _ = late.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

            return await asked.WaitAsync(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && !IsTheReadersOwn(request))
        {
            _logger?.LogError(ex, "the host's token provider failed, so a public call goes on without a token");

            return null;
        }
    }

    private static bool IsTheReadersOwn(HttpRequestMessage request) =>
        request.RequestUri?.AbsolutePath.Contains("/api/explorer/my/", StringComparison.OrdinalIgnoreCase) == true;
}

/// <summary>
/// The default when no host registers one: never supplies a token, so the explorer calls
/// Munin anonymously exactly as it did before the seam existed.
/// </summary>
internal sealed class AnonymousTokenProvider : IMuninExplorerTokenProvider
{
    public Task<string?> GetTokenAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<string?>(null);
}
