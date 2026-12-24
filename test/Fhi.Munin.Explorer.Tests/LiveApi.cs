using System.Net;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Sdk;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// Where the contract-drift tests point, and whether they are allowed to leave the machine.
/// </summary>
/// <remarks>
/// Off unless <see cref="EnabledVariable"/> says otherwise. A test that reaches the network on
/// every <c>dotnet test</c> makes the whole suite as reliable as somebody else's server and as
/// fast as their slowest endpoint, which is how a suite stops being run at all. The scheduled
/// workflow sets the variable; nothing else does.
/// </remarks>
internal static class LiveApi
{
    /// <summary>Set to anything but <c>0</c> or <c>false</c> to let the drift tests call the API.</summary>
    public const string EnabledVariable = "MUNIN_EXPLORER_LIVE";

    /// <summary>
    /// Which API to check, spelled the way a host spells it in configuration
    /// (<c>MuninExplorer:ApiBaseUrl</c>), so there is one name to remember rather than two.
    /// </summary>
    public const string BaseUrlVariable = "MuninExplorer__ApiBaseUrl";

    /// <summary>The public, anonymous test API the sample hosts already read. No secret to hold.</summary>
    public const string DefaultBaseUrl = "https://runa.munin.skytest.fhi.no";

    /// <summary>
    /// Written into the failure message when the API could not be reached at all, so the workflow
    /// can tell that apart from a real difference and title its issue accordingly.
    /// </summary>
    /// <remarks>
    /// <c>scripts/drift-failure-kind.sh</c> greps the results file for this exact word, and
    /// <see cref="ShapeDriftTest"/> asserts the two have not drifted apart.
    /// </remarks>
    public const string UnreachableMarker = "API-UNREACHABLE";

    /// <summary>The name <c>IHttpClientFactory</c> gives the explorer's client.</summary>
    /// <remarks>
    /// <c>AddHttpClient&lt;IMuninExplorerClient, …&gt;</c> names the client after the interface, and
    /// that name is how a handler is attached to the pipeline the real client uses. If the
    /// convention ever changes, nothing is recorded and
    /// <see cref="LiveApiConnection.RoundTripAsync{T}"/> says so rather than passing.
    /// </remarks>
    public const string ClientName = nameof(IMuninExplorerClient);

    /// <summary>An explorer access token, raw and with no <c>Bearer</c> prefix. Unset by default.</summary>
    /// <remarks>
    /// Every <c>my/lists</c> route sits behind the API's authenticated explorer policy, so the arms
    /// that write a reader's list can only run as somebody. Without one they skip themselves rather
    /// than reporting a 401 as drift.
    /// </remarks>
    public const string TokenVariable = "MUNIN_EXPLORER_TOKEN";

    public static bool IsEnabled =>
        Environment.GetEnvironmentVariable(EnabledVariable) is { Length: > 0 } enabled
        && !enabled.Equals("0", StringComparison.OrdinalIgnoreCase)
        && !enabled.Equals("false", StringComparison.OrdinalIgnoreCase);

    public static string BaseUrl =>
        Environment.GetEnvironmentVariable(BaseUrlVariable) is { Length: > 0 } url ? url : DefaultBaseUrl;

    public static string? Token =>
        Environment.GetEnvironmentVariable(TokenVariable) is { Length: > 0 } token ? token : null;
}

/// <summary>
/// A <see cref="FactAttribute"/> that skips itself unless <see cref="LiveApi.EnabledVariable"/> is set.
/// </summary>
/// <remarks>
/// Skipped rather than filtered out, so the reason is written where somebody reading the test
/// output can see it — a filter that excluded them would leave a run that looks like it covered
/// everything. Internal like every other helper here: xUnit discovers and honours the attribute
/// from inside the test assembly, so there is nothing for it to be public for.
/// </remarks>
internal class LiveApiFactAttribute : FactAttribute
{
    public LiveApiFactAttribute()
    {
        if (!LiveApi.IsEnabled)
        {
            Skip = $"Calls the live API. Set {LiveApi.EnabledVariable}=1 to run it " +
                   $"(against {LiveApi.BaseUrl}; override with {LiveApi.BaseUrlVariable}).";
        }
    }
}

/// <summary>
/// A <see cref="LiveApiFactAttribute"/> that also needs a token, for the authenticated routes.
/// </summary>
/// <remarks>
/// Skipped separately from the offline gate on purpose: a reader of the output has to be able to
/// tell "the suite stayed on this machine" from "the suite went out with nobody to go as", because
/// only the second one leaves the <c>my/lists</c> half of the contract unchecked on a live run.
/// </remarks>
internal sealed class LiveListsFactAttribute : LiveApiFactAttribute
{
    public LiveListsFactAttribute()
    {
        if (Skip is null && LiveApi.Token is null)
        {
            Skip = $"Writes to a signed-in reader's own list. Set {LiveApi.TokenVariable} to an " +
                   $"explorer access token for {LiveApi.BaseUrl} to run it.";
        }
    }
}

