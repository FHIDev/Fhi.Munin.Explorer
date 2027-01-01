using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Logging;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Client;

/// <summary>
/// <see cref="IMuninExplorerClient"/> over the public Munin Explorer API.
/// </summary>
internal sealed class MuninExplorerClient(
    HttpClient httpClient, ILogger<MuninExplorerClient>? logger = null, MissingRoutes? missingRoutes = null)
    : IMuninExplorerClient
{
    private readonly MissingRoutes _missingRoutes = missingRoutes ?? new();

    // AddMuninExplorer's AddLogging is what makes this resolvable, not the default: ActivatorUtilities,
    // which AddHttpClient builds a typed client with, throws rather than substituting one for a
    // service it cannot satisfy. The default is for the tests, which new this up. Guarded: ExplorerLog.
    private readonly ILogger? _logger = ExplorerLog.Guard(logger);

    // Shared by the client and any test host, so a serialisation difference cannot
    // quietly appear between them.
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        // See NullAsEmptyCollections. Without it an explicit "additionalProperties": null in the
        // payload lands in a property the contract declares non-nullable, and the first read of it
        // throws while rendering.
        Converters = { new NullAsEmptyCollections() },

        // The same failure in the other shape that does not refuse a null — see NullAsEmptyStrings,
        // and AGENTS.md under "What an explicit null does" for the properties that still refuse one.
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { NullAsEmptyStrings.Modifier } }
    };

    public async Task<Page<VariableSummary>> SearchVariablesAsync(
        string? search,
        VariableFilter? filter = null,
        int page = 1,
        int pageSize = 25,
        SortField sort = SortField.Default,
        SortDirection direction = SortDirection.Ascending,
        CancellationToken cancellationToken = default)
    {
        var url = $"api/explorer/variables?{RowsPerDatasamling}&page={page}&size={pageSize}";
        if (!string.IsNullOrWhiteSpace(search))
        {
            url += $"&search={Uri.EscapeDataString(search)}";
        }

        url = WithFilter(url, filter);

        // The default order has no token: it is what the API does when no sort arrives, so it sends
        // only a non-default direction. Every chosen field sends both, so the URL says which order it
        // asked for — Navn included, which is not the default order (Fhi.Metadata-bgvdh).
        if (sort != SortField.Default)
        {
            url += $"&sort={SortToken(sort)}&sortDir={DirectionToken(direction)}";
        }
        else if (direction != SortDirection.Ascending)
        {
            url += $"&sortDir={DirectionToken(direction)}";
        }

        // A search with no hits is an empty page from Munin, never a 404.
        return await GetOrNullAsync<Page<VariableSummary>>(url, cancellationToken, alwaysServed: "api/explorer/variables")
            ?? new Page<VariableSummary>();
    }

    public async Task<VariableIdSet> GetVariableIdsAsync(
        string? search,
        VariableFilter? filter = null,
        CancellationToken cancellationToken = default)
    {
        var url = WithFilter("api/explorer/variables/ids" + Query(("search", search)), filter);

        // The route has no id to miss, so a 404 means an API older than it, not an empty result.
        // The URL stays out of the message: it carries the reader's search, and the caller logs this.
        return await GetOrNullAsync<VariableIdSet>(url, cancellationToken)
            ?? throw new HttpRequestException(
                "api/explorer/variables/ids answered 404: this Munin API predates the route.",
                inner: null,
                HttpStatusCode.NotFound);
    }

    public async Task<VariableRowSet> GetVariableRowsAsync(
        string? search,
        VariableFilter? filter = null,
        CancellationToken cancellationToken = default)
    {
        var url = WithFilter("api/explorer/variables/rows" + Query(("search", search)), filter);

        return await GetOrNullAsync<VariableRowSet>(url, cancellationToken)
            ?? throw new HttpRequestException(
                "api/explorer/variables/rows answered 404: this Munin API predates the route.",
                inner: null,
                HttpStatusCode.NotFound);
    }

    // The opt-in to one row per (variable, datasamling); without it the API answers one per variable,
    // which a deployed older package keys on (Fhi.Metadata-d07al.1).
    private const string RowsPerDatasamling = "rader=datasamling";

    /// <summary>Every download's limit: past a cold code-list fetch, under Munin's 300-second ingress.</summary>
    internal static readonly TimeSpan ExportTimeout = TimeSpan.FromSeconds(150);

    private static readonly (string, string?) Rader = ("rader", "datasamling");

    public async Task<FilterOptions> GetFiltersAsync(
        string? search = null,
        VariableFilter? filter = null,
        string? language = null,
        CancellationToken cancellationToken = default)
    {
        // The same narrowing the variable search was given, so the counts describe the list beside
        // them. The API is what makes a facet not narrow itself — see the remarks on the interface.
        var url = WithFilter("api/explorer/filters" + Query(Rader, ("search", search)), filter);

        return await GetOrNullAsync<FilterOptions>(url, cancellationToken, language, alwaysServed: "api/explorer/filters")
               ?? new FilterOptions();
    }

    public async Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
        string? search = null,
        string? kildeType = null,
        CancellationToken cancellationToken = default)
    {
        var url = "api/explorer/kilder" + Query(("search", search), ("kildeType", kildeType));

        return await GetOrNullAsync<IReadOnlyList<KildeSummary>>(url, cancellationToken, alwaysServed: "api/explorer/kilder") ?? [];
    }

    public async Task<IReadOnlyList<PropertyMetadataEntry>> GetKildePropertyMetadataAsync(
        CancellationToken cancellationToken = default) =>
        // The route is the API's own spelling — a sibling of api/explorer/kilder rather than a
        // field on it, because the vocabulary is one row per key and not one per kilde. No
        // Accept-Language: the entries carry optionsJson with every label in it, and a caller that
        // renders one response to readers in two languages is the case that field exists for.
        await GetOrNullAsync<IReadOnlyList<PropertyMetadataEntry>>(
            "api/explorer/kilder/egenskaper", cancellationToken, alwaysServed: "api/explorer/kilder/egenskaper") ?? [];

    private const string ConditionFieldsRoute = "api/explorer/variables/vilkar";

    public Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(CancellationToken cancellationToken = default) =>
        GetConditionFieldsAsync([], cancellationToken);

    public async Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(
        IReadOnlyCollection<string> optInFields, CancellationToken cancellationToken = default)
    {
        var query = string.Join('&', optInFields.Select(field => "felter=" + Uri.EscapeDataString(field)));
        var url = query.Length == 0 ? ConditionFieldsRoute : ConditionFieldsRoute + "?" + query;

        try
        {
            return await GetOrNullAsync<IReadOnlyList<ConditionField>>(url, cancellationToken, alwaysServed: ConditionFieldsRoute) ?? [];
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // An API without the route has no fields to offer. The search beside the form still works.
            return [];
        }
    }

    public async Task<IReadOnlyList<MeshTerm>> SearchMeshTermsAsync(string text, int limit = 20, CancellationToken cancellationToken = default)
    {
        var url = $"api/explorer/mesh/search?q={Uri.EscapeDataString(text)}&limit={Math.Clamp(limit, 1, 50)}";
        return await GetOrNullAsync<IReadOnlyList<MeshTerm>>(url, cancellationToken, alwaysServed: "api/explorer/mesh/search") ?? [];
    }

    public Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetOrNullAsync<KildeDetail>($"api/explorer/kilder/{id}", cancellationToken);

    public async Task<Guid?> FindKildeIdByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        KildeCodes.IsLinkCode(code)
            ? (await GetOrNullAsync<KildeCodeMatch>(
                $"api/explorer/kilder/code/{Uri.EscapeDataString(code.Trim())}", cancellationToken))?.Id
            : null;

    private sealed record KildeCodeMatch([property: JsonPropertyName("id")] Guid Id, [property: JsonPropertyName("code")] string Code);

    public Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetOrNullAsync<KildeHierarchy>($"api/explorer/kilder/{id}/hierarchy", cancellationToken);

    public Task<DatasamlingDetail?> GetDatasamlingAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetOrNullAsync<DatasamlingDetail>($"api/explorer/datasamling/{id}", cancellationToken);

    public Task<DelkildeDetail?> GetDelkildeAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetOrNullAsync<DelkildeDetail>($"api/explorer/delkilder/{id}", cancellationToken);

    // Singular, like api/explorer/datasamling/{id} and unlike api/explorer/kilder/{id} and delkilder/{id}:
    // the route is the API's own spelling either way.
    public Task<InstrumentDetail?> GetInstrumentAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetOrNullAsync<InstrumentDetail>($"api/explorer/instrument/{id}", cancellationToken);

    public Task<VariableDetail?> GetVariableAsync(
        Guid id,
        bool includeHistorical = false,
        CancellationToken cancellationToken = default) =>
        GetVariableAsync(id, includeHistorical, datasamlingId: null, cancellationToken);

    public Task<VariableDetail?> GetVariableAsync(
        Guid id,
        bool includeHistorical,
        Guid? datasamlingId,
        CancellationToken cancellationToken = default)
    {
        // Only sent when set: the API defaults to false and to the primary datasamling, and a shorter URL caches better.
        var url = $"api/explorer/variables/{id}" + Query(
            ("includeHistorical", includeHistorical ? "true" : null),
            ("datasamlingId", datasamlingId?.ToString("D")));

        return GetOrNullAsync<VariableDetail>(url, cancellationToken);
    }

    public async Task<VariableDetail?> GetVariableByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        if (!VariableCodes.IsLinkCode(code))
        {
            return null;
        }

        try
        {
            return await GetOrNullAsync<VariableDetail>(
                // Historical variables too: the link names one variable, whatever its versions' status.
                $"api/explorer/variables/code/{Uri.EscapeDataString(code.Trim())}?includeHistorical=true", cancellationToken);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
        {
            // 409: the code's one-letter fold names two variables, so the link names neither (Fhi.Metadata-9huq2.27).
            return null;
        }
    }

    public async Task<IReadOnlyList<VariableVersion>> GetVariableTimelineAsync(
        Guid id,
        CancellationToken cancellationToken = default) =>
        await GetOrNullAsync<IReadOnlyList<VariableVersion>>($"api/explorer/variables/{id}/timeline", cancellationToken) ?? [];

    public Task<KodeverkCodes?> GetKodeverkCodesAsync(
        Guid variableId,
        string kodeverkType,
        string kodeverkReference,
        CancellationToken cancellationToken = default)
    {
        // Both segments are escaped, and both need it for a different reason. The type is one of
        // three enum names today and safe as it stands, but it is the API's vocabulary rather than
        // ours and is passed through verbatim. The reference genuinely varies: V-AK sends dotted
        // OIDs, V-KK sends integers, and helsefaglige references like "NCMP-NCSP-NCRP" are free
        // text — a reference carrying a slash would otherwise be read as two path segments and
        // answer 404 for a link the catalogue does publish. Escaping is not enough on its own for
        // a dot segment, which no escaping survives; see EscapePathSegment.
        return GetOrNullAsync<KodeverkCodes>(CodesRoute(variableId, kodeverkType, kodeverkReference), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
        Guid variableId,
        string kodeverkType,
        string kodeverkReference,
        string query,
        int skip = 0,
        int take = 50,
        CancellationToken cancellationToken = default) =>
        GetOrNullAsync<KodeverkCodePage>(
            $"{CodesRoute(variableId, kodeverkType, kodeverkReference)}/search?q={Uri.EscapeDataString(query ?? "")}&skip={skip}&take={take}",
            cancellationToken);

    /// <inheritdoc/>
    public Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
        Guid variableId,
        string kodeverkType,
        string kodeverkReference,
        string? node,
        int skip = 0,
        int take = 50,
        CancellationToken cancellationToken = default)
    {
        var at = string.IsNullOrEmpty(node) ? "" : $"node={Uri.EscapeDataString(node)}&";
        return GetOrNullAsync<KodeverkCodePage>(
            $"{CodesRoute(variableId, kodeverkType, kodeverkReference)}/children?{at}skip={skip}&take={take}",
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<int?> CountKodeverkCodesAsync(
        Guid variableId,
        DesiredCodeChoice choice,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(choice);
        var which = choice.Kind switch
        {
            DesiredCodeKinds.Node => $"node={Uri.EscapeDataString(choice.Code)}",
            DesiredCodeKinds.Range => $"fra={Uri.EscapeDataString(choice.Code)}&til={Uri.EscapeDataString(choice.To ?? "")}",
            _ => $"kode={Uri.EscapeDataString(choice.Code)}",
        };
        var count = await GetOrNullAsync<KodeverkCodeCount>(
            $"{CodesRoute(variableId, choice.KodeverkType, choice.KodeverkReference)}/count?{which}",
            cancellationToken);
        return count?.Count;
    }

    /// <inheritdoc/>
    public async Task<int?> CountKodeverkCodesUnionAsync(
        Guid variableId,
        IReadOnlyList<DesiredCodeChoice> choices,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(choices);
        if (choices.Count is 0 or > MaxUnionChoices)
        {
            throw new ArgumentException($"Count 1 to {MaxUnionChoices} choices at a time, not {choices.Count}.", nameof(choices));
        }

        var first = choices[0];
        if (choices.Any(c => c.KodeverkType != first.KodeverkType || c.KodeverkReference != first.KodeverkReference))
        {
            throw new ArgumentException("Every choice in one union count must come from the same code list.", nameof(choices));
        }

        var query = string.Join("&", choices.Select(choice => choice.Kind switch
        {
            DesiredCodeKinds.Node => $"node={Uri.EscapeDataString(choice.Code)}",
            DesiredCodeKinds.Range => $"intervall={Uri.EscapeDataString($"{choice.Code}..{choice.To}")}",
            _ => $"kode={Uri.EscapeDataString(choice.Code)}",
        }));
        var count = await GetOrNullAsync<KodeverkCodeCount>(
            $"{CodesRoute(variableId, first.KodeverkType, first.KodeverkReference)}/count-union?{query}",
            cancellationToken);
        return count?.Count;
    }

    // The API's own ceiling on one union count; the picker skips the count while an imported item is over it.
    private const int MaxUnionChoices = 200;

    private static string CodesRoute(Guid variableId, string kodeverkType, string kodeverkReference) =>
        $"api/explorer/variables/{variableId}"
        + $"/kodeverk/{EscapePathSegment(kodeverkType, nameof(kodeverkType))}"
        + $"/{EscapePathSegment(kodeverkReference, nameof(kodeverkReference))}/codes";

    // ------------------------------------------------------------------ the user's own variable lists

    public async Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
        // A user with no lists is answered with an empty array, never a 404.
        await GetOrNullAsync<IReadOnlyList<VariableList>>(
            MyLists, cancellationToken, requiresAuthentication: true, alwaysServed: MyLists) ?? [];

    public async Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        using var response = await SendAsync(HttpMethod.Post, MyLists, new NameBody(name), cancellationToken);

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new MuninExplorerUnauthorizedException();
        }

        await ThrowIfListQuotaAsync(response, cancellationToken).ConfigureAwait(false);

        // 201 with the stored list as its body. A 400 — an empty name, or one over 200 characters —
        // is thrown by EnsureSuccessStatusCode, because a name the user typed and the API refused
        // is something to tell them about rather than an absence to render.
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<VariableList>(Json, cancellationToken)
               ?? throw new InvalidOperationException(
                   $"{MyLists} answered {(int)response.StatusCode} without a list in the body, so there is "
                   + "nothing to return. The endpoint answers 201 with the created list.");
    }

    public Task<bool> RenameMyListAsync(Guid id, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);

        return SendForFoundAsync(HttpMethod.Put, MyList(id), new NameBody(name), cancellationToken);
    }

    public Task<bool> DeleteMyListAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendForFoundAsync(HttpMethod.Delete, MyList(id), body: null, cancellationToken);

    public Task<Page<VariableListItem>?> GetMyListVariablesAsync(
        Guid id,
        int page = 1,
        int pageSize = 100,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        GetMyListVariablesAsync(id, ended: null, page, pageSize, kildeIds, cancellationToken);

    /// <inheritdoc />
    public async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
        Guid id,
        bool? ended,
        int page = 1,
        int pageSize = 100,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default)
    {
        // Both always sent, unlike the optional parameters on the read endpoints: this one is
        // behind a token and never cached publicly, so there is no shorter URL worth having, and a
        // page that says which page it is beats one that leaves it implied.
        var url = new StringBuilder($"{MyListVariables(id)}?page={page}&size={pageSize}");

        // Repeated rather than comma-joined: that is what the API's Guid[] binder reads, and it is
        // the spelling a reader of the network tab can check against the endpoint.
        foreach (var kildeId in kildeIds ?? [])
        {
            url.Append("&kildeId=").Append(kildeId.ToString("D"));
        }

        // Left out when null: without it Munin answers every entry, as before the parameter.
        if (ended is { } split)
        {
            url.Append("&ended=").Append(split ? "true" : "false");
        }

        var result = await GetOrNullAsync<Page<VariableListItem>>(
            url.ToString(), cancellationToken, requiresAuthentication: true);

        return result is null ? null : WithDerivedTotalPages(result);
    }

    public Task<bool> AddVariablesToMyListAsync(
        Guid id,
        IReadOnlyCollection<Guid> variableIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(variableIds);
        RefuseAnOversizedBatch(variableIds.Count, nameof(variableIds));

        return AddVariablesCoreAsync(id, variableIds, cancellationToken);
    }

    private async Task<bool> AddVariablesCoreAsync(
        Guid id,
        IReadOnlyCollection<Guid> variableIds,
        CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, MyListVariables(id), new VariableIdsBody(variableIds), cancellationToken);

        await ThrowIfListQuotaAsync(response, cancellationToken).ConfigureAwait(false);

        return Found(response);
    }

    public async Task<bool> AddItemsToMyListAsync(
        Guid id,
        IReadOnlyCollection<VariableDatasamlingKey> items,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        RefuseAnOversizedBatch(items.Count, nameof(items));

        using var response = await SendAsync(HttpMethod.Post, MyListVariables(id), new ItemsBody(items), cancellationToken);

        // Munin names the refused (variable, datasamling) pairs, or only the variables when it is older, so a caller can say which rows it refused.
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var refused = await RefusedItemsAsync(response, cancellationToken).ConfigureAwait(false);
            throw new ListItemsRefusedException(
                refused?.VariableIds is { Count: > 0 } ids ? ids : null, refused?.Items is { Count: > 0 } pairs ? pairs : null);
        }

        await ThrowIfListQuotaAsync(response, cancellationToken).ConfigureAwait(false);

        return Found(response);
    }

    // Only a 409 naming one of the two quota codes with a positive limit is the quota; any other 409 throws as before.
    private async Task ThrowIfListQuotaAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode != HttpStatusCode.Conflict)
        {
            return;
        }

        ListQuotaBody? body;

        try
        {
            body = await response.Content.ReadFromJsonAsync<ListQuotaBody>(Json, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            // The 409 still throws, as any other 409 does; only the reading of it as the quota is lost.
            _logger?.LogWarning(cause, "a 409 body could not be read");
            return;
        }

        ListQuotaKind? kind = body?.Code switch
        {
            "list-limit" => ListQuotaKind.Lists,
            "row-limit" => ListQuotaKind.Rows,
            _ => null
        };

        if (kind is { } k && body!.Limit is > 0 and var limit)
        {
            throw new MuninExplorerListQuotaException(k, limit, string.IsNullOrWhiteSpace(body.Error) ? null : body.Error);
        }
    }

    /// <summary>Munin's 409 for a person at a list quota (Fhi.Metadata-oiips.57).</summary>
    private sealed record ListQuotaBody(
        [property: JsonPropertyName("error")] string? Error,
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("limit")] int? Limit);

    private static async Task<RefusedItemsBody?> RefusedItemsAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<RefusedItemsBody>(Json, cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Munin's 400 for items whose datasamling is not the variable's own.</summary>
    private sealed record RefusedItemsBody(
        [property: JsonPropertyName("variabelIds")] IReadOnlyList<Guid>? VariableIds,
        [property: JsonPropertyName("refusedItems")] IReadOnlyList<VariableDatasamlingKey>? Items);

    public Task<bool> RemoveItemsFromMyListAsync(
        Guid id,
        IReadOnlyCollection<VariableDatasamlingKey> items,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        RefuseAnOversizedBatch(items.Count, nameof(items));

        // A DELETE with a body, as RemoveVariablesFromMyListAsync explains.
        return SendForFoundAsync(HttpMethod.Delete, MyListVariables(id), new ItemsBody(items), cancellationToken);
    }

    public Task<bool> RemoveVariablesFromMyListAsync(
        Guid id,
        IReadOnlyCollection<Guid> variableIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(variableIds);
        RefuseAnOversizedBatch(variableIds.Count, nameof(variableIds));

        // A DELETE carrying a body, which is unusual enough to be worth saying out loud: the API
        // takes the ids to remove the same way the add takes the ids to add, so the two calls
        // differ only in the verb. Sending them as a query string instead would put up to 2000
        // GUIDs — some 74 000 characters — in a URL, which no server accepts.
        return SendForFoundAsync(
            HttpMethod.Delete, MyListVariables(id), new VariableIdsBody(variableIds), cancellationToken);
    }

    /// <inheritdoc/>
    public Task<DesiredDataResult> SetMyListDesiredDataAsync(
        Guid id,
        Guid variableId,
        string? freeText,
        CancellationToken cancellationToken = default) =>
        WriteDesiredDataAsync(MyListVariableDesiredData(id, variableId), freeText, cancellationToken);

    /// <inheritdoc/>
    public Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
        Guid id,
        Guid itemId,
        string? freeText,
        CancellationToken cancellationToken = default) =>
        WriteDesiredDataAsync($"{MyList(id)}/items/{itemId}/desired-data", freeText, cancellationToken);

    /// <inheritdoc/>
    public Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
        Guid id,
        Guid itemId,
        string? freeText,
        IReadOnlyList<DesiredCodeChoice> choices,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(choices);
        return WriteDesiredDataAsync($"{MyList(id)}/items/{itemId}/desired-data", freeText, cancellationToken, choices);
    }

    private async Task<DesiredDataResult> WriteDesiredDataAsync(
        string route,
        string? freeText,
        CancellationToken cancellationToken,
        IReadOnlyList<DesiredCodeChoice>? choices = null)
    {
        // Trimmed here because the API trims before it measures, so a caller told "612 of 500" got
        // the number the API used rather than one counting whitespace it was about to drop.
        var text = freeText?.Trim();
        var clearing = string.IsNullOrEmpty(text);

        // Type and text both null when clearing, so "", "   " and null are one request; the type goes with any text or
        // choice, pinning the shape written. Null choices (a text-only write) leave the stored ones as they are.
        var body = new DesiredDataBody(clearing && choices is not { Count: > 0 } ? null : FreeTextType, clearing ? null : text, choices);

        using var response = await SendAsync(HttpMethod.Put, route, body, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new DesiredDataResult(DesiredDataOutcome.NotFound);
        }

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            // Read rather than thrown, unlike CreateMyListAsync's 400: the reader's text is still
            // in the field they typed it into, and "could not save" would send them retyping
            // something the API will refuse identically. The ceiling comes out of the refusal so
            // no number is written down here to drift from the API's.
            var refusal = await ReadRefusalAsync(response, cancellationToken);

            return new DesiredDataResult(
                DesiredDataOutcome.Refused, refusal?.MaxLength, refusal?.Received, refusal?.MaxSelections, refusal?.Index);
        }

        // 503 with codes: the code list could not be read to check them, so nothing was stored.
        if (response.StatusCode == HttpStatusCode.ServiceUnavailable && choices is { Count: > 0 })
        {
            return new DesiredDataResult(DesiredDataOutcome.ListUnavailable);
        }

        // Same as the writes above: this endpoint is authenticated, so a 401/403 is thrown as its
        // own type rather than falling into the general failure below.
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new MuninExplorerUnauthorizedException();
        }

        response.EnsureSuccessStatusCode();

        return new DesiredDataResult(DesiredDataOutcome.Saved);
    }

    /// <inheritdoc/>
    public Task<DesiredDataResult> SetMyListNotesAsync(
        Guid id,
        Guid variableId,
        string? text,
        CancellationToken cancellationToken = default) =>
        WriteNotesAsync(MyListVariableNotes(id, variableId), text, cancellationToken);

    /// <inheritdoc/>
    public Task<DesiredDataResult> SetMyListItemNotesAsync(
        Guid id,
        Guid itemId,
        string? text,
        CancellationToken cancellationToken = default) =>
        WriteNotesAsync($"{MyList(id)}/items/{itemId}/notes", text, cancellationToken);

    private async Task<DesiredDataResult> WriteNotesAsync(string route, string? text, CancellationToken cancellationToken)
    {
        var trimmed = text?.Trim();
        var body = new NotesBody(string.IsNullOrEmpty(trimmed) ? null : trimmed);

        using var response = await SendAsync(HttpMethod.Put, route, body, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new DesiredDataResult(DesiredDataOutcome.NotFound);
        }

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var refusal = await ReadRefusalAsync(response, cancellationToken);

            return new DesiredDataResult(DesiredDataOutcome.Refused, refusal?.MaxLength, refusal?.Received);
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new MuninExplorerUnauthorizedException();
        }

        response.EnsureSuccessStatusCode();

        return new DesiredDataResult(DesiredDataOutcome.Saved);
    }

    /// <summary>The create and rename body, spelled the way the API spells it.</summary>
    /// <remarks>
    /// A private record rather than a public contract: a caller passes a name, and the envelope it
    /// travels in is this client's business. A host substituting its own
    /// <see cref="IMuninExplorerClient"/> writes its own, and is looking at the API for the shape
    /// either way. The wire name is explicit for the same reason every DTO's is.
    /// </remarks>
    private sealed record NameBody([property: JsonPropertyName("name")] string Name);

    /// <summary>The batch add and remove body, spelled the way the API spells it.</summary>
    /// <remarks>
    /// Private for the same reason <see cref="NameBody"/> is. The wire name matters more here:
    /// <c>variabelIds</c> is not what the web serialiser would derive from <c>VariableIds</c>, and
    /// a body whose one property is unrecognised binds to null — which the API answers as
    /// "request body is required", a message that says nothing about the spelling that caused it.
    /// </remarks>
    /// <summary>The body of a saved list's export; the list itself is in the route.</summary>
    private sealed record ExportMyListBody(
        [property: JsonPropertyName("format")] string Format,
        [property: JsonPropertyName("includeKodeverk")] bool IncludeKodeverk,
        [property: JsonPropertyName("kildeIds")] IReadOnlyCollection<Guid>? KildeIds,
        [property: JsonPropertyName("explorerPageUrl")] Uri? ExplorerPageUrl,
        [property: JsonPropertyName("excludeEnded"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ExcludeEnded = false);

    /// <summary>
    /// The export request. Named rather than anonymous, like the bodies beside it: the wire names
    /// carry the Norwegian stem, and an anonymous object puts that spelling out of reach of review.
    /// </summary>
    private sealed record ExportRequestBody(
        [property: JsonPropertyName("variabelIds")] IReadOnlyCollection<Guid> VariableIds,
        [property: JsonPropertyName("format")] string Format,
        [property: JsonPropertyName("includeKodeverk")] bool IncludeKodeverk,
        [property: JsonPropertyName("kildeIdFilter")] Guid? KildeIdFilter);

    /// <summary>The export by (variable, datasamling) items; the API reads <c>items</c> and ignores the ids beside them.</summary>
    private sealed record ExportItemsBody(
        [property: JsonPropertyName("variabelIds")] IReadOnlyCollection<Guid> VariableIds,
        [property: JsonPropertyName("items")] IReadOnlyCollection<VariableDatasamlingKey> Items,
        [property: JsonPropertyName("format")] string Format,
        [property: JsonPropertyName("includeKodeverk")] bool IncludeKodeverk,
        [property: JsonPropertyName("explorerPageUrl")] Uri? ExplorerPageUrl);

    /// <summary>
    /// The spelling the API accepts for <c>format</c>.
    /// </summary>
    /// <remarks>
    /// Written out rather than lowercasing the enum name. Both give the same two strings today, but
    /// only this one keeps saying so if a member is ever renamed - and the failure it guards against
    /// is silent in the worst way: a request for CSV that comes back as a spreadsheet.
    /// </remarks>
    private static string WireName(ExportFormat format) => format switch
    {
        ExportFormat.Xlsx => "xlsx",
        ExportFormat.Csv => "csv",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "No API wire name for this export format.")
    };

    private sealed record VariableIdsBody(
        [property: JsonPropertyName("variabelIds")] IReadOnlyCollection<Guid> VariableIds);

    /// <summary>The (variable, datasamling) add and remove body; the pair's own wire names spell each item.</summary>
    private sealed record ItemsBody(
        [property: JsonPropertyName("items")] IReadOnlyCollection<VariableDatasamlingKey> Items);

    /// <summary>The "Ønskede data" body, spelled the way the API spells it.</summary>
    /// <remarks>
    /// Private like <see cref="NameBody"/>. A null type and text are written (a clear); null selections are left
    /// out, which the API reads as «keep the stored choices».
    /// </remarks>
    private sealed record DesiredDataBody(
        [property: JsonPropertyName("type")] string? Type,
        [property: JsonPropertyName("freeText")] string? FreeText,
        [property: JsonPropertyName("selections"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<DesiredCodeChoice>? Selections = null);

    /// <summary>The notes body; a null text is what the API reads as a clear.</summary>
    private sealed record NotesBody([property: JsonPropertyName("text")] string? Text);

    /// <summary>What the API called the annotation the reader typed, as it spells it.</summary>
    /// <remarks>
    /// <c>ExplorerDesiredDataTypes.FreeText</c> on the API's side. Any other value is refused with
    /// a 400 whether or not text came with it, so this is not a string to guess at.
    /// </remarks>
    private const string FreeTextType = "freeText";

    /// <summary>The shape the API refuses with — the sentence, and the numbers behind it.</summary>
    /// <remarks>
    /// Only the numbers are read. The sentence follows the request's <c>Accept-Language</c>, which
    /// this call does not send, so a caller drawing it would show the API's default language to a
    /// reader who may not be reading in it.
    /// </remarks>
    private sealed record DesiredDataRefusal(
        [property: JsonPropertyName("maxLength")] int? MaxLength,
        [property: JsonPropertyName("received")] int? Received,
        [property: JsonPropertyName("maxSelections")] int? MaxSelections = null,
        [property: JsonPropertyName("index")] int? Index = null);

    /// <summary>Unpacks a refusal, answering null when the body is not one.</summary>
    /// <remarks>
    /// A 400 with an unreadable body is still a refusal — it is the ceiling that goes missing, not
    /// the refusal — so this must not throw and take the whole write down with it. Wider than the
    /// parser's own exceptions because not every reason is the parser's: a charset the runtime
    /// cannot resolve throws an invalid operation. Cancellation is the caller's and travels on.
    /// </remarks>
    private async Task<DesiredDataRefusal?> ReadRefusalAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<DesiredDataRefusal>(Json, cancellationToken);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            // Warning: the refusal stands, and what is lost is the ceiling the caller would have
            // named to the reader. The body is not logged — it is the API's, and reading it again
            // here is the very thing that just failed.
            _logger?.LogWarning(cause, "a refusal body could not be read");

            return null;
        }
    }

    private const string MyLists = "api/explorer/my/lists";

    private static string MyList(Guid id) => $"{MyLists}/{id}";

    private static string MyListVariables(Guid id) => $"{MyList(id)}/variables";

    private static string MyListExport(Guid id) => $"{MyList(id)}/export";

    private static string MyListShare(Guid id) => $"{MyList(id)}/share";

    private static string MyListImportReport(Guid id) => $"{MyList(id)}/import-report";

    /// <summary>The per-variable annotation route. The API spells the segment <c>variabelId</c>.</summary>
    private static string MyListVariableDesiredData(Guid id, Guid variableId) =>
        $"{MyListVariables(id)}/{variableId}/desired-data";

    private static string MyListVariableNotes(Guid id, Guid variableId) =>
        $"{MyListVariables(id)}/{variableId}/notes";

    /// <summary>Refuses a batch the API would refuse, before it costs a round trip.</summary>
    /// <remarks>
    /// The API answers an oversized batch with a 400 whose body names the ceiling — which
    /// <c>EnsureSuccessStatusCode</c> then throws away, leaving the caller an
    /// <see cref="HttpRequestException"/> reading "400 (Bad Request)" and nothing to act on. So the
    /// ceiling is checked here, where the message can say what it is and what to do about it.
    /// <para>
    /// Refused rather than split. See <see cref="IMuninExplorerClient.MaxVariablesPerBatch"/>: a
    /// split turns one call that either happened or did not into several that may have half
    /// happened, and the return value has no way to say which.
    /// </para>
    /// </remarks>
    private static void RefuseAnOversizedBatch(int count, string parameterName)
    {
        if (count <= IMuninExplorerClient.MaxVariablesPerBatch)
        {
            return;
        }

        throw new ArgumentException(
            $"{count} variable ids is more than the API takes in one call: the maximum batch size is "
            + $"{IMuninExplorerClient.MaxVariablesPerBatch}. Split them — "
            + $"ids.Chunk({nameof(IMuninExplorerClient)}.{nameof(IMuninExplorerClient.MaxVariablesPerBatch)}) — "
            + "and call once per batch, so a failure part-way through names the batch it stopped at.",
            parameterName);
    }

    /// <summary>
    /// Fills in the page count the <c>my/lists</c> variables envelope leaves out.
    /// </summary>
    /// <remarks>
    /// That envelope carries items, totalCount, page and size, and — alone among the paged
    /// endpoints — no totalPages. Deserialised into the shared <see cref="Page{T}"/> it would
    /// therefore read as zero pages of a hundred-odd entries, and a pager binding to it would
    /// render nothing at all: the failure this repository keeps meeting, a DTO's own default shown
    /// as though it were data.
    /// <para>
    /// Derived rather than modelled with a second paging type, because the number is not in doubt —
    /// the size in the answer is the one the API actually used, clamps and all. Only filled in when
    /// the API sent none, so the day the envelope grows a totalPages of its own, that is the number
    /// the caller sees rather than ours quietly standing in front of it.
    /// </para>
    /// </remarks>
    private static Page<T> WithDerivedTotalPages<T>(Page<T> page) =>
        page is { TotalPages: 0, TotalCount: > 0, Size: > 0 }
            ? page with { TotalPages = (page.TotalCount + page.Size - 1) / page.Size }
            : page;

    /// <summary>Sends a write and reports whether the list it named was the caller's to write to.</summary>
    /// <remarks>
    /// Every one of these endpoints answers 404 both for a list that does not exist and for one
    /// belonging to somebody else — deliberately, so a caller cannot learn which list ids are real
    /// by watching the difference. It reads as "no such list of yours" here, which is the only
    /// thing a caller can act on and the same not-a-fault the read endpoints map to null.
    /// <para>
    /// A 429 is not one of those, and never reaches this method: <see cref="SendAsync"/> throws it
    /// as <see cref="MuninExplorerRateLimitedException"/> first. Reading it as <c>false</c> would
    /// tell the reader their list is gone when it is only their request that was refused.
    /// </para>
    /// </remarks>
    private async Task<bool> SendForFoundAsync(
        HttpMethod method,
        string url,
        object? body,
        CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, url, body, cancellationToken);

        return Found(response);
    }

    private static bool Found(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        // These endpoints are authenticated, so a 401/403 is thrown rather than read as false —
        // returning false here would be indistinguishable from "a user with nothing saved".
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new MuninExplorerUnauthorizedException();
        }

        response.EnsureSuccessStatusCode();

        return true;
    }

    // A 429 is thrown here so every write, wherever it reads status, inherits it as every read does from
    // GetOrNullAsync, and a write that sends its own request does not. Disposed first: no caller can dispose it.
    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string url,
        object? body,
        CancellationToken cancellationToken,
        TimeSpan? timeout = null)
    {
        using var request = new HttpRequestMessage(method, url);

        if (timeout is { } limit)
        {
            request.Options.Set(RequestTimeoutHandler.Limit, limit);
        }

        if (body is not null)
        {
            // The runtime type, not the declared one: body is typed object here, and serialising it
            // as declared would write "{}" for every one of these envelopes.
            request.Content = JsonContent.Create(body, body.GetType(), options: Json);
        }

        var response = await httpClient.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var retryAfter = RetryAfter(response);
            response.Dispose();

            throw new MuninExplorerRateLimitedException(retryAfter);
        }

        return response;
    }

    /// <summary>Escape one free-text value for the path, refusing one the path cannot carry.</summary>
    /// <remarks>
    /// <see cref="Uri.EscapeDataString(string)"/> escapes a slash but leaves a dot alone, because a
    /// dot is unreserved — and percent-encoding it does not help: <see cref="Uri"/> unescapes
    /// <c>%2E</c> while canonicalising and removes the dot segments afterwards, so <c>%2E%2E</c>
    /// resolves exactly as <c>..</c> does. A reference of <c>..</c> would then climb out of the
    /// codes endpoint and address a different one on the same host, carrying whatever the message
    /// handlers attach.
    /// <para>
    /// Since it cannot be escaped it is refused, before any request is made. The check runs over
    /// the slash-separated parts rather than the whole value, because a server that percent-decodes
    /// the target before normalising it resolves an encoded separator the same as a plain one — so
    /// <c>a/../b</c> is no safer for having its slashes escaped on the way out. The backslash is in
    /// the split for that same reason: <see cref="Uri.EscapeDataString(string)"/> writes it as
    /// <c>%5C</c>, and a server that decodes before normalising can read it as a separator.
    /// </para>
    /// <para>
    /// The rule is deliberately wider than the two segments that actually normalise. Only <c>.</c>
    /// and <c>..</c> are dot segments — <see cref="Uri"/> leaves a longer run of dots alone — but a
    /// kodeverk reference is never nothing but dots, so refusing every all-dot part costs the
    /// caller nothing and does not depend on which normaliser the target server happens to run.
    /// </para>
    /// </remarks>
    private static string EscapePathSegment(string value, string parameterName)
    {
        foreach (var part in value.Split('/', '\\'))
        {
            if (part.Length > 0 && part.All(character => character == '.'))
            {
                throw new ArgumentException(
                    $"'{value}' cannot be sent as a path segment: '{part}' is nothing but dots.",
                    parameterName);
            }
        }

        return Uri.EscapeDataString(value);
    }

    /// <summary>
    /// GET and deserialise, mapping 429 to <see cref="MuninExplorerRateLimitedException"/> and 404 to null, except
    /// where <paramref name="alwaysServed"/> names the route: there a 404 is a failure like any other.
    /// </summary>
    /// <remarks>
    /// The explorer is a public page reachable by deep link, so a request for something that has
    /// been unpublished — or for an id someone typed — is an ordinary event the caller should be
    /// able to render as "not found".
    /// <para>
    /// A 429 is the other status this method reads, and it is read only to throw something the
    /// caller can recognise: the API is answering, and the reader has to be told they asked too
    /// often rather than that the catalogue is down. It is deliberately not given the 404 branch's
    /// treatment — see <see cref="MuninExplorerRateLimitedException"/> for why a throttled call
    /// must not come back as an empty result. Every other failure still throws, as an
    /// <see cref="HttpRequestException"/> from <c>EnsureSuccessStatusCode</c>.
    /// </para>
    /// </remarks>
    private async Task<T?> GetOrNullAsync<T>(
        string url,
        CancellationToken cancellationToken,
        string? language = null,
        bool requiresAuthentication = false,
        string? alwaysServed = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);

        // Accept-Language, because some names are resolved server side from editable master data
        // and follow the request culture — the datatype facet is the first. Without it a component
        // rendering in English labels its datatype column in Norwegian. The API's output cache is
        // keyed on the resolved culture too, so the header is also what stops the two languages
        // serving each other's cached body.
        if (!string.IsNullOrWhiteSpace(language))
        {
            request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(language));
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);

        // A route with no id in it has nothing to miss, so there a 404 is about the route. The route and not the URL:
        // the URL carries the reader's search, and this is logged (Fhi.Metadata-l9l2n.260).
        if (response.StatusCode == HttpStatusCode.NotFound && alwaysServed is not null)
        {
            if (_missingRoutes.IsNew(alwaysServed))
            {
                _logger?.LogError(
                    "Munin answered 404 on {Route}, which it always serves. The route may be closed in that environment, "
                    + "Munin may be older than this package, or ApiBaseUrl may have a wrong path. Not said again for this route",
                    alwaysServed);
            }

            throw new HttpRequestException($"{alwaysServed} answered 404.", inner: null, HttpStatusCode.NotFound);
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return default;
        }

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new MuninExplorerRateLimitedException(RetryAfter(response));
        }

        // Only the my/lists reads pass true here: everything else on this method is public, so a
        // 401/403 on those never reaches this branch and falls to EnsureSuccessStatusCode below,
        // same as before.
        if (requiresAuthentication && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new MuninExplorerUnauthorizedException();
        }

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
    }

    /// <summary>How long a 429 asked us to wait, or null when it did not say.</summary>
    /// <remarks>
    /// <c>Retry-After</c> comes in two forms and the API is free to send either: delta-seconds,
    /// which lands in <c>Delta</c>, and an HTTP date, which lands in <c>Date</c> and has to be
    /// turned into a wait here. A reader whose clock runs behind the server's would otherwise be
    /// handed a negative wait, so a date already past is floored at zero rather than sent on as a
    /// number that reads like "you should have gone earlier".
    /// <para>
    /// Null when the header is absent, which is not an anomaly worth guessing a default for: the
    /// value is carried for logging and nothing acts on it — see
    /// <see cref="MuninExplorerRateLimitedException.RetryAfter"/>.
    /// </para>
    /// </remarks>
    private static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        var header = response.Headers.RetryAfter;

        if (header?.Delta is { } delta)
        {
            return delta;
        }

        if (header?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;

            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }

        return null;
    }

    /// <summary>
    /// The API's own token for a sort order. Spelled out rather than derived from the enum name,
    /// because an unrecognised token is not rejected by the API — it silently falls back to the
    /// default order instead. <see cref="SortField.Default"/> has no token and never reaches here.
    /// </summary>
    /// <remarks>
    /// Every member has its own arm, and an unknown one throws rather than falling through to
    /// <c>name</c>. Falling through is the exact failure <see cref="SortField"/> was made a closed
    /// set to prevent: a member added without a token here would quietly ask for the default order
    /// while the UI claimed another, with nothing to notice it. Throwing makes that a bug report
    /// instead of a wrong list.
    /// </remarks>
    private static string SortToken(SortField sort) => sort switch
    {
        SortField.Name => "name",
        SortField.Code => "kode",
        SortField.Kilde => "kilde",
        SortField.Datasamling => "datasamling",
        SortField.Variabelgruppe => "variabelgruppe",
        SortField.DataType => "datatype",
        SortField.Status => "status",
        SortField.DataPeriod => "dataperiode",
        _ => throw new ArgumentOutOfRangeException(nameof(sort), sort, "No API sort token for this field.")
    };

    /// <summary>The API's own token for a direction — same reasoning as <see cref="SortToken"/>.</summary>
    private static string DirectionToken(SortDirection direction) => direction switch
    {
        SortDirection.Ascending => "asc",
        SortDirection.Descending => "desc",
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "No API sort token for this direction.")
    };

    /// <summary>Appends a <see cref="VariableFilter"/>'s parameters to a URL that may already have some.</summary>
    /// <remarks>
    /// The filter writes its own query string, using the API's own parameter names, so that the one
    /// place those names are spelled out is the contract every caller already has to hold — a host
    /// putting the same filter in its URL and this client putting it on the wire cannot drift apart.
    /// A filter that narrows nothing adds nothing, which keeps the unfiltered URL as short and as
    /// cacheable as it was before filtering existed.
    /// </remarks>
    private static string WithFilter(string url, VariableFilter? filter)
    {
        var query = filter?.ToQueryString();

        if (string.IsNullOrEmpty(query))
        {
            return url;
        }

        return url + (url.Contains('?', StringComparison.Ordinal) ? '&' : '?') + query;
    }

    /// <summary>Builds <c>?a=1&amp;b=2</c> from the parameters that actually have a value.</summary>
    private static string Query(params (string Name, string? Value)[] parameters)
    {
        var query = new StringBuilder();

        foreach (var (name, value) in parameters)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            query.Append(query.Length == 0 ? '?' : '&')
                 .Append(name)
                 .Append('=')
                 .Append(Uri.EscapeDataString(value));
        }

        return query.ToString();
    }

    /// <inheritdoc />
    [Obsolete("Use ExportMyListAsync for the reader's own list, with its \"Ønskede data\", or ExportItemsAsync for a list nobody has saved. ExportListAsync is removed in 3.0.0.")]
    public async Task<ExportedList> ExportListAsync(
        IReadOnlyCollection<Guid> variableIds,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        Guid? kildeIdFilter = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(variableIds);

        var body = new ExportRequestBody(
            variableIds,
            // The lowercase wire name. The API spells these out with
            // [JsonStringEnumMemberName("xlsx"/"csv")], and its converter accepts those and
            // the numbers — but not "Csv". Sending format.ToString() therefore 400-ed every
            // download. Verified against test 2026-08-27: "csv" and 1 both give text/csv,
            // "xlsx" and 0 both give a spreadsheet, "Csv" gives 400.
            WireName(format),
            includeKodeverk,
            kildeIdFilter);

        // Through the shared write helper rather than the HttpClient directly, so this write reads
        // 429 the way the my/lists writes do. Sending its own request was what left a throttled
        // download indistinguishable from a 500.
        using var response = await SendAsync(
            HttpMethod.Post, "api/explorer/lists/export", body, cancellationToken, ExportTimeout);

        // Not mapped to null the way a missing variable is: a failed export is a failure, and a
        // caller that showed "nothing to download" for a 500 would be lying about why.
        response.EnsureSuccessStatusCode();

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);

        // The API's own name and type. Composing them here would get CSV-with-codebooks wrong: it
        // answers with a zip of two files, not a csv.
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
            ?? "variabelliste";

        return new ExportedList(bytes, contentType, fileName);
    }

    /// <summary>The API's <c>MaxVariabelCount</c> for an export by items, and so the browser list's ceiling too.</summary>
    internal const int MaxExportItems = 2000;

    /// <inheritdoc />
    public async Task<ExportedList> ExportItemsAsync(
        IReadOnlyCollection<VariableDatasamlingKey> items,
        Uri? explorerPageUrl = null,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (items.Count > MaxExportItems)
        {
            throw new ArgumentException($"At most {MaxExportItems} items can be exported at once; got {items.Count}.", nameof(items));
        }

        // The ids beside the items, which replace them, so an API older than items still exports the variables.
        var body = new ExportItemsBody(
            [.. items.Select(i => i.VariableId).Distinct()], items, WireName(format), includeKodeverk,
            UsablePageUrl(explorerPageUrl));

        using var response = await SendAsync(
            HttpMethod.Post, "api/explorer/lists/export", body, cancellationToken, ExportTimeout);
        response.EnsureSuccessStatusCode();

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
            ?? "variabelliste";

        return new ExportedList(bytes, contentType, fileName);
    }

    // The API's own rule (absolute http or https, no credentials, no fragment, at most 4096 characters). It
    // answers 400 to anything else, so an address it would refuse is left out: the file comes without links.
    private static Uri? UsablePageUrl(Uri? page) =>
        page is { IsAbsoluteUri: true, UserInfo.Length: 0, Fragment.Length: 0, AbsoluteUri.Length: <= 4096 }
        && (page.Scheme == Uri.UriSchemeHttp || page.Scheme == Uri.UriSchemeHttps)
            ? page
            : null;

    /// <inheritdoc />
    public Task<ExportedList> ExportVariablesAsync(
        string? search,
        VariableFilter? filter,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        CancellationToken cancellationToken = default) =>
        ExportVariablesAsync(search, filter, null, format, includeKodeverk, cancellationToken);

    /// <inheritdoc />
    public async Task<ExportedList> ExportVariablesAsync(
        string? search,
        VariableFilter? filter,
        Uri? explorerPageUrl,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        CancellationToken cancellationToken = default)
    {
        var url = WithFilter(
            "api/explorer/variables/export" + Query(
                ("search", search),
                ("format", WireName(format)),
                ("includeKodeverk", includeKodeverk ? "true" : null),
                ("explorerPageUrl", UsablePageUrl(explorerPageUrl)?.AbsoluteUri)),
            filter);

        using var response = await SendAsync(HttpMethod.Get, url, null, cancellationToken, ExportTimeout);
        response.EnsureSuccessStatusCode();

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
            ?? "Variabler";

        return new ExportedList(bytes, contentType, fileName);
    }

    /// <inheritdoc />
    public Task<ExportedList?> ExportMyListAsync(
        Guid id,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        ExportMyListAsync(id, null, format, includeKodeverk, kildeIds, cancellationToken);

    /// <inheritdoc />
    public Task<ExportedList?> ExportMyListAsync(
        Guid id,
        Uri? explorerPageUrl,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        ExportMyListAsync(id, explorerPageUrl, excludeEnded: false, format, includeKodeverk, kildeIds, cancellationToken);

    /// <inheritdoc />
    public async Task<ExportedList?> ExportMyListAsync(
        Guid id,
        Uri? explorerPageUrl,
        bool excludeEnded,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default)
    {
        var body = new ExportMyListBody(WireName(format), includeKodeverk, kildeIds is { Count: > 0 } ? kildeIds : null,
            UsablePageUrl(explorerPageUrl), excludeEnded);

        using var response = await SendAsync(HttpMethod.Post, MyListExport(id), body, cancellationToken, ExportTimeout);

        // Another tab deleted the list, or it was never this reader's: the API answers both alike.
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new MuninExplorerUnauthorizedException();
        }

        response.EnsureSuccessStatusCode();

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
            ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
            ?? "variabelliste";

        return new ExportedList(bytes, contentType, fileName);
    }

    /// <inheritdoc />
    [Obsolete("RedeemIdentityLinkAsync has no caller in this package or its hosts. It is removed in 3.0.0.")]
    public async Task<IdentityLinkOutcome> RedeemIdentityLinkAsync(
        string? code,
        CancellationToken cancellationToken = default)
    {
        // Sent as given, including null and blank. The endpoint answers those with its own
        // invalid_code contract on purpose, so a client-side guard here would only invent a second
        // way to say the same thing — and one the reader could not tell apart from the server's.
        using var response = await SendAsync(
            HttpMethod.Post, LinkRedeem, new CodeBody(code), cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            return IdentityLinkOutcome.Linked;
        }

        // Only the two statuses the endpoint refuses with carry an error body worth reading. A 401,
        // a 500 or anything else is not a refusal the reader can act on, so it falls through to
        // EnsureSuccessStatusCode below and throws like every other unplanned failure.
        if (response.StatusCode is not (HttpStatusCode.BadRequest or HttpStatusCode.Conflict))
        {
            response.EnsureSuccessStatusCode();
        }

        var error = await ReadLinkErrorAsync(response, cancellationToken).ConfigureAwait(false);

        return error switch
        {
            "invalid_code" => IdentityLinkOutcome.InvalidCode,
            "expired_code" => IdentityLinkOutcome.ExpiredCode,
            "code_already_used" => IdentityLinkOutcome.CodeAlreadyUsed,
            "cannot_link_to_self" => IdentityLinkOutcome.CannotLinkToSelf,
            "both_identities_already_linked" => IdentityLinkOutcome.BothIdentitiesAlreadyLinked,

            // A refusal we do not have a word for. Read as "check what you typed", which is the
            // one instruction that is never actively wrong: it asks for a retry the limiter can
            // absorb, where "make a new code" would send the reader back to Runa for nothing.
            _ => IdentityLinkOutcome.InvalidCode
        };
    }

    /// <summary>The error string off a refusal, or null when the body did not carry one.</summary>
    /// <remarks>
    /// Swallows a malformed body rather than throwing: the status already said the redemption was
    /// refused, and a caller that threw here would turn a refusal the reader can act on into a
    /// failure they cannot. The caller maps null to its own fallback.
    /// </remarks>
    private static async Task<string?> ReadLinkErrorAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content
                .ReadFromJsonAsync<LinkErrorBody>(Json, cancellationToken)
                .ConfigureAwait(false);

            return body?.Error;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private const string LinkRedeem = "api/explorer/my/link/redeem";

    /// <summary>The redeem body, spelled the way the API spells it.</summary>
    /// <remarks>Private for the same reason <see cref="NameBody"/> is.</remarks>
    private sealed record CodeBody([property: JsonPropertyName("code")] string? Code);

    /// <summary>The refusal body both failing statuses carry.</summary>
    /// <remarks>
    /// The error string only. The endpoint documents no other field, and a caller that bound more
    /// would be asserting a shape the API never promised.
    /// </remarks>
    private sealed record LinkErrorBody([property: JsonPropertyName("error")] string? Error);

    private const string ShareLists = "api/explorer/lists/share";

    public async Task<string> ShareListAsync(
        string name,
        IReadOnlyCollection<VariableListItem> items,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(items);

        var body = new ShareBody(name, [.. items.Select(SharedItemBody.From)]);

        using var response = await SendAsync(HttpMethod.Post, ShareLists, body, cancellationToken);

        if (response.StatusCode == HttpStatusCode.BadRequest
            && (await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false))
                .Contains("exceeds the maximum allowed size", StringComparison.Ordinal))
        {
            throw new SharedSnapshotTooLargeException();
        }

        response.EnsureSuccessStatusCode();

        var answer = await response.Content
            .ReadFromJsonAsync<CodeBody>(Json, cancellationToken)
            .ConfigureAwait(false);

        return answer?.Code is { Length: > 0 } code
            ? code
            : throw new InvalidOperationException(
                $"{ShareLists} answered {(int)response.StatusCode} without a code in the body. "
                + "The endpoint answers 201 with {\"code\": \"...\"}.");
    }

    public async Task<string?> ShareMyListAsync(Guid id, CancellationToken cancellationToken = default)
    {
        using var response = await SendAsync(HttpMethod.Post, MyListShare(id), body: null, cancellationToken);

        // Another tab deleted the list, or it was never this reader's: the API answers both alike.
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new MuninExplorerUnauthorizedException();
        }

        response.EnsureSuccessStatusCode();

        var answer = await response.Content
            .ReadFromJsonAsync<CodeBody>(Json, cancellationToken)
            .ConfigureAwait(false);

        return answer?.Code is { Length: > 0 } code
            ? code
            : throw new InvalidOperationException(
                $"{MyListShare(id)} answered {(int)response.StatusCode} without a code in the body. "
                + "The endpoint answers 201 with {\"code\": \"...\"}.");
    }

    public Task<ListImportReport?> GetMyListImportReportAsync(Guid id, CancellationToken cancellationToken = default) =>
        // 404 for a list not imported as for one not the reader's: both are "no report" to the caller.
        GetOrNullAsync<ListImportReport>(MyListImportReport(id), cancellationToken, requiresAuthentication: true);

    public Task<bool> DismissMyListImportReportAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendForFoundAsync(HttpMethod.Put, $"{MyListImportReport(id)}/dismissed", body: null, cancellationToken);

    public Task<bool> RemoveMyListImportEntryAsync(Guid id, Guid entryId, CancellationToken cancellationToken = default) =>
        SendForFoundAsync(HttpMethod.Delete, $"{MyListImportReport(id)}/entries/{entryId}", body: null, cancellationToken);

    public async Task<SharedList?> GetSharedListAsync(
        string? code,
        CancellationToken cancellationToken = default)
    {
        if (SharedList.NormalizeCode(code) is not { } normalized)
        {
            return null;
        }

        using var response = await SendAsync(
            HttpMethod.Get, $"{ShareLists}/{normalized}", body: null, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);

        using var snapshot = await JsonDocument
            .ParseAsync(stream, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return SharedSnapshot.Read(snapshot.RootElement);
    }

    /// <summary>
    /// Under Munin's <c>SharedListSnapshots.MaxSnapshotBytes</c>, 524,288 characters of the snapshot it stores, with
    /// room for the server's own spelling of the same items.
    /// </summary>
    internal const int MaxShareSnapshotChars = 500_000;

    /// <summary>About how many characters Munin will store for this share, measured as it measures them.</summary>
    internal static int ShareSnapshotLength(string name, IEnumerable<VariableListItem> items) =>
        JsonSerializer.Serialize(new ShareBody(name, [.. items.Select(SharedItemBody.From)])).Length;

    /// <summary>The share body. The API stores <c>items</c> verbatim, so their names are the contract.</summary>
    private sealed record ShareBody(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("items")] IReadOnlyList<SharedItemBody> Items);

    /// <summary>
    /// One shared item under Runa's field names, and nothing private: a code is readable by anyone
    /// holding it, so the free text and notes stay behind, as Runa's stripPrivateAnnotations does. The
    /// chosen codes go with it (Fhi.Metadata-emsc0.3.5), left out when there are none.
    /// </summary>
    internal sealed record SharedItemBody(
        [property: JsonPropertyName("variabelId")] Guid VariableId,
        [property: JsonPropertyName("variabelCode")] string? VariableCode,
        [property: JsonPropertyName("variabelName")] string? VariableName,
        [property: JsonPropertyName("kildeId")] Guid? KildeId,
        [property: JsonPropertyName("kildeName")] string? KildeName,
        [property: JsonPropertyName("kildeKortNavn")] string? KildeShortName,
        [property: JsonPropertyName("datasamlingName")] string? DatasamlingName,
        [property: JsonPropertyName("variabelgruppeName")] string? VariabelgruppeName,
        [property: JsonPropertyName("dataType")] string? DataType,
        [property: JsonPropertyName("dataFrom")] DateTimeOffset? DataFrom,
        [property: JsonPropertyName("dataTo")] DateTimeOffset? DataTo,
        [property: JsonPropertyName("versjonStatus")] string? VersionStatus,
        [property: JsonPropertyName("datasamlingId")] Guid? DatasamlingId,
        [property: JsonPropertyName("desiredDataCodes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<DesiredCodeView>? DesiredDataCodes = null)
    {
        public static SharedItemBody From(VariableListItem item) => new(
            item.VariableId, item.VariableCode, item.VariableName, item.KildeId, item.KildeName,
            item.KildeShortName, item.DatasamlingName, item.VariabelgruppeName, item.DataType,
            item.DataFrom, item.DataTo, item.VersionStatus, item.DatasamlingId,
            item.DesiredDataCodes.Count > 0 ? item.DesiredDataCodes : null);
    }
}

/// <summary>Munin refused a share because its snapshot is over the stored size, which no retry changes.</summary>
internal sealed class SharedSnapshotTooLargeException()
    : HttpRequestException("The shared list's snapshot exceeds the API's maximum size.", null, HttpStatusCode.BadRequest);

/// <summary>
/// Munin refused a batch of list items: <see cref="VariableIds"/> names the variables and <see cref="Items"/> the refused
/// (variable, datasamling) pairs, each null when its answer did not. An older Munin names no pairs.
/// </summary>
internal sealed class ListItemsRefusedException(IReadOnlyList<Guid>? variableIds, IReadOnlyList<VariableDatasamlingKey>? items = null)
    : HttpRequestException("The API refused a batch of list items.", null, HttpStatusCode.BadRequest)
{
    public IReadOnlyList<Guid>? VariableIds { get; } = variableIds;

    public IReadOnlyList<VariableDatasamlingKey>? Items { get; } = items;
}
