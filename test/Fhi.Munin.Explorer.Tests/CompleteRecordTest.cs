using System.Text.Json;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// "Alle metadatafelt": the section that lists the whole record, so no field a reader came for is
/// missing from the page.
/// </summary>
/// <remarks>
/// NOT the placement leftovers: the seeded catch-all holds 53 of the Tromsø payload's 73 definitions,
/// so rows come from every entry with a value, duplicates included (Fhi.Metadata-35w0p.21), except
/// a field whose twin draws the same text in a row of its own (Fhi.Metadata-avypo).
/// </remarks>
public class CompleteRecordTest : ExplorerTestContext
{
    public CompleteRecordTest() =>
        Services.AddSingleton<IMuninExplorerClient>(new HierarchyClient());

    /// <summary>The kilde view fetches its tree on its own; an empty one is enough to render.</summary>
    private sealed class HierarchyClient : EmptyMuninExplorerClient
    {
        public override Task<KildeHierarchy?> GetKildeHierarchyAsync(
            Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeHierarchy?>(new() { KildeId = id });
    }

    /// <summary>
    /// Tromsøundersøkelsen as captured, with groupKey, but with its placements stripped, so these
    /// tests keep measuring the layout drawn without them.
    /// </summary>
    private static KildeDetail Tromso() =>
        TestData.KildeWithoutPlacements("kilde-med-delkilder.json");

    /// <summary>
    /// Barnediabetes as an API from before placements sends it: no groupKey, no groupSortOrder, no
    /// sections.
    /// </summary>
    /// <remarks>
    /// Derived from the capture rather than captured, since no environment serves that shape any more
    /// and the capture itself must stay free to refresh (Fhi.Metadata-l9l2n.118).
    /// </remarks>
    private static KildeDetail UnplacedBarnediabetes()
    {
        var kilde = JsonSerializer.Deserialize<KildeDetail>(
                        TestData.Read("kilde-barnediabetes.json"), MuninExplorerClient.Json)
                    ?? throw new InvalidOperationException("kilde-barnediabetes.json no longer reads as a KildeDetail.");

        return kilde with
        {
            PropertyMetadata = [.. kilde.PropertyMetadata.Select(entry => entry with { GroupKey = null, GroupSortOrder = null })],
            Sections = [],
        };
    }

    /// <summary>The datasamling from before placements, which <see cref="DatasamlingBefore"/> was counted on.</summary>
    private static DatasamlingDetail Datasamling() =>
        JsonSerializer.Deserialize<DatasamlingDetail>(
            TestData.Read(Fixture.DatasamlingUnplaced), MuninExplorerClient.Json)
        ?? throw new InvalidOperationException($"{Fixture.DatasamlingUnplaced} no longer reads as a DatasamlingDetail.");

    private static VariableDetail Variable() =>
        JsonSerializer.Deserialize<VariableDetail>(
            TestData.Read("variable.json"), MuninExplorerClient.Json)
        ?? throw new InvalidOperationException("variable.json no longer reads as a VariableDetail.");

    private IRenderedComponent<KildeView> RenderKilde(KildeDetail kilde, string? language = null) =>
        Render<KildeView>(b => b.Add(c => c.Kilde, kilde).Add(c => c.Language, language));

    private const string Disclosure = "details.munin-explorer-complete-record";

    private const string Lead = "p.munin-explorer-complete-record__lead";

    private const string Fields = "dl.munin-explorer-complete-record__fields";

    // -----------------------------------------------------------------------
    // Criterion 1 — the contract reads groupKey, proved over a payload nobody typed

    [Fact]
    public void GroupKey_WhenReadFromTheCapturedPayload_ThenEveryEntryCarriesTheSectionItWasPlacedIn()
    {
        // Over the fixture rather than over an entry built here: a hand-made PropertyMetadataEntry
        // proves the record agrees with itself and says nothing about the wire shape. Strict
        // deserialisation rejects unmapped members and never absent ones, so a test over a fixture
        // without the field passes whether or not the contract maps it.
        var entries = Tromso().PropertyMetadata;

        Assert.Equal(73, entries.Count);
        Assert.DoesNotContain(entries, entry => string.IsNullOrWhiteSpace(entry.GroupKey));
        Assert.Equal(53, entries.Count(entry => entry.GroupKey == CatalogueProperties.CatchAllGroupKey));
        Assert.Contains("om-registeret", entries.Select(entry => entry.GroupKey));
    }