/// <summary>Answers with the one token the run was given. No refresh: a test run is short.</summary>
internal sealed class LiveApiTokenProvider(string token) : IMuninExplorerTokenProvider
{
    public Task<string?> GetTokenAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(token);
}

/// <summary>One recorded exchange with the API — the body exactly as it arrived.</summary>
internal sealed record RecordedResponse(Uri? Uri, HttpStatusCode Status, string Body);

/// <summary>What the recording handler writes to, and the tests read from.</summary>
/// <remarks>
/// Separate from the handler because <c>IHttpClientFactory</c> owns the handlers it builds — it
/// creates them per pipeline and disposes them when the pipeline expires — so a handler is the
/// wrong place to keep anything a test still needs afterwards.
/// </remarks>
internal sealed class ResponseLog
{
    private readonly List<RecordedResponse> responses = [];

    public IReadOnlyList<RecordedResponse> Responses => responses;

    public void Add(RecordedResponse response) => responses.Add(response);

    public void Clear() => responses.Clear();
}

/// <summary>Copies each response body out on its way through, leaving the response usable.</summary>
internal sealed class RecordingHandler(ResponseLog log) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);

        // ReadAsStringAsync buffers the content before it reads it, so the client can still read
        // the same response afterwards. Recording by consuming the network stream would leave the
        // client with nothing, which is a test that breaks the thing it is measuring.
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        log.Add(new RecordedResponse(request.RequestUri, response.StatusCode, body));

        return response;
    }
}

/// <summary>
/// The real client, wired the way a host wires it, with every response body kept for comparison.
/// </summary>
/// <remarks>
/// Deliberately the real <see cref="IMuninExplorerClient"/> rather than a hand-written request:
/// the URLs, the query strings and the deserialiser options are all part of what can drift, and a
/// test that spells them out itself would keep passing after the client stopped working.
/// </remarks>
internal sealed class LiveApiConnection : IDisposable
{
    private readonly ServiceProvider provider;
    private readonly ResponseLog log;

    private LiveApiConnection(ServiceProvider provider, ResponseLog log)
    {
        this.provider = provider;
        this.log = log;
        Client = provider.GetRequiredService<IMuninExplorerClient>();
    }

    public IMuninExplorerClient Client { get; }

    /// <summary>Opens a connection to <see cref="LiveApi.BaseUrl"/>.</summary>
    /// <param name="answeredBy">
    /// Answers the requests instead of the network. Only <see cref="ShapeDriftTest"/> passes one:
    /// it is what lets the nightly job's whole path — client, recording, comparison, failure — be
    /// proved against a payload we have deliberately broken, on a runner with no network at all.
    /// </param>
    /// <param name="token">
    /// Calls as this explorer user rather than anonymously, which the <c>my/lists</c> routes
    /// require. Registered ahead of <c>AddMuninExplorer</c>, because that uses <c>TryAdd</c> and
    /// the anonymous default would otherwise win and the calls would go out unauthenticated.
    /// </param>
    public static LiveApiConnection Open(HttpMessageHandler? answeredBy = null, string? token = null)
    {
        var services = new ServiceCollection();

        services.AddSingleton<ResponseLog>();
        services.AddTransient<RecordingHandler>();

        if (token is not null)
        {
            services.AddSingleton<IMuninExplorerTokenProvider>(new LiveApiTokenProvider(token));
        }

        services.AddMuninExplorer(options => options.ApiBaseUrl = LiveApi.BaseUrl);

        // Attached to the pipeline the client already has rather than to one of our own, so the
        // recording sits behind the handlers a host would run and sees what the client sees.
        var client = services.AddHttpClient(LiveApi.ClientName).AddHttpMessageHandler<RecordingHandler>();

        if (answeredBy is not null)
        {
            client.ConfigurePrimaryHttpMessageHandler(() => answeredBy);
        }

        var provider = services.BuildServiceProvider();

        return new LiveApiConnection(provider, provider.GetRequiredService<ResponseLog>());
    }

    /// <summary>
    /// Makes one call and fails the test if what came back does not survive a round trip through
    /// the contracts unchanged in shape.
    /// </summary>
    /// <remarks>
    /// The call is passed in rather than made by the caller so the response being compared is
    /// unambiguously the response that call produced. Tests are free to make other calls — finding
    /// an id to ask about, usually — outside this method without confusing it.
    /// </remarks>
    public async Task<T> RoundTripAsync<T>(Func<IMuninExplorerClient, Task<T>> call)
    {
        var (value, response) = await SendAsync(call);

        var drift = ShapeDrift.Against(response.Body, value);

        if (drift.Count > 0)
        {
            Assert.Fail(Explain(response.Uri, drift));
        }

        return value;
    }

