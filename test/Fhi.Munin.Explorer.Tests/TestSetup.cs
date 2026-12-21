using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// An <see cref="IMuninExplorerClient"/> where every endpoint answers "nothing" — except
/// <see cref="CreateMyListAsync"/>, which has no honest "nothing" to answer and throws instead.
/// </summary>
/// <remarks>
/// Component tests care about one endpoint each. Deriving from this keeps them from having to
/// restate the whole interface — and keeps adding an endpoint from touching every test fake.
/// </remarks>
internal abstract class EmptyMuninExplorerClient : IMuninExplorerClient
{
    /// <summary>As the interface's own default: an API with no avansert søk fields.</summary>
    public virtual Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ConditionField>>([]);

    /// <summary>As the interface's own default: the opt-in fields are ignored.</summary>
    public virtual Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(
        IReadOnlyCollection<string> optInFields, CancellationToken cancellationToken = default) =>
        GetConditionFieldsAsync(cancellationToken);

    /// <summary>As the interface's own default: no MeSH terms.</summary>
    public virtual Task<IReadOnlyList<MeshTerm>> SearchMeshTermsAsync(string text, int limit = 20, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MeshTerm>>([]);

    /// <summary>As the interface's own default: no kilde by code, so a code link shows the not-found view.</summary>
    public virtual Task<Guid?> FindKildeIdByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        Task.FromResult<Guid?>(null);

    /// <summary>
    /// Refuses, like the interface's own default. A fake that answered with an empty file would
    /// let a test pass while the reader got nothing openable.
    /// </summary>
    [Obsolete("Mirrors IMuninExplorerClient.ExportListAsync, removed in 3.0.0.")]
    public virtual Task<ExportedList> ExportListAsync(
        IReadOnlyCollection<Guid> variableIds,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        Guid? kildeIdFilter = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This fake does not export.");

    /// <inheritdoc cref="ExportListAsync"/>
    public virtual Task<ExportedList?> ExportMyListAsync(
        Guid id,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This fake does not export.");

    /// <summary>As the interface's own default: <paramref name="excludeEnded"/> is dropped on the way to the overload above.</summary>
    public virtual Task<ExportedList?> ExportMyListAsync(
        Guid id,
        Uri? explorerPageUrl,
        bool excludeEnded,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        ((IMuninExplorerClient)this).ExportMyListAsync(id, explorerPageUrl, format, includeKodeverk, kildeIds, cancellationToken);

    /// <inheritdoc cref="ExportListAsync"/>
    public virtual Task<ExportedList> ExportItemsAsync(
        IReadOnlyCollection<VariableDatasamlingKey> items,
        Uri? explorerPageUrl = null,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This fake does not export.");

    /// <inheritdoc cref="ExportListAsync"/>
    public virtual Task<ExportedList> ExportVariablesAsync(
        string? search,
        VariableFilter? filter,
        ExportFormat format = ExportFormat.Xlsx,
        bool includeKodeverk = false,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This fake does not export.");

    /// <summary>
    /// Refuses, like the interface's own default. A fake that answered <c>Linked</c> would let a
    /// test pass while the reader's two accounts stayed apart.
    /// </summary>
    [Obsolete("Mirrors IMuninExplorerClient.RedeemIdentityLinkAsync, removed in 3.0.0.")]
    public virtual Task<IdentityLinkOutcome> RedeemIdentityLinkAsync(
        string? code,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This fake does not redeem identity links.");

    /// <summary>Refuses, like the interface's own default: a made-up code would open nothing.</summary>
    public virtual Task<string> ShareListAsync(
        string name,
        IReadOnlyCollection<VariableListItem> items,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This fake does not share lists.");

    /// <summary>Refuses, like the interface's own default: a made-up code would open nothing.</summary>
    public virtual Task<string?> ShareMyListAsync(Guid id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This fake does not share saved lists.");

    /// <summary>The interface's own default: no report, so a list never shows one.</summary>
    public virtual Task<ListImportReport?> GetMyListImportReportAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListImportReport?>(null);

    /// <summary>Refuses, like the interface's own default.</summary>
    public virtual Task<bool> DismissMyListImportReportAsync(Guid id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This fake does not hide import reports.");

    /// <summary>Refuses, like the interface's own default.</summary>
    public virtual Task<bool> RemoveMyListImportEntryAsync(Guid id, Guid entryId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This fake does not remove import report entries.");

    /// <summary>The API's 404: no shared list behind any code.</summary>
    public virtual Task<SharedList?> GetSharedListAsync(
        string? code,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<SharedList?>(null);

    public virtual Task<Page<VariableSummary>> SearchVariablesAsync(
        string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
        SortField sort = SortField.Default,
        SortDirection direction = SortDirection.Ascending,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new Page<VariableSummary>());

    public virtual Task<VariableIdSet> GetVariableIdsAsync(
        string? search, VariableFilter? filter = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new VariableIdSet());

    /// <summary>Refuses, like the interface's own default, so a fake that has not opted in saves by variable.</summary>
    public virtual Task<VariableRowSet> GetVariableRowsAsync(
        string? search, VariableFilter? filter = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This fake has no rows route.");

    public virtual Task<FilterOptions> GetFiltersAsync(
        string? search = null,
        VariableFilter? filter = null,
        string? language = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new FilterOptions());

    public virtual Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
        string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<KildeSummary>>([]);

    public virtual Task<IReadOnlyList<PropertyMetadataEntry>> GetKildePropertyMetadataAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PropertyMetadataEntry>>([]);

    public virtual Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<KildeDetail?>(null);

    public virtual Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<KildeHierarchy?>(null);

    public virtual Task<DatasamlingDetail?> GetDatasamlingAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<DatasamlingDetail?>(null);

    public virtual Task<DelkildeDetail?> GetDelkildeAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<DelkildeDetail?>(null);

    public virtual Task<VariableDetail?> GetVariableAsync(
        Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
        Task.FromResult<VariableDetail?>(null);

    /// <summary>The interface's own default: the datasamling ignored, the variable answered as the other overload does.</summary>
    public virtual Task<VariableDetail?> GetVariableAsync(
        Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default) =>
        GetVariableAsync(id, includeHistorical, cancellationToken);

    public virtual Task<IReadOnlyList<VariableVersion>> GetVariableTimelineAsync(
        Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VariableVersion>>([]);

    public virtual Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
        Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
        CancellationToken cancellationToken = default) => Task.FromResult<KodeverkCodePage?>(null);

    public virtual Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
        Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
        CancellationToken cancellationToken = default) => Task.FromResult<KodeverkCodePage?>(null);

    public virtual Task<int?> CountKodeverkCodesAsync(
        Guid variableId, DesiredCodeChoice choice, CancellationToken cancellationToken = default) =>
        Task.FromResult<int?>(null);

    public virtual Task<int?> CountKodeverkCodesUnionAsync(
        Guid variableId, IReadOnlyList<DesiredCodeChoice> choices, CancellationToken cancellationToken = default) =>
        Task.FromResult<int?>(null);

    public virtual Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
        Guid id, Guid itemId, string? freeText, IReadOnlyList<DesiredCodeChoice> choices,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

    public virtual Task<KodeverkCodes?> GetKodeverkCodesAsync(
        Guid variableId, string kodeverkType, string kodeverkReference,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<KodeverkCodes?>(null);

    public virtual Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VariableList>>([]);

    // "Nothing" has no honest shape for a create, which either produces a list or fails. A fake
    // that is asked to create one and has not been told what to answer is a test setup mistake,
    // so it says so rather than handing back an empty record that reads as a real list.
    public virtual Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException(
            $"{nameof(EmptyMuninExplorerClient)} has no list to create. Override "
            + $"{nameof(CreateMyListAsync)} in the fake that needs it.");

    public virtual Task<bool> RenameMyListAsync(Guid id, string name, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public virtual Task<bool> DeleteMyListAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public virtual Task<Page<VariableListItem>?> GetMyListVariablesAsync(
        Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Page<VariableListItem>?>(null);

    /// <summary>As the interface's own default: the unsplit read for false and null, and no ended entries for true.</summary>
    public virtual Task<Page<VariableListItem>?> GetMyListVariablesAsync(
        Guid id, bool? ended, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        ended == true
            ? Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem> { Items = [], PageNumber = page, Size = pageSize })
            : GetMyListVariablesAsync(id, page, pageSize, kildeIds, cancellationToken);

    public virtual Task<bool> AddVariablesToMyListAsync(
        Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public virtual Task<bool> RemoveVariablesFromMyListAsync(
        Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    /// <summary>The interface's own default, by variable, so a fake overriding only that sees every add.</summary>
    public virtual Task<bool> AddItemsToMyListAsync(
        Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default) =>
        AddVariablesToMyListAsync(id, [.. items.Select(i => i.VariableId).Distinct()], cancellationToken);

    /// <summary>The interface's own default, by variable.</summary>
    public virtual Task<bool> RemoveItemsFromMyListAsync(
        Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default) =>
        RemoveVariablesFromMyListAsync(id, [.. items.Select(i => i.VariableId).Distinct()], cancellationToken);

    public virtual Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
        Guid id, Guid itemId, string? freeText, CancellationToken cancellationToken = default) =>
        Task.FromResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

    public virtual Task<DesiredDataResult> SetMyListItemNotesAsync(
        Guid id, Guid itemId, string? text, CancellationToken cancellationToken = default) =>
        Task.FromResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

    // "Nothing" for this write is the API's own 404: no such list, or no such variable in it. Not
    // Saved, which would report an annotation this fake never held.
    public virtual Task<DesiredDataResult> SetMyListDesiredDataAsync(
        Guid id, Guid variableId, string? freeText, CancellationToken cancellationToken = default) =>
        Task.FromResult(new DesiredDataResult(DesiredDataOutcome.NotFound));

    public virtual Task<DesiredDataResult> SetMyListNotesAsync(
        Guid id, Guid variableId, string? text, CancellationToken cancellationToken = default) =>
        Task.FromResult(new DesiredDataResult(DesiredDataOutcome.NotFound));
}

/// <summary>
/// A host's own client as it stands before it has caught up: it implements
/// <see cref="IMuninExplorerClient"/> itself, and it does not implement
/// <see cref="IMuninExplorerClient.GetKildePropertyMetadataAsync"/>.
/// </summary>
/// <remarks>
/// The one type here that must not derive from <see cref="EmptyMuninExplorerClient"/>, and the one
/// whose value is in what it leaves out. <c>GetKildePropertyMetadataAsync</c> is the first member
/// on that interface with a body, and the body exists for exactly one reader: a host that
/// implements the contract rather than consuming <c>MuninExplorerClient</c>, whose build would
/// otherwise stop on the upgrade. The interface is already on the feed, and a version there cannot
/// be taken back from whoever restored it — so that promise is worth a type rather than a
/// paragraph.
/// <para>
/// Every other fake in this suite overrides the member, which leaves the default body dead as far
/// as the tests are concerned: it could be deleted with the whole suite green and the breakage
/// would land on a host at the next publish. Here it is the only implementation there is, so
/// deleting it stops this build instead — as does adding any further member without a default,
/// which is the same promise made to the same reader.
/// </para>
/// <para>
/// Deliberately hand-written rather than derived: inheriting the empty fake would inherit that
/// member too, and the guard would assert nothing while looking like it did.
/// </para>
/// </remarks>
internal sealed class UnupgradedHostClient(params KildeSummary[] kilder) : IMuninExplorerClient
{
    public Task<Page<VariableSummary>> SearchVariablesAsync(
        string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
        SortField sort = SortField.Default,
        SortDirection direction = SortDirection.Ascending,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new Page<VariableSummary>());

    public Task<FilterOptions> GetFiltersAsync(
        string? search = null,
        VariableFilter? filter = null,
        string? language = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new FilterOptions());

    public Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
        string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<KildeSummary>>(kilder);

    public Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<KildeDetail?>(null);

    public Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<KildeHierarchy?>(null);

    public Task<DatasamlingDetail?> GetDatasamlingAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<DatasamlingDetail?>(null);

    public Task<VariableDetail?> GetVariableAsync(
        Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
        Task.FromResult<VariableDetail?>(null);

    public Task<IReadOnlyList<VariableVersion>> GetVariableTimelineAsync(
        Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VariableVersion>>([]);

    public Task<KodeverkCodes?> GetKodeverkCodesAsync(
        Guid variableId, string kodeverkType, string kodeverkReference,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<KodeverkCodes?>(null);

    public Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VariableList>>([]);

    public Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException($"{nameof(UnupgradedHostClient)} has no list to create.");

    public Task<bool> RenameMyListAsync(Guid id, string name, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task<bool> DeleteMyListAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public (Guid Id, int Page, int PageSize, IReadOnlyCollection<Guid>? KildeIds)? LastListRead { get; private set; }

    public Task<Page<VariableListItem>?> GetMyListVariablesAsync(
        Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default)
    {
        LastListRead = (id, page, pageSize, kildeIds);
        return Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem> { Items = [], TotalCount = 0, PageNumber = page, Size = pageSize, TotalPages = 1 });
    }

    public Task<bool> AddVariablesToMyListAsync(
        Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task<bool> RemoveVariablesFromMyListAsync(
        Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}

/// <summary>
/// An <see cref="HttpMessageHandler"/> that answers from a lambda and remembers what it was asked.
/// </summary>
/// <remarks>
/// The request message itself is disposed by <c>HttpClient</c> once the call completes, so what the
/// test needs to assert on is copied out here rather than kept as a reference.
/// </remarks>
internal sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public Uri? LastUri { get; private set; }

    /// <summary>
    /// The verb of the last request, which is half of what a route assertion is about.
    /// </summary>
    /// <remarks>
    /// The variable-list endpoints are the reason this is recorded: <c>my/lists/{id}/variables</c>
    /// is one URL that adds on POST and removes on DELETE, so a test asserting only on the path
    /// would pass with the two swapped.
    /// </remarks>
    public HttpMethod? LastMethod { get; private set; }

    /// <summary>The last request body, verbatim, or null where there was none.</summary>
    /// <remarks>
    /// Kept as the JSON that actually went out rather than as a deserialised object: what these
    /// tests are checking is the spelling of the wire names, and reading it back through the same
    /// contract that wrote it would agree with itself whatever that spelling turned out to be.
    /// </remarks>
    public string? LastBody { get; private set; }

    public IReadOnlyList<string> LastClientHeader { get; private set; } = [];
    public AuthenticationHeaderValue? LastAuthorization { get; private set; }

    /// <summary>The languages asked for, which decide what the API names its facets in.</summary>
    public IReadOnlyList<string> LastAcceptLanguage { get; private set; } = [];
    public int Calls { get; private set; }

    /// <summary>Answers <c>200 OK</c> with the given JSON body to every request.</summary>
    public static StubHttpHandler Ok(string json) => Answering(HttpStatusCode.OK, json);

    /// <summary>Answers with the given status and JSON body.</summary>
    /// <remarks>
    /// <c>201 Created</c> is what this exists for: <c>POST /api/explorer/my/lists</c> answers with
    /// the stored list under that status rather than under 200, so a stub that only knows how to
    /// say 200 would test a response the API never sends.
    /// </remarks>
    public static StubHttpHandler Answering(HttpStatusCode status, string json) => new(_ => new HttpResponseMessage(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    });

    /// <summary>Answers with the given status and an empty body.</summary>
    public static StubHttpHandler Status(HttpStatusCode status) => new(_ => new HttpResponseMessage(status));

    /// <summary>Does not answer at all: throws as the transport does when nothing is listening.</summary>
    /// <remarks>
    /// The two forms are both real and land in different catch clauses — a refused connection or
    /// an unknown host arrives as <see cref="HttpRequestException"/>, while a connect that times
    /// out arrives as <see cref="TaskCanceledException"/> — so the exception is passed in rather
    /// than chosen here.
    /// </remarks>
    public static StubHttpHandler Throwing(Exception cause) => new(_ => throw cause);

    /// <summary>Answers <c>429 Too Many Requests</c>, with a <c>Retry-After</c> when given one.</summary>
    /// <remarks>
    /// The header is optional and both cases are real: the API sets it, and a proxy in front of it
    /// can drop it. A stub that could only send it would leave the header-less path untested, which
    /// is the one where a wait of "unknown" must not become a wait of zero.
    /// <para>
    /// A fresh response per call, like every factory here, so a test that counts calls can also
    /// read the answer each of them got.
    /// </para>
    /// </remarks>
    public static StubHttpHandler RateLimited(TimeSpan? retryAfter = null) => new(_ =>
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);

        if (retryAfter is { } delta)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(delta);
        }

        return response;
    });

    /// <summary>
    /// Answers <c>429 Too Many Requests</c> with a <c>Retry-After</c> in its other form — an HTTP
    /// date rather than a number of seconds.
    /// </summary>
    /// <remarks>
    /// Both forms are legal and the API is free to send either, so the date branch is a parse and a
    /// subtraction the delta branch never exercises. The one worth pinning is a date already past,
    /// which a reader whose clock runs behind the server's meets routinely: it has to floor at zero
    /// rather than travel as a negative wait that reads like "you should have gone earlier".
    /// </remarks>
    public static StubHttpHandler RateLimitedUntil(DateTimeOffset when) => new(_ =>
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new RetryConditionHeaderValue(when);

        return response;
    });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        LastUri = request.RequestUri;
        LastMethod = request.Method;
        LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        LastClientHeader = request.Headers.TryGetValues(Explorer.Client.ClientHeaderHandler.Header, out var values)
            ? [.. values]
            : [];
        LastAuthorization = request.Headers.Authorization;
        LastAcceptLanguage = [.. request.Headers.AcceptLanguage.Select(v => v.Value)];

        return respond(request);
    }
}

/// <summary>Responses captured from the live Munin Explorer API, embedded in the test assembly.</summary>
/// <remarks>
/// Round-tripping a real payload is the test that actually catches contract drift; a fixture
/// written by hand only ever proves the DTO agrees with itself. Re-capture with, for example,
/// <c>curl https://runa.munin.skytest.fhi.no/api/explorer/filters</c> when an endpoint changes.
/// </remarks>
internal static class TestData
{
    /// <summary>The prefix an embedded fixture carries: the assembly name plus the folder they live in.</summary>
    /// <remarks><c>Testdata/</c> is a directory name and therefore not renamed with the code.</remarks>
    private const string Prefix = "Fhi.Munin.Explorer.Tests.Testdata.";

    /// <summary>Every fixture in the directory, so a check can hold a list against what is really there.</summary>
    public static IEnumerable<string> Names() =>
        typeof(TestData).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal))
            .Select(name => name[Prefix.Length..]);

    public static string Read(string fileName)
    {
        var resource = $"{Prefix}{fileName}";

        using var stream = typeof(TestData).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Embedded test data '{resource}' not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8);

        return reader.ReadToEnd();
    }

    /// <summary>A KildeDetail capture with GroupSortOrder and Sections cleared: the unplaced view.</summary>
    public static KildeDetail KildeWithoutPlacements(string fileName)
    {
        var kilde = JsonSerializer.Deserialize<KildeDetail>(Read(fileName), MuninExplorerClient.Json)
                    ?? throw new InvalidOperationException($"{fileName} no longer reads as a KildeDetail.");

        return kilde with
        {
            PropertyMetadata = [.. kilde.PropertyMetadata.Select(entry => entry with { GroupSortOrder = null })],
            Sections = [],
        };
    }
}
