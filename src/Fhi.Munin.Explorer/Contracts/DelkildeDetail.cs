using System.Text.Json.Serialization;

namespace Fhi.Munin.Explorer.Contracts;

/// <summary>Full detail for one delkilde, as returned by <c>GET /api/explorer/delkilder/{id}</c>.</summary>
/// <remarks>Own values are null where inherited; the <c>Effective…</c> value applies, and its <c>…Source</c> says who supplied it.</remarks>
public sealed record DelkildeDetail
{
    [JsonPropertyName("id")] public Guid Id { get; init; }

    /// <summary>Stable delkilde code, e.g. <c>K_TR.BIODATA</c>.</summary>
    [JsonPropertyName("code")] public string Code { get; init; } = "";

    [JsonPropertyName("kortNavn")] public string? ShortName { get; init; }

    /// <summary>Display name. Called <c>name</c> where the delkilde is nested in a kilde.</summary>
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

    /// <summary>Own value if set, otherwise inherited.</summary>
    [JsonPropertyName("effectiveGyldigFra")] public DateTimeOffset? EffectiveValidFrom { get; init; }

    /// <summary>Own value if set, otherwise inherited.</summary>
    [JsonPropertyName("effectiveGyldigTil")] public DateTimeOffset? EffectiveValidTo { get; init; }

    /// <summary>Own value if set, otherwise the kilde's: a delkilde above is never asked for this one.</summary>
    [JsonPropertyName("effectiveLovverk")] public string? EffectiveLegalBasis { get; init; }

    /// <summary>Own value if set, otherwise inherited.</summary>
    [JsonPropertyName("effectiveDataansvarlig")] public string? EffectiveDataController { get; init; }

    /// <summary>Own value if set, otherwise inherited.</summary>
    [JsonPropertyName("effectiveDatabehandler")] public string? EffectiveDataProcessor { get; init; }

    /// <summary>Own value if set, otherwise inherited.</summary>
    [JsonPropertyName("effectiveGradAvPersonidentifikasjon")] public string? EffectivePersonIdentificationLevel { get; init; }

    /// <summary>Who supplied <see cref="EffectiveValidFrom"/>; null when the delkilde holds it itself, or nobody does.</summary>
    [JsonPropertyName("gyldigFraSource")] public ValueSource? ValidFromSource { get; init; }

    /// <summary>Who supplied <see cref="EffectiveValidTo"/>; null as for <see cref="ValidFromSource"/>.</summary>
    [JsonPropertyName("gyldigTilSource")] public ValueSource? ValidToSource { get; init; }

    /// <summary>Who supplied <see cref="EffectiveLegalBasis"/>; null as for <see cref="ValidFromSource"/>.</summary>
    [JsonPropertyName("lovverkSource")] public ValueSource? LegalBasisSource { get; init; }

    /// <summary>Who supplied <see cref="EffectiveDataController"/>; null as for <see cref="ValidFromSource"/>.</summary>
    [JsonPropertyName("dataansvarligSource")] public ValueSource? DataControllerSource { get; init; }

    /// <summary>Who supplied <see cref="EffectiveDataProcessor"/>; null as for <see cref="ValidFromSource"/>.</summary>
    [JsonPropertyName("databehandlerSource")] public ValueSource? DataProcessorSource { get; init; }

    /// <summary>Who supplied <see cref="EffectivePersonIdentificationLevel"/>; null as for <see cref="ValidFromSource"/>.</summary>
    [JsonPropertyName("gradAvPersonidentifikasjonSource")] public ValueSource? PersonIdentificationLevelSource { get; init; }

    /// <summary>The owning kilde's kildetype; null exactly when that kilde has none.</summary>
    [JsonPropertyName("effectiveKildetype")] public string? EffectiveKildetype { get; init; }

    /// <summary>Distinct visible variables in this delkilde and the delkilder below it.</summary>
    [JsonPropertyName("variableCount")] public int VariableCount { get; init; }

    /// <summary>Curated free-form metadata. May hold an older copy of Lovverk, Dataansvarlig, Databehandler or
    /// GradAvPersonidentifikasjon: read those four from the typed fields.</summary>
    [JsonPropertyName("additionalProperties")]
    public IReadOnlyDictionary<string, string?> AdditionalProperties { get; init; } =
        new Dictionary<string, string?>();

