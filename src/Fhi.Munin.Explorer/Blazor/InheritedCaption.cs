using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components.Rendering;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>The «Arvet fra kilden …» line under a value its record leaves to the kilde or a delkilde.</summary>
/// <param name="Lead">«Arvet fra kilden» or «Arvet fra delkilden», in the reader's language.</param>
/// <param name="Name">The source's name, or empty where Munin sent none.</param>
/// <param name="NameLanguage">A <c>lang</c> for <paramref name="Name"/> when it is not in the reader's language.</param>
/// <param name="Language">The reader's own tag, written on the caption since the value around it may be marked otherwise.</param>
internal readonly record struct InheritedCaption(string Lead, string Name, string? NameLanguage, string Language)
{
    /// <summary>
    /// The caption as a quiet paragraph inside the value's <c>dd</c>. Consumes seven sequence numbers.
    /// </summary>
    /// <remarks>
    /// Stiler's own <c>caption</c>, the grey of the hero row's note, so no new class name needs a rule.
    /// </remarks>
    internal void Render(RenderTreeBuilder builder, int seq)
    {
        builder.OpenElement(seq, "p");
        builder.AddAttribute(seq + 1, "class", "caption margin--none");
        builder.AddAttribute(seq + 2, "lang", Language);
        builder.AddContent(seq + 3, string.IsNullOrWhiteSpace(Name) ? Lead : $"{Lead} ");

        if (!string.IsNullOrWhiteSpace(Name))
        {
            builder.OpenElement(seq + 4, "span");
            builder.AddAttribute(seq + 5, "lang", NameLanguage);
            builder.AddContent(seq + 6, Name);
            builder.CloseElement();
        }

        builder.CloseElement();
    }
}

/// <summary>
/// Which of a datasamling's or delkilde's drawn values come from an ancestor, by catalogue key or <see cref="ValidityPeriod"/>, and
/// from whom.
/// </summary>
internal static class InheritedCaptions
{
    /// <summary>
    /// The public kilde fields Munin sends in <c>InheritedProperties</c> and <c>OwnKildeProperties</c>, on a datasamling and a
    /// delkilde alike.
    /// </summary>
    internal const string Homepage = "Hjemmeside";

    /// <inheritdoc cref="Homepage"/>
    internal const string DataControllerOrgNumber = "OrgnrDataansvarlig";

    /// <inheritdoc cref="Homepage"/>
    internal const string DataControllerHerId = "HERidDataansvarlig";

    /// <inheritdoc cref="Homepage"/>
    internal const string DataSourceHerId = "HERidDatakilde";

    /// <summary>
    /// Fields normally set only on the kilde, so a caption would repeat on every page and add little.
    /// </summary>
    /// <remarks>Kildetype has no datasamling column at all. The list is the display owner's to confirm.</remarks>
    internal static readonly IReadOnlySet<string> Omitted = new HashSet<string>(StringComparer.Ordinal)
    {
        CatalogueColumns.Kildetype,
        CatalogueColumns.LegalBasis,
        CatalogueColumns.DataController,
        CatalogueColumns.DataProcessor,
        DataControllerOrgNumber,
        DataSourceHerId,
    };

    /// <summary>The key of the one row that draws gyldig fra and gyldig til together; no catalogue key.</summary>
    internal const string ValidityPeriod = "GyldigFra+GyldigTil";

    /// <summary>
    /// A caption for every inherited value the page can draw, less <paramref name="omitted"/> (by default <see cref="Omitted"/>).
    /// </summary>
    /// <remarks>
    /// Lovverk, dataansvarlig and databehandler fall back to the kilde alone, so they name it. Validity and identification
    /// level go through the delkilde chain, so Munin names who answered; where it sends no source, nothing is captioned.
    /// </remarks>
    internal static IReadOnlyDictionary<string, InheritedCaption> For(DatasamlingDetail datasamling, Texts text,
                                                                      string reader, IReadOnlySet<string>? omitted = null)
    {
        var captions = new Dictionary<string, InheritedCaption>(StringComparer.Ordinal);
        var kilde = Caption(text.InheritedFromKilde, datasamling.ParentKildeName, datasamling.ParentKildeNameEn, reader);

        Inherit(captions, CatalogueColumns.LegalBasis, datasamling.LegalBasis, datasamling.EffectiveLegalBasis, kilde);
        Inherit(captions, CatalogueColumns.DataController, datasamling.DataController,
                datasamling.EffectiveDataController, kilde);
        Inherit(captions, CatalogueColumns.DataProcessor, datasamling.DataProcessor,
                datasamling.EffectiveDataProcessor, kilde);
        Inherit(captions, CatalogueColumns.Kildetype, null, datasamling.EffectiveKildetype, kilde);

        InheritValidity(captions, (datasamling.EffectiveValidFrom, datasamling.ValidFromSource),
                        (datasamling.EffectiveValidTo, datasamling.ValidToSource), text, reader);
        Inherit(captions, CatalogueColumns.PersonIdentification,
                string.IsNullOrWhiteSpace(datasamling.EffectivePersonIdentificationLevel)
                    ? null
                    : datasamling.PersonIdentificationLevelSource, text, reader);

        InheritKildeFields(captions, datasamling.InheritedProperties, datasamling.OwnKildeProperties, text, reader);

        captions.Keys.Where((omitted ?? Omitted).Contains).ToList().ForEach(key => captions.Remove(key));

        return captions;
    }

