namespace Fhi.Munin.Explorer.Contracts;

/// <summary>
/// Everything the components are allowed to know about fetching data.
/// </summary>
/// <remarks>
/// The RCL depends on this interface and never on <c>HttpClient</c>, configuration or any
/// host type — which is what lets the same component render inside helsedata's Optimizely
/// CMS and inside a standalone Blazor app. The implementation lives in
/// <c>Fhi.Munin.Explorer.Client</c>; a host is free to substitute its own.
/// <para>
/// A request for something that does not exist answers null, or an empty collection, rather than
/// throwing: an id in a URL the user edited is a normal event on a public page, not a fault.
/// Anything else — a 500, a timeout, a network failure — still throws, because that is a fault and
/// the caller has to be able to tell the two apart.
/// </para>
/// <para>
/// One of those throws has a type of its own. The API rate-limits per address, and a refusal on
/// that count comes back as <see cref="MuninExplorerRateLimitedException"/> rather than as the
/// general failure: it is neither a fault nor a "not published", and the only thing that helps is
/// waiting — which is why an implementation must not answer it with null, with an empty
/// collection, with <c>false</c> from one of the writes below, or with a retry of its own. The
/// reasoning is on the exception.
/// </para>
/// <para>
/// The <c>my/lists</c> methods follow the same rule in the shape a write can take it: one that names
/// a list the signed-in user does not have answers <c>false</c> rather than throwing — null from a
/// read, the export and the share, <see cref="DesiredDataOutcome.NotFound"/> from a
/// <see cref="DesiredDataResult"/> write — because a list deleted in another tab is the same ordinary
/// event as an edited id. They are, with the obsolete <see cref="RedeemIdentityLinkAsync"/>, the only
/// part of this interface that needs a token, and the only writes that refuse a non-null argument
/// with an <see cref="ArgumentException"/> before anything is sent — an oversized batch, see
/// <see cref="MaxVariablesPerBatch"/>. They are not the only methods that can:
/// <see cref="GetKodeverkCodesAsync"/> refuses a path segment it cannot carry the same way.
/// </para>
/// <para>
/// Those same <c>my/lists</c> methods answer a 401/403 as
/// <see cref="MuninExplorerUnauthorizedException"/> rather than the general failure, for a host
/// that declares <c>IsAuthenticated</c> true while its token provider sends nothing the API
/// accepts — the RCL cannot verify that claim, only the API's answer to it.
/// </para>
/// </remarks>
public interface IMuninExplorerClient
{
    /// <summary>Search published variables: one row per variable and datasamling it is delivered from.</summary>
    /// <remarks>
    /// The server orders with the variable code as a secondary key, so rows sharing a value come
    /// back in the same sequence every time — which is what keeps paging through a sorted result
    /// from showing the same row twice.
    /// <para>
    /// A variable in three datasamlinger is three rows sharing one <see cref="VariableSummary.Id"/>,
    /// each with that datasamling's period and statistics flag; <see cref="VariableSummary.RowKey"/>
    /// tells them apart and <see cref="Page{T}.TotalCount"/> counts rows. An API older than the
    /// opt-in answers one row per variable, with <see cref="VariableSummary.RowKey"/> null.
    /// </para>
    /// </remarks>
    /// <param name="search">Free-text search. Null or empty returns unfiltered results.</param>
    /// <param name="filter">Facet narrowing on top of the search. Null, or <see cref="VariableFilter.None"/>, narrows nothing.</param>
    /// <param name="page">1-based page number.</param>
    /// <param name="pageSize">Rows per page.</param>
    /// <param name="sort">Order to sort by. Defaults to the API's own order.</param>
    /// <param name="direction">Direction to sort in.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<Page<VariableSummary>> SearchVariablesAsync(
        string? search,
        VariableFilter? filter = null,
        int page = 1,
        int pageSize = 25,
        SortField sort = SortField.Default,
        SortDirection direction = SortDirection.Ascending,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The distinct variable ids a search matches, unpaged. Not the rows <see cref="SearchVariablesAsync"/>
    /// pages through — see <see cref="GetVariableRowsAsync"/>. The default throws: this interface is on the feed.
    /// </summary>
    Task<VariableIdSet> GetVariableIdsAsync(
        string? search,
        VariableFilter? filter = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(GetVariableIdsAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// The (variable, datasamling) rows <see cref="SearchVariablesAsync"/> would page through, unpaged,
    /// for saving a whole result row by row.
    /// </summary>
    /// <remarks>
    /// Throws <see cref="HttpRequestException"/> with <see cref="System.Net.HttpStatusCode.NotFound"/>
    /// from an API older than the route. The default throws <see cref="NotSupportedException"/>: this
    /// interface is on the feed, and a host implementing it keeps building on the upgrade.
    /// </remarks>
    /// <param name="search">Same free-text search as <see cref="SearchVariablesAsync"/>.</param>
    /// <param name="filter">Same narrowing as <see cref="SearchVariablesAsync"/>.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    Task<VariableRowSet> GetVariableRowsAsync(
        string? search,
        VariableFilter? filter = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(GetVariableRowsAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// Fetch the filter facets and their counts. The counts count rows, as
    /// <see cref="SearchVariablesAsync"/> does, so a facet total equals the list total.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The counts are cross-filtered, so pass the same <paramref name="search"/> and
    /// <paramref name="filter"/> the variable search used or the numbers will describe a different
    /// selection than the list beside them.
    /// </para>
    /// <para>
    /// A facet does not narrow itself: the API drops the selection made <em>in</em> a facet before
    /// counting that facet, so choosing one kilde leaves the other kilder listed with the counts
    /// they would add. It is the selection in the <em>other</em> facets that moves those numbers,
    /// which is what makes a filter reversible without a second request.
    /// </para>
    /// </remarks>
    /// <param name="search">Same free-text search as <see cref="SearchVariablesAsync"/>.</param>
    /// <param name="filter">Same narrowing as <see cref="SearchVariablesAsync"/>.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    /// <param name="language">
    /// The language to resolve facet display names in, as a two-letter code — <c>"nb"</c> or
    /// <c>"en"</c>. Sent as <c>Accept-Language</c>. The datatype facet's name is resolved server
    /// side from editable master data, so it follows this rather than being mapped by the caller.
    /// Null leaves the header off and takes the API's own default.
    /// <para>
    /// A parameter rather than something configured once on the client, which was considered and
    /// does not work here: the language is a <see cref="Fhi.Munin.Explorer.Contracts"/> consumer's
    /// per-render state, not its per-application state. Two explorers can sit on one page in two
    /// languages, and helsedata serves /no/ and /en/ from one application — a delegating handler or
    /// a culture provider registered in DI cannot tell those apart, and would label one of them
    /// wrongly. It has to travel with the call that asks.
    /// </para>
    /// </param>
    Task<FilterOptions> GetFiltersAsync(
        string? search = null,
        VariableFilter? filter = null,
        string? language = null,
        CancellationToken cancellationToken = default);

    /// <summary>The fields an avansert søk condition can test (<see cref="VariableFilter.Conditions"/>). The default
    /// answers empty, so a host's own implementation that predates this member gets no avansert søk, not a failure.</summary>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ConditionField>>([]);

    /// <summary>The fields as <see cref="GetConditionFieldsAsync(CancellationToken)"/> lists them, and the opt-in fields
    /// <paramref name="optInFields"/> names as well (<see cref="ConditionField.MeshField"/>). The default ignores them.</summary>
    /// <param name="optInFields">Field tokens the API lists only when asked for; an API that predates one leaves it out.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(
        IReadOnlyCollection<string> optInFields, CancellationToken cancellationToken = default) =>
        GetConditionFieldsAsync(cancellationToken);

    /// <summary>MeSH descriptors for the avansert søk term picker: an exact descriptor id, or a name or Norwegian
    /// synonym starting with <paramref name="text"/>, exact matches first. Empty below two characters, and from an
    /// API that predates the route; the default answers empty too.</summary>
    /// <param name="text">What the reader typed; at most 200 characters.</param>
    /// <param name="limit">The most terms to return, 1 to 50.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<IReadOnlyList<MeshTerm>> SearchMeshTermsAsync(string text, int limit = 20, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MeshTerm>>([]);

    /// <summary>List all kilder with summary metadata.</summary>
    /// <remarks>Not paged — the API returns the full list in one array.</remarks>
    /// <param name="search">Case-insensitive substring match on name, code or short name.</param>
    /// <param name="kildeType">Restrict to one kildetype, e.g. <c>sentraltHelseregister</c>.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
        string? search = null,
        string? kildeType = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The vocabulary behind the curated properties the kilde list carries: one entry per key its
    /// <see cref="KildeSummary.AdditionalProperties"/> bag can hold. Empty when the API serves none.
    /// </summary>
    /// <remarks>
    /// The same shape as <see cref="KildeDetail.PropertyMetadata"/>, and for the same reason —
    /// <c>additionalProperties</c> is a bag of stored codes with no dictionary beside it, so a
    /// caller drawing a word for one of those codes needs the vocabulary that defines it. The
    /// detail endpoints ship theirs with the record; the list does not, because the vocabulary is
    /// global rather than per kilde and repeating it on every row would send it some sixty times.
    /// This is the list's half, served as a sibling of it.
    /// <para>
    /// No language parameter, deliberately, and it is the one thing that would look like an
    /// omission: <see cref="GetKilderAsync"/> is fetched language-agnostically and its rows are
    /// rendered to whichever reader is looking, so a caller switching language without refetching
    /// has to be able to switch the words too. That means reading
    /// <see cref="PropertyMetadataEntry.OptionsJson"/>, which carries both labels, rather than
    /// <see cref="PropertyMetadataEntry.Options"/>, which carries the one the request asked for.
    /// </para>
    /// <para>
    /// The one member here with a body, and it answers nothing. This interface is already on the
    /// feed, and a version there cannot be taken back from whoever restored it — so it is a
    /// contract with hosts rather than a seam inside this package, and anything implementing it
    /// instead of consuming <c>MuninExplorerClient</c> stops compiling on upgrade when a member
    /// arrives without a default. Empty is a working answer rather than a placeholder: it is the
    /// state a caller reaches anyway when the endpoint is unreachable, and
    /// <c>KildeSearch</c> already treats that as labels lost and nothing else — the coded facets
    /// show the catalogue's own tokens. What it costs is that a host which never overrides it gets
    /// CURIEs on two facets silently, which is the price of not breaking the ones that have not
    /// caught up; anything louder would be a page-level failure over a label.
    /// </para>
    /// </remarks>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<IReadOnlyList<PropertyMetadataEntry>> GetKildePropertyMetadataAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PropertyMetadataEntry>>([]);

    /// <summary>Fetch one kilde with its delkilde/datasamling tree. Null when no such kilde is published.</summary>
    Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The id of the kilde a link's code names (<c>?kilde=dar</c>): with or without «K_», in any case, with the reader's
    /// ÆØÅ. Null when no published kilde has it, or two do.
    /// </summary>
    /// <remarks>
    /// Carries a default body, answering null, so a host implementing this contract itself keeps building; its readers
    /// then get the not-found view for a code link, and id links work as before.
    /// </remarks>
    Task<Guid?> FindKildeIdByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        Task.FromResult<Guid?>(null);

    /// <summary>
    /// Fetch the kilde's navigation tree — ids, names and counts only. Null when no such kilde is
    /// published. Prefer this over <see cref="GetKildeAsync"/> when all that is needed is a tree.
    /// </summary>
    Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetch the kilde's navigation tree, and say whether it also holds the datasamlinger an administrator has
    /// force-published that have no variable a reader can see. The list of kilder counts those.
    /// </summary>
    /// <remarks>
    /// Such a datasamling has a <see cref="HierarchyDatasamling.VariableCount"/> of 0. A Munin older than the
    /// parameter ignores it and answers the tree without them. The default body does the same, so a host
    /// implementing this contract itself keeps building.
    /// </remarks>
    /// <param name="id">The kilde's id.</param>
    /// <param name="includeForcePublished">Include them. False answers as the overload without the parameter does.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    Task<KildeHierarchy?> GetKildeHierarchyAsync(
        Guid id,
        bool includeForcePublished,
        CancellationToken cancellationToken = default) =>
        GetKildeHierarchyAsync(id, cancellationToken);

    /// <summary>Fetch one datasamling. Null when no such datasamling is published.</summary>
    Task<DatasamlingDetail?> GetDatasamlingAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Fetch one delkilde. Null when it is not published, and for every id from a Munin without the route.</summary>
    /// <remarks>The default answers null, so a host with a client of its own still compiles and links no delkilde page.</remarks>
    Task<DelkildeDetail?> GetDelkildeAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<DelkildeDetail?>(null);

    /// <summary>
    /// Fetch one instrument — the questionnaire or scale a variable was collected with. Null when
    /// the instrument is unknown, disabled, or linked to no variable the explorer publishes.
    /// </summary>
    /// <remarks>
    /// The ids come from <see cref="VariableDetail.Instruments"/>. The variables themselves are not
    /// in the answer; ask <see cref="SearchVariablesAsync"/> with
    /// <see cref="VariableFilter.InstrumentIds"/> for those.
    /// <para>
    /// It has a body for the reason <see cref="GetKildePropertyMetadataAsync"/> does, and answers
    /// the same way that one does: this interface is already on the feed, and a member arriving
    /// without a default stops the build of any host that implements the contract rather than
    /// consuming <c>MuninExplorerClient</c>. Null is what the rest of this package already treats
    /// as "no such instrument", so a host that has not caught up draws a variable's instruments and
    /// a not-found page behind them, rather than failing anywhere.
    /// </para>
    /// </remarks>
    /// <param name="id">The instrument's id.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<InstrumentDetail?> GetInstrumentAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<InstrumentDetail?>(null);

    /// <summary>Fetch one variable with version history, kodeverk and statistics. Null when not published.</summary>
    /// <param name="id">The variable's id.</param>
    /// <param name="includeHistorical">
    /// Include variables whose every version has expired. Off by default, so a search result and a
    /// detail page agree on what exists.
    /// </param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<VariableDetail?> GetVariableAsync(
        Guid id,
        bool includeHistorical = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetch one variable as delivered from one datasamling: that datasamling's period, statistics
    /// type and statistics. Null when not published, or not in that datasamling.
    /// </summary>
    /// <remarks>
    /// <see cref="DatasamlingReference.DataFrom"/> and <see cref="DatasamlingReference.DataTo"/> are
    /// filled for every datasamling in the answer. The default ignores
    /// <paramref name="datasamlingId"/> and answers the variable as <see cref="GetVariableAsync(Guid, bool, CancellationToken)"/>
    /// does, so a host implementing this interface keeps building and still draws a detail.
    /// </remarks>
    /// <param name="id">The variable's id.</param>
    /// <param name="includeHistorical">As on the overload without a datasamling.</param>
    /// <param name="datasamlingId">The datasamling; null is the variable's primary one, as the other overload answers.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    Task<VariableDetail?> GetVariableAsync(
        Guid id,
        bool includeHistorical,
        Guid? datasamlingId,
        CancellationToken cancellationToken = default) =>
        GetVariableAsync(id, includeHistorical, cancellationToken);

