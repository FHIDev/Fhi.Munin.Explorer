using System.Text.Json.Serialization;

namespace Fhi.Munin.Explorer.Contracts;

/// <summary>
/// Full detail for one datasamling, as returned by <c>GET /api/explorer/datasamling/{id}</c>.
/// </summary>
/// <remarks>
/// The same datasamling also appears nested inside <see cref="KildeDetail"/>; this endpoint is for
/// opening one directly, e.g. from a deep link, and adds the parent kilde reference needed for a
/// breadcrumb. Own vs. <c>Effective…</c> values follow the inheritance rule described on
/// <see cref="KildeDetail"/>.
/// </remarks>
public sealed record DatasamlingDetail
{
    [JsonPropertyName("id")] public Guid Id { get; init; }

    /// <summary>Stable code, e.g. <c>K_ALS.INKLUSJON</c>.</summary>
    [JsonPropertyName("code")] public string Code { get; init; } = "";

    [JsonPropertyName("kortNavn")] public string? ShortName { get; init; }

    /// <summary>Display name. Called <c>name</c> where the datasamling is nested in a kilde.</summary>
    [JsonPropertyName("preferredTerm")] public string PreferredTerm { get; init; } = "";

    /// <summary>The name in English; null when Munin has none, so the reader is shown <see cref="PreferredTerm"/>.</summary>
    [JsonPropertyName("preferredTermEn")] public string? PreferredTermEn { get; init; }

    [JsonPropertyName("beskrivelse")] public string? Description { get; init; }

    /// <summary>The description in English; null when Munin has none, so the reader is shown <see cref="Description"/>.</summary>
    [JsonPropertyName("beskrivelseEn")] public string? DescriptionEn { get; init; }

    [JsonPropertyName("opprettet")] public DateTimeOffset? Created { get; init; }
    [JsonPropertyName("sistOppdatert")] public DateTimeOffset? LastUpdated { get; init; }

    /// <summary>Own value; null means inherited.</summary>
    [JsonPropertyName("gyldigFra")] public DateTimeOffset? ValidFrom { get; init; }

    /// <summary>Own value; null means inherited.</summary>
    [JsonPropertyName("gyldigTil")] public DateTimeOffset? ValidTo { get; init; }

    /// <summary>Own value; null means inherited.</summary>
    [JsonPropertyName("lovverk")] public string? LegalBasis { get; init; }

    /// <summary>Own value; null means inherited.</summary>
    [JsonPropertyName("dataansvarlig")] public string? DataController { get; init; }

    /// <summary>Own value; null means inherited.</summary>
    [JsonPropertyName("databehandler")] public string? DataProcessor { get; init; }

    /// <summary>Own value; null means inherited.</summary>
    [JsonPropertyName("gradAvPersonidentifikasjon")] public string? PersonIdentificationLevel { get; init; }

    /// <summary>
    /// How the datasamling's statistics are counted over time, e.g. <c>yearly</c>. Governs how a
    /// statistics view renders rows for continuous variables. Not inherited.
    /// </summary>
    [JsonPropertyName("statistikkType")] public string? StatisticsType { get; init; }

    /// <summary>
    /// What one row of the data represents — the unit being counted (person, episode, …). Observed
    /// as an empty string when nobody has filled it in. Not inherited.
    /// </summary>
    [JsonPropertyName("telleEnhet")] public string? CountingUnit { get; init; }

    /// <summary>How often data is collected. Not inherited.</summary>
    [JsonPropertyName("frekvens")] public string? Frequency { get; init; }

    /// <summary>
    /// The day the source system itself last changed the datasamling, as opposed to
    /// <see cref="LastUpdated"/>, which is when Munin last wrote its copy. Not inherited.
    /// </summary>
    /// <remarks>
    /// Sent as a bare ISO date with no time or offset, e.g. <c>"2026-05-11"</c>, so it is a
    /// <see cref="DateOnly"/> rather than a <see cref="DateTimeOffset"/>: an offset type would invent
    /// a UTC midnight the source never stated, which renders as the previous day west of UTC. Null
    /// when the source system has reported no date, or reported one Munin could not read.
    /// </remarks>
    [JsonPropertyName("sistOppdatertKildesystem")] public DateOnly? SourceSystemLastUpdated { get; init; }

    /// <summary>Own value if set, otherwise resolved up the delkilde chain to the kilde.</summary>
    [JsonPropertyName("effectiveLovverk")] public string? EffectiveLegalBasis { get; init; }

    /// <summary>Own value if set, otherwise inherited.</summary>
    [JsonPropertyName("effectiveDataansvarlig")] public string? EffectiveDataController { get; init; }

    /// <summary>Own value if set, otherwise inherited.</summary>
    [JsonPropertyName("effectiveDatabehandler")] public string? EffectiveDataProcessor { get; init; }

    /// <summary>Own value if set, otherwise inherited.</summary>
    [JsonPropertyName("effectiveGradAvPersonidentifikasjon")] public string? EffectivePersonIdentificationLevel { get; init; }

    /// <summary>Own value if set, otherwise inherited.</summary>
    [JsonPropertyName("effectiveGyldigFra")] public DateTimeOffset? EffectiveValidFrom { get; init; }

    /// <summary>Own value if set, otherwise inherited.</summary>
    [JsonPropertyName("effectiveGyldigTil")] public DateTimeOffset? EffectiveValidTo { get; init; }

