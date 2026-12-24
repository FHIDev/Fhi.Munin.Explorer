using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fhi.Munin.Explorer.Client;

/// <summary>Options a host supplies when registering the explorer.</summary>
public sealed class MuninExplorerOptions
{
    /// <summary>
    /// Base URL of the Munin API: <c>https://explorer.munin.skytest.fhi.no</c> in test,
    /// <c>https://explorer.munin.sky.fhi.no</c> in production.
    /// <para>
    /// Use the <c>explorer</c> host, never the same name without a prefix: the unprefixed one resolves
    /// to a private address and is reachable only from inside FHI's network, so a host that uses it works
    /// on the FHI network and fails silently once deployed elsewhere. One value serves the variable and
    /// the source explorer alike. <c>runa</c> and <c>kelda</c> name the UIs and may become internal.
    /// </para>
    /// <para>
    /// Must be an absolute <c>https</c> URL, since the host's token is sent on every call; plain <c>http</c> is
    /// accepted only for a loopback host such as a local stub. Anything else fails <c>AddMuninExplorer</c> at startup.
    /// </para>
    /// </summary>
    public string? ApiBaseUrl { get; set; }

    /// <summary>
    /// The host's pages the kilde page's «Søk om tilgang» points to (configuration section
    /// <c>MuninExplorer:AccessLinks</c>). Defaults to helsedata.no's; a host without them sets its own, or an empty
    /// href to drop that link. Null gives no kilde an application through the host.
    /// </summary>
    public Blazor.KildeAccessLinks? AccessLinks { get; set; } = Blazor.KildeAccessLinks.Helsedata;

    /// <summary>
    /// Features a host may turn on in one environment before another, each off by default
    /// (configuration section <c>MuninExplorer:Features</c>).
    /// </summary>
    public MuninExplorerFeatures Features { get; } = new();
}

/// <summary>
/// Features a host turns on per environment, each off by default. A feature left null here is read from the host's
/// configuration key <c>MuninExplorer:Features:&lt;name&gt;</c> (<c>true</c> turns it on; absent or any other value is
/// off), whichever <c>AddMuninExplorer</c> overload the host calls, so an environment's appsettings can turn it on without
/// a code change. The configuration overload reads the key when it is called, the delegate overload when the first
/// component needs it; either way a change takes a restart. A value set here wins over the key. An entry is
/// removed, its feature then always on, once helsedata has had it on in production through a release.
/// </summary>
public sealed class MuninExplorerFeatures
{
    /// <summary>
    /// The code picker («Velg fra kodelisten») under «Ønskede data» in a signed-in reader's saved list; key
    /// <c>MuninExplorer:Features:CodePicker</c>. Off: «Ønskede data» is one free-text field, and codes already saved
    /// through Munin are still shown, read-only.
    /// </summary>
    /// <remarks>The same key turns on a variable list for a reader who is not signed in, kept only in their browser's
    /// local storage. The save button adds a row to it, the list tab shows it, and it can be downloaded, shared or
    /// emptied; at sign-in the reader may save it as a new list of their own, every row or, when Munin refuses any,
    /// none. It holds catalogue fields only, never anything about the reader. It needs a list tab to show the list:
    /// <c>VariableExplorer</c>, or <c>VariableSearch</c> given a <c>VariableList</c> fragment holding
    /// <c>VariableListView</c>; mounted alone, <c>VariableSearch</c> offers a signed-out reader no save button. Off: a
    /// signed-out reader has no list and no save button.</remarks>
    public bool? CodePicker { get; set; }

    /// <summary>Avansert søk in the variable search; key <c>MuninExplorer:Features:AdvancedSearch</c>. Off, nothing
    /// of it is drawn and a link's <c>vilkar</c> are dropped, so nothing narrows the list that the reader cannot
    /// see or remove.</summary>
    public bool? AdvancedSearch { get; set; }