    /// <summary>Makes one call and hands back the body exactly as it arrived.</summary>
    /// <remarks>
    /// What <see cref="FixtureDriftTest"/> compares a capture against. The contracts are deliberately
    /// kept out of the way: a fixture is a copy of what the API sent, not of what the DTOs make of it.
    /// </remarks>
    public async Task<string> BodyOfAsync<T>(Func<IMuninExplorerClient, Task<T>> call)
    {
        var (_, response) = await SendAsync(call);

        return response.Body;
    }

    /// <summary>Makes one call for its value alone — finding something to ask about, usually.</summary>
    /// <remarks>
    /// Neither recorded nor compared, but translated the same way: <see cref="LiveCatalogue"/> makes
    /// tens of these per run discovering ids, and an outage in one of them without the marker
    /// <c>scripts/drift-failure-kind.sh</c> reads is filed as drift (Fhi.Metadata-ghxh4).
    /// </remarks>
    public async Task<T> FetchAsync<T>(Func<IMuninExplorerClient, Task<T>> call)
    {
        ArgumentNullException.ThrowIfNull(call);

        try
        {
            return await call(Client);
        }
        catch (HttpRequestException cause) when (cause.StatusCode == HttpStatusCode.NotFound)
        {
            // An answer, not an outage: the endpoint has moved, and that is drift (Fhi.Metadata-l9l2n.260).
            throw new XunitException($"{cause.Message} Asked at {LiveApi.BaseUrl}. There is no response to check.", cause);
        }
        catch (Exception cause) when (cause is HttpRequestException or TaskCanceledException)
        {
            // Nothing answered, so nothing was compared and this run says nothing about the
            // contracts. Its own kind rather than a failed comparison because the workflow titles
            // its issue from it (Fhi.Metadata-ghxh4).
            throw new XunitException(Unreachable(cause), cause);
        }
    }

    private async Task<(T Value, RecordedResponse Response)> SendAsync<T>(Func<IMuninExplorerClient, Task<T>> call)
    {
        ArgumentNullException.ThrowIfNull(call);

        log.Clear();

        var value = await FetchAsync(call);

        if (log.Responses.Count != 1)
        {
            Assert.Fail(
                $"Expected the call to make exactly one request; it made {log.Responses.Count}. " +
                $"Zero means nothing was recorded, which means {nameof(RecordingHandler)} is not in the " +
                $"pipeline of the client named '{LiveApi.ClientName}' — check that name against what " +
                "AddHttpClient<IMuninExplorerClient, MuninExplorerClient> registers.");
        }

        var response = log.Responses[0];

        if (response.Status != HttpStatusCode.OK)
        {
            // Not folded in with the drift findings: a 404 deserialises to a default DTO that would
            // round-trip against an empty body and look like a clean pass. The endpoint moving is
            // drift too, and this is where it shows up.
            Assert.Fail($"{response.Uri} answered {(int)response.Status} {response.Status}, so there is no response to check.");
        }

        return (value, response);
    }

    public void Dispose() => provider.Dispose();

    /// <summary>Why no comparison happened, said so it cannot be read as drift.</summary>
    /// <remarks>
    /// The base URL is quoted because it is nearly always the answer: the Munin test API answers
    /// outside FHI's network only under its <c>runa.</c> and <c>kelda.</c> names, so the wrong one
    /// succeeds by hand on the VPN and times out on a hosted runner.
    /// </remarks>
    private static string Unreachable(Exception cause) =>
        $"""
         {LiveApi.UnreachableMarker}: could not reach {LiveApi.BaseUrl} — {cause.GetType().Name}: {cause.Message}

         Nothing was fetched, so nothing was compared. This run says nothing about whether the
         contracts still fit, and no DTO needs editing on account of it.

         Check that {LiveApi.BaseUrlVariable} names a host published outside FHI's network.
         """;

    private static string Explain(Uri? uri, IReadOnlyList<string> drift) =>
        $"""
         {uri} no longer matches Fhi.Munin.Explorer.Contracts — {drift.Count} difference(s):

         {string.Join(Environment.NewLine + Environment.NewLine, drift.Select(finding => "  * " + finding))}

         The API and this package are released separately, so this is the build that notices.
         Update the DTO under src/Fhi.Munin.Explorer.Contracts, re-capture the matching file under
         test/Fhi.Munin.Explorer.Tests/Testdata/ so the offline ContractCoverageTest agrees with the
         same payload, and write a changelog fragment — a contract change is one every host sees.
         """;
}
