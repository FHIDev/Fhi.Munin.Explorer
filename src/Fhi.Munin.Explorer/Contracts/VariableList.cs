using System.Text.Json.Serialization;

namespace Fhi.Munin.Explorer.Contracts;

/// <summary>
/// One of the signed-in user's saved variable lists, as returned by
/// <c>GET /api/explorer/my/lists</c>.
/// </summary>
/// <remarks>
/// The owner is not part of the payload and cannot be: every <c>my/lists</c> endpoint resolves the
/// user from the token and answers only for that user's lists, so a list that comes back is by
/// construction the caller's own. A list belonging to somebody else is answered as
/// <c>404 Not Found</c> rather than as a refusal, which is what keeps a caller from probing for
/// which list ids exist.
/// </remarks>
public sealed record VariableList
{
    [JsonPropertyName("id")] public Guid Id { get; init; }

    /// <summary>The name the user gave the list. The API trims it and holds it to 200 characters.</summary>
    [JsonPropertyName("name")] public string Name { get; init; } = "";

    [JsonPropertyName("createdAt")] public DateTimeOffset? CreatedAt { get; init; }

    /// <summary>
    /// Last change to the list row, which a rename is and an add or a remove is not. Munin holds it
    /// to that meaning, so putting a variable in a list leaves this where it was.
    /// </summary>
    [JsonPropertyName("updatedAt")] public DateTimeOffset? UpdatedAt { get; init; }

    /// <summary>How many variables the list holds — its stored memberships, never a page of them.</summary>
    /// <remarks>
    /// The same number <c>GET my/lists/{id}/variables</c> answers with as its <c>totalCount</c>,
    /// memberships whose variable has left the catalogue included, since that endpoint returns
    /// those rows too. Non-nullable, and 0 for a list with nothing in it: the API sends it for every
    /// list and sends an explicit 0 for a new one, so a blank here would be this package's doing.
    /// </remarks>
    [JsonPropertyName("variableCount")] public int VariableCount { get; init; }

    /// <summary>
    /// The system the list was imported from, such as <c>helsedata-legacy</c>, or <see langword="null"/> for a list
    /// made here, and from an API that predates imports. Only an imported list has a
    /// <see cref="IMuninExplorerClient.GetMyListImportReportAsync"/>.
    /// </summary>
    [JsonPropertyName("importedFrom")] public string? ImportedFrom { get; init; }

    /// <summary>
    /// How many rows are still in <see cref="ListImportReport.NotFound"/>, the ones with the status
    /// <see cref="ListImportStatuses.Duplicate"/> included: removing one lowers it. 0 for a list made here, and from an
    /// older API.
    /// </summary>
    [JsonPropertyName("importNotFoundCount")] public int ImportNotFoundCount { get; init; }

    /// <summary>
    /// How many items on the list came over without their notes, their desired data or some of their picked codes. <see langword="null"/> when the API
    /// does not say, which an API older than the count does not: null means unknown, not none, so read the report.
    /// </summary>
    [JsonPropertyName("importSkippedCount")] public int? ImportSkippedCount { get; init; }

    /// <summary>Whether the reader has hidden the import report; false for a list made here, and from an older API.</summary>
    [JsonPropertyName("importReportDismissed")] public bool ImportReportDismissed { get; init; }

    /// <summary>
    /// Whether any variable on the list has ended, as the list's own variables view marks it. <see langword="null"/> when
    /// the API does not say: an API older than the field, and Munin while its catalogue is being rebuilt. Null means
    /// unknown, not no.
    /// </summary>
    /// <remarks>
    /// As of the last read of the lists, or for a list made since, as Munin answered its creation: <see langword="false"/>,
    /// 0 and empty. <see cref="State.VariableListState"/> moves <see cref="VariableCount"/> after an add or a removal,
    /// and leaves this, <see cref="EndedVariableCount"/> and <see cref="KildeCodes"/> as they were, except that with
    /// <c>MuninExplorer:Features:EndedVariablesSection</c> on a removal from a list with ended variables reads the lists
    /// again. So a list made here
    /// and filled reads <see langword="false"/> until the lists are read again with
    /// <see cref="IMuninExplorerClient.GetMyListsAsync"/>, which gives current values. An item whose
    /// variable has left the catalogue counts in neither this nor <see cref="EndedVariableCount"/>.
    /// </remarks>
    [JsonPropertyName("hasEndedVariables")] public bool? HasEndedVariables { get; init; }

    /// <summary>
    /// How many of the list's variables have ended, counted per item, so one variable saved from two datasamlinger counts
    /// twice. <see langword="null"/> on the same terms as <see cref="HasEndedVariables"/>.
    /// </summary>
    [JsonPropertyName("endedVariableCount")] public int? EndedVariableCount { get; init; }

