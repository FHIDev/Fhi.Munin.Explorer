using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Logging;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// A source, in the shape both explorers show it: what it is called, the catalogue's own metadata
/// about it, and the facts that are the same for every source.
/// </summary>
/// <remarks>
/// Shared deliberately, and built as a core with slots rather than one view with flags. Measured on
/// 2026-08-20, Runa and Kelda render the same source identically down to the heading order — same
/// name block, same eight metadata groups, same two fact boxes, and — since
/// Fhi.Metadata-rhybi — the same word over the datasamlinger. Kelda then adds sections Runa
/// does not have.
/// <para>
/// A boolean per Kelda section would make this the one place where both explorers leak into each
/// other, and every later difference would add another flag. Instead each explorer passes its own
/// sections in through <see cref="NamedSections"/>, and this component never learns which one is calling.
/// </para>
/// <para>
/// Ships no CSS, like everything else in this package: it emits the host's class names so the
/// surrounding site styles it.
/// </para>
/// <para>
/// Register IMuninExplorerClient through AddMuninExplorer before mounting. The collection
/// hierarchy is fetched separately and uses the same collapsed disclosures in every explorer.
/// Descriptions and validity tables remain available in a separate metadata disclosure.
/// </para>
/// </remarks>
public sealed partial class KildeView : ComponentBase, IDisposable
{
    /// <summary>The source to show. Nothing renders until this is set.</summary>
    [Parameter, EditorRequired]
    public KildeDetail? Kilde { get; set; }

    /// <inheritdoc cref="VariableSearch.Language"/>
    [Parameter]
    public string? Language { get; set; }

    /// <summary>
    /// The heading level this view's title should use.
    /// </summary>
    /// <remarks>
    /// Two on a page of its own, where the site's own <c>h1</c> is above it; deeper when it opens
    /// inside a result row, which already sits under headings of its own. A view that always
    /// emitted <c>h1</c> would be wrong in one of those places, and heading order is how a screen
    /// reader user navigates a page rather than decoration.
    /// </remarks>
    [Parameter]
    public int HeadingLevel { get; set; } = 2;

    /// <summary>
    /// Sections to place after this view's own blocks, for the explorer that owns them. Each is drawn
    /// under a heading at the level of those blocks and listed in the contents nav.
    /// </summary>
    /// <remarks>
    /// Kelda passes its variables, access criteria and prices here. Runa passes nothing at all.
    /// </remarks>
    [Parameter]
    public IReadOnlyList<DetailNamedSection>? NamedSections { get; set; }

    /// <summary>
    /// Markup to place last, after <see cref="NamedSections"/>.
    /// </summary>
    /// <remarks>
    /// Drawn as given and not listed in the contents nav: this view cannot see an id or a heading
    /// inside a fragment. Kelda passes whatever its own host hung on the explorer here; a host that
    /// wants its section in the nav mounts this view and uses <see cref="NamedSections"/>.
    /// </remarks>
    [Parameter]
    public RenderFragment? Sections { get; set; }

    /// <summary>
    /// Where this source sits, for the breadcrumb: the steps above it, outermost first. This view
    /// appends the source's own name as the last step, so a caller never has to say it twice and
    /// the current page can never end up drawn as a link.
    /// </summary>
    /// <remarks>
    /// Every step's target comes from here because this package has none to give: there is no
    /// router and helsedata's addresses are not ours. Pass nothing — which a caller with no
    /// addresses of its own has to — and no trail is drawn at all; pass a step with a null
    /// <see cref="DetailTrailStep.Href"/> and it is drawn as plain text rather than as a dead link.
    /// </remarks>
    [Parameter]
    public IReadOnlyList<DetailTrailStep>? Trail { get; set; }

    /// <summary>
    /// Page-level controls, gathered into a row above the name block.
    /// </summary>
    /// <remarks>
    /// For what acts on the source this page is about. The way out of whatever surface the view
    /// opened inside is not that: it belongs to the surface, has to be on screen while the payload
    /// is still in flight — which is before this view exists — and repeating it here would put the
    /// same control on the page twice.
    /// </remarks>
    [Parameter]
    public RenderFragment? Actions { get; set; }

    /// <summary>
    /// The host's pages «Søk om tilgang» points to. Null takes the ones registered with
    /// <see cref="Client.MuninExplorerOptions.AccessLinks"/>, which is how a CMS mount gets them: it
    /// cannot pass an object such as this.
    /// </summary>
    [Parameter]
    public KildeAccessLinks? AccessLinks { get; set; }

    /// <summary>
    /// The host's wording of the open-data sentence for a kilde with open data but no address of its own, with
    /// <c>{0}</c> for the kilde's name. It should read on into «, men hjemmesiden er …» / «, but the website is …»,
    /// which follows when the kilde has a website; a closing full stop or exclamation mark is dropped first. Null or
    /// blank takes the package's text. <see cref="KildeExplorer"/> and <see cref="VariableExplorer"/> pass theirs down.
    /// </summary>
    [Parameter]
    public string? OpenDataWithoutPage { get; set; }

    internal const string OpenDataWithoutPageName = "MuninExplorerOpenDataWithoutPage";

    // The same link the fact list draws for a catalogue address, so the kilde's website opens alike in both places.
    private static RenderFragment WebsiteLink(string href, string text) => builder =>
    {
        builder.OpenComponent<CatalogueLink>(0);
        builder.AddComponentParameter(1, nameof(CatalogueLink.Href), href);
        builder.AddComponentParameter(2, nameof(CatalogueLink.ChildContent), (RenderFragment)(child => child.AddContent(0, text)));
        builder.CloseComponent();
    };

    [CascadingParameter(Name = OpenDataWithoutPageName)] private string? CascadedOpenDataWithoutPage { get; set; }