    /// <summary>Own value if set, otherwise inherited.</summary>
    [JsonPropertyName("effectiveInklusjonsOgEksklusjonskriterier")] public string? EffectiveInclusionAndExclusionCriteria { get; init; }

    /// <summary>
    /// Always the owning kilde's kildetype — there is no per-datasamling column. Null exactly when
    /// that kilde has none.
    /// </summary>
    [JsonPropertyName("effectiveKildetype")] public string? EffectiveKildetype { get; init; }

    /// <summary>Visible published variables pinned into this datasamling.</summary>
    [JsonPropertyName("variableCount")] public int VariableCount { get; init; }

    /// <summary>
    /// Own inclusion and exclusion criteria; null when not filled in. Use
    /// <see cref="EffectiveInclusionAndExclusionCriteria"/> for the inherited value.
    /// </summary>
    [JsonPropertyName("inklusjonsOgEksklusjonskriterier")] public string? InclusionAndExclusionCriteria { get; init; }

    /// <summary>Curated free-form metadata; see <see cref="KildeSummary.AdditionalProperties"/>.</summary>
    /// <remarks>
    /// Non-nullable, and kept so by the deserialiser rather than by the initialiser below it —
    /// see <see cref="KildeSummary.AdditionalProperties"/> for what an explicit JSON null does
    /// to that initialiser and what reads it instead.
    /// </remarks>
    [JsonPropertyName("additionalProperties")]
    public IReadOnlyDictionary<string, string?> AdditionalProperties { get; init; } =
        new Dictionary<string, string?>();

    /// <summary>
    /// Public kilde fields this one leaves blank, by key, each with where its value comes from. The keys are among
    /// Hjemmeside, OrgnrDataansvarlig, HERidDataansvarlig and HERidDatakilde; empty when nothing is inherited.
    /// </summary>
    [JsonPropertyName("inheritedProperties")]
    public IReadOnlyDictionary<string, InheritedValue> InheritedProperties { get; init; } =
        new Dictionary<string, InheritedValue>();

    /// <summary>
    /// The same public kilde fields where this datasamling holds a value itself, by key. Munin keeps the keys apart
    /// from <see cref="InheritedProperties"/> and <see cref="AdditionalProperties"/>; should a key also appear in
    /// <see cref="InheritedProperties"/>, the own value is drawn instead. Empty from a Munin that predates it.
    /// </summary>
    [JsonPropertyName("ownKildeProperties")]
    public IReadOnlyDictionary<string, string?> OwnKildeProperties { get; init; } =
        new Dictionary<string, string?>();

    /// <summary>Labels, grouping and order for the keys in <see cref="AdditionalProperties"/>.</summary>
    [JsonPropertyName("propertyMetadata")] public IReadOnlyList<PropertyMetadataEntry> PropertyMetadata { get; init; } = [];

    /// <summary>Every section this page draws, property and built-in alike, in render order.</summary>
    /// <remarks>
    /// Empty against an API that predates the field — see <see cref="SectionPlacement"/> for what a
    /// view draws then. Carried rather than drawn: the datasamling page still orders its own blocks.
    /// </remarks>
    [JsonPropertyName("sections")] public IReadOnlyList<SectionPlacement> Sections { get; init; } = [];

    /// <summary>Owning delkilde, or null when the datasamling hangs directly off the kilde.</summary>
    [JsonPropertyName("parentDelkildeId")] public Guid? ParentDelkildeId { get; init; }

    /// <summary>Owning kilde — present even when the datasamling sits under a delkilde.</summary>
    [JsonPropertyName("parentKildeId")] public Guid ParentKildeId { get; init; }

    /// <summary>Owning kilde's display name, for a breadcrumb without a second request.</summary>
    [JsonPropertyName("parentKildeNavn")] public string ParentKildeName { get; init; } = "";

    /// <summary>The kilde's name in English; null when Munin has none, so the reader is shown <see cref="ParentKildeName"/>.</summary>
    [JsonPropertyName("parentKildeNavnEn")] public string? ParentKildeNameEn { get; init; }

    /// <summary>Who supplied <see cref="EffectiveValidFrom"/>; null when the datasamling holds it itself, or nobody does.</summary>
    /// <remarks>Also null from an API, or a cached response, that predates the field.</remarks>
    [JsonPropertyName("gyldigFraSource")] public ValueSource? ValidFromSource { get; init; }

    /// <summary>Who supplied <see cref="EffectiveValidTo"/>; null as for <see cref="ValidFromSource"/>.</summary>
    [JsonPropertyName("gyldigTilSource")] public ValueSource? ValidToSource { get; init; }

    /// <summary>Who supplied <see cref="EffectivePersonIdentificationLevel"/>; null as for <see cref="ValidFromSource"/>.</summary>
    [JsonPropertyName("gradAvPersonidentifikasjonSource")] public ValueSource? PersonIdentificationLevelSource { get; init; }

    /// <summary>The MeSH terms tagged on this datasamling, in Norwegian name order; empty when it has none.</summary>
    /// <remarks>Empty from an API that predates the field. Carried rather than drawn: no view renders it yet.</remarks>
    [JsonPropertyName("meshTags")] public IReadOnlyList<MeshTerm> MeshTags { get; init; } = [];
}
