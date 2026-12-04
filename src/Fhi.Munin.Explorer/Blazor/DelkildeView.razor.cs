using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Logging;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>A delkilde in full, built as <see cref="DatasamlingView"/> is and wearing its class names.</summary>
/// <remarks>Inherited fields are drawn from their <c>Effective…</c> value, with «Arvet fra …» naming who supplied it.</remarks>
public sealed partial class DelkildeView : ComponentBase
{
    private static readonly string[] TypedKeys =
    [
        CatalogueColumns.LegalBasis, CatalogueColumns.DataController, CatalogueColumns.DataProcessor,
        CatalogueColumns.PersonIdentification,
    ];

    [Inject] private IServiceProvider Services { get; set; } = null!;

    private bool Formatted => Services.GetService<CatalogueFormattingSwitch>()?.On == true;

    private readonly KildeTypeVocabulary _kildeTypes = new();

    [CascadingParameter] private KildeTypeVocabulary? SharedKildeTypes { get; set; }

    [CascadingParameter(Name = KildeView.OpenDataWithoutPageName)] private string? OpenDataWithoutPage { get; set; }

    private KildeTypeVocabulary KildeTypes => SharedKildeTypes ?? _kildeTypes;

    private ILogger? _log;
    private ILogger? Log => _log ??= ExplorerLog.For<DelkildeView>(Services);

    /// <summary>The delkilde to show. Nothing renders until this is set.</summary>
    [Parameter, EditorRequired] public DelkildeDetail? Delkilde { get; set; }

    /// <inheritdoc cref="VariableSearch.Language"/>
    [Parameter] public string? Language { get; set; }

    /// <inheritdoc cref="KildeView.HeadingLevel"/>
    [Parameter] public int HeadingLevel { get; set; } = 2;

    /// <inheritdoc cref="KildeView.HeadingId"/>
    [Parameter] public string? HeadingId { get; set; }

    /// <inheritdoc cref="KildeView.Trail"/>
    /// <remarks>Without one the page draws the delkilde's place in its kilde under the name instead.</remarks>
    [Parameter] public IReadOnlyList<DetailTrailStep>? Trail { get; set; }

    /// <summary>Where the owning kilde can be opened, given its id. Null draws its name as plain text.</summary>
    [Parameter] public Func<Guid, string>? KildeHref { get; set; }

    /// <summary>Where another delkilde can be opened, given its id. Null draws no link to one.</summary>
    [Parameter] public Func<Guid, string>? DelkildeHref { get; set; }

    /// <summary>Where a datasamling can be opened, given its id. Null draws no link to one.</summary>
    [Parameter] public Func<Guid, string>? DatasamlingHref { get; set; }

    /// <summary>The host's variable explorer filtered to this delkilde. Null or blank omits the link.</summary>
    [Parameter] public string? VariablesHref { get; set; }

    private Texts T => Texts.For(Language);

    private string Reader => ReaderLanguage.Of(Language);

    private int BlockLevel => Math.Min(HeadingLevel + 1, 6);

    private int GroupLevel => Math.Min(HeadingLevel + 2, 6);

    private CatalogueName Named =>
        T.NamedFor(Delkilde?.PreferredTerm, Delkilde?.PreferredTermEn, Delkilde?.Code, Reader);

    private (string? Text, bool Norwegian) ParentKilde =>
        ReaderLanguage.Pick(Delkilde?.ParentKildeName, Delkilde?.ParentKildeNameEn, Reader);

    private string? ParentKildeLang => CatalogueProperties.Foreign(ParentKilde.Norwegian, Reader);

    private string? ParentKildeAddress =>
        Delkilde is { ParentKildeId: var id } && id != Guid.Empty ? KildeHref?.Invoke(id) : null;

    private IReadOnlyList<DetailTrailStep>? PageTrail =>
        Delkilde is null ? null : DetailTrail.Append(Trail, Named.Marked, Reader);

    private IReadOnlyList<DetailTrailStep>? SourceTrail =>
        Delkilde is { } delkilde && Trail is not { Count: > 0 } && !string.IsNullOrWhiteSpace(ParentKilde.Text)
            ? [new(ParentKilde.Text, ParentKildeAddress, ParentKildeLang),
               .. PathSteps(delkilde, DelkildeHref, T, Reader),
               new(Named.Text, null, Named.Lang(Reader))]
            : null;