    /// <summary>
    /// The detail of the variable a link's code names (<c>?variabel=V_MFR.KJONN</c>), in any case and with the reader's
    /// ÆØÅ, as by its id. Null when no published variable has it, or its one-letter fold names two.
    /// </summary>
    /// <remarks>
    /// Carries a default body, answering null, so a host implementing this contract itself keeps building. While this
    /// answers null, <see cref="Blazor.VariableExplorer"/> writes no code into its own links and keeps naming variables
    /// by id; a code link that arrives anyway opens as a search for the code. A null is taken as that variable's alone,
    /// and is not asked again: for each variable a reader opens the explorer sends at most two requests, a
    /// <see cref="GetVariableAsync(Guid, bool, CancellationToken)"/> to learn the code and then this, besides the detail
    /// the view itself reads and the lookup of a code link the reader arrives by.
    /// </remarks>
    Task<VariableDetail?> GetVariableByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        Task.FromResult<VariableDetail?>(null);

    /// <summary>
    /// Fetch every published version of a variable, newest and oldest alike. Empty when the
    /// variable does not exist.
    /// </summary>
    Task<IReadOnlyList<VariableVersion>> GetVariableTimelineAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetch the code values behind one of a variable's kodeverk links. Null when the catalogue
    /// publishes none for it.
    /// </summary>
    /// <remarks>
    /// Its own call rather than part of <see cref="GetVariableAsync(Guid, bool, CancellationToken)"/>, because a kodeverk can run
    /// to hundreds of codes and most readers never open one. Ask for it when a reader says so.
    /// <para>
    /// Null covers three cases the caller cannot usefully tell apart, and all of which read as "no
    /// codes to show": a <c>HelsefagligKodeverk</c> link, whose values the API does not serve at all
    /// — <see cref="KodeverkLink.HasCodeValues"/> is false on those, so a UI can keep from asking; a
    /// reference the upstream code register does not know; and a variable that is not published.
    /// A fault still throws, the same rule the rest of this interface follows.
    /// </para>
    /// <para>
    /// Both the type and the reference are carried in the request path, so neither may contain a
    /// part that is nothing but dots — <c>..</c> would address a different endpoint on the same
    /// host, and no escaping survives the normalisation that makes it do so. One that does is
    /// refused with an <see cref="ArgumentException"/> before any request is made.
    /// </para>
    /// </remarks>
    /// <param name="variableId">The variable the link hangs off.</param>
    /// <param name="kodeverkType">The link's <see cref="KodeverkLink.KodeverkType"/>, verbatim apart from the dot rule above.</param>
    /// <param name="kodeverkReference">The link's <see cref="KodeverkLink.KodeverkReference"/>, verbatim apart from the dot rule above.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<KodeverkCodes?> GetKodeverkCodesAsync(
        Guid variableId,
        string kodeverkType,
        string kodeverkReference,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Searches a variable's code list by code or term, one page at a time: the search-first picker for a list too large
    /// to tick (ICD-10, NKPK, ATC). Null when the variable or the link is unknown.
    /// </summary>
    /// <remarks>
    /// <paramref name="query"/> needs a letter or a digit and at most 100 characters; the API refuses others, which arrives as an
    /// <see cref="HttpRequestException"/>. The path rule of <see cref="GetKodeverkCodesAsync"/> applies to the type and
    /// the reference. <c>take</c> is 1 to 100. The default refuses, so an implementation written before this member
    /// still builds.
    /// </remarks>
    Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
        Guid variableId,
        string kodeverkType,
        string kodeverkReference,
        string query,
        int skip = 0,
        int take = 50,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(SearchKodeverkCodesAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// The codes directly under <paramref name="node"/> in a variable's code tree, or the top level when it is null.
    /// Null when the variable or the link is unknown; <c>take</c> is 1 to 100. The default refuses, as
    /// <see cref="SearchKodeverkCodesAsync"/>'s does.
    /// </summary>
    Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
        Guid variableId,
        string kodeverkType,
        string kodeverkReference,
        string? node,
        int skip = 0,
        int take = 50,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(GetKodeverkCodeChildrenAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// How many codes one choice covers: 1 for a code, otherwise the codes in a node with everything under it, or in a
    /// range. Null when the
    /// variable, the link or the code is unknown. The choice's own type and reference are the link asked. The default
    /// refuses, as <see cref="SearchKodeverkCodesAsync"/>'s does.
    /// </summary>
    Task<int?> CountKodeverkCodesAsync(
        Guid variableId,
        DesiredCodeChoice choice,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(CountKodeverkCodesAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// How many codes several choices from one code list cover together, each code counted once: E11 with everything
    /// under it and the block E10-E14 count E10-E14's codes. Null when the variable, the link or a choice is unknown.
    /// </summary>
    /// <remarks>
    /// Every choice must name the same type and reference, the link asked, and there must be 1 to 200 of them; others are
    /// refused with an <see cref="ArgumentException"/> before any request is made. The default refuses, as
    /// <see cref="SearchKodeverkCodesAsync"/>'s does.
    /// </remarks>
    Task<int?> CountKodeverkCodesUnionAsync(
        Guid variableId,
        IReadOnlyList<DesiredCodeChoice> choices,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(CountKodeverkCodesUnionAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    // ------------------------------------------------------------------ the user's own variable lists
    // `api/explorer/my/lists` needs an IMuninExplorerTokenProvider registered before AddMuninExplorer;
    // without one every call throws MuninExplorerUnauthorizedException: a host fault, not an empty list.

    /// <summary>
    /// The largest number of variable ids the API accepts in one batch add or remove.
    /// </summary>
    /// <remarks>
    /// Declared on the contract rather than inside the client because the ceiling belongs to the
    /// API: a host substituting its own <see cref="IMuninExplorerClient"/> is talking to the same
    /// endpoint and meets the same limit. A caller with more ids than this splits them itself —
    /// <c>ids.Chunk(IMuninExplorerClient.MaxVariablesPerBatch)</c> — and calls once per chunk.
    /// <para>
    /// The splitting is left to the caller on purpose. One call either happens or does not; a
    /// split does not, and a client that quietly turned 2500 ids into two requests would leave the
    /// list holding the first 2000 when the second failed, with nothing in the return value to say
    /// so. A caller doing the splitting knows how far it got, which is what it needs to retry or to
    /// tell the user.
    /// </para>
    /// <para>
    /// A <c>static readonly</c> field rather than a <c>const</c>, which reads identically at the
    /// call site and behaves differently across the package boundary: a const literal is copied
    /// into the host's IL when the host compiles, so a host that restored a newer
    /// <c>Fhi.Munin.Explorer</c> after the API raised its ceiling would keep chunking at the old
    /// number while this assembly's own check used the new one. This way the shipped package is
    /// the single answer.
    /// </para>
    /// </remarks>
    static readonly int MaxVariablesPerBatch = 2000;

    /// <summary>The signed-in user's saved variable lists, newest changes and all. Empty when they have none.</summary>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default);

    /// <summary>Create a list for the signed-in user and return it as the API stored it.</summary>
    /// <remarks>
    /// The API trims the name and refuses one that is empty or longer than 200 characters, with a
    /// message in the caller's language. That refusal is a <c>400</c> and therefore throws: it is
    /// something the user must be told about, not an absence to render.
    /// </remarks>
    /// <param name="name">What to call the list.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    /// <exception cref="MuninExplorerListQuotaException">The person already holds as many lists as Munin allows.</exception>
    Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rename one of the signed-in user's lists. False when they have no list with that id.
    /// </summary>
    /// <remarks>
    /// The name is the only thing a list has to change, which is why this is a rename rather than
    /// an update taking the whole record — the API's own body carries nothing else either.
    /// </remarks>
    /// <param name="id">The list to rename.</param>
    /// <param name="name">What to call it instead.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<bool> RenameMyListAsync(Guid id, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Delete one of the signed-in user's lists, and everything in it. False when they have no list
    /// with that id.
    /// </summary>
    /// <param name="id">The list to delete.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<bool> DeleteMyListAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of what is in a list. Null when the signed-in user has no list with that id.
    /// </summary>
    /// <remarks>
    /// Paged where <see cref="GetMyListsAsync"/> is not, because a list is as long as the user made
    /// it. The API clamps <paramref name="pageSize"/> to at most 1000 and both numbers to at least
    /// 1, and the page that comes back says which size it actually used.
    /// </remarks>
    /// <param name="id">The list to read.</param>
    /// <param name="page">1-based page number.</param>
    /// <param name="pageSize">Entries per page. The API's own default is 100 and its ceiling is 1000.</param>
    /// <param name="kildeIds">
    /// Optional: only the entries whose variable belongs to one of these kilder, and several of
    /// them union rather than intersect. Null or empty is every kilde, never none.
    /// <para>
    /// The API narrows before it counts and pages, so <c>TotalCount</c> and the pages describe the
    /// same rows — this is not a filter a caller could get the same answer from by sieving a page
    /// it already has. What it cannot return is an entry whose variable has left the catalogue:
    /// with no row in the read model it belongs to no kilde, so only an unfiltered read carries
    /// those.
    /// </para>
    /// </param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<Page<VariableListItem>?> GetMyListVariablesAsync(
        Guid id,
        int page = 1,
        int pageSize = 100,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of a list's entries, only its ended ones (<paramref name="ended"/> true), only the rest (false), or all
    /// (null). Ended means the variable's version has ended in the catalogue; an entry whose variable has left the
    /// catalogue counts as not ended.
    /// </summary>
    /// <remarks>
    /// Needs a Munin with the split (Munin #7908); an older one ignores <paramref name="ended"/> and answers every entry.
    /// The default body, for a host's own client, ignores
    /// <paramref name="ended"/> for false and null and answers an empty page for true, so such a client draws no
    /// ended section and keeps the ended entries in the main table.
    /// </remarks>
    Task<Page<VariableListItem>?> GetMyListVariablesAsync(
        Guid id,
        bool? ended,
        int page = 1,
        int pageSize = 100,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        ended == true
            ? Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem> { Items = [], PageNumber = page, Size = pageSize })
            : GetMyListVariablesAsync(id, page, pageSize, kildeIds, cancellationToken);

    /// <summary>
    /// Add variables to one of the signed-in user's lists. False when they have no list with that id.
    /// </summary>
    /// <remarks>
    /// Adding a variable the list already holds is not an error — the API stores each id once, so a
    /// caller need not work out the difference before calling. An empty collection is a legitimate
    /// call and is still sent: the answer says whether the list exists.
    /// </remarks>
    /// <param name="id">The list to add to.</param>
    /// <param name="variableIds">
    /// The variables to add, at most <see cref="MaxVariablesPerBatch"/> of them. More than that is
    /// refused with an <see cref="ArgumentException"/> before any request is made, rather than sent
    /// and answered with a <c>400</c> the caller has to unpack.
    /// </param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    /// <exception cref="MuninExplorerListQuotaException">The add would take the person past the rows Munin allows across their lists.</exception>
    Task<bool> AddVariablesToMyListAsync(
        Guid id,
        IReadOnlyCollection<Guid> variableIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Add (variable, datasamling) items to one of the signed-in user's lists. False when they have
    /// no list with that id.
    /// </summary>
    /// <remarks>
    /// The API refuses a datasamling that is not one of the variable's own with a <c>400</c>, which
    /// throws. An item the list already holds is skipped, as with <see cref="AddVariablesToMyListAsync"/>.
    /// The default sends the variables through <see cref="AddVariablesToMyListAsync"/>, which saves a
    /// variable's one open datasamling and is refused for a variable in several.
    /// </remarks>
    /// <param name="id">The list to add to.</param>
    /// <param name="items">The items, at most <see cref="MaxVariablesPerBatch"/>, refused before sending otherwise.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    /// <exception cref="MuninExplorerListQuotaException">The add would take the person past the rows Munin allows across their lists.</exception>
    Task<bool> AddItemsToMyListAsync(
        Guid id,
        IReadOnlyCollection<VariableDatasamlingKey> items,
        CancellationToken cancellationToken = default) =>
        AddVariablesToMyListAsync(id, [.. items.Select(i => i.VariableId).Distinct()], cancellationToken);

    /// <summary>
    /// Remove (variable, datasamling) items from one of the signed-in user's lists, leaving the same
    /// variable from another datasamling where it is. False when they have no list with that id.
    /// </summary>
    /// <remarks>
    /// The default sends the variables through <see cref="RemoveVariablesFromMyListAsync"/>, which
    /// takes each variable out from every datasamling.
    /// </remarks>
    /// <param name="id">The list to remove from.</param>
    /// <param name="items">The items, at most <see cref="MaxVariablesPerBatch"/>.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    Task<bool> RemoveItemsFromMyListAsync(
        Guid id,
        IReadOnlyCollection<VariableDatasamlingKey> items,
        CancellationToken cancellationToken = default) =>
        RemoveVariablesFromMyListAsync(id, [.. items.Select(i => i.VariableId).Distinct()], cancellationToken);

    /// <summary>
    /// Remove variables from one of the signed-in user's lists, from every datasamling they were
    /// saved from. False when they have no list with that id.
    /// </summary>
    /// <remarks>
    /// Removing an id the list does not hold is not an error either, for the same reason adding a
    /// duplicate is not. The batch ceiling is the same one, and is enforced here the same way.
    /// </remarks>
    /// <param name="id">The list to remove from.</param>
    /// <param name="variableIds">The variables to remove, at most <see cref="MaxVariablesPerBatch"/> of them.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<bool> RemoveVariablesFromMyListAsync(
        Guid id,
        IReadOnlyCollection<Guid> variableIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the reader's "Ønskede data" annotation against one variable in one of their lists,
    /// or clears it.
    /// </summary>
    /// <remarks>
    /// Answers with more than "was it yours", as every <see cref="DesiredDataResult"/> write here does.
    /// The API caps the text at 500 characters and refuses a longer one with a <c>400</c> naming the
    /// ceiling, which is a refusal of something the reader typed rather than a fault — so it comes back as
    /// <see cref="DesiredDataOutcome.Refused"/> with the ceiling attached, not as a throw and not
    /// as a silent success. A caller that cannot draw that distinction leaves the reader typing
    /// into a field that keeps refusing without saying so.
    /// <para>
    /// Clearing and writing are the same call: null, empty, or nothing but whitespace removes the
    /// text, which is what the API does with a blank body. Chosen codes stay: clear them with
    /// <see cref="SetMyListItemDesiredCodesAsync"/>. The text is trimmed on the way
    /// out because the API trims it on the way in, so the caller is told about the length the API
    /// will actually measure.
    /// </para>
    /// <para>
    /// Carries a default body, like <see cref="ExportListAsync"/> and
    /// <see cref="GetKildePropertyMetadataAsync"/> and for the same reader: this interface is
    /// already on the feed, and a host that implements it rather than consuming
    /// <c>MuninExplorerClient</c> would otherwise stop building on the upgrade. The default refuses
    /// rather than reporting a save that never happened.
    /// </para>
    /// </remarks>
    /// <param name="id">The list the variable is in.</param>
    /// <param name="variableId">The variable to annotate. Spelled <c>variabelId</c> in the route.</param>
    /// <param name="freeText">
    /// What the reader wants from this variable. Null, empty or whitespace clears the text; chosen codes stay.
    /// </param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<DesiredDataResult> SetMyListDesiredDataAsync(
        Guid id,
        Guid variableId,
        string? freeText,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(SetMyListDesiredDataAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// <see cref="SetMyListDesiredDataAsync"/> for one item, by <see cref="VariableListItem.ItemId"/>:
    /// the route that still answers when the variable is in the list from several datasamlinger,
    /// where the variable's own route answers <c>409</c>.
    /// </summary>
    /// <remarks>The default refuses, for the reason <see cref="SetMyListDesiredDataAsync"/>'s does.</remarks>
    /// <param name="id">The list the item is in.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="freeText">Null, empty or whitespace clears the text; chosen codes stay.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
        Guid id,
        Guid itemId,
        string? freeText,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(SetMyListItemDesiredDataAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// <see cref="SetMyListItemDesiredDataAsync"/> with the chosen codes: the free text and every choice the item keeps,
    /// replacing the stored ones. An empty <paramref name="choices"/> clears them.
    /// </summary>
    /// <remarks>
    /// The API checks every choice against the variable's code list: one it cannot find is
    /// <see cref="DesiredDataOutcome.Refused"/> with <see cref="DesiredDataResult.InvalidIndex"/>, more than it stores is
    /// Refused with <see cref="DesiredDataResult.MaxSelections"/>, and a list it cannot read now is
    /// <see cref="DesiredDataOutcome.ListUnavailable"/>. Nothing is stored then. The default refuses, for the reason
    /// <see cref="SetMyListDesiredDataAsync"/>'s does.
    /// </remarks>
    Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
        Guid id,
        Guid itemId,
        string? freeText,
        IReadOnlyList<DesiredCodeChoice> choices,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(SetMyListItemDesiredCodesAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary><see cref="SetMyListNotesAsync"/> for one item, by <see cref="VariableListItem.ItemId"/>.</summary>
    /// <remarks>The default refuses, for the reason <see cref="SetMyListDesiredDataAsync"/>'s does.</remarks>
    /// <param name="id">The list the item is in.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="text">Null, empty or whitespace clears the notes.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    Task<DesiredDataResult> SetMyListItemNotesAsync(
        Guid id,
        Guid itemId,
        string? text,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(SetMyListItemNotesAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// Writes the reader's own notes ("Mine notater") on one variable in one of their lists, or
    /// clears them.
    /// </summary>
    /// <remarks>
    /// Answers the way <see cref="SetMyListDesiredDataAsync"/> does, with the same result: the API caps
    /// the notes at 2000 characters and a longer text comes back as
    /// <see cref="DesiredDataOutcome.Refused"/> with the ceiling attached. Null, empty or whitespace
    /// clears them, and the text is trimmed on the way out because the API trims it on the way in.
    /// <para>
    /// Carries a default body that refuses, for the reason <see cref="SetMyListDesiredDataAsync"/>
    /// does: a host implementing this interface itself keeps building on the upgrade.
    /// </para>
    /// </remarks>
    /// <param name="id">The list the variable is in.</param>
    /// <param name="variableId">The variable the notes are about. Spelled <c>variabelId</c> in the route.</param>
    /// <param name="text">The notes. Null, empty or whitespace clears them.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<DesiredDataResult> SetMyListNotesAsync(
        Guid id,
        Guid variableId,
        string? text,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(SetMyListNotesAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// The reader's chosen variables as a file — xlsx, csv, or a zip when codebooks come too.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Anonymous, unlike the rest of <c>my/lists</c>: the ids travel in the body, so the endpoint
    /// has no need to know whose list they came from. That is why it lives under
    /// <c>api/explorer/lists</c> rather than <c>my/lists</c>, and why no token is required.
    /// </para>
    /// <para>
    /// The ceiling here is the API's own <c>MaxVariabelCount</c> of 2000, which is not the same
    /// number as <see cref="MaxVariablesPerBatch"/>, and is enforced server-side with a 400 that
    /// names it.
    /// </para>
    /// <para>
    /// Carries a default body, like <see cref="GetKildePropertyMetadataAsync"/> and for the same
    /// reader: a host that implements this contract rather than consuming
    /// <c>MuninExplorerClient</c> would otherwise stop building on the upgrade, and a version
    /// already on the feed cannot be taken back from whoever restored it. The default refuses
    /// rather than answering emptily — an empty file is a worse answer than a clear no.
    /// </para>
    /// </remarks>
    /// <param name="variableIds">The variables to export.</param>
    /// <param name="format">Xlsx or Csv. Csv with codebooks answers with a zip.</param>
    /// <param name="includeKodeverk">Whether to include the codebooks alongside the variables.</param>
    /// <param name="kildeIdFilter">Optional: only the variables belonging to one kilde.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    [Obsolete("Use ExportMyListAsync for the reader's own list, with its \"Ønskede data\", or ExportItemsAsync for a list nobody has saved. ExportListAsync is removed in 3.0.0.")]
    Task<ExportedList> ExportListAsync(
        IReadOnlyCollection<Guid> variableIds,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        Guid? kildeIdFilter = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(ExportListAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// A list nobody has saved — say a signed-out reader's — as a file, one line per (variable, datasamling): xlsx,
    /// csv, or a zip when codebooks come too. The supported successor to <see cref="ExportListAsync"/>.
    /// </summary>
    /// <remarks>
    /// Anonymous, like <see cref="ExportListAsync"/>, and on the same route: the items travel in the body. The API's
    /// ceiling is 2000 items; more is refused with an <see cref="ArgumentException"/> before anything is sent.
    /// Its default body throws <see cref="NotSupportedException"/>, so a host that implements this interface itself
    /// still builds after the upgrade and says plainly that it has no such export.
    /// </remarks>
    /// <param name="items">The rows to export, each a variable and the datasamling it was chosen from.</param>
    /// <param name="explorerPageUrl">The host's Explorer page, for links in the file; null leaves them out.</param>
    /// <param name="format">Xlsx or Csv. Csv with codebooks answers with a zip.</param>
    /// <param name="includeKodeverk">Whether to include the codebooks alongside the variables.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    /// <returns>The file, named and typed by the API.</returns>
    /// <exception cref="MuninExplorerRateLimitedException">The API's rate limiter refused the request.</exception>
    /// <exception cref="HttpRequestException">The API refused or failed the export.</exception>
    Task<ExportedList> ExportItemsAsync(
        IReadOnlyCollection<VariableDatasamlingKey> items,
        Uri? explorerPageUrl = null,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(ExportItemsAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// One of the signed-in reader's lists as a file, with each variable's "Ønskede data" filled in: xlsx, csv,
    /// or a zip when codebooks come too.
    /// </summary>
    /// <remarks>
    /// Authenticated, unlike <see cref="ExportListAsync"/>: the annotations belong to the reader's list, so the API
    /// reads the list itself rather than ids from the body. <paramref name="kildeIds"/> narrows it the way it
    /// narrows <see cref="GetMyListVariablesAsync(Guid, int, int, IReadOnlyCollection{Guid}?, CancellationToken)"/>, ended entries included. The API's ceiling is
    /// 2000 variables. Carries a default body for the reader <see cref="ExportListAsync"/> names.
    /// </remarks>
    /// <param name="id">The list to export.</param>
    /// <param name="format">Xlsx or Csv. Csv with codebooks answers with a zip.</param>
    /// <param name="includeKodeverk">Whether to include the codebooks alongside the variables.</param>
    /// <param name="kildeIds">When non-empty, only the variables from these kilder.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    /// <returns>The file, or <see langword="null"/> when the list is not the reader's or no longer exists.</returns>
    Task<ExportedList?> ExportMyListAsync(
        Guid id,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(ExportMyListAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>Exports with links to the host's Explorer page, without its search state or fragment.</summary>
    /// <remarks>Existing client implementations retain their export behavior through the default overload.</remarks>
    Task<ExportedList?> ExportMyListAsync(
        Guid id,
        Uri? explorerPageUrl,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        ExportMyListAsync(id, format, includeKodeverk, kildeIds, cancellationToken);

    /// <summary>Exports as the overload above does, leaving the list's ended variables out when <paramref name="excludeEnded"/> is true.</summary>
    /// <remarks>
    /// Needs a Munin with the field (Munin #7908); an older one ignores it and exports them. The default body, for a
    /// host's own client, ignores <paramref name="excludeEnded"/>.
    /// </remarks>
    Task<ExportedList?> ExportMyListAsync(
        Guid id,
        Uri? explorerPageUrl,
        bool excludeEnded,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        ExportMyListAsync(id, explorerPageUrl, format, includeKodeverk, kildeIds, cancellationToken);

    /// <summary>
    /// Everything a search matches, as the file helsedata.no's variable search downloads: an xlsx workbook,
    /// a csv, or a zip of two csv files when codebooks come too.
    /// </summary>
    /// <remarks>
    /// Anonymous, like the search itself, and with no 2000 ceiling: the API reads the search and
    /// <paramref name="filter"/> itself rather than a list of ids, and answers 400 only past 100 000
    /// variables. It answers 503 when the codebooks cannot be fetched, rather than leaving them out of the
    /// file. Carries a default body for hosts that implement this interface themselves.
    /// </remarks>
    /// <param name="search">The search text, as passed to <see cref="SearchVariablesAsync"/>.</param>
    /// <param name="filter">The filters, as passed to <see cref="SearchVariablesAsync"/>.</param>
    /// <param name="format">Xlsx or Csv. Csv with codebooks answers with a zip.</param>
    /// <param name="includeKodeverk">Whether to include the codebooks alongside the variables.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away.</param>
    /// <returns>The file, named and typed by the API.</returns>
    /// <exception cref="MuninExplorerRateLimitedException">The API's rate limiter refused the request.</exception>
    /// <exception cref="HttpRequestException">The API refused or failed the export.</exception>
    Task<ExportedList> ExportVariablesAsync(
        string? search,
        VariableFilter? filter,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(ExportVariablesAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>Exports with links to the host's Explorer page, without its search state or fragment.</summary>
    /// <remarks>Existing client implementations retain their export behavior through the default overload.</remarks>
    Task<ExportedList> ExportVariablesAsync(
        string? search,
        VariableFilter? filter,
        Uri? explorerPageUrl,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        CancellationToken cancellationToken = default) =>
        ExportVariablesAsync(search, filter, format, includeKodeverk, cancellationToken);

    /// <summary>
    /// Redeem a code minted on the reader's other login, so both logins become one person and the
    /// lists saved under either are visible from both.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Authenticated, and against the signed-in user the token names: the code says which other
    /// login to join, never which account is doing the joining. The endpoint is symmetric — either
    /// side may mint and either may redeem — so this is the redeeming half only, which is the half
    /// this package needs. Minting belongs where the reader can read the code off the screen.
    /// </para>
    /// <para>
    /// A refusal comes back as an <see cref="IdentityLinkOutcome"/> rather than an exception,
    /// because every refusal the endpoint is designed to give is something to tell the reader in
    /// their own language. A 429 still throws
    /// <see cref="MuninExplorerRateLimitedException"/>, like every other write.
    /// </para>
    /// <para>
    /// Carries a default body for the same reader <see cref="ExportListAsync"/> does: a host that
    /// implements this contract itself would otherwise stop building on the upgrade, and a version
    /// already on the feed cannot be taken back from whoever restored it.
    /// </para>
    /// </remarks>
    /// <param name="code">
    /// The code as the reader typed it. Case, hyphens and the characters people substitute for the
    /// ones on screen are all the API's to normalise, so it is sent as given rather than cleaned up
    /// here — two normalisers that disagree refuse codes the server would have taken.
    /// </param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    [Obsolete("RedeemIdentityLinkAsync has no caller in this package or its hosts. It is removed in 3.0.0.")]
    Task<IdentityLinkOutcome> RedeemIdentityLinkAsync(
        string? code,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(RedeemIdentityLinkAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// Store a snapshot of a list behind a share code, and return the code.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Anonymous, like <see cref="ExportListAsync"/>: the snapshot travels in the body, and anyone
    /// holding the code can read it for 90 days. So the items are posted with the display fields and
    /// <see cref="VariableListItem.DesiredDataCodes"/> only — never
    /// <see cref="VariableListItem.DesiredDataFreeText"/>, <see cref="VariableListItem.DesiredDataType"/> or
    /// <see cref="VariableListItem.Notes"/>, which stay private. The field names are the
    /// ones Runa posts, so a code made here opens in Runa and the other way round.
    /// </para>
    /// <para>
    /// For a list that is not saved. The list view shares the reader's saved lists with
    /// <see cref="ShareMyListAsync"/>, whose code stops working when the list is deleted; this one's does not.
    /// </para>
    /// <para>
    /// The API refuses an empty list, a blank name, a name over 200 characters, more than 10 000
    /// items or a snapshot over 512 KB (524,288 characters, about 990 full items) with a 400, which throws. Carries a default body for the reader
    /// <see cref="ExportListAsync"/> gives.
    /// </para>
    /// </remarks>
    /// <param name="name">The list's name, shown to whoever opens the code.</param>
    /// <param name="items">The variables in the order they should be shown.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    /// <returns>The code, as the API minted it: 6 or 10 upper-case letters or digits.</returns>
    Task<string> ShareListAsync(
        string name,
        IReadOnlyCollection<VariableListItem> items,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(ShareListAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// Share one of the reader's saved lists behind a share code, and return the code. Null when the list is
    /// gone or was never the reader's.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="ShareListAsync"/>, nothing travels in the body: the API builds the snapshot from the stored
    /// list, with the chosen codes but without notes or the desired-data text, and ties the code to the list, so
    /// deleting the list makes the code answer 404. It still expires after 90 days. Needs the reader's token, as the
    /// rest of <c>my/lists</c> does; a 401 or 403 throws <see cref="MuninExplorerUnauthorizedException"/>. An empty
    /// list, or one over 10 000 items, is a 400 and throws.
    /// </remarks>
    /// <param name="id">The saved list's id.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    /// <returns>The code, as the API minted it, or null for a list the reader does not have.</returns>
    Task<string?> ShareMyListAsync(Guid id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(ShareMyListAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// What the import of one of the reader's lists left behind: the rows that matched no variable, the
    /// repeated rows with the status <see cref="ListImportStatuses.Duplicate"/>, and the items whose notes, desired data
    /// or some of the picked codes were left off. Null for a list that was not imported, is not the reader's, or is gone.
    /// </summary>
    /// <remarks>
    /// Only a list with <see cref="VariableList.ImportedFrom"/> set has one. A 401 or 403 throws
    /// <see cref="MuninExplorerUnauthorizedException"/> and a 429 <see cref="MuninExplorerRateLimitedException"/>.
    /// The default answers null, so a host's own implementation that predates this member shows no report rather than
    /// failing.
    /// </remarks>
    /// <param name="id">The saved list's id.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<ListImportReport?> GetMyListImportReportAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListImportReport?>(null);

    /// <summary>
    /// Hide an imported list's report for good: <see cref="VariableList.ImportReportDismissed"/> is true from then on.
    /// False when the list was not imported, is not the reader's, or is gone.
    /// </summary>
    /// <remarks>A 401 or 403 throws <see cref="MuninExplorerUnauthorizedException"/> and a 429
    /// <see cref="MuninExplorerRateLimitedException"/>. Carries a default body for the reader <see cref="ExportListAsync"/> names.</remarks>
    /// <param name="id">The saved list's id.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<bool> DismissMyListImportReportAsync(Guid id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(DismissMyListImportReportAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// Remove one row from an imported list's report, once the reader has dealt with it. False when the list or the
    /// row is not the reader's, or is gone.
    /// </summary>
    /// <remarks>A 401 or 403 throws <see cref="MuninExplorerUnauthorizedException"/> and a 429
    /// <see cref="MuninExplorerRateLimitedException"/>. Carries a default body for the reader <see cref="ExportListAsync"/> names.</remarks>
    /// <param name="id">The saved list's id.</param>
    /// <param name="entryId">The row's <see cref="ListImportNotFound.EntryId"/>.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<bool> RemoveMyListImportEntryAsync(Guid id, Guid entryId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(RemoveMyListImportEntryAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");

    /// <summary>
    /// Read a shared list back by its code. Null when the code is unknown, expired or malformed.
    /// </summary>
    /// <remarks>
    /// Case-insensitive. A code that is not 6 or 10 ASCII letters or digits answers null without a
    /// request, since the API cannot have minted it. The snapshot is read tolerantly — see
    /// <see cref="SharedList"/>. Carries a default body for the reader
    /// <see cref="ExportListAsync"/> gives.
    /// </remarks>
    /// <param name="code">The code as the reader typed it or the link carried it.</param>
    /// <param name="cancellationToken">Cancelled when the caller goes away — in a Blazor host, when the component is disposed.</param>
    Task<SharedList?> GetSharedListAsync(
        string? code,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"This {nameof(IMuninExplorerClient)} does not implement {nameof(GetSharedListAsync)}. " +
            "Consume MuninExplorerClient, or implement the member.");
}