    // -----------------------------------------------------------------------
    // Criterion 2 — confirmed rather than rebuilt: Fhi.Metadata-35w0p.19 shipped the gathering by key

    [Fact]
    public void Groups_WhenTwoSectionsShareAHeading_ThenTheKeyStillTellsThemApart()
    {
        // Shipped by .19 and covered in CataloguePropertiesTest. Asserted again here because the
        // catch-all is recognised the same way, so an implementation that slid back to matching
        // headings would break both at once.
        PropertyMetadataEntry[] metadata =
        [
            Entry("A", "Innhold", "innhold-kilde"),
            Entry("B", "Innhold", "innhold-samling"),
        ];

        var groups = CatalogueProperties.Groups(metadata, Bag(("A", "en"), ("B", "to")), "no");

        Assert.Equal(["innhold-kilde", "innhold-samling"], groups.Select(group => group.Key));
    }

    // -----------------------------------------------------------------------
    // Criteria 3 and 4 — the disclosure, and the rename that must not switch it off

    [Fact]
    public void CatchAll_WhenThePayloadKeysIt_ThenTheLeadAndACollapsedDisclosureAreDrawn()
    {
        var cut = RenderKilde(Tromso());

        var details = cut.Find(Disclosure);

        Assert.Contains("bortsett fra felt som holder strukturerte data", cut.Find(Lead).TextContent, StringComparison.Ordinal);
        Assert.False(details.HasAttribute("open"));
        Assert.Equal("Alle felt, slik de er registrert",
                     AccessibleName.Of(details.QuerySelector("summary")!));
    }

    [Fact]
    public void CatchAll_WhenACuratorRenamesTheSection_ThenTheLeadAndTheDisclosureSurviveIt()
    {
        // The criterion that kills a `group.Name == "Alle metadatafelt"` implementation. Munin's
        // curator API can rename a section (Fhi.Metadata-8w2xu), and a rename moves
        // groupTranslations while leaving groupKey exactly where it was.
        var cut = RenderKilde(Renamed(Tromso(), Retitled));

        Assert.Contains("bortsett fra felt som holder strukturerte data", cut.Find(Lead).TextContent, StringComparison.Ordinal);
        Assert.False(cut.Find(Disclosure).HasAttribute("open"));
        Assert.Contains(Retitled, Headings(cut));
        Assert.DoesNotContain("Alle metadatafelt", Headings(cut));
    }

    [Fact]
    public void CatchAll_WhenAnotherSectionIsTitledLikeIt_ThenThatSectionIsStillAnOrdinaryGroup()
    {
        // The same rule read from the other side: the heading is a curator's to write anywhere, so
        // a group merely CALLED "Alle metadatafelt" has to draw the way every other group draws.
        var kilde = Tromso() with
        {
            PropertyMetadata = [Entry("A", "Alle metadatafelt", "om-registeret")],
            AdditionalProperties = Bag(("A", "en")),
        };

        var cut = RenderKilde(kilde);

        Assert.Contains("Alle metadatafelt", Headings(cut));
        Assert.Empty(cut.FindAll(Disclosure));
        Assert.Empty(cut.FindAll(Lead));
    }

    [Fact]
    public void CatchAll_WhenADatasamlingCarriesIt_ThenThatPageDrawsItToo()
    {
        // Munin seeds a catch-all on all three surfaces, and the three views loop their groups
        // identically, so recognition lives in the shared code or in none of them. The unplaced
        // datasamling carries no groupKey, so the payload is built here rather than read.
        var datasamling = Datasamling() with
        {
            PropertyMetadata = [Entry("A", "Alle metadatafelt", CatalogueProperties.CatchAllGroupKey)],
            AdditionalProperties = Bag(("A", "en")),
        };

        var cut = Render<DatasamlingView>(b => b.Add(c => c.Datasamling, datasamling));

        Assert.Contains("datasamlingen", cut.Find(Lead).TextContent, StringComparison.Ordinal);
        Assert.False(cut.Find(Disclosure).HasAttribute("open"));
    }

    [Fact]
    public void CatchAll_WhenAVariableCarriesIt_ThenThatPageDrawsItToo()
    {
        // The third surface, for the reason the second one is here.
        var variable = Variable() with
        {
            PropertyMetadata = [Entry("A", "Alle metadatafelt", CatalogueProperties.CatchAllGroupKey)],
            AdditionalProperties = Bag(("A", "en")),
        };

        var cut = Render<VariableView>(b => b.Add(c => c.Variable, variable));

        Assert.Contains("variabelen", cut.Find(Lead).TextContent, StringComparison.Ordinal);
        Assert.False(cut.Find(Disclosure).HasAttribute("open"));
    }