    /// <summary>Bold and italic with <c>*</c>, and lists written with <c>-</c> or <c>1.</c>, in the catalogue's authored
    /// text; key <c>MuninExplorer:Features:CatalogueFormatting</c>. The lists wear <c>munin-explorer-text__list</c>, which
    /// needs a Stiler that styles it: without it, a numbered list in a row panel is drawn as a kilde trail. Off, the text
    /// shows those markers as written, and links and line breaks render as before.</summary>
    public bool? CatalogueFormatting { get; set; }

    /// <summary>A MeSH condition in avansert søk, with a term picker; key <c>MuninExplorer:Features:MeshSearch</c>. It
    /// lives in avansert søk, so it shows only with <see cref="AdvancedSearch"/> on too. A picked term also finds what
    /// is tagged with a narrower term. Off, the explorer does not ask Munin for the field, and a link's <c>mesh</c>
    /// conditions are dropped as any condition the form cannot show is.</summary>
    public bool? MeshSearch { get; set; }

    /// <summary>Columns in the variable search's result list that fit their longest word, in a panel that scrolls
    /// sideways when they need more width than the page gives; key <c>MuninExplorer:Features:AutofitColumns</c>. A word
    /// breaks in the middle only in Navn, or the code under it, when it doesn't fit within Navn's cap: 60 % of the panel,
    /// less 60px for the arrow and the padding.
    /// It needs Stiler 0.1.223 or later, which styles <c>munin-explorer-data-list__result--autofit</c>. Off, the list is drawn
    /// as before.</summary>
    public bool? AutofitColumns { get; set; }

    /// <summary>A delkilde page in the kildeutforsker, and «Vis delkilde» on an open variable in <c>VariableSearch</c> and <c>VariableListView</c>; key <c>MuninExplorer:Features:DelkildePage</c>.
    /// Needs <c>GET /api/explorer/delkilder/{id}</c>: a kilde reads its first delkilde before its links until one is served, and an opened
    /// variable reads its own delkilde, once per component and again after a failure, before the button. Off, nothing is drawn or asked.</summary>
    public bool? DelkildePage { get; set; }

    /// <summary>A kilde's places by name, «Geografisk dekning» in the kilde page's Kildeinformasjon; key
    /// <c>MuninExplorer:Features:KildePlaces</c>. Reads <c>places</c> from <c>GET /api/explorer/kilder/{id}</c>, which an older
    /// Munin does not send, and then nothing is drawn. Off, nothing about places is drawn.</summary>
    public bool? KildePlaces { get; set; }

    /// <summary>A searchable «Velg liste» in a signed-in reader's saved lists, once they have 8 lists or more; key
    /// <c>MuninExplorer:Features:ListPicker</c>. A button naming the shown list opens a panel with a search field, a sort
    /// (A–Å or newest first) and the reader's last three choices on top; the sort and those three are kept in this browser
    /// only. Off, or under 8 lists, «Velg liste» is the plain select it was.</summary>
    public bool? ListPicker { get; set; }

    /// <summary>A list's ended variables in a section of their own, marked in the list picker and left out of its count and
    /// download; key <c>MuninExplorer:Features:EndedVariablesSection</c>. Needs a Munin with <c>?ended</c> and
    /// <c>excludeEnded</c> (Munin #7908): an older one shows every entry in both the section and the table.</summary>
    public bool? EndedVariablesSection { get; set; }
}

