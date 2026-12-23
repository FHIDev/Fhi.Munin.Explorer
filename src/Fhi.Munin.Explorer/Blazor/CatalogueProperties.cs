using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>One language's text out of a translation bag, and the language it is in.</summary>
/// <param name="Text">The text as that language holds it.</param>
/// <param name="Language">What to mark it with: <c>no</c>, <c>en</c>, or the catalogue's own tag.</param>
internal readonly record struct LocalisedText(string Text, string Language);

/// <summary>One curated property, resolved into what a reader should see.</summary>
/// <param name="Label">The property's name in the reader's language, or the nearest available.</param>
/// <param name="LabelLanguage">Which language <paramref name="Label"/> actually ended up in.</param>
/// <param name="Values">
/// Every language the value holds, the reader's first. One entry for all but the multilingual
/// types, whose bags the catalogue leaves open.
/// </param>
/// <param name="Href">Where the value should link, for the properties the catalogue types as a URL or an Email.</param>
/// <param name="Hrefs">One target per address, where the value is a <c>;</c>-joined list of them.</param>
/// <param name="Authored">Drawn through <see cref="CatalogueMarkdown"/>; see <see cref="CatalogueProperties.AuthoredKeys"/>.</param>
/// <param name="InlineLinks">Drawn through <see cref="CatalogueMarkdown.Linked"/>: Lovverk with an address in it.</param>
/// <param name="Items">A multi-select's several values, one per line in the vocabulary's order; <c>Values</c> joins them.</param>
/// <param name="Caption">Where an inherited value came from, drawn under it; null for a record's own value.</param>
internal readonly record struct PropertyRow(
    string Label,
    string LabelLanguage,
    IReadOnlyList<LocalisedText> Values,
    string? Href = null,
    IReadOnlyList<string>? Hrefs = null,
    bool Authored = false,
    bool InlineLinks = false,
    IReadOnlyList<LocalisedText>? Items = null,
    InheritedCaption? Caption = null);

/// <summary>A named group of properties, as the catalogue arranges them.</summary>
/// <remarks>
/// <c>Key</c> identifies the group where the payload names one; <c>Name</c> only titles it, and a
/// curator can rename that. Null against an API that predates the field.
/// </remarks>
internal sealed record PropertyGroup(
    string Name,
    string NameLanguage,
    IReadOnlyList<PropertyRow> Rows,
    string? Key = null);

/// <summary>
/// Resolving the catalogue's own properties: their names, their groups, and the words behind their
/// coded values.
/// </summary>
/// <remarks>
/// Nothing here knows which properties exist. Keys, labels, ordering, grouping and vocabularies all
/// arrive with the payload, because they are editable master data — a property added or renamed in
/// Munin shows up without this package being touched, and a copy of any of it would be stale the
/// first time someone edited a definition.
/// <para>
/// Shared rather than private to one explorer: the variabelutforsker and the kildeutforsker ship
/// from the same package and both draw properties this way. A second copy would drift from this one
/// the first time either was edited.
/// </para>
/// </remarks>
internal static class CatalogueProperties
{
    /// <summary>Norwegian as a culture name, which is neither of the tags we render with.</summary>
    private const string NorwegianCulture = "nb-NO";

    /// <summary>Munin's key for the catch-all section: the whole record rather than a selection from it.</summary>
    /// <remarks>
    /// The key and never the heading — a curator can rename the section (Fhi.Metadata-8w2xu), and a
    /// match on "Alle metadatafelt" would turn it back into an ordinary group with no failing test.
    /// </remarks>
    internal const string CatchAllGroupKey = "alle-metadatafelt";