    [Fact]
    public void CatchAll_WhenThePayloadPredatesGroupKey_ThenNoSectionClaimsToBeTheCompleteRecord()
    {
        // Nothing in a pre-placement payload can be recognised as the catch-all, and inventing one
        // out of the leftovers would put the completeness sentence over a page where it is not true.
        var cut = RenderKilde(UnplacedBarnediabetes());

        Assert.NotEmpty(Headings(cut));
        Assert.Empty(cut.FindAll(Disclosure));
        Assert.Empty(cut.FindAll(Lead));
    }

    // -----------------------------------------------------------------------
    // Criterion 5 — the complete record, measured

    /// <summary>
    /// What the section draws on the Tromsø payload: the 30 of its 73 definitions that have a
    /// value, less the plain Formål its tagged mirror repeats, plus the four facts no property
    /// definition carries.
    /// </summary>
    /// <remarks>
    /// Pinned rather than bounded. The two wrong answers this bead has been rewritten against are
    /// 53 — the placement leftovers — and the 8 this payload drew while the catch-all was an
    /// ordinary group, so a count that only said "more than a handful" would not tell them apart.
    /// </remarks>
    private const int TromsoRecordRows = 33;

    [Fact]
    public void CompleteRecord_OnTheCapturedPayload_ThenItListsEachFieldWithAValueOnce()
    {
        var cut = RenderKilde(Tromso());

        Assert.Equal(TromsoRecordRows, cut.FindAll($"{Fields} > div").Count);
    }

    [Fact]
    public void CompleteRecord_OnTheCapturedPayload_ThenItRepeatsTheFieldsTheNamedSectionsDrew()
    {
        // The specified duplication. Formål and Anbefalte bruksområder are drawn under "Om
        // registeret" above and have to be in the record as well, or the sentence over it is false.
        var cut = RenderKilde(Tromso());

        Assert.Contains("Formål", RecordLabels(cut));
        Assert.Contains("Anbefalte bruksområder", RecordLabels(cut));
        Assert.Contains("Formål", NamedSectionLabels(cut));
        Assert.Contains("Anbefalte bruksområder", NamedSectionLabels(cut));
    }

    [Fact]
    public void CompleteRecord_OnTheCapturedPayload_ThenTheIdentityColumnsAreInItToo()
    {
        // The four Munin keeps in columns of their own rather than in the bag. They reach no named
        // section on this payload, and the page header draws them as a title and a badge, so
        // without these the record would be missing the fields a reader looks for first.
        var labels = RecordLabels(RenderKilde(Tromso()));

        Assert.Contains("Foretrukken term", labels);
        Assert.Contains("Kode", labels);
        Assert.Contains("Kortnavn", labels);
        Assert.Contains("Kildetype", labels);
    }

    [Fact]
    public void CompleteRecord_OnTheCapturedPayload_ThenTheFourComputedFactsCloseIt()
    {
        // No placement can ever carry these — they are counts and dates rather than curated
        // properties — so the renderer appends them or they are in no section at all.
        var labels = RecordLabels(RenderKilde(Tromso()));

        Assert.Equal(
            ["Totalt antall variabler", "Antall datasamlinger", "Dataperiode", "Sist oppdatert i katalogen"],
            labels.Skip(labels.Count - 4));
    }

    // -----------------------------------------------------------------------
    // Criterion 6 — no field is lost

    /// <summary>
    /// What each page drew before this section existed, counted on <c>aa21596</c> as (dt, dd): the
    /// source out of kilde-med-delkilder.json, and the two payloads carrying no groupKey at all.
    /// </summary>
    private static readonly (int Terms, int Definitions) KildeBefore = (34, 36);

    /// <inheritdoc cref="KildeBefore"/>
    private static readonly (int Terms, int Definitions) DatasamlingBefore = (17, 17);

    /// <inheritdoc cref="KildeBefore"/>
    private static readonly (int Terms, int Definitions) VariableBefore = (14, 14);