    /// <summary>The delkilder above <paramref name="delkilde"/> as trail steps, outermost first.</summary>
    internal static IEnumerable<DetailTrailStep> PathSteps(
        DelkildeDetail delkilde, Func<Guid, string>? href, Texts texts, string reader) =>
        delkilde.Path.Select(step =>
        {
            var named = texts.NamedFor(step.Name, step.NameEn, step.Code, reader);

            return new DetailTrailStep(named.Text, href?.Invoke(step.Id), named.Lang(reader));
        });

    private (string? Text, bool Norwegian) ShownDescription =>
        ReaderLanguage.Pick(Delkilde?.Description, Delkilde?.DescriptionEn, Reader);

    // Not when it only repeats the name, as on the datasamling page.
    private string? Description =>
        ShownDescription.Text is { } description
        && !string.IsNullOrWhiteSpace(description)
        && !string.Equals(description.Trim(), Named.Text.Trim(), StringComparison.Ordinal)
        && !string.Equals(description.Trim(), Delkilde?.PreferredTerm.Trim(), StringComparison.Ordinal)
            ? description
            : null;

    private readonly string _instance = Guid.NewGuid().ToString("N")[..8];

    private string DescriptionRestId => $"munin-explorer-delkilde-description-{_instance}";

    private bool _descriptionOpen;
    private Guid? _descriptionOf;

    private void ToggleDescription(MouseEventArgs clicked)
    {
        if (!RowPress.WasSelectionStandingStill(clicked))
        {
            _descriptionOpen = !_descriptionOpen;
        }
    }

    // The access block asks the kilde, so it is handed the parts of it the delkilde's payload carries.
    private IReadOnlyList<KildeAccess.Offer> AccessOffers =>
        Delkilde?.Kilde is { } kilde
            ? KildeAccess.Offers(
                new KildeDetail
                {
                    Id = kilde.Id,
                    Code = kilde.Code,
                    PreferredTerm = kilde.PreferredTerm,
                    DataController = kilde.DataController,
                    AdditionalProperties = kilde.AccessProperties,
                },
                Services.GetService<KildeAccessLinks>()?.For(Reader), T, OpenDataWithoutPage)
            : [];

    private CataloguePlacement _placement = CataloguePlacement.None;
    private IReadOnlyList<PropertyGroup> _groups = [];
    private IReadOnlyDictionary<string, InheritedCaption> _captions = new Dictionary<string, InheritedCaption>();

    private IReadOnlyList<DetailLayoutSection> Layout { get; set; } = [];

    private IReadOnlyList<DetailTocEntry> Toc { get; set; } = [];

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        if (_descriptionOf != Delkilde?.Id)
        {
            _descriptionOf = Delkilde?.Id;
            _descriptionOpen = false;
        }

        Build();