    private IReadOnlyList<KildeAccess.Offer> AccessOffers =>
        Kilde is { } kilde
            ? KildeAccess.Offers(kilde, (AccessLinks ?? Services.GetService<KildeAccessLinks>())?.For(Reader), T,
                OpenDataWithoutPage ?? CascadedOpenDataWithoutPage)
            : [];

    /// <summary>
    /// An id for the name heading, so a surrounding region can label itself by it.
    /// </summary>
    /// <remarks>
    /// The drill-in is a landmark, and a landmark is only useful if a screen reader can say which
    /// source it just entered. That means the name it points at has to be this component's, not a
    /// second heading outside it saying the same thing.
    /// </remarks>
    [Parameter]
    public string? HeadingId { get; set; }

    private Texts T => Texts.For(Language);

    private string Reader => ReaderLanguage.Of(Language);

    /// <summary>Optional, so a host that mounts this view without a client loses no more than the API's kildetype word.</summary>
    [Inject] private IServiceProvider Services { get; set; } = null!;

    private readonly KildeTypeVocabulary _kildeTypes = new();

    /// <summary>The explorer's own, when one mounted this view, so the view and its explorer say one word.</summary>
    [CascadingParameter] private KildeTypeVocabulary? SharedKildeTypes { get; set; }

    private KildeTypeVocabulary KildeTypes => SharedKildeTypes ?? _kildeTypes;

    /// <summary>
    /// The name the page's heading carries, resolved through the member the heading reads so the
    /// sticky bar and the name block cannot say it in different words.
    /// </summary>
    private CatalogueName StickyNamed => T.NamedFor(Kilde?.PreferredTerm, Kilde?.PreferredTermEn, Kilde?.Code, Reader);

    private string? StickyNameLang => StickyNamed.Lang(Reader);

    /// <summary>The identifier line under the name, or nothing where it is not drawn.</summary>
    /// <remarks>
    /// Nothing where the heading has already fallen back to the code (Fhi.Metadata-w13lk). The name
    /// block, the sticky bar and <see cref="DrawnElsewhere"/> all read this one answer.
    /// </remarks>
    private string? IdentifierLine => StickyNamed.Named ? Identifiers : null;

    /// <summary>«K_BDR · BDR · sist oppdatert i katalogen 24.08.2026», each part only where it has a value.</summary>
    private string? CodeLine =>
        Kilde is not { } kilde
            ? null
            : string.Join(" · ", new[]
              {
                  StickyNamed.Named ? kilde.Code : null,
                  kilde.ShortName,
                  CatalogueDate.DayOrNothing(kilde.LastUpdated, Language) is { } day ? T.CodeLineUpdated(day) : null,
              }.Where(part => !string.IsNullOrWhiteSpace(part))) is { Length: > 0 } line ? line : null;

    /// <summary>
    /// Where «Vis N variabler» goes: the variable explorer narrowed to this kilde. Kelda passes it;
    /// without it there is no link, since no section on this page lists the variables.
    /// </summary>
    [Parameter]
    public string? VariablesHref { get; set; }

    private string? JumpToVariables =>
        Kilde is { TotalVariables: > 0 } kilde && !string.IsNullOrWhiteSpace(VariablesHref)
            ? T.JumpToVariables(kilde.TotalVariables)
            : null;

    [CascadingParameter(Name = DetailToc.PageAddressName)]
    private string? PageAddress { get; set; }

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    // A bare host may rewrite the query under a standing view, so the hrefs follow it as DetailToc's do.
    protected override void OnInitialized() => Navigation.LocationChanged += Moved;

    /// <inheritdoc />
    public void Dispose() => Navigation.LocationChanged -= Moved;

    private void Moved(object? sender, LocationChangedEventArgs e) => _ = InvokeAsync(StateHasChanged);

    /// <summary>The page's own path and query before the <c>#</c>, as <see cref="DetailToc"/> builds it and for its reason.</summary>
    private string JumpHref(string id) =>
        $"{(PageAddress is { Length: > 0 } given ? given : UrlMirror.LocalPathAndQuery(new Uri(Navigation.Uri)))}#{id}";

    private string? JumpToDataCollections =>
        DataCollections.Count > 0 ? T.JumpToDataCollections(DataCollections.Count) : null;

    /// <summary>The identifiers beside the bar's name, on the name block's own terms.</summary>
    private string? StickyCode => IdentifierLine;

    /// <summary>The trail the chassis draws — see <see cref="DetailTrail.Append"/> for the rule.</summary>
    private IReadOnlyList<DetailTrailStep>? PageTrail =>
        Kilde is { } kilde
            ? DetailTrail.Append(Trail, StickyNamed.Marked, Reader)
            : null;

    /// <summary>The level for the two block headings, and for each metadata group under them.</summary>
    private int BlockLevel => Math.Min(HeadingLevel + 1, 6);

    private int GroupLevel => Math.Min(HeadingLevel + 2, 6);

    /// <summary>
    /// The identifier line under the name: <c>K_ALS (ALS)</c>, or just the code when there is no
    /// short name to put beside it.
    /// </summary>
    private string? Identifiers =>
        Kilde is { } kilde ? Identifier(kilde.Code, kilde.ShortName) : null;

    /// <inheritdoc cref="Identifiers"/>
    /// <remarks>
    /// Shared with the delkilder in the tree below, which have a code and a short name of the same
    /// shape — <c>K_TR.BIODATA</c> — and are looked up by them the same way.
    /// </remarks>
    private static string? Identifier(string? code, string? shortName) =>
        string.IsNullOrWhiteSpace(code) ? null
        : string.IsNullOrWhiteSpace(shortName) ? code
        : $"{code} ({shortName})";

    /// <summary>The description as the name block draws it, or null where the catalogue holds none.</summary>
    private (string Lead, string? Folded)? Description =>
        ShownDescription.Text is { } text && !string.IsNullOrWhiteSpace(text)
            ? DescriptionLead.Split(text, Services.GetService<CatalogueFormattingSwitch>()?.On == true)
            : null;