/// <summary>The one call a host makes to use the explorer components.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>A backstop past the longest limit a call asks <see cref="RequestTimeoutHandler"/> for, so the handler's fires.</summary>
    private static readonly TimeSpan RequestCeiling = MuninExplorerClient.ExportTimeout + TimeSpan.FromSeconds(10);

    private static bool FeatureOn(IConfiguration? configuration, string feature) =>
        bool.TryParse(configuration?[$"MuninExplorer:Features:{feature}"], out var on) && on;

    /// <summary>How long to spend reaching the host before giving up on it.</summary>
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    /// <summary>How long a connection may be kept before a fresh one is opened for it.</summary>
    private static readonly TimeSpan ConnectionLifetime = TimeSpan.FromSeconds(30);

    // ConnectTimeout is the limit that bites on an unreachable host; HttpClient.Timeout is the
    // ceiling and not the way out. PooledConnectionLifetime retires connections and re-resolves
    // DNS. Plain handler on browser, where neither it nor SocketsHttpHandler exists.
    private static HttpMessageHandler PrimaryHandler()
    {
        if (OperatingSystem.IsBrowser())
        {
            return new HttpClientHandler();
        }

        return new SocketsHttpHandler
        {
            ConnectTimeout = ConnectTimeout,
            PooledConnectionLifetime = ConnectionLifetime,
        };
    }

    /// <summary>Registers the explorer's data client.</summary>
    /// <remarks>
    /// Calls are anonymous unless the host has already registered its own
    /// <see cref="Contracts.IMuninExplorerTokenProvider"/>. Registration order decides it:
    /// register yours <em>before</em> this call, or the anonymous default wins and the
    /// explorer quietly keeps calling without a token.
    /// </remarks>
    /// <param name="services">The host's service collection.</param>
    /// <param name="configure">Sets at least <see cref="MuninExplorerOptions.ApiBaseUrl"/>.</param>
    /// <returns>The same collection, so calls can be chained.</returns>
    public static IServiceCollection AddMuninExplorer(
        this IServiceCollection services,
        Action<MuninExplorerOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        var options = new MuninExplorerOptions();
        configure(options);

        if (string.IsNullOrWhiteSpace(options.ApiBaseUrl))
        {
            // Fail at startup with a message that says what to set. The alternative is a
            // host that boots happily and renders an empty explorer in production.
            throw new InvalidOperationException(
                $"{nameof(MuninExplorerOptions)}.{nameof(MuninExplorerOptions.ApiBaseUrl)} must be set — " +
                "the base URL of the Munin API, e.g. https://explorer.munin.skytest.fhi.no. Keep the explorer " +
                "prefix: the same name without one is internal to FHI's network, so a host " +
                "outside it reaches nothing and the reader is told only that variables could not be fetched.");
        }

        // The host's bearer token rides on every call, so it must not cross the network in clear text.
        if (!Uri.TryCreate(options.ApiBaseUrl, UriKind.Absolute, out var apiBase)
            || !(apiBase.Scheme == Uri.UriSchemeHttps || (apiBase.Scheme == Uri.UriSchemeHttp && apiBase.IsLoopback)))
        {
            throw new InvalidOperationException(
                $"{nameof(MuninExplorerOptions)}.{nameof(MuninExplorerOptions.ApiBaseUrl)} must be an absolute https URL, " +
                "e.g. https://explorer.munin.skytest.fhi.no; http is accepted only for a loopback host (localhost, 127.0.0.1, ::1).");
        }

        // So the components have somewhere to write the exceptions they swallow. Idempotent and
        // TryAdd-based inside, so a host that already configured logging keeps every provider and
        // filter it set; a host that configured none stops being one this package cannot report to.
        services.AddLogging();

        // TryAdd, so a host that wants real tokens registers its own provider BEFORE
        // calling AddMuninExplorer and wins. Registered as a singleton on purpose: the
        // handler pipeline below is built and cached by IHttpClientFactory in its own
        // scope and reused across callers, so nothing scoped may be captured in it.
        services.TryAddSingleton<IMuninExplorerTokenProvider, AnonymousTokenProvider>();

        services.TryAddSingleton<MissingRoutes>();
        services.AddTransient(_ => new RequestTimeoutHandler(TimeProvider.System));
        services.AddTransient<ClientHeaderHandler>();
        services.AddTransient<TransientRetryHandler>();
        services.AddTransient<BearerTokenHandler>();

        // Scoped, so the surfaces sharing a circuit share one copy of the user's lists. Never
        // singleton: that would be one user's lists served to every circuit on the server.
        services.TryAddScoped(provider =>
        {
            var state = ActivatorUtilities.CreateInstance<VariableListState>(provider);
            state.CountsEndedApart = provider.GetService<Blazor.EndedVariablesSwitch>()?.On == true;
            return state;
        });

        if (options.AccessLinks is { } accessLinks)
        {
            services.TryAddSingleton(accessLinks);
        }

        var codePicker = options.Features.CodePicker;
        services.TryAddSingleton(provider => new Blazor.CodePickerSwitch(
            codePicker ?? FeatureOn(provider.GetService<IConfiguration>(), nameof(MuninExplorerFeatures.CodePicker))));

        var advancedSearch = options.Features.AdvancedSearch;
        services.TryAddSingleton(provider => new Blazor.AdvancedSearchSwitch(
            advancedSearch ?? FeatureOn(provider.GetService<IConfiguration>(), nameof(MuninExplorerFeatures.AdvancedSearch))));

        var meshSearch = options.Features.MeshSearch;
        services.TryAddSingleton(provider => new Blazor.MeshSearchSwitch(
            meshSearch ?? FeatureOn(provider.GetService<IConfiguration>(), nameof(MuninExplorerFeatures.MeshSearch))));

        var autofitColumns = options.Features.AutofitColumns;
        services.TryAddSingleton(provider => new Blazor.AutofitColumnsSwitch(
            autofitColumns ?? FeatureOn(provider.GetService<IConfiguration>(), nameof(MuninExplorerFeatures.AutofitColumns))));

        var delkildePage = options.Features.DelkildePage;
        services.TryAddSingleton(provider => new Blazor.DelkildePageSwitch(
            delkildePage ?? FeatureOn(provider.GetService<IConfiguration>(), nameof(MuninExplorerFeatures.DelkildePage))));
        services.TryAddScoped<Blazor.DelkildePageProbe>();

        var kildePlaces = options.Features.KildePlaces;
        services.TryAddSingleton(provider => new Blazor.KildePlacesSwitch(
            kildePlaces ?? FeatureOn(provider.GetService<IConfiguration>(), nameof(MuninExplorerFeatures.KildePlaces))));

        var listPicker = options.Features.ListPicker;
        services.TryAddSingleton(provider => new Blazor.ListPickerSwitch(
            listPicker ?? FeatureOn(provider.GetService<IConfiguration>(), nameof(MuninExplorerFeatures.ListPicker))));

        var endedVariables = options.Features.EndedVariablesSection;
        services.TryAddSingleton(provider => new Blazor.EndedVariablesSwitch(
            endedVariables ?? FeatureOn(provider.GetService<IConfiguration>(), nameof(MuninExplorerFeatures.EndedVariablesSection))));

        var catalogueFormatting = options.Features.CatalogueFormatting;
        services.TryAddSingleton(provider => new Blazor.CatalogueFormattingSwitch(
            catalogueFormatting ?? FeatureOn(provider.GetService<IConfiguration>(), nameof(MuninExplorerFeatures.CatalogueFormatting))));

        services.AddHttpClient<IMuninExplorerClient, MuninExplorerClient>(client =>
        {
            // Trailing slash so relative routes ("api/explorer/...") resolve against the
            // base address instead of replacing its last segment.
            client.BaseAddress = new Uri(options.ApiBaseUrl.TrimEnd('/') + "/");

            // A backstop only: RequestTimeoutHandler holds each call to thirty seconds unless it asks
            // for longer, since a search still running at thirty is not going to be read. (Fhi.Metadata-phgeg)
            client.Timeout = RequestCeiling;
        })
        .ConfigurePrimaryHttpMessageHandler(PrimaryHandler)
        // Outermost, so the limit covers the token fetch and a retry as well as the call.
        .AddHttpMessageHandler<RequestTimeoutHandler>()
        // Identifies this component to Munin's observability — see ClientHeaderHandler.
        .AddHttpMessageHandler<ClientHeaderHandler>()
        // Attaches the host's user token when it supplies one. With no provider
        // registered the default supplies none and calls stay anonymous, which is what
        // public metadata browsing needs.
        .AddHttpMessageHandler<BearerTokenHandler>()
        // Innermost, so it repeats the network call and not the whole chain above it.
        .AddHttpMessageHandler<TransientRetryHandler>()
        // The pairing PooledConnectionLifetime asks for: with both set, the factory would discard
        // a pool every two minutes while the handler retires connections on its own schedule, and
        // which of the two refreshed DNS would be whichever fired first.
        .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

        return services;
    }

    /// <summary>
    /// Reads <c>MuninExplorer:ApiBaseUrl</c> from configuration
    /// (environment variable <c>MuninExplorer__ApiBaseUrl</c>), <c>MuninExplorer:AccessLinks</c> for
    /// <see cref="MuninExplorerOptions.AccessLinks"/>, and <c>MuninExplorer:Features</c> for
    /// <see cref="MuninExplorerOptions.Features"/>.
    /// </summary>
    public static IServiceCollection AddMuninExplorer(
        this IServiceCollection services,
        IConfiguration configuration,
        string? developmentFallback = null)
    {
        var fromConfiguration = configuration["MuninExplorer:ApiBaseUrl"];
        // Each key overrides helsedata's default only where it is set, so a host can drop one link with an empty value;
        // MuninExplorer:AccessLinks:<no|en>:<key> does the same for one language.
        var access = configuration.GetSection("MuninExplorer:AccessLinks");
        var defaults = Blazor.KildeAccessLinks.Helsedata;
        var languages = new[] { "no", "en" }
            .Where(language => access.GetSection(language).Exists())
            .ToDictionary(language => language, language => Links(access.GetSection(language)));
        var accessLinks = new Blazor.KildeAccessLinks(
            access["ApplicationHref"] ?? defaults.ApplicationHref,
            access["PersonalDataGuideHref"] ?? defaults.PersonalDataGuideHref,
            access["AnonymousDataGuideHref"] ?? defaults.AnonymousDataGuideHref,
            access["OpenDataHref"] ?? defaults.OpenDataHref)
        {
            Languages = languages.Count > 0 ? languages : null,
        };
        return services.AddMuninExplorer(o =>
        {
            o.ApiBaseUrl = string.IsNullOrWhiteSpace(fromConfiguration) ? developmentFallback : fromConfiguration;
            o.AccessLinks = accessLinks;
            o.Features.CodePicker = FeatureOn(configuration, nameof(MuninExplorerFeatures.CodePicker));
            o.Features.AdvancedSearch = FeatureOn(configuration, nameof(MuninExplorerFeatures.AdvancedSearch));
            o.Features.CatalogueFormatting = FeatureOn(configuration, nameof(MuninExplorerFeatures.CatalogueFormatting));
            o.Features.MeshSearch = FeatureOn(configuration, nameof(MuninExplorerFeatures.MeshSearch));
            o.Features.AutofitColumns = FeatureOn(configuration, nameof(MuninExplorerFeatures.AutofitColumns));
            o.Features.DelkildePage = FeatureOn(configuration, nameof(MuninExplorerFeatures.DelkildePage));
            o.Features.KildePlaces = FeatureOn(configuration, nameof(MuninExplorerFeatures.KildePlaces));
            o.Features.ListPicker = FeatureOn(configuration, nameof(MuninExplorerFeatures.ListPicker));
            o.Features.EndedVariablesSection = FeatureOn(configuration, nameof(MuninExplorerFeatures.EndedVariablesSection));
        });
    }

    private static Blazor.KildeAccessLinks Links(IConfiguration section) =>
        new(section["ApplicationHref"], section["PersonalDataGuideHref"], section["AnonymousDataGuideHref"], section["OpenDataHref"]);
}