    [Theory]
    [InlineData("kilde")]
    [InlineData("datasamling")]
    [InlineData("variabel")]
    public void Pages_AfterTheSectionArrives_ThenNoneOfThemDrawsFewerFieldsThanBefore(string page)
    {
        // The criterion the section exists for. Equal is a pass: a payload without a groupKey
        // cannot grow a catch-all, and must not shrink either.
        var (before, after) = page switch
        {
            "kilde" => (KildeBefore, Pairs(RenderKilde(Tromso()))),
            "datasamling" => (DatasamlingBefore,
                              Pairs(Render<DatasamlingView>(b => b.Add(c => c.Datasamling, Datasamling())))),
            _ => (VariableBefore, Pairs(Render<VariableView>(b => b.Add(c => c.Variable, Variable())))),
        };

        Assert.True(after.Terms >= before.Terms && after.Definitions >= before.Definitions,
                    $"{page} draws {after} where it drew {before} before the complete record existed.");
    }

    // -----------------------------------------------------------------------
    // Criterion 7 — every other section byte-identical

    [Fact]
    public void NamedSections_AfterTheSectionArrives_ThenTheirMarkupIsWhatItWas()
    {
        // Captured off aa21596, before any of this existed, and compared character for character:
        // "the page still looks right" by eye is what let four defects through on 2026-09-03.
        Assert.Equal(Golden(), NamedSectionsMarkup(RenderKilde(Tromso())));
    }

    /// <summary>The recorded markup, its provenance header stripped.</summary>
    private static string Golden()
    {
        var lines = File.ReadAllLines(Repo.In("test", "named-sections-kilde-med-delkilder.html"));
        var markup = lines.SkipWhile(line => !line.TrimEnd().EndsWith("-->", StringComparison.Ordinal)).Skip(1);

        return string.Join("\n", markup);
    }

    [Fact]
    public void CompleteRecord_WhenTheDescriptionsCarryLinks_ThenItsRowsRenderThemRatherThanTheSource()
    {
        // The one section meant to repeat the descriptions, so it must draw them as the ingress does.
        var tromso = Tromso();
        var values = new Dictionary<string, string?>(tromso.AdditionalProperties)
        {
            ["BeskrivelseFlerspraklig"] = """{"nb":"Se [UiT](https://uit.no/nb)."}""",
        };

        var fields = RenderKilde(tromso with { Description = "Se [UiT](https://uit.no).", AdditionalProperties = values })
            .Find(Fields);

        var hrefs = fields.QuerySelectorAll("a").Select(a => a.GetAttribute("href")).ToList();

        Assert.Contains("https://uit.no", hrefs);
        Assert.Contains("https://uit.no/nb", hrefs);
        Assert.DoesNotContain("](https://uit.no", fields.TextContent, StringComparison.Ordinal);
    }

    // -----------------------------------------------------------------------
    // Criterion 8 — the claim is true in the language it is made in

    [Fact]
    public void Lead_WhenTheReaderIsEnglish_ThenTheClaimIsMadeInTheirLanguage()
    {
        // The sentence is this package's own prose, so it is translated rather than marked foreign.
        var lead = RenderKilde(Tromso(), "en").Find(Lead);

        Assert.Contains("apart from fields that hold structured data", lead.TextContent, StringComparison.Ordinal);
        Assert.Null(lead.GetAttribute("lang"));
    }

    // -----------------------------------------------------------------------
    // Fhi.Metadata-avypo — a language-tagged mirror that repeats its twin is listed once

    [Fact]
    public void CompleteRecord_WhenTheTaggedPurposeRepeatsThePlainOne_ThenPurposeIsListedOnce()
    {
        // Tromsø holds the same purpose in Formaal and in a one-entry FormaalFlerspraklig.
        var cut = RenderKilde(Tromso());

        Assert.Single(RecordLabels(cut), label => label == "Formål");
    }

    [Fact]
    public void CompleteRecord_WhenTheTaggedPurposeAlsoHoldsEnglish_ThenBothRowsStay()
    {
        var tromso = Tromso();
        var purpose = tromso.AdditionalProperties["Formaal"] ?? "";
        var cut = RenderKilde(tromso with
        {
            AdditionalProperties = With(tromso, ("FormaalFlerspraklig", JsonSerializer.Serialize(new[]
            {
                new { value = purpose, language = "nb" },
                new { value = "Research on cardiovascular disease and other public health challenges.", language = "en" },
            }))),
        });

        Assert.Equal(2, RecordLabels(cut).Count(label => label == "Formål"));
    }