    /// <summary>The codes of the kilder the list's variables come from, leaving out a kilde the explorer does not show.</summary>
    /// <remarks>
    /// Empty for a list with nothing in it, and from an API older than the field. Also empty when Munin could not read
    /// the kilder, which it sends as an explicit null, and while its catalogue is being rebuilt: this package reads an
    /// explicit null on any collection as empty. So an empty value on a list whose <see cref="VariableCount"/> is above
    /// 0 does not prove the list draws on no kilde; do not show it to a reader as «no kilder». When
    /// <see cref="HasEndedVariables"/> is null, this is unknown too.
    /// <para>
    /// A host that implements <see cref="IMuninExplorerClient"/> itself reads Munin with its own options and must read an
    /// explicit null here as empty, or this property holds null.
    /// </para>
    /// <para>
    /// Record equality compares this list by reference, so two reads of the same list are usually not equal as records.
    /// </para>
    /// </remarks>
    [JsonPropertyName("kildeCodes")] public IReadOnlyList<string> KildeCodes { get; init; } = [];
}

/// <summary>
/// One variable in a saved list, as returned by <c>GET /api/explorer/my/lists/{id}/variables</c>.
/// </summary>
/// <remarks>
/// <para>
/// The list itself still stores only the id and the time it was added — a saved list survives a
/// variable being unpublished, and a stored copy of a name would be shown as though it were
/// current. The display fields below are not stored: the API resolves them from the read model as
/// it answers, for the page it is answering with.
/// </para>
/// <para>
/// They are all optional and may be <see langword="null"/> together, which means that id has no row
/// in the read model — retracted, unpublished, or not yet projected. Such an entry is still
/// returned rather than dropped, so the paging totals stay honest, and a caller decides what to
/// draw for it.
/// </para>
/// </remarks>
public sealed record VariableListItem
{
    /// <summary>
    /// The variable this entry points at. Spelled <c>variabelId</c> on the wire, which is why the
    /// property carries an explicit name rather than relying on the default.
    /// </summary>
    [JsonPropertyName("variabelId")] public Guid VariableId { get; init; }

    /// <summary>When the variable was put in the list.</summary>
    [JsonPropertyName("addedAt")] public DateTimeOffset? AddedAt { get; init; }

    // The display fields, resolved by the API as it answers. Named as they are on the wire, which
    // keeps the Norwegian stem the rest of this contract already uses — variabelId, not variableId.

    [JsonPropertyName("variabelCode")] public string? VariableCode { get; init; }

    [JsonPropertyName("variabelName")] public string? VariableName { get; init; }

    [JsonPropertyName("kildeId")] public Guid? KildeId { get; init; }

    [JsonPropertyName("kildeName")] public string? KildeName { get; init; }

    [JsonPropertyName("kildeKortNavn")] public string? KildeShortName { get; init; }

    [JsonPropertyName("datasamlingName")] public string? DatasamlingName { get; init; }

    [JsonPropertyName("variabelgruppeName")] public string? VariabelgruppeName { get; init; }

    [JsonPropertyName("dataType")] public string? DataType { get; init; }

    [JsonPropertyName("dataFrom")] public DateTimeOffset? DataFrom { get; init; }

    [JsonPropertyName("dataTo")] public DateTimeOffset? DataTo { get; init; }

    /// <summary>
    /// Spelled as a string rather than an enum, the same way <see cref="VariableSummary.VersionStatus"/>
    /// is: the package deserialises with <c>JsonSerializerDefaults.Web</c>, which carries no
    /// string-enum converter, so an enum here would need one registered by every host.
    /// </summary>
    [JsonPropertyName("versjonStatus")] public string? VersionStatus { get; init; }

    /// <summary>
    /// Whether the variable links a kodeverk. <see langword="null"/> means not known rather than
    /// no: the API sends null with the other display fields for an entry the read model does not
    /// hold, and a shared list's snapshot does not carry it at all.
    /// </summary>
    [JsonPropertyName("hasKodeverk")] public bool? HasKodeverk { get; init; }

    /// <summary>
    /// Whether the variable has published statistics, with <see langword="null"/> on the same
    /// terms as <see cref="HasKodeverk"/>.
    /// </summary>
    [JsonPropertyName("hasStatistikk")] public bool? HasStatistics { get; init; }

    // The reader's own annotation — "Ønskede data", what they want out of this variable. Stored on
    // the membership rather than resolved per page, so unlike the display fields above it survives
    // the variable leaving the catalogue: an orphaned entry still carries what its reader wrote.

    /// <summary>
    /// Which shape the annotation takes, or <see langword="null"/> when the reader has written
    /// none. <c>freeText</c> is the only value the API stores today; a value this package does not
    /// recognise means the API has grown a second shape and is not free text.
    /// </summary>
    [JsonPropertyName("desiredDataType")] public string? DesiredDataType { get; init; }