    private (string? Text, bool Norwegian) ShownDescription =>
        ReaderLanguage.Pick(Kilde?.Description, Kilde?.DescriptionEn, Reader);

    private string? DescriptionLang => CatalogueProperties.Foreign(ShownDescription.Norwegian, Reader);

    private readonly string _instance = Guid.NewGuid().ToString("N")[..8];

    private string DescriptionRestId => $"munin-explorer-kilde-description-{_instance}";

    private bool _descriptionOpen;
    private Guid? _descriptionKilde;

    /// <summary>A double-click or shift-click on the toggle is taking text, not asking for more.</summary>
    private void ToggleDescription(MouseEventArgs clicked)
    {
        if (!RowPress.WasSelectionStandingStill(clicked))
        {
            _descriptionOpen = !_descriptionOpen;
        }
    }

    private bool _resolved;
    private KildeDetail? _resolvedKilde;
    private string? _resolvedLanguage;
    private IReadOnlyList<PropertyGroup> _groups = [];
    private CataloguePlacement _placement = CataloguePlacement.None;

    /// <summary>The catalogue's metadata, grouped and ordered as the catalogue arranges it.</summary>
    private IReadOnlyList<PropertyGroup> Groups
    {
        get
        {
            Resolve();

            return _groups;
        }
    }

    /// <summary>
    /// The placement questions this page asks: the payload's curated bag with the source's own
    /// columns merged in — see <see cref="CatalogueColumns"/> for why a column-backed value has to
    /// be put there at all — and this view's own suppressions.
    /// </summary>
    /// <remarks>
    /// Read into a local wherever two questions are asked about one fact, so the pair is answered
    /// over one payload — see <see cref="CataloguePlacement"/>.
    /// </remarks>
    private CataloguePlacement Placement
    {
        get
        {
            Resolve();

            return _placement;
        }
    }

    /// <summary>
    /// Fills both caches, once per (Kilde, Language) pair rather than per access.
    /// </summary>
    /// <remarks>
    /// The markup reads the groups twice per render — the empty check, then the loop — and each
    /// call was rebuilding DrawnElsewhere's set and re-walking every property (Fhi.Metadata-43jrq).
    /// The merged values are read once per hero fact on top of that, and are what the groups are
    /// built from, so the two belong to the same pair.
    /// </remarks>
    private void Resolve()
    {
        if (_resolved && ReferenceEquals(_resolvedKilde, Kilde) && _resolvedLanguage == Language
            && _resolvedReferenceLinked == ReferenceLinked)
        {
            return;
        }

        _resolved = true;
        _resolvedKilde = Kilde;
        _resolvedLanguage = Language;
        _resolvedReferenceLinked = ReferenceLinked;

        if (Kilde is not { } kilde)
        {
            _placement = CataloguePlacement.None;
            _groups = [];

            return;
        }

        _placement = new CataloguePlacement(kilde.PropertyMetadata,
                                            CatalogueColumns.Values(kilde, Language),
                                            Reader,
                                            DrawnElsewhere(kilde));

        _groups = CatalogueProperties.Groups(kilde.PropertyMetadata, _placement.Values, Reader,
                                             _placement.DrawnElsewhere,
                                             CompleteRecord.Values(kilde, _placement.Values),
                                             RepeatedInRecord(kilde),
                                             qualifiedInRecord: QualifiedInRecord(kilde));
    }

    /// <summary>
    /// The lead over the catch-all section, and the four facts it lists that no property definition
    /// carries.
    /// </summary>
    /// <remarks>
    /// Every one of them is drawn elsewhere on this page as well, which is the section's own rule:
    /// it is the complete record, so it repeats what the sections above already showed.
    /// </remarks>
    private CompleteRecordExtras CompleteRecordFacts =>
        Kilde is not { } kilde
            ? new(T.CompleteRecordLeadKilde, [])
            : new(T.CompleteRecordLeadKilde,
                  [
                      (T.FieldTotalVariables, TotalVariables, false),
                      (T.FieldDataCollections, DataCollections.Count.ToString(), false),
                      (T.FieldDataPeriod, DataPeriod, false),
                      (T.FieldLastUpdated, CatalogueDate.DayOrNothing(kilde.LastUpdated, Language), false),
                  ]);