    [Fact]
    public void CompleteRecord_WhenTheLegalBasisMirrorRepeatsLovverk_ThenOnlyLovverkIsListed()
    {
        const string basis = "Forskrift om befolkningsbaserte helseundersøkelser § 3.";
        var tromso = Tromso();
        var cut = RenderKilde(tromso with
        {
            LegalBasis = basis,
            AdditionalProperties = With(tromso, ("Lovverk", basis), ("hasLegalBasis", basis)),
        });

        Assert.Contains("Lovverk", RecordLabels(cut));
        Assert.DoesNotContain("Rettslig grunnlag", RecordLabels(cut));
    }

    [Fact]
    public void CompleteRecord_WhenTheLegalBasisMirrorSaysSomethingElse_ThenBothAreListed()
    {
        // Tromsø's Lovverk is a lovdata address and its hasLegalBasis a list of acts.
        var labels = RecordLabels(RenderKilde(Tromso()));

        Assert.Contains("Lovverk", labels);
        Assert.Contains("Rettslig grunnlag", labels);
    }

    [Fact]
    public void CompleteRecord_WhenTheTaggedPurposeHasNoDefinition_ThenThePlainOneStays()
    {
        // A mirror with no definition draws no row, so dropping its twin would lose the purpose outright.
        var tromso = Tromso();
        var cut = RenderKilde(tromso with
        {
            PropertyMetadata = [.. tromso.PropertyMetadata.Where(entry => entry.Key != "FormaalFlerspraklig")],
        });

        Assert.Single(RecordLabels(cut), label => label == "Formål");
    }

    [Fact]
    public void CompleteRecord_WhenTheTaggedPurposeIsLabelledOnlyByItsQualifier_ThenThePlainOneStays()
    {
        // «(språkmerket)» alone strips to nothing, so the mirror draws no row of its own.
        var tromso = Tromso();
        var cut = RenderKilde(tromso with
        {
            PropertyMetadata =
            [
                .. tromso.PropertyMetadata.Select(entry => entry.Key == "FormaalFlerspraklig"
                    ? entry with { DisplayNameTranslations = new Dictionary<string, string> { ["no"] = " (språkmerket)" } }
                    : entry),
            ],
        });

        Assert.Single(RecordLabels(cut), label => label == "Formål");
    }

    [Fact]
    public void CompleteRecord_WhenLovverkHasNoDefinition_ThenTheLegalBasisMirrorStays()
    {
        const string basis = "Forskrift om befolkningsbaserte helseundersøkelser § 3.";
        var tromso = Tromso();
        var cut = RenderKilde(tromso with
        {
            LegalBasis = basis,
            AdditionalProperties = With(tromso, ("Lovverk", basis), ("hasLegalBasis", basis)),
            PropertyMetadata = [.. tromso.PropertyMetadata.Where(entry => entry.Key != "Lovverk")],
        });

        Assert.Contains("Rettslig grunnlag", RecordLabels(cut));
    }

    // -----------------------------------------------------------------------
    // Fhi.Metadata-l9l2n.241 — the health data access body's name, in a plain and a multilingual field

    private const string AccessBody = "Helsedatatilgangsorgan (HDAB): navn";

    private const string AccessBodyInEnglish = "Health data access body (HDAB): name";

    // Tromsø holds only the plain name, «Helsedataservice»; the labels are the ones Munin #8056 gives the two.
    private static KildeDetail WithAccessBodyNames(string? names, string? name = "Helsedataservice")
    {
        var tromso = Tromso();

        return tromso with
        {
            AdditionalProperties = With(tromso, ("healthDataAccessBodyName", name), ("HealthDataAccessBodyNameFlerspraklig", names)),
            PropertyMetadata =
            [
                .. tromso.PropertyMetadata.Select(entry => entry.Key switch
                {
                    "healthDataAccessBodyName" => entry with { DisplayNameTranslations = Named("", "") },
                    "HealthDataAccessBodyNameFlerspraklig" => entry with { DisplayNameTranslations = Named(" (flerspråklig)", " (multilingual)") },
                    _ => entry,
                }),
            ],
        };

        static Dictionary<string, string> Named(string norwegian, string english) =>
            new() { ["no"] = AccessBody + norwegian, ["en"] = AccessBodyInEnglish + english };
    }