    /// <summary>
    /// The reader's own words, or <see langword="null"/> when they have written none. The API
    /// trims it and holds it to 500 characters — see
    /// <see cref="IMuninExplorerClient.SetMyListDesiredDataAsync"/> for what happens to a longer one.
    /// </summary>
    [JsonPropertyName("desiredDataFreeText")] public string? DesiredDataFreeText { get; init; }

    /// <summary>
    /// The reader's own notes on this variable in this list ("Mine notater"), or <see langword="null"/>
    /// when they have written none. Private like <see cref="DesiredDataFreeText"/>: a shared list never
    /// carries them. The API trims them and holds them to 2000 characters — see
    /// <see cref="IMuninExplorerClient.SetMyListNotesAsync"/>.
    /// </summary>
    [JsonPropertyName("notes")] public string? Notes { get; init; }

    /// <summary>
    /// This item's own id in the list, which the notes and "Ønskede data" writes address. Null from
    /// an API older than items keyed by datasamling, and in a shared list's snapshot.
    /// </summary>
    [JsonPropertyName("itemId")] public Guid? ItemId { get; init; }

    /// <summary>
    /// The datasamling the variable was saved from: an item is the variable as delivered from one
    /// datasamling, and <see cref="DatasamlingName"/>, <see cref="DataFrom"/>, <see cref="DataTo"/>
    /// and <see cref="HasStatistics"/> are that datasamling's. Null for a variable in none, and for
    /// one saved before items named a datasamling — see <see cref="CandidateDatasamlinger"/>.
    /// </summary>
    [JsonPropertyName("datasamlingId")] public Guid? DatasamlingId { get; init; }

    /// <summary>The code of <see cref="DatasamlingId"/>, or null on the same terms.</summary>
    [JsonPropertyName("datasamlingCode")] public string? DatasamlingCode { get; init; }

    /// <summary>
    /// The datasamlinger the reader can choose among for an item whose datasamling is not chosen
    /// ("datasamling ikke valgt"). Empty for every other item, and from an older API.
    /// </summary>
    [JsonPropertyName("candidateDatasamlinger")] public IReadOnlyList<DatasamlingCandidate> CandidateDatasamlinger { get; init; } = [];

    /// <summary>
    /// The codes the reader chose from the variable's code lists, as the API describes them. Empty when none are chosen,
    /// and from an older API. In a shared list built by a client these are whatever that client posted, never checked:
    /// show them as text only.
    /// </summary>
    [JsonPropertyName("desiredDataCodes")] public IReadOnlyList<DesiredCodeView> DesiredDataCodes { get; init; } = [];
}

/// <summary>The kinds of code choice, as the API spells them.</summary>
public static class DesiredCodeKinds
{
    /// <summary>One code.</summary>
    public const string Code = "kode";

    /// <summary>A node with everything under it.</summary>
    public const string Node = "node";

    /// <summary>A range from <see cref="DesiredCodeChoice.Code"/> to <see cref="DesiredCodeChoice.To"/>; health code systems only.</summary>
    public const string Range = "range";
}

/// <summary>One choice to store: a code, a node or a range, from one of the variable's code lists.</summary>
/// <param name="KodeverkType">The link's <see cref="KodeverkLink.KodeverkType"/>.</param>
/// <param name="KodeverkReference">The link's <see cref="KodeverkLink.KodeverkReference"/>.</param>
/// <param name="Kind">One of <see cref="DesiredCodeKinds"/>.</param>
/// <param name="Code">The code, the node, or a range's first code.</param>
/// <param name="To">A range's last code; null for the other kinds.</param>
public sealed record DesiredCodeChoice(
    [property: JsonPropertyName("kodeverkType")] string KodeverkType,
    [property: JsonPropertyName("kodeverkReference")] string KodeverkReference,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("kode")] string Code,
    [property: JsonPropertyName("til")] string? To = null);

/// <summary>A stored choice as the API describes it: its term(s), whether a code in it has expired, how many codes it covers.</summary>
public sealed record DesiredCodeView
{
    [JsonPropertyName("kodeverkType")] public string KodeverkType { get; init; } = "";

    [JsonPropertyName("kodeverkReference")] public string KodeverkReference { get; init; } = "";

    /// <summary>The code list's name, when the API sends it; null from an API that does not.</summary>
    [JsonPropertyName("kodeverkNavn")] public string? KodeverkName { get; init; }

    /// <summary>One of <see cref="DesiredCodeKinds"/>; a value this package does not know is shown as a code.</summary>
    [JsonPropertyName("kind")] public string Kind { get; init; } = "";

    [JsonPropertyName("kode")] public string Code { get; init; } = "";