    /// <summary>Keys whose value already appears elsewhere on the page, so the metadata does not repeat them.</summary>
    /// <remarks>
    /// Beskrivelse duplicates the ingress where there is one (Fhi.Metadata-8yqoz). Formaal is safely dropped
    /// when FormaalFlerspraklig also holds a value; Tittel is not, and hasLegalBasis only where it says
    /// what Lovverk says, since the EHDS mirrors can hold content the two lack (Fhi.Metadata-43jrq).
    /// </remarks>
    private IReadOnlySet<string> DrawnElsewhere(KildeDetail kilde)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal)
        {
            // The name block, and Kildeinformasjon's row in this package's words (Fhi.Metadata-zg89n).
            CatalogueColumns.PreferredTerm, CatalogueColumns.Code, CatalogueColumns.Kildetype,
        };

        // Only while the name block draws a description; without one, a placed Beskrivelse is the only copy.
        if (!string.IsNullOrWhiteSpace(kilde.Description))
        {
            keys.Add(CatalogueColumns.Description);
            keys.Add("BeskrivelseFlerspraklig");
        }

        // KortNavn stands in the code line under the name whenever there is one (Fhi.Metadata-4ggs9).
        if (!string.IsNullOrWhiteSpace(kilde.ShortName))
        {
            keys.Add(CatalogueColumns.ShortName);
        }

        if (Filled(kilde, "Formaal") && Filled(kilde, "FormaalFlerspraklig"))
        {
            keys.Add("Formaal");
        }

        // The ingress already says it word for word: K_BIV on test, in both keys (Fhi.Metadata-esf2i).
        if (Filled(kilde, "Formaal") && SameText(kilde.AdditionalProperties["Formaal"], kilde.Description))
        {
            keys.Add("Formaal");
        }

        if (Filled(kilde, "FormaalFlerspraklig")
            && CatalogueProperties.TaggedTexts(kilde.AdditionalProperties["FormaalFlerspraklig"]) is { Count: > 0 } purposes
            && purposes.All(purpose => SameText(purpose, kilde.Description)))
        {
            keys.Add("FormaalFlerspraklig");
        }

        // Its EHDS mirror repeats Lovverk on most kilder on test, as plain text and at times with a space
        // lost after a «;» (K_BDR), so spacing is ignored here (Fhi.Metadata-gpxp6).
        if (LegalBasisMirrorRepeats(kilde))
        {
            keys.Add("hasLegalBasis");
        }

        // Drawn as the Variables section's sentence, where a caller passes that section.
        if (ReferenceLinked)
        {
            keys.Add(VariableReference.Key);
        }

        return keys;
    }

    /// <summary>Keys the complete record leaves out because another of its rows already says the same.</summary>
    /// <remarks>
    /// Stripped of the storage qualifier, a text and its multilingual twin read as one row twice (Fhi.Metadata-avypo,
    /// Fhi.Metadata-l9l2n.241). A key goes only where its twin draws a labelled row, or the text would be lost outright.
    /// </remarks>
    private IReadOnlySet<string> RepeatedInRecord(KildeDetail kilde)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);

        if (Filled(kilde, "Formaal")
            && Labelled(kilde, "FormaalFlerspraklig")
            && Filled(kilde, "FormaalFlerspraklig")
            && CatalogueProperties.TaggedTexts(kilde.AdditionalProperties["FormaalFlerspraklig"]) is { Count: > 0 } purposes
            && purposes.All(purpose => SameText(purpose, kilde.AdditionalProperties["Formaal"])))
        {
            keys.Add("Formaal");
        }

        if (Labelled(kilde, CatalogueColumns.LegalBasis) && LegalBasisMirrorRepeats(kilde))
        {
            keys.Add("hasLegalBasis");
        }

        if (AccessBodyNameRepeats(kilde))
        {
            keys.Add(AccessBodyName);
        }

        return keys;
    }

    private const string AccessBodyName = "healthDataAccessBodyName";
    private const string AccessBodyNames = "HealthDataAccessBodyNameFlerspraklig";

    // One language is enough, unlike Formål, but it must be one the row draws: «no» and «nb» are one slot, and «no» wins.
    private bool AccessBodyNameRepeats(KildeDetail kilde) =>
        Filled(kilde, AccessBodyName)
        && CatalogueProperties.Row(kilde.PropertyMetadata, kilde.AdditionalProperties, Reader, AccessBodyNames) is { } names
        && names.Values.Any(name => SameText(name.Text, kilde.AdditionalProperties[AccessBodyName]));

    /// <summary>The access body's multilingual name, where a plain one of the same label says something else.</summary>
    private HashSet<string> QualifiedInRecord(KildeDetail kilde) =>
        Filled(kilde, AccessBodyName)
        && !AccessBodyNameRepeats(kilde)
        && Label(kilde, AccessBodyName) is { } label
        && string.Equals(label, Label(kilde, AccessBodyNames), StringComparison.OrdinalIgnoreCase)
            ? [AccessBodyNames]
            : [];

    private bool Labelled(KildeDetail kilde, string key) => Label(kilde, key) is not null;

    private string? Label(KildeDetail kilde, string key) =>
        kilde.PropertyMetadata
             .Where(entry => string.Equals(entry.Key, key, StringComparison.Ordinal))
             .Select(entry => CatalogueProperties.Localised(entry.DisplayNameTranslations, Reader).Text)
             .Select(label => label is null ? null : CatalogueProperties.WithoutStorageQualifier(label))
             .FirstOrDefault(label => !string.IsNullOrWhiteSpace(label));

    private static bool LegalBasisMirrorRepeats(KildeDetail kilde) =>
        Filled(kilde, "hasLegalBasis")
        && kilde.AdditionalProperties["hasLegalBasis"] is { } mirror
        && (CatalogueProperties.TaggedTexts(mirror) is { Count: > 0 } bases ? bases : [mirror])
            .All(basis => SameText(Unspaced(basis), Unspaced(kilde.LegalBasis))
                          && SameText(Unspaced(basis), Unspaced(PlacedLegalBasis(kilde))));

    // Nothing on either side is nothing to compare, not the same text.
    private static bool SameText(string? a, string? b) =>
        Plain(a) is { Length: > 0 } plain && string.Equals(plain, Plain(b), StringComparison.OrdinalIgnoreCase);

    // What a placed Lovverk row shows: the bag's own value where it holds one (CatalogueColumns.Merge).
    // The mirror is dropped only when it equals both this and the typed column, so neither is hidden.
    private static string? PlacedLegalBasis(KildeDetail kilde) =>
        Filled(kilde, CatalogueColumns.LegalBasis) ? kilde.AdditionalProperties[CatalogueColumns.LegalBasis] : kilde.LegalBasis;

    private static string Unspaced(string? text) => string.Concat((text ?? "").Where(c => !char.IsWhiteSpace(c)));

    private static string Plain(string? text) =>
        string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.');

    // AdditionalProperties is declared non-nullable but System.Text.Json writes an explicit JSON
    // null straight over it (see Rows_WhenTheBagIsNull_ThenThereAreNoRowsRatherThanAThrow), so a
    // host substituting its own client can still hand this a null dictionary.
    private static bool Filled(KildeDetail kilde, string key) =>
        kilde.AdditionalProperties?.TryGetValue(key, out var value) is true && !string.IsNullOrWhiteSpace(value);

    /// <summary>
    /// The five values the hero row and the fact boxes both draw, resolved once each.
    /// </summary>
    /// <remarks>
    /// One member per value rather than one expression per surface: the hero repeats what the
    /// sections show on purpose, and two resolutions of one field are how the same fact ends up on
    /// one page under two different words.
    /// </remarks>
    private string? KildetypeLabel =>
        Kilde is { Kildetype: { } type } && !string.IsNullOrWhiteSpace(type) ? KildeTypes.Name(T, Language, type) : null;

    /// <inheritdoc cref="KildetypeLabel"/>
    /// <remarks>
    /// The catalogue's own word once it has placed the key in a section, this package's vocabulary
    /// until then. Both spell the same code — <c>Direkte personidentifiserbare data</c> against
    /// <c>Direkte identifiserbar</c> — so a hero reading one while the section reads the other is
    /// the DataType collision again (Fhi.Metadata-bct95).
    /// </remarks>
    private string? PersonIdentification
    {
        get
        {
            if (Kilde is not { } kilde)
            {
                return null;
            }

            // Both questions over one snapshot, so the word drawn cannot belong to a payload other
            // than the one whose placement chose it.
            var placement = Placement;

            return placement.Placed(CatalogueColumns.PersonIdentification)
                ? placement.Curated(CatalogueColumns.PersonIdentification)
                : string.IsNullOrWhiteSpace(kilde.PersonIdentificationLevel)
                    ? null
                    : T.PersonIdentificationLabel(kilde.PersonIdentificationLevel);
        }
    }

    /// <inheritdoc cref="KildetypeLabel"/>
    private string? Validity =>
        Kilde is { } kilde ? CatalogueDate.Period(kilde.ValidFrom, kilde.ValidTo, Language, T) : null;

    /// <inheritdoc cref="CataloguePlacement.UnlessPlaced"/>
    private IReadOnlyList<TRow> UnlessPlaced<TRow>(string key, TRow row) => Placement.UnlessPlaced(key, row);

    /// <inheritdoc cref="KildetypeLabel"/>
    private string? DataPeriod =>
        Kilde is { } kilde ? CatalogueDate.Period(kilde.DataFrom, kilde.DataTo, Language, T) : null;

    /// <inheritdoc cref="KildetypeLabel"/>
    /// <remarks>
    /// A zero is drawn, not dropped: <see cref="KildeSortOrder"/> and KildeSearch's zero-weight
    /// count class both read nought off this non-nullable int as a count of none. The one exception
    /// is a kilde that names where its variables are described instead (<see cref="VariableReference"/>).
    /// </remarks>
    private string? TotalVariables =>
        Kilde is { TotalVariables: 0 } && ReferenceLinked
            ? T.VariablesDescribedElsewhere
            : Kilde?.TotalVariables.ToString();

    // The page gives the address only in a caller's Variables section. Without one, the count and
    // the raw property stay as they were: "described elsewhere" with no address helps nobody.
    private bool ReferenceLinked =>
        VariableReference.Of(Kilde?.AdditionalProperties) is not null
        && NamedSections?.Any(section => section.Id == DetailSectionIds.Variables) is true;

    private bool _resolvedReferenceLinked;

    /// <summary>
    /// The facts every source has, which is why they are typed fields rather than curated properties.
    /// </summary>
    /// <remarks>
    /// The third element says whether the value is the catalogue's own words. Two of these are ours
    /// — the kildetype and the identification level are vocabularies this package translates — and
    /// the rest are stored once, in Norwegian, however the reader is reading, apart from the places, whose countries
    /// Munin names in English too (<see cref="PlacesRow"/>).
    /// <para>
    /// Six of them are column-backed properties the catalogue can place in a section of its own,
    /// and each yields when it does — see <see cref="UnlessPlaced"/> and <see cref="ValidityRows"/>,
    /// which yields one end at a time because the catalogue places two keys where this shows one row.
    /// Kildetype is not among them: it is in <see cref="DrawnElsewhere"/>, so no section draws it and
    /// this row always does. Sist oppdatert has no property definition at all.
    /// </para>
    /// </remarks>
    private IReadOnlyList<(string Label, string? Value, bool Norwegian, string? Href)> SourceInformation =>
        Kilde is not { } kilde
            ? []
            : [
                (T.FacetKildeType, KildetypeLabel, false, null),
                .. UnlessPlaced(CatalogueColumns.LegalBasis,
                                (T.FieldLegalBasis, CatalogueMarkdown.Words(kilde.LegalBasis),
                                 CatalogueMarkdown.Prose(kilde.LegalBasis),
                                 CatalogueMarkdown.Link(kilde.LegalBasis)?.Href)),
                .. UnlessPlaced(CatalogueColumns.DataController,
                                (T.FieldDataController, kilde.DataController, true, (string?)null)),
                .. UnlessPlaced(CatalogueColumns.DataProcessor,
                                (T.FieldDataProcessor, kilde.DataProcessor, true, (string?)null)),
                .. UnlessPlaced(CatalogueColumns.PersonIdentification,
                                (T.FieldPersonIdentification, PersonIdentification, false, (string?)null)),
                .. ValidityRows.Select(row => (row.Label, row.Value, row.Norwegian, (string?)null)),
                .. PlacesRow(kilde),
                (T.FieldLastUpdated, CatalogueDate.DayOrNothing(kilde.LastUpdated, Language), false, null),
            ];

    /// <summary>The kilde's places by name, with the parent that tells two of one name apart; none with the flag off.</summary>
    /// <remarks>Marked Norwegian for an English reader only when every name shown is the Norwegian one: a mixed list,
    /// «Norway, Herøy», has no single language to mark.</remarks>
    private IEnumerable<(string Label, string? Value, bool Norwegian, string? Href)> PlacesRow(KildeDetail kilde)
    {
        if (kilde.Places.Count == 0 || Services.GetService<KildePlacesSwitch>()?.On != true)
        {
            yield break;
        }

        var english = ReaderLanguage.IsEnglish(Language);
        var shown = kilde.Places
            .Where(p => !string.IsNullOrWhiteSpace(p.Name))
            .Select(p => (Name: english && !string.IsNullOrWhiteSpace(p.NameEn) ? p.NameEn : p.Name, Norwegian: p.Name, p.Parent))
            .ToList();
        if (shown.Count > 0)
        {
            var allNorwegian = shown.All(p => p.Name == p.Norwegian);
            var names = shown.Select(p => string.IsNullOrWhiteSpace(p.Parent) ? p.Name : $"{p.Name} ({p.Parent})");
            yield return (T.FieldPlaces, string.Join(", ", names), allNorwegian, null);
        }
    }

    /// <inheritdoc cref="CataloguePlacement.ValidityRows"/>
    private IReadOnlyList<(string Label, string? Value, bool Norwegian)> ValidityRows =>
        Kilde is { } kilde
            ? Placement.ValidityRows(Validity,
                                     CatalogueDate.DayOrNothing(kilde.ValidFrom, Language),
                                     CatalogueDate.DayOrNothing(kilde.ValidTo, Language), T)
            : [];

    /// <summary>Counts and dates, which belong to no language.</summary>
    private IReadOnlyList<(string Label, string? Value, bool Norwegian)> Statistics =>
        Kilde is not { } kilde
            ? []
            : [
                (T.FieldTotalVariables, TotalVariables, false),
                (T.FieldDataPeriod, DataPeriod, false),
            ];

    /// <summary>
    /// The five facts a source leads with, in the order the mockup puts them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every one of them is still drawn below — the data period and the variable count in
    /// Statistikk, the rest in Kildeinformasjon or, once the catalogue places the key, in the
    /// section it placed it in — and every value here is the member that section reads, so the two
    /// cannot come out in different words. None of these keys goes into
    /// <see cref="DrawnElsewhere"/> on the hero's account: a hero row is a summary in a different
    /// register and is meant to repeat. Kildetype is there for Kildeinformasjon's row.
    /// </para>
    /// <para>
    /// No Lovverk, which is free text up to a thousand characters (Fhi.Metadata-gpxp6), and no note under
    /// Dataansvarlig: the payload carries no contact role, so it is left off rather than invented.
    /// </para>
    /// </remarks>
    private IReadOnlyList<DetailFact> HeroFacts =>
        Kilde is not { } kilde
            ? []
            : [
                new DetailFact(T.FacetKildeType, KildetypeLabel),
                new DetailFact(T.FieldDataController, kilde.DataController,
                               CatalogueProperties.Foreign("no", Reader)),
                new DetailFact(T.FieldPersonIdentification, PersonIdentification),
                new DetailFact(T.FieldDataPeriod, DataPeriod,
                               NoteLabel: T.FieldValidity, Note: Validity),
                new DetailFact(T.FieldTotalVariables, TotalVariables,
                               Note: DataCollections.Count > 0
                                   ? T.DatasamlingCountCrumb(DataCollections.Count)
                                   : null),
            ];

    /// <summary>The contents nav, one entry per section this view drew, in that order.</summary>
    private IReadOnlyList<DetailTocEntry> Toc { get; set; } = [];

    /// <summary>The same sections as markup — see <see cref="BuildLayout"/>.</summary>
    private IReadOnlyList<DetailLayoutSection> Layout { get; set; } = [];

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        // Another kilde in the same view starts folded again.
        if (_descriptionKilde != Kilde?.Id)
        {
            _descriptionKilde = Kilde?.Id;
            _descriptionOpen = false;
        }

        Layout = BuildLayout();
        Toc = BuildToc(Layout);

        // Rebuilt once the word arrives, because the layout holds the facts that carry it.
        if (KildeTypes.Load(Services.GetService<IMuninExplorerClient>(), Language,
                ExplorerLog.For<KildeView>(Services)) is { } loading)
        {
            await loading;
            Layout = BuildLayout();
            Toc = BuildToc(Layout);
        }
    }

    /// <summary>
    /// Every section this page draws, in the order the payload puts them.
    /// </summary>
    /// <remarks>
    /// A group the payload names no section for keeps the Metadata block rather than being dropped:
    /// a heading is a curator's to reword, so it can carry no <c>id</c> a reader could share.
    /// </remarks>
    private IReadOnlyList<DetailLayoutSection> BuildLayout()
    {
        if (Kilde is not { } kilde)
        {
            return [];
        }

        HashSet<string> named = new(
            kilde.Sections.Select(section => section.Key).Where(key => !string.IsNullOrEmpty(key)),
            StringComparer.Ordinal);

        IReadOnlyList<PropertyGroup> ungrouped =
            [.. Groups.Where(group => group.Key is null || !named.Contains(group.Key))];

        HashSet<string> ids = new(StringComparer.Ordinal);

        List<DetailLayoutSection> groups =
        [
            .. Groups.Where(group => group.Key is not null && named.Contains(group.Key))
                     .Select(group => new DetailLayoutSection(
                         group.Key, DetailSectionIds.ReserveGroupId(group.Key!, ids), group.Name,
                         CatalogueProperties.Foreign(group.NameLanguage, Reader),
                         AccessFirst(group.Key, DetailBlocks.GroupBody(group, Language, CompleteRecordFacts)))),
        ];

        List<DetailLayoutSection> blocks = [.. Blocks(ungrouped)];

        // Without a «Tilgang og ansvar» section in the payload the explanation still has to be somewhere: its own
        // section, after the placed ones, rather than nowhere.
        if (AccessOffers.Count > 0 && !groups.Any(group => group.Key == AccessGroupKey))
        {
            blocks.Add(new(null, DetailSectionIds.Access, T.HeadingAccess, null, AccessDetails(AccessOffers, Reader)));
        }

        return DetailLayout.Order(kilde.Sections, groups, blocks);
    }

    /// <summary>The section «Søk om tilgang» is explained at the top of; Tilgangsnivå itself is placed there.</summary>
    internal const string AccessGroupKey = "tilgang-og-ansvar";

    private RenderFragment AccessFirst(string? groupKey, RenderFragment body) =>
        groupKey == AccessGroupKey && AccessOffers.Count > 0
            ? builder =>
            {
                builder.AddContent(0, AccessDetails(AccessOffers, Reader));
                builder.AddContent(1, body);
            }
    : body;

    /// <summary>
    /// This view's own sections, each under the key a placement row moves it by, in the order the
    /// view falls back to for whichever of them the payload places nowhere.
    /// </summary>
    /// <remarks>
    /// Kildeinformasjon and Statistikk are named by no mockup and reserved by no seed yet, so they
    /// draw here, at the end, rather than being dropped. Both carry a key regardless, so the first
    /// seed that names one moves it with no release of this package.
    /// </remarks>
    /// <param name="ungrouped">The groups the Metadata block gathers, and whether it draws at all.</param>
    private IReadOnlyList<DetailLayoutSection> Blocks(IReadOnlyList<PropertyGroup> ungrouped)
    {
        List<DetailLayoutSection> blocks = [];

        if (ungrouped.Count > 0)
        {
            blocks.Add(new(null, DetailSectionIds.Metadata, T.HeadingMetadata, null,
                           DetailBlocks.Groups(ungrouped, GroupLevel, Language, CompleteRecordFacts)));
        }

        // The tree's own status line carries the loading, empty and error states, so this block has
        // no empty state to suppress it on.
        blocks.Add(new(SectionKeys.DataCollections, DetailSectionIds.DataCollections,
                       DataCollectionsHeading ?? DefaultDataCollectionsHeading, null, DataCollectionsBody));

        if (DetailBlocks.AnyLinkedFacts(SourceInformation))
        {
            blocks.Add(new(SectionKeys.SourceInformation, DetailSectionIds.Source, T.HeadingSourceInformation,
                           null, DetailBlocks.LinkedFacts(SourceInformation, Language, linkedLabel: T.FieldLegalBasis)));
        }

        if (DetailBlocks.AnyFacts(Statistics))
        {
            blocks.Add(new(SectionKeys.Statistics, DetailSectionIds.Statistics, T.HeadingStatistics,
                           null, DetailBlocks.Facts(Statistics, Language)));
        }

        return blocks;
    }

    /// <summary>The delkilde and datasamling tree, and the catalogue's own words about it below.</summary>
    private RenderFragment DataCollectionsBody => builder =>
    {
        if (Kilde is not { } kilde)
        {
            return;
        }

        builder.OpenComponent<KildeHierarchyView>(0);
        builder.AddComponentParameter(1, nameof(KildeHierarchyView.KildeId), kilde.Id);
        builder.AddComponentParameter(2, nameof(KildeHierarchyView.Language), Language);
        builder.AddComponentParameter(3, nameof(KildeHierarchyView.ShowNodeIcons), ShowNodeIcons);
        builder.AddComponentParameter(4, nameof(KildeHierarchyView.DatasamlingHref), DatasamlingHref);
        builder.AddComponentParameter(5, nameof(KildeHierarchyView.DelkildeHref), DelkildeHref);
        builder.CloseComponent();

        if (DataCollections.Count == 0 && Delkilder.Count == 0)
        {
            return;
        }

        builder.OpenElement(10, "details");
        // Keyed on the source, so opening one kilde's disclosure does not leave the next one open.
        builder.SetKey(kilde.Id);
        builder.AddAttribute(11, "class", "munin-explorer-hierarchy__metadata");

        builder.OpenElement(12, "summary");
        builder.AddContent(13, T.HierarchyMetadata);
        builder.CloseElement();

        builder.AddContent(14, DataCollectionStructure);

        builder.CloseElement();
    };

    /// <summary>The nav, read off the drawn sections so a link cannot point at a block left out.</summary>
    private IReadOnlyList<DetailTocEntry> BuildToc(IReadOnlyList<DetailLayoutSection> layout)
    {
        DetailTocBuilder toc = new();

        if (Kilde is null)
        {
            return toc.Entries;
        }

        foreach (var section in layout)
        {
            toc.Always(section.Id, section.Heading, section.HeadingLanguage);
        }

        toc.AddNamed(NamedSections);

        return toc.Entries;
    }

    /// <summary>
    /// The heading for the datasamling section, when the explorer using this view wants a word of
    /// its own over it.
    /// </summary>
    /// <remarks>
    /// Neither explorer passes one: both take <see cref="DefaultDataCollectionsHeading"/>, which
    /// follows the source rather than the explorer. Kept for a host rendering this view directly
    /// with a word of its own.
    /// </remarks>
    [Parameter]
    public string? DataCollectionsHeading { get; set; }

    /// <summary>
    /// Whether the delkilde and datasamling tree draws its node icons — see
    /// <see cref="KildeHierarchyView.ShowNodeIcons"/>, which this is passed straight to.
    /// </summary>
    /// <remarks>
    /// <see cref="VariableSearch"/> offers it further up, as the <c>Ikoner</c> switch in its filter
    /// panel, and hands the reader's own choice to this view when they drill into a kilde.
    /// <see cref="KildeSearch"/> offers nothing of the kind, so a host that wants the icons off in
    /// the kildeutforsker mounts this view, or <see cref="KildeHierarchyView"/>, itself.
    /// </remarks>
    [Parameter]
    public bool ShowNodeIcons { get; set; } = true;

    /// <summary>
    /// Where a datasamling in the tree can be opened, given its id — see
    /// <see cref="KildeHierarchyView.DatasamlingHref"/>, which this is passed straight to. Null, the
    /// default, draws no link.
    /// </summary>
    /// <remarks>
    /// Only <see cref="KildeSearch"/> sets it. <see cref="VariableSearch"/> reaches a datasamling
    /// through the variable that named one, so its tree leaves this null and the two explorers show
    /// the same view with one link each has a route for.
    /// </remarks>
    [Parameter]
    public Func<Guid, string>? DatasamlingHref { get; set; }

    /// <inheritdoc cref="KildeHierarchyView.DelkildeHref"/>
    [Parameter]
    public Func<Guid, string>? DelkildeHref { get; set; }

    /// <summary>
    /// The section's own word for itself, which the source decides rather than the explorer: it
    /// draws the delkilder now, so the wording for a flat table promised none of them
    /// (Fhi.Metadata-wtz80).
    /// </summary>
    private string DefaultDataCollectionsHeading =>
        Delkilder.Count > 0 ? T.HeadingDelkilderAndDataCollections : T.HeadingDataCollections;

    /// <summary>
    /// Every datasamling the source holds, delkilder included — the count behind the heading, not
    /// what the view draws. <see cref="DataCollectionStructure"/> keeps each under its own delkilde.
    /// </summary>
    private IReadOnlyList<KildeDatasamling> DataCollections =>
        Kilde is { } kilde ? [.. Flatten(kilde)] : [];

    /// <summary>The source's own delkilder. Most sources have none.</summary>
    private IReadOnlyList<KildeDelkilde> Delkilder => Kilde?.Delkilder ?? [];

    /// <summary>
    /// Where a top-level delkilde's name sits, so the heading outline walks the same tree the list
    /// draws. Stops at 6 with the outline.
    /// </summary>
    private int DelkildeLevel => Math.Min(BlockLevel + 1, 6);

    private static IEnumerable<KildeDatasamling> Flatten(KildeDetail kilde) =>
        kilde.Datasamlinger.Concat(kilde.Delkilder.SelectMany(Flatten));

    private static IEnumerable<KildeDatasamling> Flatten(KildeDelkilde delkilde) =>
        delkilde.Datasamlinger.Concat(delkilde.Children.SelectMany(Flatten));

    /// <summary>
    /// The datasamlinger under the delkilde each belongs to. A real &lt;ul&gt;/&lt;li&gt;: it
    /// carries the relationship to a screen reader, where indentation carries it only to a sighted
    /// one, and a browser indents it unasked so it survives a host with no rule (Fhi.Metadata-wtz80).
    /// </summary>
    private RenderFragment DataCollectionStructure => builder =>
    {
        if (Kilde is not { } kilde)
        {
            return;
        }

        var seq = 0;
        Children(builder, ref seq, KildeChildren.Of(kilde), DelkildeLevel);
    };

    /// <summary>
    /// One parent's children in the rank the API resolved across both kinds: each run of
    /// datasamlinger a table and each run of delkilder a list, in one interleaved sequence.
    /// </summary>
    private void Children(RenderTreeBuilder builder, ref int seq, IReadOnlyList<KildeChild> children, int level)
    {
        foreach (var run in KildeChildren.Runs(children))
        {
            if (run[0].Datasamling is not null)
            {
                DatasamlingTable.Render(builder, ref seq, [.. run.Select(child => child.Datasamling!)],
                                        T, Language, Reader);
            }
            else
            {
                DelkildeList(builder, ref seq, [.. run.Select(child => child.Delkilde!)], level);
            }
        }
    }

    /// <summary>
    /// One level of the tree. The name wears <c>headline-xxs</c> because Stiler's scale has nothing
    /// verified between it and the <c>headline-s</c> above; the heading LEVEL carries the depth.
    /// </summary>
    private void DelkildeList(RenderTreeBuilder builder, ref int seq,
                              IReadOnlyList<KildeDelkilde> delkilder, int level)
    {
        if (delkilder.Count == 0)
        {
            return;
        }

        builder.OpenElement(seq++, "ul");
        builder.AddAttribute(seq++, "class", "munin-explorer-kilde__delkilder");

        foreach (var delkilde in delkilder)
        {
            builder.OpenElement(seq++, "li");
            builder.AddAttribute(seq++, "class", "munin-explorer-kilde__delkilde");

            var named = T.NamedFor(delkilde.Name, delkilde.NameEn, delkilde.Code, Reader);

            builder.OpenElement(seq++, $"h{level}");
            builder.AddAttribute(seq++, "class",
                                 "headline headline-xxs margin--none munin-explorer-kilde__delkilde-name");
            builder.AddAttribute(seq++, "lang", named.Lang(Reader));
            builder.AddContent(seq++, named.Text);
            builder.CloseElement();

            // The kilde's own identifier line, one level down and wearing the same name - unless the
            // heading above has already fallen back to it (Fhi.Metadata-w13lk).
            if (named.Named && Identifier(delkilde.Code, delkilde.ShortName) is { } identifiers)
            {
                builder.OpenElement(seq++, "p");
                builder.AddAttribute(seq++, "class", "caption margin--none munin-explorer-kilde__identifiers");
                builder.AddContent(seq++, identifiers);
                builder.CloseElement();
            }

            // The delkilde's own words, under its name line. Authored with markdown links more
            // often than any other field (Fhi.Metadata-3osk6), which is what CatalogueMarkdown draws.
            var description = ReaderLanguage.Pick(delkilde.Description, delkilde.DescriptionEn, Reader);

            if (!string.IsNullOrWhiteSpace(description.Text))
            {
                builder.AddContent(seq++, CatalogueText.Of(description.Text, "p", "munin-explorer-kilde__delkilde-description",
                                                           CatalogueProperties.Foreign(description.Norwegian, Reader)));
            }

            Children(builder, ref seq, KildeChildren.Of(delkilde), Math.Min(level + 1, 6));

            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