    /// <summary>Free-text keys authored with markdown links, <c>&lt;br&gt;</c>, emphasis and lists. Named, not typed, as 5bcr7
    /// named its fields: a type rule would reach any field that later takes the type. This decides how
    /// a key is drawn; whether it is drawn at all stays with <c>drawnElsewhere</c>.</summary>
    internal static readonly IReadOnlySet<string> AuthoredKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        CatalogueColumns.Description,
        "BeskrivelseFlerspraklig",
        "BeskrivelseEngelsk",
        "Kvalitetsnote",
        "Innsamlingsmetode",
        "InklusjonsOgEksklusjonskriterier",
        "Forskrift",
        "GeografiskAvgrensning",
        "FormaalFlerspraklig",
        "Formaal",
        "JuridiskNote",
        "Kommentar",
    };

    /// <summary>The only two cultures this package ever formats in, resolved once.</summary>
    /// <remarks>
    /// Once rather than per call, because <see cref="Formatting"/> is a caught throw on exactly the
    /// host it was written for: with <c>InvariantGlobalization</c> every name fails. The date
    /// helpers run twice per period cell, so a page of results would construct, throw and catch a
    /// <see cref="CultureNotFoundException"/> some fifty times per render, and the degraded host
    /// would be the one paying for it. Resolved here it costs two throws at type load, once.
    /// </remarks>
    private static readonly CultureInfo NorwegianFormatting = Formatting(NorwegianCulture);

    /// <inheritdoc cref="NorwegianFormatting"/>
    private static readonly CultureInfo EnglishFormatting = Formatting(ReaderLanguage.English);

    /// <summary>The culture to format dates and numbers in for this reader.</summary>
    /// <remarks>
    /// <c>nb-NO</c> rather than a bare <c>no</c>: the neutral culture gives ISO-ish dates, and the
    /// point of formatting per reader is that a Norwegian one sees a Norwegian date. English is
    /// content with the neutral <c>en</c> because the reasoning does not carry over — the neutral
    /// English culture already formats the way an English reader expects, and picking a region for
    /// them would be picking one the host never asked for, with <c>en-GB</c> and <c>en-US</c>
    /// disagreeing about which way round a numeric date goes.
    /// </remarks>
    internal static CultureInfo Culture(string? language)
        => ReaderLanguage.IsEnglish(language) ? EnglishFormatting : NorwegianFormatting;

    /// <summary>A culture by name, or the invariant one where the host has none.</summary>
    /// <remarks>
    /// A host built with <c>InvariantGlobalization</c> has <c>PredefinedCulturesOnly</c> on, and
    /// there <see cref="CultureInfo.GetCultureInfo(string)"/> throws rather than returning
    /// anything. Thrown from the initialiser of <see cref="NorwegianFormatting"/> or
    /// <see cref="CatalogueOrder"/> it becomes a <c>TypeInitializationException</c> that takes
    /// every property row with it and cannot be retried once thrown. The same reasoning the type's
    /// own remarks give for not parsing tokens as cultures applies here: a host we cannot format
    /// for should cost us the formatting, not the page.
    /// <para>
    /// <see cref="CultureNotFoundException"/> alone is the whole surface, checked rather than
    /// assumed: with <c>PredefinedCulturesOnly</c> on, every name fails that way — including
    /// <c>nb-NO</c> and <c>en</c> — and with it off the only failures are names ICU will not
    /// fabricate a culture for, which fail the same way. Internal rather than private so a test can
    /// reach the branch, which no host running the suite can otherwise take.
    /// </para>
    /// </remarks>
    internal static CultureInfo Formatting(string name)
    {
        try
        {
            return CultureInfo.GetCultureInfo(name);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    /// <summary>The order the catalogue's own names sort in.</summary>
    /// <remarks>
    /// Norwegian, always, and deliberately not the reader's language or the thread's. The strings
    /// being sorted are names the catalogue stores once in Norwegian, so æ, ø and å belong at the
    /// end of the alphabet whoever is reading. Sorting them by the reader's culture would put an
    /// English reader's list in a different order from a Norwegian colleague's for the same source,
    /// and sorting by the thread's would make the order depend on whatever the host happened to set.
    /// </remarks>
    internal static readonly StringComparer CatalogueOrder =
        StringComparer.Create(NorwegianFormatting, ignoreCase: false);

    /// <summary>
    /// A <c>lang</c> for text that is not in the reader's language, or null when it is.
    /// </summary>
    /// <remarks>
    /// Curation is uneven, so an English page carries some Norwegian: labels nobody translated, and
    /// every free-text value, which the catalogue only ever stores in Norwegian. Marking those lets
    /// a screen reader switch voice rather than read Norwegian with English phonetics, which is the
    /// difference between an accent and being unintelligible. Text already in the reader's language
    /// is left unmarked so it inherits from the host.
    /// </remarks>
    internal static string? Foreign(string language, string reader)
        => string.Equals(language, reader, StringComparison.OrdinalIgnoreCase) ? null : language;

    /// <summary>
    /// The same, for a value that may have fallen back off the catalogue's Norwegian — a code, or
    /// this component's own prose. Neither is Norwegian to pronounce, so neither is marked.
    /// </summary>
    internal static string? Foreign(bool norwegian, string reader) =>
        norwegian ? Foreign("no", reader) : null;

    // How the catalogue marks "one value per language" vs. "a set of them" onto a display name, in
    // both curated languages — a storage detail for the curator, not the reader (Fhi.Metadata-43jrq).
    private static readonly string[] StorageQualifiers =
    [
        " (språkmerket)", " (language-tagged)",
        " (flerspråklig)", " (multilingual)",
    ];

    /// <summary>A display name with the catalogue's own storage qualifier removed, if it had one.</summary>
    internal static string WithoutStorageQualifier(string label)
    {
        foreach (var qualifier in StorageQualifiers)
        {
            if (label.EndsWith(qualifier, StringComparison.OrdinalIgnoreCase))
            {
                return label[..^qualifier.Length];
            }
        }

        return label;
    }

    /// <summary>
    /// The properties worth drawing, as label and value, in the catalogue's order.
    /// </summary>
    /// <remarks>
    /// A key with no metadata is skipped rather than drawn under its raw name: the bag can carry
    /// keys the catalogue no longer curates, and "FlerkodetFelt: 1" tells a reader nothing.
    /// <para>
    /// <paramref name="values"/> is nullable although every contract declares
    /// <c>AdditionalProperties</c> non-nullable — see
    /// <see cref="Contracts.KildeSummary.AdditionalProperties"/> for how a null gets in, and
    /// <c>NullAsEmptyCollections</c> for what stops it arriving from this package's own client. A
    /// host can substitute that client, so it is taken here as well: as the empty bag, which is
    /// what the payload means by it, and which is the same answer <c>KildeSearch.Property</c>
    /// gives on the list side. Guarded here rather than at each call site because every one of them
    /// passes a field declared that way: <c>KildeView</c>, <c>VariableView</c>,
    /// <c>InstrumentView</c>. Unguarded it throws while
    /// rendering, where the try/catch around the fetch is long since finished and cannot catch it.
    /// </para>
    /// <para>
    /// <paramref name="drawnElsewhere"/> means what it means in <see cref="Groups"/>, and is here
    /// so <see cref="Placed"/> answers over the same keys the section is given (Fhi.Metadata-bct95).
    /// </para>
    /// </remarks>
    internal static List<PropertyRow> Rows(
        IEnumerable<PropertyMetadataEntry> metadata,
        IReadOnlyDictionary<string, string?>? values,
        string reader,
        IReadOnlySet<string>? drawnElsewhere = null,
        IReadOnlyDictionary<string, InheritedCaption>? captions = null,
        IReadOnlySet<string>? qualified = null)
    {
        var rows = new List<PropertyRow>();
        var present = values ?? ReadOnlyDictionary<string, string?>.Empty;

        foreach (var entry in metadata.OrderBy(m => m.SortOrder).ThenBy(m => m.Key, StringComparer.Ordinal))
        {
            if (drawnElsewhere is not null && drawnElsewhere.Contains(entry.Key))
            {
                continue;
            }

            if (!present.TryGetValue(entry.Key, out var raw) || string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var (rawLabel, labelLanguage) = Localised(entry.DisplayNameTranslations, reader);

            if (string.IsNullOrWhiteSpace(rawLabel))
            {
                continue;
            }

            var label = WithoutStorageQualifier(rawLabel);
            InheritedCaption? caption = captions is not null && captions.TryGetValue(entry.Key, out var found)
                ? found
                : null;

            // A curated label that was ONLY the qualifier — "(språkmerket)" with nothing before
            // it — strips to nothing rather than to prose, and an empty <dt> is worse than the
            // qualifier it replaced.
            if (string.IsNullOrWhiteSpace(label))
            {
                continue;
            }

            if (qualified is not null && qualified.Contains(entry.Key))
            {
                label = rawLabel;
            }

            // A key whose value the view has nothing honest to draw is dropped rather than drawn
            // empty. Only the structured types answer this way — see Value.
            if (Value(entry, raw, reader) is not { } resolved)
            {
                continue;
            }

            // Whatever the declared type, since applicableLegislation is a String: only a value no
            // vocabulary turned into words, and only where every part is an address (Fhi.Metadata-61s28).
            if (resolved is [{ Text: var text }] && text == raw && CatalogueMarkdown.LinkList(raw) is { } hrefs)
            {
                rows.Add(new PropertyRow(label, labelLanguage, [new LocalisedText(raw.Trim(), reader)],
                                         Hrefs: hrefs, Caption: caption));
                continue;
            }

            // A field the catalogue declares to be a URL exists to be followed, so a value that
            // is one link — [label](url) or bare — becomes an anchor. A URL as its own label is
            // prose in no language, so it stays unmarked (WCAG 3.1.2); a worded one is Norwegian.
            if (Typed(entry, UrlType) && CatalogueMarkdown.Link(raw) is { } link)
            {
                var labelIsTheAddress = CatalogueMarkdown.IsAddress(link);

                rows.Add(new PropertyRow(label, labelLanguage,
                                         [new LocalisedText(link.Label, labelIsTheAddress ? reader : "no")],
                                         link.Href, Caption: caption));
                continue;
            }

            // An Email field is there to be written to: one valid address becomes a mailto, anything else stays text.
            if (Typed(entry, EmailType) && CatalogueMarkdown.Mailto(raw) is { } mailto)
            {
                rows.Add(new PropertyRow(label, labelLanguage, [new LocalisedText(mailto["mailto:".Length..], reader)], mailto, Caption: caption));
                continue;
            }

            var authored = AuthoredKeys.Contains(entry.Key);
            var inlineLinks = !authored
                              && string.Equals(entry.Key, CatalogueColumns.LegalBasis, StringComparison.Ordinal)
                              && resolved is [{ Text: var words }] && words == raw
                              && (CatalogueMarkdown.HasWebAddress(raw) || CatalogueMarkdown.Link(raw) is not null);
            // Several chosen values, such as a kilde's helsedata.no access levels, read one per line (Fhi.Metadata-l9l2n.129).
            var items = Typed(entry, MultiSelectType) && ChosenWords(entry, raw, reader) is { Count: > 1 } chosen
                ? chosen
                : null;
            rows.Add(new PropertyRow(label, labelLanguage, resolved, Authored: authored, InlineLinks: inlineLinks,
                                     Items: items, Caption: caption));
        }

        return rows;
    }

    /// <summary>
    /// One curated property by key, resolved exactly as the group below the fold resolves it, or
    /// null where the catalogue holds nothing worth drawing for it.
    /// </summary>
    /// <remarks>
    /// Through <see cref="Rows"/> rather than beside it, because the caller is a hero fact that the
    /// metadata groups also draw: a second lookup would be a second chance to translate the same
    /// code into a different word, which is the whole reason a variable's DataType is kept out of
    /// its groups. The label carries the storage qualifier stripped and the value the vocabulary
    /// resolved, both once.
    /// <para>
    /// A key the payload types as a URL answers with the row's <see cref="PropertyRow.Href"/> set;
    /// a hero fact draws the words and drops the link, since the section below still offers it.
    /// </para>
    /// </remarks>
    internal static PropertyRow? Row(
        IEnumerable<PropertyMetadataEntry> metadata,
        IReadOnlyDictionary<string, string?>? values,
        string reader,
        string key)
    {
        var rows = Rows(metadata.Where(entry => string.Equals(entry.Key, key, StringComparison.Ordinal)),
                        values, reader);

        return rows.Count > 0 ? rows[0] : null;
    }

    /// <summary>
    /// Whether <see cref="Groups"/> draws this key in a section of its own on this surface.
    /// </summary>
    /// <remarks>
    /// A view that draws a fact in a list of its own asks this before drawing it: the same fact in
    /// a section and in a fact box comes out under the same label in two different words and reads
    /// as two legitimate rows, which is the failure <c>drawnElsewhere</c> exists for
    /// (Fhi.Metadata-bct95). Asked of the payload rather than assumed, because a key is placed per
    /// environment and per surface: unplaced, the section draws nothing and the box still must.
    /// <para>
    /// Answered through <see cref="Rows"/>, over the same <paramref name="values"/> and the same
    /// <paramref name="drawnElsewhere"/> the section is given, rather than by asking whether the
    /// entry names a group. Naming one is not enough to be drawn: a key with no value, none the
    /// reader has a label for, one whose label is the storage qualifier alone, or one typed so the
    /// view has nothing honest to draw is placed and still drawn nowhere — and a fact box that had
    /// already yielded to it would leave the fact on no surface at all.
    /// </para>
    /// </remarks>
    internal static bool Placed(
        IEnumerable<PropertyMetadataEntry> metadata,
        IReadOnlyDictionary<string, string?>? values,
        string reader,
        string key,
        IReadOnlySet<string>? drawnElsewhere = null) =>
        Rows(metadata.Where(entry => string.Equals(entry.Key, key, StringComparison.Ordinal)
                                     && GroupName(entry, reader) is not null),
             values, reader, drawnElsewhere).Count > 0;

    /// <summary>
    /// The section an entry names, and the language it named it in, or nothing where it names none.
    /// </summary>
    /// <remarks>
    /// Shared with <see cref="Groups"/> rather than spelled twice, and <see cref="Placed"/> asks
    /// both this and the row itself: a key called placed that the grouping drops is a fact that
    /// leaves the fact box and never arrives in a section, and no test of either alone would see it.
    /// <para>
    /// Stripping the qualifier titles the group, and where the payload carries no <c>groupKey</c> it
    /// identifies it too: the heading is what matches there, so a qualifier on one entry of a group
    /// and not another would split it. With a key present nothing ever compares headings.
    /// </para>
    /// </remarks>
    private static (string Name, string Language)? GroupName(PropertyMetadataEntry entry, string reader)
    {
        var (rawName, language) = Localised(entry.GroupTranslations, reader);

        if (string.IsNullOrWhiteSpace(rawName))
        {
            return null;
        }

        // A group named only the qualifier strips to an empty heading, which the "every key empty"
        // rule in Groups cannot catch on its own.
        var name = WithoutStorageQualifier(rawName);

        return string.IsNullOrWhiteSpace(name) ? null : (name, language);
    }

    /// <summary>
    /// The properties gathered into the groups the catalogue puts them in.
    /// </summary>
    /// <remarks>
    /// Three rules. A source on Runa carries 73 properties across 13 groups but shows 8.
    /// <list type="number">
    /// <item>
    /// A group whose every key is empty is dropped. Five go that way on a typical source, one of
    /// them holding eleven unset keys — drawing them would be eleven blank rows under a heading
    /// that promised something.
    /// </item>
    /// <item>
    /// Two entries are the same group when they carry the same <c>groupKey</c>. Where the payload
    /// has none, the localised heading identifies the group instead — which is what splits one
    /// group in two the moment a curator renames it in one language only.
    /// </item>
    /// <item>
    /// Groups are ordered by <c>groupSortOrder</c>, and where the payload has none by the lowest
    /// sort order among the keys that <em>have</em> values — two numbering spaces, so every placed
    /// group leads as a block rather than interleaving on the numbers. Counting all the keys would put
    /// two groups on the same number and leave their order to however the dictionary enumerated;
    /// counting only the populated ones separates them and matches what Runa shows, at the price of
    /// a section that moves up the page when a previously-empty property is filled in.
    /// </item>
    /// </list>
    /// <para>
    /// The payload's own answer is preferred in both cases and required in neither. This package
    /// ships on its own cadence and meets APIs that predate each field, so a release of it must
    /// never become a reason to deploy Munin.
    /// </para>
    /// <para>
    /// <paramref name="drawnElsewhere"/> names keys the caller renders itself, so the same fact does
    /// not appear twice on one page. A variable's <c>DataType</c> is the case this was written for:
    /// a block of its own shows it, and left in the groups it also appeared there — under the same
    /// label, with a different word, because that block translates the code and the group resolves it
    /// through the catalogue's own vocabulary, whose Norwegian labels for this field are English.
    /// Dropping the key drops the group with it whenever nothing else in that group is filled in,
    /// which is exactly what Runa shows.
    /// </para>
    /// <para>
    /// A key the payload files under no group at all is drawn nowhere here, deliberately. Those
    /// keys are the column-backed ones, which every detail view already draws in markup of its own,
    /// so a catch-all section would be the same duplication <paramref name="drawnElsewhere"/> exists
    /// to prevent — reached from the other side.
    /// </para>
    /// <para>
    /// <paramref name="completeRecordValues"/> is the one section meant to repeat, so the
    /// <see cref="CatchAllGroupKey"/> group is built from the whole payload, not its own members.
    /// Null draws it as an ordinary group, which is what an API without the key sends.
    /// <paramref name="repeatedInRecord"/> are keys whose text another row of that record already shows;
    /// <paramref name="qualifiedInRecord"/> are keys that keep the storage qualifier there, being the
    /// only thing that tells them from a row of the same name.
    /// </para>
    /// <para>
    /// <paramref name="values"/> is nullable for the reason <see cref="Rows"/> gives, and taken the
    /// same way. Normalised here as well as there because the group ordering reads the bag directly
    /// rather than through <see cref="Rows"/>.
    /// </para>
    /// </remarks>
    internal static List<PropertyGroup> Groups(
        IReadOnlyList<PropertyMetadataEntry> metadata,
        IReadOnlyDictionary<string, string?>? values,
        string reader,
        IReadOnlySet<string>? drawnElsewhere = null,
        IReadOnlyDictionary<string, string?>? completeRecordValues = null,
        IReadOnlySet<string>? repeatedInRecord = null,
        IReadOnlyDictionary<string, InheritedCaption>? captions = null,
        IReadOnlySet<string>? qualifiedInRecord = null)
    {
        var present = values ?? ReadOnlyDictionary<string, string?>.Empty;
        var groups = new List<Gathering>();

        foreach (var entry in metadata)
        {
            if (drawnElsewhere is not null && drawnElsewhere.Contains(entry.Key))
            {
                continue;
            }

            if (GroupName(entry, reader) is not { } placement)
            {
                continue;
            }

            var (name, language) = placement;
            var key = string.IsNullOrWhiteSpace(entry.GroupKey) ? null : entry.GroupKey;

            // A keyed group is never matched by heading and an unkeyed one never by key: the two
            // identities are different claims, and letting them meet would merge a group the
            // payload named with one it only titled.
            var existing = key is null
                ? groups.Find(g => g.Key is null && string.Equals(g.Name, name, StringComparison.Ordinal))
                : groups.Find(g => string.Equals(g.Key, key, StringComparison.Ordinal));

            if (existing is null)
            {
                // Taken here rather than filled in later by the first entry that happens to carry
                // one: a group half-way through the rollout would otherwise be declared placed by
                // a straggler, and where it lands would follow the payload's order.
                existing = new Gathering(key, name, language, entry.GroupSortOrder);
                groups.Add(existing);
            }

            existing.Entries.Add(entry);
        }

        var resolved = new List<(PropertyGroup Group, bool Inferred, int Order)>();

        foreach (var group in groups)
        {
            // The catch-all promises the complete record, so it is drawn from every entry the
            // payload carries rather than from its own members — and without drawnElsewhere, whose
            // whole job is to stop a fact appearing twice on one page.
            var complete = completeRecordValues is not null
                           && string.Equals(group.Key, CatchAllGroupKey, StringComparison.Ordinal);

            var rows = complete
                ? Rows(metadata, completeRecordValues, reader, repeatedInRecord, captions, qualifiedInRecord)
                : Rows(group.Entries, present, reader, captions: captions);

            if (rows.Count == 0)
            {
                continue;
            }

            // The scan behind the ?? is only reached when the group is unplaced, so an older payload
            // pays for it and a placed one does not.
            var order = group.PlacedOrder ?? group.Entries
                .Where(e => present.TryGetValue(e.Key, out var raw) && !string.IsNullOrWhiteSpace(raw))
                .Select(e => e.SortOrder)
                .DefaultIfEmpty(int.MaxValue)
                .Min();

            resolved.Add((new PropertyGroup(group.Name, group.Language, rows, group.Key),
                          group.PlacedOrder is null,
                          order));
        }

        // Placed groups first, as a block: the two orders are different numbering spaces, so a
        // payload part-way through the rollout must not interleave them on the arithmetic. Ordering
        // is stable, so groups that tie keep the order the payload listed them in.
        return [.. resolved.OrderBy(g => g.Inferred).ThenBy(g => g.Order).Select(g => g.Group)];
    }

    /// <summary>One group as it is being gathered: what identifies it, what titles it, what it holds.</summary>
    /// <remarks>
    /// <see cref="Key"/> and <see cref="PlacedOrder"/> are both null against an API that predates
    /// them, and that nullness is the whole of the fallback: the heading identifies the group
    /// instead, and its position is inferred from its members.
    /// </remarks>
    private sealed class Gathering(string? key, string name, string language, int? placedOrder)
    {
        internal string? Key { get; } = key;

        internal string Name { get; } = name;

        internal string Language { get; } = language;

        internal int? PlacedOrder { get; } = placedOrder;

        internal List<PropertyMetadataEntry> Entries { get; } = [];
    }

    // The catalogue's names for the property types whose value is not prose. Matched
    // case-insensitively: Type is a string so a type added server side cannot break
    // deserialisation, and casing that shifts there must not put the envelope back on the page.
    private const string MultilingualTextType = "MultilingualText";
    private const string UrlType = "Url";
    private const string EmailType = "Email";
    private const string LangTaggedListType = "LangTaggedList";
    private const string MultiSelectType = "MultiSelect";
    private const string ObjectType = "Object";

    // The shape the view already draws the catalogue's own semicolon lists in, so unwrapping a
    // list into a row does not introduce a second way of showing one.
    private const string Separator = "; ";

    private const string SourceSystemDayKey = "SistOppdatert";

    private static bool Typed(PropertyMetadataEntry entry, string type)
        => string.Equals(entry.Type, type, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A stored value as a reader should see it, in every language it holds, or nothing where
    /// there is nothing honest to draw.
    /// </summary>
    /// <remarks>
    /// Only the two multilingual types carry more than one slot. The rest answer with one, so a
    /// caller has a single shape to draw rather than a cell here and a list there.
    /// </remarks>
    internal static IReadOnlyList<LocalisedText>? Value(PropertyMetadataEntry entry, string raw, string reader)
    {
        // A curated label over uncurated parts: no honest single cell, so the row goes instead.
        if (Typed(entry, ObjectType))
        {
            return null;
        }

        // Typed String, written yyyyMMdd; the kilde list's column already reads it so (Fhi.Metadata-49ahq).
        if (string.Equals(entry.Key, SourceSystemDayKey, StringComparison.Ordinal)
            && CatalogueDate.SourceSystemDay(raw, reader) is { } day && day != raw.Trim())
        {
            return [new LocalisedText(day, reader)];
        }

        var bag =
            Typed(entry, MultilingualTextType) ? Multilingual(raw, reader)
            : Typed(entry, LangTaggedListType) ? Tagged(raw, reader)
            : null;

        if (bag is not null)
        {
            return bag;
        }

        var option = Option(entry, raw, reader);
        var word = Word(option);

        // An unwrapping declines on a value that is not the shape its type promises, which the
        // catalogue produces often enough to be the path rather than the net — and a value that
        // disagrees with its type is still a value, so it is shown as it arrived.
        var (text, language) =
            (Typed(entry, MultiSelectType) ? Chosen(entry, raw, reader) : null)
            ?? (option is { Curated: true } ? word : null)
            ?? PackageWord(entry, raw, reader)
            ?? word
            ?? (raw, "no");

        return [new LocalisedText(text, language)];
    }

    /// <summary>
    /// This package's own word for a code the vocabulary does not label, in the reader's language.
    /// </summary>
    /// <remarks>
    /// Only Frekvens has one: Munin sends its enum member's name, which no reader should see, and the
    /// word carries the reader's tag because it is written in their language (Fhi.Metadata-l9l2n.121).
    /// </remarks>
    private static (string Label, string Language)? PackageWord(PropertyMetadataEntry entry, string raw, string reader) =>
        entry.Key == CatalogueColumns.Frequency && Texts.For(reader).KnownFrequencyLabel(raw) is { } word
            ? (word, reader)
            : null;

    /// <summary>A value parsed as JSON, or nothing where it is not structured.</summary>
    /// <returns>A document the caller owns; <see cref="JsonElement"/> outlives no document.</returns>
    private static JsonDocument? Structured(string raw)
    {
        // Parsed only past a first character that could open one: values that are not envelopes are
        // the common case on some of these types, and each would otherwise cost a thrown
        // JsonException per row per render, on the same reasoning NorwegianFormatting gives.
        var trimmed = raw.AsSpan().TrimStart();

        if (trimmed.IsEmpty || (trimmed[0] is not '{' and not '['))
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(raw);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Every language a multilingual envelope holds, or nothing where it is not one.</summary>
    private static IReadOnlyList<LocalisedText>? Multilingual(string raw, string reader)
    {
        // The envelope's keys are language tags, so it is a translation bag and resolved by
        // AllLocalised rather than by a second copy of the fallback.
        using var document = Structured(raw);

        if (document?.RootElement.ValueKind is not JsonValueKind.Object)
        {
            return null;
        }

        var translations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind is JsonValueKind.String
                && property.Value.GetString() is { } text
                && !string.IsNullOrWhiteSpace(text))
            {
                translations[property.Name] = text;
            }
        }

        var slots = AllLocalised(translations, reader);

        return slots.Count == 0 ? null : slots;
    }

    /// <summary>
    /// Every language a list whose entries carry their own tags holds, or nothing where the value
    /// is not such a list.
    /// </summary>
    private static IReadOnlyList<LocalisedText>? Tagged(string raw, string reader)
    {
        // Gathered per language and joined per language, so a reader gets one language's list whole
        // rather than another's spliced through it.
        using var document = Structured(raw);

        if (document?.RootElement.ValueKind is not JsonValueKind.Array)
        {
            return null;
        }

        var byLanguage = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var element in document.RootElement.EnumerateArray())
        {
            var (text, tag) = Entry(element);

            if (text is not { } present || string.IsNullOrWhiteSpace(present))
            {
                continue;
            }

            // By slot rather than by tag: a list holding both a "no" entry and an "nb" one is one
            // language's list in two spellings, and gathering them apart would drop all but the
            // first once AllLocalised resolved the two buckets to the same slot.
            var language = SlotLanguage(tag);

            if (!byLanguage.TryGetValue(language, out var texts))
            {
                byLanguage[language] = texts = [];
            }

            texts.Add(present);
        }

        if (byLanguage.Count == 0)
        {
            return null;
        }

        var joined = byLanguage.ToDictionary(
            l => l.Key,
            l => string.Join(Separator, l.Value),
            StringComparer.OrdinalIgnoreCase);

        var slots = AllLocalised(joined, reader);

        return slots.Count == 0 ? null : slots;
    }

    /// <summary>Every text a language-tagged list holds, whatever its language; empty where the value is not one.</summary>
    internal static IReadOnlyList<string> TaggedTexts(string? raw)
    {
        using var document = raw is null ? null : Structured(raw);

        return document?.RootElement.ValueKind is JsonValueKind.Array
            ? [.. document.RootElement.EnumerateArray()
                  .Select(element => Entry(element).Text)
                  .Where(text => !string.IsNullOrWhiteSpace(text))
                  .Select(text => text!)]
            : [];
    }

    /// <summary>One entry of a language-tagged list, as its text and the language it claims.</summary>
    private static (string? Text, string Language) Entry(JsonElement element) => element.ValueKind switch
    {
        // Untagged text is Norwegian, which is where the catalogue's own always sits.
        JsonValueKind.String => (element.GetString(), "no"),
        JsonValueKind.Object => (
            element.TryGetProperty("value", out var value) && value.ValueKind is JsonValueKind.String
                ? value.GetString()
                : null,
            element.TryGetProperty("language", out var language)
            && language.ValueKind is JsonValueKind.String
            && language.GetString() is { Length: > 0 } tag
                ? tag
                : "no"),
        _ => (null, "no"),
    };

    /// <summary>
    /// The vocabulary's words for every code a multi-valued property holds, or nothing where the
    /// value is not a list of codes.
    /// </summary>
    private static (string Value, string Language)? Chosen(PropertyMetadataEntry entry, string raw, string reader)
    {
        if (ChosenWords(entry, raw, reader) is not { } words)
        {
            return null;
        }

        // One lang covers the whole cell, so it is honest only where every part agrees; mixed, it
        // falls to Norwegian with the rest of the catalogue's own text.
        var languages = words.Select(word => word.Language).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        return (string.Join(Separator, words.Select(word => word.Text)), languages.Count == 1 ? languages[0] : "no");
    }

    /// <summary>
    /// A multi-select's codes as words, in the vocabulary's order; a code it does not word comes last, as itself.
    /// </summary>
    private static List<LocalisedText>? ChosenWords(PropertyMetadataEntry entry, string raw, string reader)
    {
        // Word matches on the whole stored value, so handed ["a","b"] it compares the array's own
        // text against the vocabulary and misses. Looked up one code at a time instead.
        using var document = Structured(raw);

        if (document?.RootElement.ValueKind is not JsonValueKind.Array)
        {
            return null;
        }

        var options = string.IsNullOrWhiteSpace(entry.OptionsJson) ? [] : Options(entry.OptionsJson, reader);
        var words = new List<(int Rank, LocalisedText Word)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var element in document.RootElement.EnumerateArray())
        {
            if (element.ValueKind is not JsonValueKind.String
                || element.GetString() is not { } code
                || string.IsNullOrWhiteSpace(code)
                || !seen.Add(code.Trim()))
            {
                continue;
            }

            var rank = Rank(options, code.Trim());

            words.Add(rank < 0
                ? (int.MaxValue, new LocalisedText(code.Trim(), "no"))
                : (rank, new LocalisedText(options[rank].Label, options[rank].Language)));
        }

        return words.Count == 0 ? null : [.. words.OrderBy(word => word.Rank).Select(word => word.Word)];
    }

    private static int Rank(IReadOnlyList<(string Value, string Label, string Language, bool Curated)> options, string code)
    {
        for (var i = 0; i < options.Count; i++)
        {
            if (string.Equals(options[i].Value, code, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The vocabulary's own word for a stored code, or nothing at all where it lists none.
    /// </summary>
    /// <remarks>
    /// The lookup <see cref="Value"/> is built on, separated out because the two callers want
    /// different things from a miss. A property row shows the code and calls it Norwegian, which is
    /// what the catalogue holds. A facet cannot: the codes it draws are CURIEs into EU and EHDS
    /// vocabularies — <c>eu-access:OP_DATPRO</c> — which are prose in no language at all, and a
    /// <c>lang="no"</c> over one hands it to a screen reader in a Norwegian voice (WCAG 3.1.2). So
    /// the miss is reported rather than papered over, and each caller says what it means by it.
    /// <para>
    /// Matching is on the whole stored value, never on the part after a colon. Two prefixes over
    /// one bare token are two values in the catalogue, so a prefix-blind lookup would answer
    /// <c>annet-vokabular:biobanks</c> with the word for <c>ehds-cat:biobanks</c> — a label naming
    /// a vocabulary entry the value is not in.
    /// </para>
    /// </remarks>
    internal static (string Label, string Language)? Word(PropertyMetadataEntry entry, string raw, string reader) =>
        Word(Option(entry, raw, reader));

    private static (string Label, string Language)? Word((string Label, string Language, bool Curated)? option) =>
        option is { } found ? (found.Label, found.Language) : null;

    /// <summary>
    /// The same lookup, saying as well whether the vocabulary curated that label or handed the code
    /// back for want of one.
    /// </summary>
    /// <remarks>
    /// <see cref="Word(PropertyMetadataEntry, string, string)"/> answers what to show, which is
    /// the code itself for an option carrying no label — the right answer for text and the wrong
    /// one for a <c>lang</c>, since marking a bare CURIE Norwegian is the defect the remarks above
    /// describe. <c>Curated</c> is decided here, off the option the label came from, so a caller
    /// needing the distinction does not re-derive it by comparing the label back against the code
    /// it was asked about.
    /// </remarks>
    internal static (string Label, string Language, bool Curated)? Option(
        PropertyMetadataEntry entry, string raw, string reader)
    {
        if (string.IsNullOrWhiteSpace(entry.OptionsJson))
        {
            return null;
        }

        foreach (var option in Options(entry.OptionsJson, reader))
        {
            if (string.Equals(option.Value, raw, StringComparison.OrdinalIgnoreCase))
            {
                return (option.Label, option.Language, option.Curated);
            }
        }

        return null;
    }

    /// <summary>
    /// The options in a vocabulary, as value and label in the reader's language.
    /// </summary>
    /// <remarks>
    /// Malformed JSON yields nothing rather than throwing. This is curated data arriving over the
    /// wire, and one bad definition should cost that one field its label, not take the page down.
    /// <para>
    /// <c>Curated</c> is false for an option the vocabulary lists with no label in any language: the
    /// label handed back is then the option's own code, which reads the same as a curated one and is
    /// not text in any language. <see cref="Option"/> says why the two have to be told apart.
    /// </para>
    /// </remarks>
    internal static IReadOnlyList<(string Value, string Label, string Language, bool Curated)> Options(
        string optionsJson,
        string reader)
    {
        try
        {
            using var document = JsonDocument.Parse(optionsJson);

            if (document.RootElement.ValueKind is not JsonValueKind.Array)
            {
                return [];
            }

            var options = new List<(string, string, string, bool)>();

            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind is not JsonValueKind.Object
                    || !element.TryGetProperty("value", out var value))
                {
                    continue;
                }

                var code = value.ToString();

                if (string.IsNullOrEmpty(code))
                {
                    continue;
                }

                var english = string.Equals(reader, "en", StringComparison.OrdinalIgnoreCase);

                // displayLabel is the vocabulary's word for a reader where label is the
                // specification's term; only DataType carries one so far (Fhi.Metadata-6qy6l).
                var label = english ? Label(element, "displayLabelEn", "labelEn") : Label(element, "displayLabel", "label");
                var language = english ? "en" : "no";

                if (string.IsNullOrWhiteSpace(label) && english)
                {
                    // No English for this option. Norwegian beats the bare code, but it is Norwegian,
                    // and saying so is what lets it be read aloud correctly.
                    label = Label(element, "displayLabel", "label");
                    language = "no";
                }

                var curated = !string.IsNullOrWhiteSpace(label);

                options.Add((code, curated ? label! : code, language, curated));
            }

            return options;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>The DataType vocabulary's word for a canonical code, or null; <c>Language</c> is
    /// null when the word is in the reader's own language.</summary>
    internal static (string Label, string? Language)? DataTypeWord(
        IReadOnlyList<PropertyMetadataEntry> metadata, string code, string reader) =>
        metadata.FirstOrDefault(e => e.Key == DataTypeKey) is { } entry
        && Option(entry, code, reader) is { Curated: true } option
            ? (option.Label, Foreign(option.Language, reader))
            : null;

    internal const string DataTypeKey = "DataType";

    private static string? Label(JsonElement option, string preferred, string fallback)
    {
        var label = option.TryGetProperty(preferred, out var chosen) ? chosen.ToString() : null;
        return string.IsNullOrWhiteSpace(label) && option.TryGetProperty(fallback, out var other)
            ? other.ToString()
            : label;
    }

    /// <summary>
    /// A translation bag's entry for the reader's language, falling back to Norwegian and then to
    /// whatever the bag does hold, with the language it ended up in.
    /// </summary>
    /// <remarks>
    /// The first of <see cref="AllLocalised"/> rather than a resolution of its own: two orderings
    /// of the same bag would answer differently the first time either was edited, and the one a
    /// label is drawn from must be the one its value is drawn from.
    /// </remarks>
    internal static (string? Text, string Language) Localised(
        IReadOnlyDictionary<string, string> translations,
        string reader)
    {
        var slots = AllLocalised(translations, reader);

        return slots.Count == 0 ? (null, reader) : (slots[0].Text, slots[0].Language);
    }

    /// <summary>
    /// Every language a translation bag holds, the reader's first and the rest behind it.
    /// </summary>
    /// <remarks>
    /// The bag is open while the page offers two languages, so resolving to the reader's alone
    /// drops slots nothing here could reach; and a tag this package cannot name keeps the
    /// catalogue's own, since the reader's is the one <see cref="Foreign(string, string)"/> drops (Fhi.Metadata-l9d5r).
    /// </remarks>
    internal static List<LocalisedText> AllLocalised(
        IReadOnlyDictionary<string, string> translations,
        string reader)
    {
        var slots = new List<LocalisedText>();

        foreach (var (tag, text) in translations
                     .Where(t => !string.IsNullOrWhiteSpace(t.Value))
                     .OrderBy(t => Rank(t.Key))
                     .ThenBy(t => t.Key, StringComparer.OrdinalIgnoreCase))
        {
            var language = SlotLanguage(tag);

            if (!slots.Any(s => string.Equals(s.Language, language, StringComparison.OrdinalIgnoreCase)))
            {
                slots.Add(new LocalisedText(text, language));
            }
        }

        var readers = slots.FindIndex(s => string.Equals(s.Language, reader, StringComparison.OrdinalIgnoreCase));

        if (readers > 0)
        {
            slots.Insert(0, slots[readers]);
            slots.RemoveAt(readers + 1);
        }

        return slots;
    }

    /// <summary>
    /// The slot a bag's tag belongs to: the language its text is shown and marked as.
    /// </summary>
    /// <remarks>
    /// Two spellings of Norwegian are one slot, so a caller that gathers by tag has to gather by
    /// this instead — <see cref="Tagged"/> holds list items rather than translations, and two
    /// buckets it kept apart would arrive here as one language with only the first surviving.
    /// </remarks>
    private static string SlotLanguage(string tag) => Rank(tag) switch
    {
        0 or 1 => ReaderLanguage.Norwegian,
        2 => ReaderLanguage.English,
        _ => tag,
    };

    /// <summary>Where a bag's tag sorts, and which tags are one slot.</summary>
    /// <remarks>
    /// <c>no</c> and <c>nb</c> rank apart so a bag holding both resolves to <c>no</c>'s text
    /// whichever language the reader arrived in, rather than to whichever the dictionary happened
    /// to enumerate first.
    /// </remarks>
    private static int Rank(string tag) =>
        tag.Equals(ReaderLanguage.Norwegian, StringComparison.OrdinalIgnoreCase) ? 0
        : tag.Equals(ReaderLanguage.ApiNorwegian, StringComparison.OrdinalIgnoreCase) ? 1
        : tag.Equals(ReaderLanguage.English, StringComparison.OrdinalIgnoreCase) ? 2
        : 3;
}