    /// <summary>Public kilde fields this delkilde leaves blank; see <see cref="DatasamlingDetail.InheritedProperties"/>.</summary>
    [JsonPropertyName("inheritedProperties")]
    public IReadOnlyDictionary<string, InheritedValue> InheritedProperties { get; init; } =
        new Dictionary<string, InheritedValue>();

    /// <summary>The same public kilde fields where this delkilde holds a value itself, by key.</summary>
    [JsonPropertyName("ownKildeProperties")]
    public IReadOnlyDictionary<string, string?> OwnKildeProperties { get; init; } =
        new Dictionary<string, string?>();

    /// <summary>Labels, grouping and order for the keys in <see cref="AdditionalProperties"/>.</summary>
    [JsonPropertyName("propertyMetadata")] public IReadOnlyList<PropertyMetadataEntry> PropertyMetadata { get; init; } = [];

    /// <summary>The sections the properties fall in, in render order; no built-in ones.</summary>
    [JsonPropertyName("sections")] public IReadOnlyList<SectionPlacement> Sections { get; init; } = [];

    /// <summary>The delkilde directly above, or null when this one hangs directly off the kilde.</summary>
    [JsonPropertyName("parentDelkildeId")] public Guid? ParentDelkildeId { get; init; }

    /// <summary>The delkilder above this one, outermost first; empty directly under the kilde.</summary>
    [JsonPropertyName("path")] public IReadOnlyList<DelkildePathStep> Path { get; init; } = [];

    /// <summary>Datasamlinger directly under this delkilde, the same ones the kilde page lists here.</summary>
    [JsonPropertyName("datasamlinger")] public IReadOnlyList<KildeDatasamling> Datasamlinger { get; init; } = [];

    /// <summary>The delkilder under this one, nested.</summary>
    [JsonPropertyName("children")] public IReadOnlyList<KildeDelkilde> Children { get; init; } = [];

    /// <summary>The owning kilde.</summary>
    [JsonPropertyName("parentKildeId")] public Guid ParentKildeId { get; init; }

    [JsonPropertyName("parentKildeNavn")] public string ParentKildeName { get; init; } = "";

    /// <summary>The kilde's name in English; null when Munin has none, so the reader is shown <see cref="ParentKildeName"/>.</summary>
    [JsonPropertyName("parentKildeNavnEn")] public string? ParentKildeNameEn { get; init; }

    /// <summary>The owning kilde, with what «Søk om tilgang» needs from it.</summary>
    [JsonPropertyName("kilde")] public DelkildeKilde? Kilde { get; init; }
}

/// <summary>A delkilde on the way down to the one <see cref="DelkildeDetail"/> describes.</summary>
public sealed record DelkildePathStep
{
    [JsonPropertyName("id")] public Guid Id { get; init; }
    [JsonPropertyName("code")] public string Code { get; init; } = "";
    [JsonPropertyName("name")] public string Name { get; init; } = "";

    /// <summary>The name in English; null when Munin has none, so the reader is shown <see cref="Name"/>.</summary>
    [JsonPropertyName("nameEn")] public string? NameEn { get; init; }
}

/// <summary>The kilde that owns a <see cref="DelkildeDetail"/>, with what a reader needs to apply for access to it.</summary>
public sealed record DelkildeKilde
{
    [JsonPropertyName("id")] public Guid Id { get; init; }
    [JsonPropertyName("code")] public string Code { get; init; } = "";
    [JsonPropertyName("kortNavn")] public string? ShortName { get; init; }
    [JsonPropertyName("preferredTerm")] public string PreferredTerm { get; init; } = "";

    /// <summary>The name in English; null when Munin has none, so the reader is shown <see cref="PreferredTerm"/>.</summary>
    [JsonPropertyName("preferredTermEn")] public string? PreferredTermEn { get; init; }

    /// <summary>Null when the kilde has none.</summary>
    [JsonPropertyName("kildetype")] public string? Kildetype { get; init; }

    [JsonPropertyName("dataansvarlig")] public string? DataController { get; init; }

    /// <summary>The kilde's access level and where to apply, keyed as in <see cref="KildeDetail.AdditionalProperties"/>.</summary>
    [JsonPropertyName("accessProperties")]
    public IReadOnlyDictionary<string, string?> AccessProperties { get; init; } =
        new Dictionary<string, string?>();
}