    /// <summary>The same for a delkilde, for every value Munin names a source for; kildetype has none, so it has no caption.</summary>
    internal static IReadOnlyDictionary<string, InheritedCaption> For(DelkildeDetail delkilde, Texts text, string reader)
    {
        var captions = new Dictionary<string, InheritedCaption>(StringComparer.Ordinal);

        foreach (var (key, value, source) in new[]
        {
            (CatalogueColumns.LegalBasis, delkilde.EffectiveLegalBasis, delkilde.LegalBasisSource),
            (CatalogueColumns.DataController, delkilde.EffectiveDataController, delkilde.DataControllerSource),
            (CatalogueColumns.DataProcessor, delkilde.EffectiveDataProcessor, delkilde.DataProcessorSource),
            (CatalogueColumns.PersonIdentification, delkilde.EffectivePersonIdentificationLevel,
             delkilde.PersonIdentificationLevelSource),
        })
        {
            Inherit(captions, key, string.IsNullOrWhiteSpace(value) ? null : source, text, reader);
        }

        InheritValidity(captions, (delkilde.EffectiveValidFrom, delkilde.ValidFromSource),
                        (delkilde.EffectiveValidTo, delkilde.ValidToSource), text, reader);
        InheritKildeFields(captions, delkilde.InheritedProperties, delkilde.OwnKildeProperties, text, reader);

        return captions;
    }

    private static void InheritValidity(Dictionary<string, InheritedCaption> captions,
                                        (DateTimeOffset? Value, ValueSource? Source) start,
                                        (DateTimeOffset? Value, ValueSource? Source) end, Texts text, string reader)
    {
        var from = start.Value is null ? null : start.Source;
        var to = end.Value is null ? null : end.Source;
        Inherit(captions, CatalogueColumns.ValidFrom, from, text, reader);
        Inherit(captions, CatalogueColumns.ValidTo, to, text, reader);

        // One caption under both ends, so only when every end shown came from the same place.
        static bool Own(DateTimeOffset? value, ValueSource? source) => value is not null && source is null;
        if (!Own(start.Value, from) && !Own(end.Value, to)
            && (from ?? to) is { } period
            && (from is null || to is null || (from.SourceLevel, from.SourceId) == (to.SourceLevel, to.SourceId)))
        {
            Inherit(captions, ValidityPeriod, period, text, reader);
        }
    }

    private static void InheritKildeFields(Dictionary<string, InheritedCaption> captions,
                                           IReadOnlyDictionary<string, InheritedValue> inherited,
                                           IReadOnlyDictionary<string, string?> own, Texts text, string reader)
    {
        foreach (var (key, value) in inherited)
        {
            var lead = Lead(value.SourceLevel, text);

            if (lead is not null && !string.IsNullOrWhiteSpace(value.Value) && OwnKildeValue(own, key) is null)
            {
                captions[key] = Caption(lead, value.SourceName, value.SourceNameEn, reader);
            }
        }
    }

    /// <summary>The datasamling's own value for a public kilde field, or null; drawn instead of an inherited one, uncaptioned.</summary>
    internal static string? OwnKildeValue(DatasamlingDetail datasamling, string key) =>
        OwnKildeValue(datasamling.OwnKildeProperties, key);

    /// <summary>The same over the record's own fields, for a datasamling or a delkilde.</summary>
    internal static string? OwnKildeValue(IReadOnlyDictionary<string, string?> ownKildeProperties, string key) =>
        ownKildeProperties.TryGetValue(key, out var own) && !string.IsNullOrWhiteSpace(own) ? own : null;

    private static void Inherit(Dictionary<string, InheritedCaption> captions, string key, string? own,
                                string? effective, InheritedCaption source)
    {
        if (string.IsNullOrWhiteSpace(own) && !string.IsNullOrWhiteSpace(effective))
        {
            captions[key] = source;
        }
    }

    private static void Inherit(Dictionary<string, InheritedCaption> captions, string key, ValueSource? source,
                                Texts text, string reader)
    {
        if (source is not null && Lead(source.SourceLevel, text) is { } lead)
        {
            captions[key] = Caption(lead, source.SourceName, source.SourceNameEn, reader);
        }
    }

    // A level this package does not know could be either, and a wrong name is worse than none.
    private static string? Lead(string level, Texts text) => level switch
    {
        "kilde" => text.InheritedFromKilde,
        "delkilde" => text.InheritedFromDelkilde,
        _ => null,
    };

    private static InheritedCaption Caption(string lead, string? name, string? nameEn, string reader)
    {
        var (text, norwegian) = ReaderLanguage.Pick(name, nameEn, reader);

        return new(lead, text ?? "", CatalogueProperties.Foreign(norwegian, reader), reader);
    }
}