    [JsonPropertyName("til")] public string? To { get; init; }

    /// <summary>The code's term; null when the code list could not be read when the list was.</summary>
    [JsonPropertyName("navn")] public string? Name { get; init; }

    [JsonPropertyName("tilNavn")] public string? ToName { get; init; }

    [JsonPropertyName("utgatt")] public bool Expired { get; init; }

    /// <summary>How many codes the choice covers; null when it could not be counted.</summary>
    [JsonPropertyName("antall")] public int? Count { get; init; }

    /// <summary>The groups and codes above the choice's code, top first; empty when unknown, and from an older API.</summary>
    [JsonPropertyName("foreldre")] public IReadOnlyList<string> Ancestors { get; init; } = [];

    /// <summary>The same choice, to send back when the reader keeps it.</summary>
    public DesiredCodeChoice ToChoice() => new(KodeverkType, KodeverkReference, Kind, Code, To);
}

/// <summary>A datasamling an item whose datasamling is not chosen can be resolved to.</summary>
public sealed record DatasamlingCandidate
{
    [JsonPropertyName("id")] public Guid Id { get; init; }

    [JsonPropertyName("name")] public string Name { get; init; } = "";
}

/// <summary>
/// How the API answered one of the annotation writes <see cref="DesiredDataResult"/> lists.
/// </summary>
public enum DesiredDataOutcome
{
    /// <summary>Written, or cleared. What the reader sent is what the API now holds.</summary>
    Saved = 0,

    /// <summary>
    /// The signed-in user has no such list, or that list does not hold that variable. The API
    /// answers both as <c>404</c> and deliberately does not tell them apart.
    /// </summary>
    NotFound,

    /// <summary>
    /// The API refused the text or a chosen code. <see cref="DesiredDataResult.MaxLength"/>,
    /// <see cref="DesiredDataResult.MaxSelections"/> or <see cref="DesiredDataResult.InvalidIndex"/> says which.
    /// </summary>
    Refused,

    /// <summary>
    /// The API could not read the variable's code list to check the chosen codes, so it stored nothing. Try again later;
    /// only a write with codes can answer this.
    /// </summary>
    ListUnavailable
}

/// <summary>
/// The answer to the annotation writes: <see cref="IMuninExplorerClient.SetMyListDesiredDataAsync"/>,
/// <see cref="IMuninExplorerClient.SetMyListNotesAsync"/> and their item forms,
/// <see cref="IMuninExplorerClient.SetMyListItemDesiredDataAsync"/>,
/// <see cref="IMuninExplorerClient.SetMyListItemDesiredCodesAsync"/> and
/// <see cref="IMuninExplorerClient.SetMyListItemNotesAsync"/>.
/// </summary>
/// <remarks>
/// A result rather than a <c>bool</c> plus a throw, which is what the other list writes use, and
/// the difference is deliberate: this endpoint refuses text the reader typed, and a caller that
/// cannot tell that from a fault has nothing to put on screen but "try again" — which is advice
/// for a reader whose text will be refused identically every time. The ceiling travels with the
/// refusal so the caller can name it without writing the number down; the API is the authority on
/// what it is, and a constant here would drift the day the API moved it.
/// <para>
/// A <c>429</c> is not one of these outcomes and never arrives as one: it is thrown as
/// <see cref="MuninExplorerRateLimitedException"/>, the same as every other write. So is any other
/// fault.
/// </para>
/// </remarks>
/// <param name="Outcome">What the API did.</param>
/// <param name="MaxLength">
/// The longest text the API accepts, as the refusal named it. Null unless
/// <paramref name="Outcome"/> is <see cref="DesiredDataOutcome.Refused"/>, and null then too when
/// the refusal named no ceiling — then <paramref name="MaxSelections"/> or <paramref name="InvalidIndex"/> may say why.
/// </param>
/// <param name="Received">How long the API measured the text as, or how many choices it counted. Null on the same terms.</param>
/// <param name="MaxSelections">The most choices the API stores per item, when it refused a write for having more.</param>
/// <param name="InvalidIndex">The 0-based position of the choice the API refused (not in the code list, or malformed).</param>
public sealed record DesiredDataResult(
    DesiredDataOutcome Outcome,
    int? MaxLength = null,
    int? Received = null,
    int? MaxSelections = null,
    int? InvalidIndex = null)
{
    // The shape before the code choices, kept so a host built against it still binds and still deconstructs.
    public DesiredDataResult(DesiredDataOutcome outcome, int? maxLength, int? received)
        : this(outcome, maxLength, received, null, null)
    {
    }

    public void Deconstruct(out DesiredDataOutcome outcome, out int? maxLength, out int? received) =>
        (outcome, maxLength, received) = (Outcome, MaxLength, Received);
}