        // Rebuilt once the word arrives, because the layout holds the facts that carry it.
        if (KildeTypes.Load(Services.GetService<IMuninExplorerClient>(), Language, Log) is { } loading)
        {
            await loading;
            Build();
        }
    }

    private void Build()
    {
        if (Delkilde is not { } delkilde)
        {
            (_placement, _groups, Layout, Toc) = (CataloguePlacement.None, [], [], []);

            return;
        }

        // The English pair is drawn with the other language's texts under Metadata, never in groups of its own.
        var drawnElsewhere = new HashSet<string>(StringComparer.Ordinal)
        {
            CatalogueColumns.PreferredTerm, CatalogueColumns.Code, CatalogueColumns.Description, "NavnEngelsk", "BeskrivelseEngelsk",
        };

        _captions = InheritedCaptions.For(delkilde, T, Reader);
        _placement = new CataloguePlacement(delkilde.PropertyMetadata, Values(delkilde), Reader, drawnElsewhere);
        _groups = CatalogueProperties.Groups(delkilde.PropertyMetadata, _placement.Values, Reader, drawnElsewhere,
                                             CompleteRecord.Values(delkilde, _placement.Values), captions: _captions);
        Layout = BuildLayout(delkilde);

        var toc = new DetailTocBuilder();
        foreach (var section in Layout)
        {
            toc.Always(section.Id, section.Heading, section.HeadingLanguage);
        }

        Toc = toc.Entries;
    }

    // The bag may hold an older copy of these four, which the …Source fields do not describe. (Fhi.Metadata-7vquc.20)
    private IReadOnlyDictionary<string, string?> Values(DelkildeDetail delkilde) =>
        CatalogueColumns.Values(
            delkilde with
            {
                AdditionalProperties = delkilde.AdditionalProperties
                    .Where(property => !TypedKeys.Contains(property.Key, StringComparer.OrdinalIgnoreCase))
                    .ToDictionary(property => property.Key, property => property.Value, StringComparer.Ordinal),
            },
            Language);

    private IReadOnlyList<DetailLayoutSection> BuildLayout(DelkildeDetail delkilde)
    {
        HashSet<string> named = new(
            delkilde.Sections.Select(section => section.Key).Where(key => !string.IsNullOrEmpty(key)),
            StringComparer.Ordinal);

        var placed = _groups.Where(group => group.Key is not null && named.Contains(group.Key)).ToList();
        var ungrouped = _groups.Except(placed).ToList();

        // Access and responsibility is one section: the catalogue's own where it has placed one, else this view's.
        var accessKey = placed.Any(group => group.Key == KildeView.AccessGroupKey)
            ? KildeView.AccessGroupKey
            : _placement.SectionOf(TypedKeys);
        var access = AccessBody;
        var accessDrawn = false;

        HashSet<string> ids = new(StringComparer.Ordinal);
        List<DetailLayoutSection> groups = [];

        foreach (var group in placed)
        {
            var body = DetailBlocks.GroupBody(group, Language, CompleteRecordFacts(delkilde));

            if (access is not null && group.Key == accessKey)
            {
                body = DetailBlocks.Both(access, body);
                accessDrawn = true;
            }

            groups.Add(new(group.Key, DetailSectionIds.ReserveGroupId(group.Key!, ids), group.Name,
                           CatalogueProperties.Foreign(group.NameLanguage, Reader), body));
        }

        List<DetailLayoutSection> blocks = [];

        var metadata = DetailBlocks.Groups(ungrouped, GroupLevel, Language, CompleteRecordFacts(delkilde));
        if (OtherLanguage(delkilde) is { Count: > 0 } other)
        {
            // A field count above one keeps the label of a row that stands alone.
            var rows = DetailBlocks.GroupBody(new(T.HeadingMetadata, Reader, other), Language, sectionFieldCount: 2);
            blocks.Add(new(null, DetailSectionIds.Metadata, T.HeadingMetadata, null, DetailBlocks.Both(rows, metadata)));
        }
        else if (ungrouped.Count > 0)
        {
            blocks.Add(new(null, DetailSectionIds.Metadata, T.HeadingMetadata, null, metadata));
        }

        if (access is not null && !accessDrawn)
        {
            blocks.Add(new(null, DetailSectionIds.Access, T.HeadingAccess, null, access));
        }

        if (KildeHierarchyNode.From(delkilde) is { Count: > 0 } nodes)
        {
            blocks.Add(new(SectionKeys.DataCollections, DetailSectionIds.DataCollections,
                           delkilde.Children.Count > 0 ? T.HeadingDelkilderAndDataCollections : T.HeadingDataCollections, null,
                           Structure(nodes)));
        }

        return OneMetadata(DetailLayout.Order(delkilde.Sections, groups, blocks));
    }

    // Runa's catalogue names several groups «Metadata», beside this view's own block of that name: the first holds
    // them all, under the block's id and language where it is one of them, so a link to that id still lands.
    private IReadOnlyList<DetailLayoutSection> OneMetadata(IReadOnlyList<DetailLayoutSection> layout)
    {
        var same = layout.Where(section => string.Equals(section.Heading, T.HeadingMetadata, StringComparison.OrdinalIgnoreCase))
                         .ToList();
        if (same.Count < 2)
        {
            return layout;
        }

        var block = same.FirstOrDefault(section => section.Id == DetailSectionIds.Metadata) ?? same[0];
        var merged = same[0] with
        {
            Id = block.Id,
            HeadingLanguage = block.HeadingLanguage,
            Body = same.Skip(1).Aggregate(same[0].Body, (all, next) => DetailBlocks.Both(all, next.Body)),
        };

        return [.. layout.Where(section => !same.Skip(1).Any(later => ReferenceEquals(later, section)))
                         .Select(section => ReferenceEquals(section, same[0]) ? merged : section)];
    }

    /// <summary>The name and description in the language the reader does not read, less what the page already shows.</summary>
    private IReadOnlyList<PropertyRow> OtherLanguage(DelkildeDetail delkilde)
    {
        var english = ReaderLanguage.IsEnglish(Language);
        var language = english ? ReaderLanguage.Norwegian : "en";
        List<PropertyRow> rows = [];

        void Add(string label, string? text, bool authored, params string?[] drawn)
        {
            if (!string.IsNullOrWhiteSpace(text) && !drawn.Any(one => string.Equals(text.Trim(), one?.Trim(), StringComparison.Ordinal)))
            {
                rows.Add(new(label, Reader, [new LocalisedText(text, language)], Authored: authored));
            }
        }

        var name = english ? delkilde.PreferredTerm : delkilde.PreferredTermEn;
        Add(T.FieldNameOtherLanguage, name, authored: false, Named.Text);
        Add(T.FieldDescriptionOtherLanguage, english ? delkilde.Description : delkilde.DescriptionEn, authored: true,
            ShownDescription.Text, name);

        return rows;
    }

    private RenderFragment Structure(IReadOnlyList<KildeHierarchyNode> nodes) => builder =>
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "munin-explorer-hierarchy");
        builder.AddContent(2, KildeHierarchyView.Nodes(nodes, T, Reader, showIcons: true, DatasamlingHref, DelkildeHref));
        builder.CloseElement();
    };

    // «Søk om tilgang» first, then who is responsible; null when there is neither.
    private RenderFragment? AccessBody
    {
        get
        {
            var facts = SourceInformation;
            var offers = AccessOffers;
            var anyFacts = DetailBlocks.AnyLinkedFacts(facts);

            if (offers.Count == 0 && !anyFacts)
            {
                return null;
            }

            return builder =>
            {
                if (offers.Count > 0)
                {
                    builder.AddContent(0, KildeView.AccessDetails(offers, Reader));
                }

                if (anyFacts)
                {
                    builder.AddContent(1, DetailBlocks.LinkedFacts(facts, Language, linkedLabel: T.FieldLegalBasis,
                                                                   captions: SourceCaptions));
                }
            };
        }
    }

    private CompleteRecordExtras CompleteRecordFacts(DelkildeDetail delkilde) =>
        new(T.CompleteRecordLeadDelkilde,
            [
                (T.FieldVariableCount, VariableCount, false),
                (T.FieldLastUpdated, CatalogueDate.DayOrNothing(delkilde.LastUpdated, Language), false),
                (T.FieldCreatedInMunin, CatalogueDate.DayOrNothing(delkilde.Created, Language), false),
            ]);

    private IReadOnlyList<(string Label, string? Value, bool Norwegian, string? Href)> SourceInformation =>
        Delkilde is not { } delkilde
            ? []
            : [
                (T.FieldSource, ParentKilde.Text, ParentKilde.Norwegian, ParentKildeAddress),
                (T.FacetKildeType, KildetypeLabel, false, null),
                .. _placement.UnlessPlaced<(string, string?, bool, string?)>(CatalogueColumns.LegalBasis,
                    (T.FieldLegalBasis, CatalogueMarkdown.Words(delkilde.EffectiveLegalBasis),
                     CatalogueMarkdown.Prose(delkilde.EffectiveLegalBasis),
                     CatalogueMarkdown.Link(delkilde.EffectiveLegalBasis)?.Href)),
                .. _placement.UnlessPlaced<(string, string?, bool, string?)>(CatalogueColumns.DataController,
                    (T.FieldDataController, delkilde.EffectiveDataController, true, null)),
                .. _placement.UnlessPlaced<(string, string?, bool, string?)>(CatalogueColumns.DataProcessor,
                    (T.FieldDataProcessor, delkilde.EffectiveDataProcessor, true, null)),
                .. _placement.UnlessPlaced<(string, string?, bool, string?)>(CatalogueColumns.PersonIdentification,
                    (T.FieldPersonIdentification, PersonIdentification, false, null)),
                .. _placement.ValidityRows(Validity,
                        CatalogueDate.DayOrNothing(delkilde.EffectiveValidFrom, Language),
                        CatalogueDate.DayOrNothing(delkilde.EffectiveValidTo, Language), T)
                    .Select(row => (row.Label, row.Value, row.Norwegian, (string?)null)),
                .. KildeFieldRows(delkilde),
                (T.FieldLastUpdated, CatalogueDate.DayOrNothing(delkilde.LastUpdated, Language), false, null),
                (T.FieldCreatedInMunin, CatalogueDate.DayOrNothing(delkilde.Created, Language), false, null),
            ];

    private IEnumerable<(string Label, string? Value, bool Norwegian, string? Href)> KildeFieldRows(DelkildeDetail delkilde)
    {
        foreach (var (key, label) in InheritedLabels)
        {
            var value = InheritedCaptions.OwnKildeValue(delkilde.OwnKildeProperties, key)
                ?? (delkilde.InheritedProperties.TryGetValue(key, out var inherited) ? inherited.Value : null);

            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            if (key == InheritedCaptions.Homepage && CatalogueMarkdown.Link(value) is { } link)
            {
                yield return (label, link.Label, !CatalogueMarkdown.IsAddress(link), link.Href);
                continue;
            }

            yield return (label, value, key == InheritedCaptions.Homepage, null);
        }
    }

    private IReadOnlyList<(string Key, string Label)> InheritedLabels =>
    [
        (InheritedCaptions.Homepage, T.FieldWebsite),
        (InheritedCaptions.DataControllerOrgNumber, T.FieldDataControllerOrgNumber),
        (InheritedCaptions.DataControllerHerId, T.FieldDataControllerHerId),
        (InheritedCaptions.DataSourceHerId, T.FieldDataSourceHerId),
    ];

    private IReadOnlyDictionary<string, InheritedCaption> SourceCaptions
    {
        get
        {
            IReadOnlyList<(string Key, string Label)> rows =
            [
                (CatalogueColumns.LegalBasis, T.FieldLegalBasis),
                (CatalogueColumns.DataController, T.FieldDataController),
                (CatalogueColumns.DataProcessor, T.FieldDataProcessor),
                (CatalogueColumns.PersonIdentification, T.FieldPersonIdentification),
                (CatalogueColumns.ValidFrom, T.FieldValidFrom),
                (CatalogueColumns.ValidTo, T.FieldValidTo),
                (InheritedCaptions.ValidityPeriod, T.FieldValidity),
                .. InheritedLabels,
            ];

            return rows.Where(row => _captions.ContainsKey(row.Key))
                       .ToDictionary(row => row.Label, row => _captions[row.Key], StringComparer.Ordinal);
        }
    }

    private string? KildetypeLabel =>
        Delkilde?.EffectiveKildetype is { } kildetype && !string.IsNullOrWhiteSpace(kildetype)
            ? KildeTypes.Name(T, Language, kildetype)
            : null;

    private string? PersonIdentification =>
        _placement.Placed(CatalogueColumns.PersonIdentification)
            ? _placement.Curated(CatalogueColumns.PersonIdentification)
            : Delkilde?.EffectivePersonIdentificationLevel is { } level && !string.IsNullOrWhiteSpace(level)
                ? T.PersonIdentificationLabel(level)
                : null;

    private string? Validity =>
        Delkilde is { } delkilde
            ? CatalogueDate.Period(delkilde.EffectiveValidFrom, delkilde.EffectiveValidTo, Language, T)
            : null;

    private string? VariableCount =>
        Delkilde is { VariableCount: > 0 } delkilde ? delkilde.VariableCount.ToString() : null;

    private IReadOnlyList<DetailFact> HeroFacts =>
        Delkilde is null
            ? []
            : [
                new(T.FieldSource, ParentKilde.Text, ParentKildeLang),
                new(T.FacetKildeType, KildetypeLabel),
                new(T.HeadingVariables, VariableCount),
                new(T.FieldValidity, Validity),
                new(T.HeroPersonIdentification, PersonIdentification),
            ];

    private IReadOnlyList<DetailFact> CompactFacts =>
        [
            new(T.FieldSource, ParentKilde.Text, ParentKildeLang),
            new(T.HeadingVariables, VariableCount),
            new(T.FieldValidity, Validity),
        ];
}