    private static List<(string Label, string Text)> AccessBodyRows(IRenderedComponent<KildeView> cut) =>
    [
        .. cut.Find(Fields).QuerySelectorAll("dt")
              .Select(term => (term.TextContent.Trim(), string.Join(" | ", term.ParentElement!.QuerySelectorAll("dd").Select(d => d.TextContent.Trim()))))
              .Where(row => row.Item1.StartsWith(AccessBody, StringComparison.Ordinal)
                            || row.Item1.StartsWith(AccessBodyInEnglish, StringComparison.Ordinal)),
    ];

    [Theory]
    [InlineData("{\"nb\":\"Helsedataservice\"}", "no")]
    [InlineData("{\"nb\":\"Helsedataservice\",\"en\":\"Health Data Service\"}", "no")]
    [InlineData("{\"nb\":\"Helsedataservice\",\"en\":\"Health Data Service\"}", "en")]
    [InlineData("{\"en\":\"Helsedataservice\"}", "no")]
    public void CompleteRecord_WhenOneLanguageOfTheAccessBodyNameIsThePlainOne_ThenOnlyTheMultilingualRowIsListed(
        string names, string language)
    {
        var row = Assert.Single(AccessBodyRows(RenderKilde(WithAccessBodyNames(names), language)));

        Assert.Equal(language == "en" ? AccessBodyInEnglish : AccessBody, row.Label);
        Assert.Contains("Helsedataservice", row.Text, StringComparison.Ordinal);
        Assert.Equal(names.Contains("Health Data Service", StringComparison.Ordinal),
                     row.Text.Contains("Health Data Service", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("{\"nb\":\"HELSEDATASERVICE\"}", "HELSEDATASERVICE")]
    [InlineData("{\"nb\":\"  Helsedataservice \"}", "Helsedataservice")]
    [InlineData("{\"nb\":\"Helsedataservice.\"}", "Helsedataservice.")]
    public void CompleteRecord_WhenTheAccessBodyNamesDifferOnlyInCapitalsSpacesOrAFullStop_ThenTheyCountAsTheSame(string names, string shown) =>
        Assert.Equal([(AccessBody, shown)], AccessBodyRows(RenderKilde(WithAccessBodyNames(names))));

    [Theory]
    [InlineData("no", AccessBody, " (flerspråklig)")]
    [InlineData("en", AccessBodyInEnglish, " (multilingual)")]
    public void CompleteRecord_WhenTheAccessBodyNamesDiffer_ThenBothAreListedAndTheMultilingualOneSaysSo(
        string language, string label, string qualifier)
    {
        var rows = AccessBodyRows(RenderKilde(WithAccessBodyNames("{\"nb\":\"Et annet organ\"}"), language));

        Assert.Equal([(label, "Helsedataservice"), (label + qualifier, "Et annet organ")], rows);
    }

    [Fact]
    public void CompleteRecord_WhenThePlainAccessBodyNameIsInATagThePageDoesNotDraw_ThenBothAreListed()
    {
        // «no» and «nb» are one slot and «no» wins, so the name under «nb» is on the page only in the plain row.
        var rows = AccessBodyRows(RenderKilde(WithAccessBodyNames("{\"no\":\"Et annet organ\",\"nb\":\"Helsedataservice\"}")));

        Assert.Contains((AccessBody, "Helsedataservice"), rows);
        Assert.Equal(2, rows.Count);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"nb\":\" \",\"en\":\"\"}")]
    [InlineData("")]
    [InlineData(null)]
    public void CompleteRecord_WhenTheMultilingualAccessBodyNameHoldsNoText_ThenThePlainOneStays(string? names) =>
        Assert.Contains((AccessBody, "Helsedataservice"), AccessBodyRows(RenderKilde(WithAccessBodyNames(names))));

    [Fact]
    public void CompleteRecord_WhenOnlyTheMultilingualAccessBodyNameIsFilledIn_ThenItsLabelIsWithoutTheQualifier() =>
        Assert.Equal([(AccessBody, "Helsedataservice")],
                     AccessBodyRows(RenderKilde(WithAccessBodyNames("{\"nb\":\"Helsedataservice\"}", name: null))));

    [Fact]
    public void CompleteRecord_WhenTheTwoAccessBodyNamesHaveTheirOwnLabels_ThenNeitherCarriesTheQualifier()
    {
        // «Navn» and «Navn på tilgangsorgan for helsedata», as the capture has them: the labels already tell the rows apart.
        var tromso = Tromso();
        var labels = RecordLabels(RenderKilde(tromso with
        {
            AdditionalProperties = With(tromso, ("HealthDataAccessBodyNameFlerspraklig", "{\"nb\":\"Et annet organ\"}")),
        }));

        Assert.Contains("Navn på tilgangsorgan for helsedata", labels);
        Assert.DoesNotContain(labels, label => label.Contains("flerspråklig", StringComparison.Ordinal));
    }

    [Fact]
    public void CompleteRecord_WhenTheMultilingualAccessBodyNameHasNoDefinition_ThenThePlainOneStays()
    {
        var kilde = WithAccessBodyNames("{\"nb\":\"Helsedataservice\"}");
        var cut = RenderKilde(kilde with
        {
            PropertyMetadata = [.. kilde.PropertyMetadata.Where(entry => entry.Key != "HealthDataAccessBodyNameFlerspraklig")],
        });

        Assert.Equal([(AccessBody, "Helsedataservice")], AccessBodyRows(cut));
    }

    // -----------------------------------------------------------------------
    // Helpers

    private static Dictionary<string, string?> With(KildeDetail kilde, params (string Key, string? Value)[] values)
    {
        var bag = new Dictionary<string, string?>(kilde.AdditionalProperties, StringComparer.Ordinal);

        foreach (var (key, value) in values)
        {
            bag[key] = value;
        }

        return bag;
    }

    /// <summary>The heading a curator's rename puts over the section in the two tests that use it.</summary>
    private const string Retitled = "Hele registreringen";

    private static (int Terms, int Definitions) Pairs<T>(IRenderedComponent<T> cut) where T : IComponent =>
        (cut.FindAll("dt").Count, cut.FindAll("dd").Count);

    /// <summary>The labels the complete record draws, in the order it draws them.</summary>
    private static IReadOnlyList<string> RecordLabels<T>(IRenderedComponent<T> cut) where T : IComponent =>
        [.. cut.FindAll($"{Fields} > div > dt").Select(dt => dt.TextContent)];

    /// <summary>The labels the named sections draw — a different list, wearing a different class.</summary>
    private static IReadOnlyList<string> NamedSectionLabels<T>(IRenderedComponent<T> cut) where T : IComponent =>
        [.. cut.FindAll("dl.munin-explorer-page__fields > div > dt").Select(dt => dt.TextContent)];

    /// <summary>Every group heading the metadata section draws.</summary>
    private static IReadOnlyList<string> Headings<T>(IRenderedComponent<T> cut) where T : IComponent =>
        [.. cut.FindAll("h4.munin-explorer-group").Select(heading => heading.TextContent)];

    /// <summary>
    /// The metadata section down to the catch-all's heading, which is the markup criterion 7 pins.
    /// </summary>
    /// <remarks>
    /// Cut at the heading rather than at a class name, so one rule reads the page as it was before
    /// this section existed and as it is now — which is what makes it a before-and-after comparison.
    /// </remarks>
    private static string NamedSectionsMarkup<T>(IRenderedComponent<T> cut) where T : IComponent
    {
        var parts = new List<string>();

        foreach (var child in cut.Find($"#{DetailSectionIds.Metadata}").Children)
        {
            if (child.TextContent is "Alle metadatafelt" or Retitled)
            {
                break;
            }

            parts.Add(child.OuterHtml);
        }

        return string.Join("\n", parts);
    }

    /// <summary>The same payload with the catch-all retitled and its key left alone.</summary>
    private static KildeDetail Renamed(KildeDetail kilde, string heading) => kilde with
    {
        PropertyMetadata =
        [
            .. kilde.PropertyMetadata.Select(entry =>
                entry.GroupKey == CatalogueProperties.CatchAllGroupKey
                    ? entry with { GroupTranslations = new Dictionary<string, string> { ["no"] = heading } }
                    : entry),
        ],
    };

    private static PropertyMetadataEntry Entry(string key, string heading, string groupKey) => new()
    {
        Key = key,
        SortOrder = 10,
        DisplayNameTranslations = new Dictionary<string, string> { ["no"] = key },
        GroupTranslations = new Dictionary<string, string> { ["no"] = heading },
        GroupKey = groupKey,
    };

    private static IReadOnlyDictionary<string, string?> Bag(params (string Key, string Value)[] values) =>
        values.ToDictionary(value => value.Key, value => (string?)value.Value, StringComparer.Ordinal);
}
