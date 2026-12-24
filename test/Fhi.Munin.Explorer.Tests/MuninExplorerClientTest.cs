using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// The client against a stubbed transport: does a real API response round-trip into the
/// contracts, and does a missing resource come back as "nothing" rather than an exception.
/// </summary>
public class MuninExplorerClientTest
{
    private const string DefaultBaseAddress = "https://runa.munin.skytest.fhi.no/";

    private static MuninExplorerClient Client(HttpMessageHandler handler, string baseAddress = DefaultBaseAddress) =>
        new(new HttpClient(handler) { BaseAddress = new Uri(baseAddress) });

    private static MuninExplorerClient WithResponse(string fixture, out StubHttpHandler handler)
    {
        handler = StubHttpHandler.Ok(TestData.Read(fixture));
        return Client(handler);
    }

    private static MuninExplorerClient WithStatus(HttpStatusCode status) => Client(StubHttpHandler.Status(status));

    /// <summary>The client answering one hand-written body, for a shape no fixture has.</summary>
    private static MuninExplorerClient WithJson(string json) => Client(StubHttpHandler.Ok(json));

    // ---------------------------------------------------------------- round-trip of real payloads

    [Fact]
    public async Task SearchVariablesAsync_WhenTheApiAnswersWithARealResponse_ThenThePageAndItsRowsAreRead()
    {
        var page = await WithResponse("variables.json", out _).SearchVariablesAsync(null);

        Assert.Equal(2, page.Items.Count);
        Assert.Equal(18289, page.TotalCount);
        Assert.Equal(9145, page.TotalPages);
        Assert.Equal("V_ALS.F1.ALSFRSR1TALE", page.Items[0].Code);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenTheApiAnswersWithARealResponse_ThenEveryFacetIsRead()
    {
        var filters = await WithResponse("filters.json", out _).GetFiltersAsync();

        // The kildetype displayName is resolved prose following Accept-Language rather than the
        // raw enum name, which is what the endpoint has sent since Munin's label change and what
        // the re-capture picked up alongside the datasamling facet. (Fhi.Metadata-iv9xp)
        Assert.Equal(4, filters.KildeTyper.Count);
        Assert.Equal("annenDatakilde", filters.KildeTyper[0].Value);
        Assert.Equal("Annen datakilde", filters.KildeTyper[0].DisplayName);
        Assert.Equal(63, filters.Kilder.Count);
        Assert.Equal(20, filters.Instruments.Count);
        Assert.Equal(20080, filters.KildeKodeverkCount);
        Assert.Equal(46037, filters.TotalCount);

        // Both parents are exercised: most datasamlinger hang straight off their kilde, and the few
        // under a delkilde are what the panel needs to draw a level deeper. (Fhi.Metadata-c7bb6)
        Assert.Equal(365, filters.Datasamlinger.Count);
        Assert.Equal(297, filters.Datasamlinger.Count(d => d.DelkildeId is null));
        Assert.All(filters.Datasamlinger, d => Assert.NotEqual(Guid.Empty, d.KildeId));
        Assert.All(filters.Datasamlinger, d => Assert.NotEmpty(d.Categories));

        // Datatypes arrive labelled: Fhi.Metadata-xxi8k made the endpoint resolve the name in the
        // request's language, and this capture went unrefreshed until FixtureDriftTest noticed.
        Assert.Equal(["1", "10", "2", "3", "4", "6", "7"], filters.DataTypes.Select(d => d.Value));
        Assert.Equal("Fødselsnummer (11 siffer)", filters.DataTypes[1].DisplayName);

        // Datakategorier are raw tokens, label and all, and the vocabulary mixes short codes with
        // prefixed EHDS ones — so a caller matches whole tokens rather than stripping a prefix.
        Assert.Equal("EINS", filters.DataCategories[0].Value);
        Assert.Contains("ehds-cat:other", filters.DataCategories.Select(c => c.Value));

        // The delkilde facet carries its kilde. Variabelgrupper is the API's curated shortlist,
        // empty with nothing chosen — FilterPanel's remarks say why that is a message rather than
        // an omission, and its wire names are pinned below against a fixed payload.
        Assert.Empty(filters.Variabelgrupper);

        // Opted-out groups ride in the tree too: the capture holds unset, "1" and "2" alike.
        Assert.Equal(1339, filters.HierarchyVariabelgrupper.Count);
        Assert.Contains(filters.HierarchyVariabelgrupper, group => group.Filter == "2");
        Assert.NotEqual(Guid.Empty, filters.Delkilder[0].KildeId);

        // Every kodeverk row in this capture has a resolved name. The null that an unreachable
        // fhi.kodeverk sends instead is pinned below, for the same reason.
        Assert.Equal("3101", filters.AdministrativtKodeverk[0].Oid);

        // Only the lower bound is known in the test environment.
        Assert.Equal(1951, filters.DateRange?.Min?.Year);
        Assert.Null(filters.DateRange?.Max);
    }

    [Fact]
    public async Task GetKilderAsync_WhenTheApiAnswersWithARealResponse_ThenTheSummaryListIsRead()
    {
        var kilder = await WithResponse("kilder.json", out _).GetKilderAsync();

        Assert.Equal(4, kilder.Count);

        var als = kilder[0];
        Assert.Equal("K_ALS", als.Code);
        Assert.Equal("ALS Registeret", als.Name);
        Assert.Equal("nasjonaltMedisinskKvalitetsregister", als.Kildetype);
        Assert.True(als.IsActive);
        Assert.True(als.HasVariableDescription);
        Assert.Equal(4, als.DatasamlingCount);
        Assert.Equal(245, als.TotalVariables);
        Assert.Equal(33, als.KodeverkShare);
        Assert.Equal(0, als.StatisticsShare);
        Assert.Null(als.HealthDcatScore); // never computed yet — see the note on the property
        Assert.Equal("alsregister@stolav.no", als.AdditionalProperties["Epost"]);

        // The founding year the Opprettet column reads, asserted where the payload is: the key is
        // curated rather than modelled, so nothing about it is a compile error, and this capture is
        // what says the spelling the ordinal lookup uses is the API's own.
        Assert.Equal("2023", als.AdditionalProperties["Opprettet"]);
    }

    [Fact]
    public async Task GetKilderAsync_WhenAKildeHasNoKildetype_ThenItIsReadAsNull()
    {
        // The API sends null and the contract used to make an empty string of it. Read off the
        // capture that still holds such a row. (Fhi.Metadata-l9l2n.61)
        var kilder = await WithResponse(Fixture.KilderNullKildetype, out _).GetKilderAsync();

        Assert.Null(kilder.Single(kilde => kilde.Code == "K_NKR-NAKKE").Kildetype);
    }

    [Fact]
    public async Task GetKilderAsync_WhenTheApiSendsTheCoverageShares_ThenAMeasuredZeroIsNotReadAsNothing()
    {
        // kilder.json carries no null share, so this is the only offline payload with one: a wrong
        // type would otherwise pass every commit.
        var kilder = await WithJson("""
            [
              { "code": "K_ALS", "andelKodeverk": 63, "andelStatistikk": 0 },
              { "code": "K_TOM", "andelKodeverk": null, "andelStatistikk": null }
            ]
            """).GetKilderAsync();

        var measured = kilder.Single(kilde => kilde.Code == "K_ALS");
        Assert.Equal(63, measured.KodeverkShare);
        Assert.Equal(0, measured.StatisticsShare);

        var unmeasured = kilder.Single(kilde => kilde.Code == "K_TOM");
        Assert.Null(unmeasured.KodeverkShare);
        Assert.Null(unmeasured.StatisticsShare);
    }

    [Fact]
    public async Task GetKildeAsync_WhenTheApiAnswersWithARealResponse_ThenTheDetailAndItsDatasamlingerAreRead()
    {
        var kilde = await WithResponse("kilde.json", out _).GetKildeAsync(Guid.NewGuid());

        Assert.NotNull(kilde);
        Assert.Equal("K_ALS", kilde.Code);

        // variable.json and variables.json are older captures and still spell
        // K_ALS's old name: the corpus is coherent per file, not as one.
        Assert.Equal("ALS Registeret", kilde.PreferredTerm);
        Assert.Equal(245, kilde.TotalVariables);
        Assert.Equal(9, kilde.Datasamlinger.Count);
        Assert.Equal(73, kilde.PropertyMetadata.Count);
        Assert.Null(kilde.DataTo); // ongoing collection

        // Inheritance: no own data controller, but an effective one resolved from the kilde.
        var inklusjon = kilde.Datasamlinger[0];
        Assert.Equal("Inklusjon", inklusjon.Name);
        Assert.Equal(1, inklusjon.PresentationOrder);
        Assert.Null(inklusjon.DataController);
        Assert.Equal("St. Olavs hospital HF", inklusjon.EffectiveDataController);
        Assert.Equal("nasjonaltMedisinskKvalitetsregister", inklusjon.EffectiveKildetype);

        // Property metadata is what makes the free-form bag renderable.
        var code = kilde.PropertyMetadata.First(p => p.Key == "Code");
        Assert.Equal("Kode", code.DisplayNameTranslations["no"]);
        Assert.Empty(code.Options); // a String property has no options to choose between

        // A SingleSelect does, and they arrive parsed and language-resolved, which is why a caller
        // is told to prefer them over picking OptionsJson apart itself.
        var kildetype = kilde.PropertyMetadata.First(p => p.Key == "Kildetype");
        Assert.Equal(8, kildetype.Options.Count);
        Assert.Equal("sentraltHelseregister", kildetype.Options[0].Value);
        Assert.Equal("Sentralt helseregister", kildetype.Options[0].DisplayName);
    }

    [Fact]
    public async Task GetKildePropertyMetadataAsync_WhenTheApiAnswersWithAVocabulary_ThenBothLabelsSurvive()
    {
        // The two entries are copied verbatim out of the propertyMetadata a real kilde detail
        // carries — Testdata/kilde.json — because the sibling endpoint serves the
        // very same DTO, built by the same helper on the API side. What matters here is that
        // optionsJson arrives as a *string* holding JSON rather than as JSON, and that both labels
        // are still inside it: the list is fetched language-agnostically, so the component picks
        // label or labelEn per render and cannot use a label the request already resolved.
        const string vocabulary = """
            [
              {
                "key": "accessRights",
                "displayNameTranslations": { "no": "Tilgangsrettigheter", "en": "Access rights" },
                "groupTranslations": { "no": "EHDS / HealthDCAT-AP", "en": "EHDS / HealthDCAT-AP" },
                "sortOrder": 300,
                "type": "SingleSelect",
                "optionsJson": "[{\"value\":\"eu-access:NON_PUBLIC\",\"label\":\"Ikke-offentlig\",\"labelEn\":\"Non-public\"}]",
                "options": [ { "value": "eu-access:NON_PUBLIC", "displayName": "Ikke-offentlig" } ]
              },
              {
                "key": "healthCategory",
                "displayNameTranslations": { "no": "Helsedatakategori", "en": "Health data category" },
                "groupTranslations": { "no": "EHDS / HealthDCAT-AP", "en": "EHDS / HealthDCAT-AP" },
                "sortOrder": 330,
                "type": "MultiSelect",
                "optionsJson": "[{\"value\":\"ehds-cat:biobanks\",\"label\":\"Biobanker\",\"labelEn\":\"Biobanks\"}]",
                "options": [ { "value": "ehds-cat:biobanks", "displayName": "Biobanker" } ]
              }
            ]
            """;

        var handler = StubHttpHandler.Ok(vocabulary);

        var entries = await Client(handler).GetKildePropertyMetadataAsync();

        Assert.Equal("/api/explorer/kilder/egenskaper", handler.LastUri?.AbsolutePath);

        // No Accept-Language, deliberately: see the remarks on the interface method.
        Assert.Equal("", handler.LastUri?.Query);

        Assert.Equal(["accessRights", "healthCategory"], entries.Select(entry => entry.Key));
        Assert.Contains("\"labelEn\":\"Biobanks\"", entries[1].OptionsJson);
        Assert.Equal("Biobanker", entries[1].Options[0].DisplayName);
    }

    // A datasamling link by code finds nothing unless "code" reaches the contract (Fhi.Metadata-l9l2n.171).
    [Fact]
    public async Task GetKildeAsync_WhenADatasamlingCarriesItsCode_ThenTheCodeIsReadAtEveryDepth()
    {
        var kilde = await WithJson("""
            {"id":"6f1b4c55-0000-0000-0000-000000000001","code":"K_KREG","preferredTerm":"Kreftregisteret",
             "datasamlinger":[{"id":"6f1b4c55-0000-0000-0000-000000000002","code":"K_KREG.HOVED","name":"Hoved","variableCount":1}],
             "delkilder":[{"id":"6f1b4c55-0000-0000-0000-000000000003","name":"Del","datasamlinger":[],
               "children":[{"id":"6f1b4c55-0000-0000-0000-000000000004","name":"Under",
                 "datasamlinger":[{"id":"6f1b4c55-0000-0000-0000-000000000005","code":"K_KREG.SVULST","name":"Svulst","variableCount":2}],
                 "children":[]}]}]}
            """).GetKildeAsync(Guid.NewGuid());

        Assert.Equal("K_KREG.HOVED", kilde!.Datasamlinger.Single().Code);
        Assert.Equal("K_KREG.SVULST", kilde.Delkilder.Single().Children.Single().Datasamlinger.Single().Code);
    }

    [Fact]
    public async Task GetKildeAsync_WhenTheKildeHasDelkilder_ThenTheDelkildeTreeAndItsDatasamlingerAreRead()
    {
        var kilde = await WithResponse("kilde-med-delkilder.json", out _).GetKildeAsync(Guid.NewGuid());

        Assert.NotNull(kilde);
        Assert.Equal("Tromsøundersøkelsen", kilde.PreferredTerm);
        Assert.Equal(4, kilde.Delkilder.Count);
        Assert.Equal(3, kilde.Datasamlinger.Count); // hanging directly off the kilde

        var tromso4 = kilde.Delkilder.First(d => d.Code == "K_TR.TR4");
        Assert.Equal(2, tromso4.Datasamlinger.Count);
        Assert.Empty(tromso4.Children);

        // A delkilde's datasamling points back at it, and inherits the university as controller.
        var firstVisit = tromso4.Datasamlinger[0];
        Assert.Equal(tromso4.Id, firstVisit.ParentDelkildeId);
        Assert.Null(tromso4.DataController);
        Assert.Equal("Universitetet i Tromsø - Norges arktiske universitet", tromso4.EffectiveDataController);
    }

    [Fact]
    public async Task GetKildeHierarchyAsync_WhenTheKildeHasDelkilder_ThenTheWholeTreeIsRead()
    {
        var hierarchy = await WithResponse("hierarchy.json", out _).GetKildeHierarchyAsync(Guid.NewGuid());

        Assert.NotNull(hierarchy);
        Assert.Equal("Tromsøundersøkelsen", hierarchy.KildeName);
        Assert.Equal(12728, hierarchy.TotalVariableCount);
        Assert.Equal(4, hierarchy.Delkilder.Count);
        Assert.Equal(3, hierarchy.DirectDatasamlinger.Count);

        // Named rather than indexed, here and below: this is a wholesale re-capture, so an ordinal
        // would silently move onto a different datasamling the next time one is taken.
        var tromso5 = hierarchy.Delkilder.Single(d => d.Name == "Tromsø5 - Den femte Tromsøundersøkelsen");
        Assert.Equal(1066, tromso5.VariableCount);

        var firstVisit = tromso5.Datasamlinger
            .Single(d => d.Name == "Tromsø5 - Den femte Tromsøundersøkelsen - første besøk");

        // A bare code, not the ehds-cat: CURIE the older captures hold: the datakategori vocabulary
        // is passed through as the catalogue authored it, which is why nothing matches on a prefix.
        Assert.Equal(["RPDG"], firstVisit.Categories);
        Assert.Equal(
            ["RPDG", "HGPD"],
            hierarchy.DirectDatasamlinger.Single(d => d.Name == "Tromsø1 - Den første Tromsøundersøkelsen").Categories);

        var groups = firstVisit.Variabelgrupper;
        Assert.NotEmpty(groups);
        Assert.All(groups, group => Assert.NotEqual(Guid.Empty, group.Id));
        Assert.Equal(1337, groups.Single(group => group.Name == "GENERAL INFORMATION").PresentationOrder);
    }

    [Fact]
    public async Task GetKildeHierarchyAsync_WhenSomeVariablesHaveExpired_ThenTheHistoricalCountIsReadApartFromTheTotal()
    {
        // The capture's own count is 0, which an unbound property returns too, so the real document
        // is given a number only a bound one can. (Fhi.Metadata-l9l2n.113)
        var capture = JsonNode.Parse(TestData.Read("hierarchy.json"))!;
        capture["historicalVariableCount"] = 204;

        var hierarchy = await WithJson(capture.ToJsonString()).GetKildeHierarchyAsync(Guid.NewGuid());

        Assert.NotNull(hierarchy);
        Assert.Equal(204, hierarchy.HistoricalVariableCount);
        Assert.Equal(12728, hierarchy.TotalVariableCount);
    }

    [Fact]
    public async Task GetInstrumentAsync_WhenTheApiAnswers_ThenItAsksTheRouteTheApiPublishes()
    {
        // Singular, as api/explorer/datasamling/{id} is and unlike api/explorer/kilder/{id}: the
        // route is the API's own spelling, and a plural here would answer 404 for every instrument.
        var instrument = await WithJson(
            """{ "id": "11111111-1111-1111-1111-111111111111", "code": "INS_SF36" }""")
            .GetInstrumentAsync(new Guid("11111111-1111-1111-1111-111111111111"));

        Assert.Equal("INS_SF36", instrument!.Code);
    }

    [Fact]
    public async Task GetInstrumentAsync_WhenTheApiAnswers_ThenTheRequestNamesTheInstrumentEndpoint()
    {
        var handler = StubHttpHandler.Ok("""{ "code": "INS_SF36" }""");
        var id = new Guid("11111111-1111-1111-1111-111111111111");

        await Client(handler).GetInstrumentAsync(id);

        Assert.Equal($"/api/explorer/instrument/{id}", handler.LastUri!.AbsolutePath);
    }

    [Fact]
    public async Task GetDatasamlingAsync_WhenTheApiAnswersWithARealResponse_ThenTheDetailAndItsParentAreRead()
    {
        var datasamling = await WithResponse("datasamling.json", out _).GetDatasamlingAsync(Guid.NewGuid());

        Assert.NotNull(datasamling);
        Assert.Equal("K_ALS.INKLUSJON", datasamling.Code);
        Assert.Equal("Inklusjon", datasamling.PreferredTerm);
        Assert.Equal("yearly", datasamling.StatisticsType);
        Assert.Equal(104, datasamling.VariableCount);
        Assert.Equal(25, datasamling.PropertyMetadata.Count);
        Assert.Equal("ALS Registeret", datasamling.ParentKildeName);
        Assert.Null(datasamling.ValidFromSource);
        Assert.Equal(("kilde", "ALS Registeret"), (datasamling.PersonIdentificationLevelSource?.SourceLevel,
                                                   datasamling.PersonIdentificationLevelSource?.SourceName));
        Assert.Null(datasamling.ParentDelkildeId); // hangs directly off the kilde
        Assert.NotNull(datasamling.InclusionAndExclusionCriteria);
        Assert.Equal("Pasienter over eller er lik 18 år, diagnostisert med ICD-10 G12.2. ",
                     datasamling.EffectiveInclusionAndExclusionCriteria);
        Assert.Equal(new DateOnly(2026, 3, 16), datasamling.SourceSystemLastUpdated);

        // Own value absent, effective value inherited from the kilde.
        Assert.Null(datasamling.LegalBasis);
        Assert.NotNull(datasamling.EffectiveLegalBasis);
    }

    [Fact]
    public async Task GetDatasamlingAsync_WhenCriteriaAreInherited_ThenTheResolvedValueIsReadSeparatelyFromTheOwnValue()
    {
        var datasamling = await WithJson("""
            {
              "inklusjonsOgEksklusjonskriterier": null,
              "effectiveInklusjonsOgEksklusjonskriterier": "Inkluderer voksne. Ekskluderer barn."
            }
            """).GetDatasamlingAsync(Guid.NewGuid());

        Assert.NotNull(datasamling);
        Assert.Null(datasamling.InclusionAndExclusionCriteria);
        Assert.Equal("Inkluderer voksne. Ekskluderer barn.", datasamling.EffectiveInclusionAndExclusionCriteria);
    }

    [Fact]
    public async Task GetVariableAsync_WhenTheApiAnswersWithARealResponse_ThenVersionsAndKodeverkAreRead()
    {
        var variable = await WithResponse("variable.json", out _).GetVariableAsync(Guid.NewGuid());

        Assert.NotNull(variable);
        Assert.Equal("V_ALS.F1.ALSFRSR1TALE", variable.Code);
        Assert.Equal("Active", variable.VersionStatus);
        Assert.Equal("2", variable.DataType);
        Assert.Equal("yearly", variable.DatasamlingStatisticsType);
        Assert.Equal(33, variable.PropertyMetadata.Count);
        Assert.Equal("ALSFRSR1Tale", variable.AdditionalProperties["DatabaseReferanse"]);

        var version = Assert.Single(variable.Versions);
        Assert.Equal(variable.VersionId, version.VersionId);
        Assert.Null(version.ValidTo); // still in force

        var link = Assert.Single(variable.KodeverkLinks);
        Assert.Equal("Kildekodeverk", link.KodeverkType);
        Assert.True(link.HasCodeValues);
        Assert.Null(link.DisplayName); // unresolved name is normal — fall back to the reference

        Assert.Equal(["Funksjonsscore", "Funksjonsskala"], variable.AllVariabelgrupper.Select(group => group.Name));
        var datasamling = Assert.Single(variable.AllDatasamlinger);
        Assert.Equal("Inklusjon", datasamling.Name);
        Assert.Equal("K_ALS.F1", datasamling.Code);
    }

    [Fact]
    public async Task GetVariableTimelineAsync_WhenTheApiAnswersWithARealResponse_ThenTheVersionsAreRead()
    {
        var timeline = await WithResponse("timeline.json", out _).GetVariableTimelineAsync(Guid.NewGuid());

        var version = Assert.Single(timeline);
        Assert.Equal("1. Tale", version.PreferredTerm);
        Assert.Equal("Active", version.Status);
        Assert.Equal(2010, version.ValidFrom?.Year);
        Assert.Null(version.PublishedAt); // not tracked for imported versions
        Assert.Equal("2", version.AdditionalProperties["DataType"]);
    }

    [Fact]
    public async Task GetKodeverkCodesAsync_WhenTheApiAnswersWithARealResponse_ThenTheEnvelopeAndItsCodesAreRead()
    {
        var codes = await WithResponse("kodeverk-codes.json", out _)
            .GetKodeverkCodesAsync(Guid.NewGuid(), "Kildekodeverk", "2336");

        Assert.NotNull(codes);

        // The envelope names the link it was fetched for, which is what lets a caller match the
        // answer to the line it asked from rather than trusting the order it came back in.
        Assert.Equal("Kildekodeverk", codes.KodeverkType);
        Assert.Equal("2336", codes.KodeverkReference);

        Assert.Equal(6, codes.Codes.Count);
        Assert.Equal("0", codes.Codes[0].Value);
        Assert.Equal("Velg verdi", codes.Codes[0].Name);
        Assert.Equal(2010, codes.Codes[0].ValidFrom?.Year);

        // No end date is the normal state of a code still in use — the whole of this kodeverk is.
        Assert.All(codes.Codes, code => Assert.Null(code.ValidTo));
    }

    [Fact]
    public async Task GetKodeverkCodesAsync_WhenAKodeverkRecordsNoStartDates_ThenValidFromIsNullRatherThanADefault()
    {
        // Kommunenummer is the live case: every code carries a gyldigTil from the import that
        // loaded it and no gyldigFra at all. A non-nullable ValidFrom would show all 885 of them as
        // starting on 01.01.0001, which reads as data rather than as an absence.
        var handler = StubHttpHandler.Ok("""
            {"kodeverkType":"AdministrativtKodeverk","kodeverkReference":"3402",
             "koder":[{"verdi":"0101","navn":"Halden","gyldigFra":null,
                       "gyldigTil":"2023-09-06T13:13:41.000Z"}]}
            """);

        var codes = await Client(handler).GetKodeverkCodesAsync(Guid.NewGuid(), "AdministrativtKodeverk", "3402");

        var code = Assert.Single(codes!.Codes);
        Assert.Null(code.ValidFrom);
        Assert.Equal(2023, code.ValidTo?.Year);
    }

    // ---------------------------------------------------------------------------- 404 and failure

    [Fact]
    public async Task GetKildeAsync_WhenTheKildeDoesNotExist_ThenNullRatherThanAThrow()
    {
        Assert.Null(await WithStatus(HttpStatusCode.NotFound).GetKildeAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetKildeHierarchyAsync_WhenTheKildeDoesNotExist_ThenNullRatherThanAThrow()
    {
        Assert.Null(await WithStatus(HttpStatusCode.NotFound).GetKildeHierarchyAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetDatasamlingAsync_WhenTheDatasamlingDoesNotExist_ThenNullRatherThanAThrow()
    {
        Assert.Null(await WithStatus(HttpStatusCode.NotFound).GetDatasamlingAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetInstrumentAsync_WhenTheInstrumentIsNotPublished_ThenNullRatherThanAThrow() =>
        // Unknown, disabled, or linked to no variable the explorer shows: the API answers 404 to
        // all three, and this client cannot tell them apart any more than a reader could.
        Assert.Null(await WithStatus(HttpStatusCode.NotFound).GetInstrumentAsync(Guid.NewGuid()));

    [Theory]
    [InlineData("\"avsloringskontroll\":\"kategorierIkkeOppsummert\",", Statistic.CategoriesNotSummarised)]
    [InlineData("\"avsloringskontroll\":\"deskriptivStatistikkIkkeGitt\",", Statistic.DescriptiveStatisticsNotGiven)]
    [InlineData("\"avsloringskontroll\":null,", null)]
    [InlineData("", null)]
    [InlineData("\"avsloringskontroll\":\"cellerUnderTreIkkeVist\",", null)]
    [InlineData("\"avsloringskontroll\":\"KategorierIkkeOppsummert\",", null)]
    public async Task GetVariableAsync_WhenAStatisticCarriesADisclosureControlMarker_ThenOnlyTheTwoKnownValuesAreRead(
        string field, string? expected)
    {
        // An unknown value is read as null rather than passed on: the drawer words each known value
        // as a reason FHI withholds data, and a marker Munin adds later must not borrow one of those
        // two reasons. Munin's own Classify is exact-case, so this is too. (Fhi.Metadata-9mxmw)
        var variable = await WithJson($$"""
            {"id":"6f1d4a5c-0000-4000-8000-000000000002","code":"ALSFRSR1Tale","preferredTerm":"1. Tale",
             "statistikker":[{ {{field}} "id":"6f1d4a5c-0000-4000-8000-000000000003","code":"ALSFRSR1Tale"}]}
            """).GetVariableAsync(Guid.NewGuid());

        Assert.Equal(expected, Assert.Single(variable!.Statistics).DisclosureControl);
    }

    [Theory]
    [InlineData("\"hasUndertryktStatistikk\":true,", true)]
    [InlineData("\"hasUndertryktStatistikk\":false,", false)]
    [InlineData("", false)]
    public async Task GetVariableAsync_WhenMuninSummarisesSuppressedStatistics_ThenTheFlagIsRead(
        string field, bool expected)
    {
        // Pins the wire name: the coverage test passes for a false it never read, since false is the default.
        var variable = await WithJson($$"""
            { {{field}} "id":"6f1d4a5c-0000-4000-8000-000000000002","code":"ALSFRSR1Tale","preferredTerm":"1. Tale"}
            """).GetVariableAsync(Guid.NewGuid());

        Assert.Equal(expected, variable!.HasSuppressedStatistics);
    }

    [Fact]
    public async Task GetVariableAsync_WhenTheVariableDoesNotExist_ThenNullRatherThanAThrow()
    {
        Assert.Null(await WithStatus(HttpStatusCode.NotFound).GetVariableAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetVariableTimelineAsync_WhenTheVariableDoesNotExist_ThenAnEmptyListRatherThanAThrow()
    {
        Assert.Empty(await WithStatus(HttpStatusCode.NotFound).GetVariableTimelineAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetKodeverkCodesAsync_WhenTheLinkHasNoServableCodes_ThenNullRatherThanAThrow()
    {
        // Every HelsefagligKodeverk link answers 404 here, and so does a reference the upstream
        // register does not know. Neither is a fault: the panel says "no code values" and carries
        // on, where a throw would take the whole variable panel down over one collapsed list.
        Assert.Null(await WithStatus(HttpStatusCode.NotFound)
            .GetKodeverkCodesAsync(Guid.NewGuid(), "HelsefagligKodeverk", "ICD-10"));
    }

    /// <summary>The reads that name no single thing, so a 404 from them is about the route.</summary>
    public static TheoryData<string> RoutesMuninAlwaysServes() =>
        ["api/explorer/variables", "api/explorer/filters", "api/explorer/kilder", "api/explorer/kilder/egenskaper",
            "api/explorer/mesh/search", "api/explorer/my/lists"];

    private static Task Read(MuninExplorerClient client, string route) => route switch
    {
        "api/explorer/variables" => client.SearchVariablesAsync("personnummer 12345"),
        "api/explorer/filters" => client.GetFiltersAsync("personnummer 12345"),
        "api/explorer/kilder" => client.GetKilderAsync("personnummer 12345"),
        "api/explorer/kilder/egenskaper" => client.GetKildePropertyMetadataAsync(),
        "api/explorer/mesh/search" => client.SearchMeshTermsAsync("personnummer 12345"),
        "api/explorer/my/lists" => client.GetMyListsAsync(),
        _ => throw new ArgumentOutOfRangeException(nameof(route), route, "no read for this route"),
    };

    private static MuninExplorerClient Recorded(RecordingLoggerProvider recorder, MissingRoutes told) =>
        new(new HttpClient(StubHttpHandler.Status(HttpStatusCode.NotFound)) { BaseAddress = new Uri(DefaultBaseAddress) },
            LoggerFactory.Create(logging => logging.AddProvider(recorder)).CreateLogger<MuninExplorerClient>(), told);

    [Theory]
    [MemberData(nameof(RoutesMuninAlwaysServes))]
    public async Task GetOrNullAsync_WhenTheRouteItselfIsMissing_ThenItThrowsAndNamesTheRouteInTheLogOnce(string route)
    {
        // An empty answer here would tell the reader that nothing was found when a route is closed or ApiBaseUrl is
        // wrong. A new client for each scope must not write the line again.
        var recorder = new RecordingLoggerProvider();
        var told = new MissingRoutes();

        var thrown = await Assert.ThrowsAsync<HttpRequestException>(() => Read(Recorded(recorder, told), route));
        await Assert.ThrowsAsync<HttpRequestException>(() => Read(Recorded(recorder, told), route));

        Assert.Equal(HttpStatusCode.NotFound, thrown.StatusCode);
        var entry = Assert.Single(recorder.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains($"404 on {route},", entry.Message);

        // The reader's own words stay out of both.
        Assert.DoesNotContain("12345", entry.Message + thrown.Message);
    }

    [Fact]
    public async Task GetConditionFieldsAsync_WhenTheRouteIsMissing_ThenTheListIsEmptyAndTheLogSaysSoOnce()
    {
        var recorder = new RecordingLoggerProvider();
        var told = new MissingRoutes();

        Assert.Empty(await Recorded(recorder, told).GetConditionFieldsAsync());
        Assert.Empty(await Recorded(recorder, told).GetConditionFieldsAsync([ConditionField.MeshField]));

        Assert.Contains("api/explorer/variables/vilkar", Assert.Single(recorder.Entries).Message);
    }

    [Fact]
    public async Task GetOrNullAsync_WhenTwoRoutesAreMissing_ThenEachIsNamedInTheLog()
    {
        var recorder = new RecordingLoggerProvider();
        var client = Recorded(recorder, new MissingRoutes());

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetFiltersAsync());
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetKilderAsync());

        Assert.Collection(
            recorder.Entries,
            entry => Assert.Contains("404 on api/explorer/filters,", entry.Message),
            entry => Assert.Contains("404 on api/explorer/kilder,", entry.Message));
    }

    [Fact]
    public async Task GetConditionFieldsAsync_WhenTheApiFails_ThenItIsRethrown()
    {
        // Only a missing route is «no fields». Any other failure has to reach the form, which says so and offers a retry.
        var client = WithStatus(HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetConditionFieldsAsync());
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetConditionFieldsAsync([ConditionField.MeshField]));
    }

    [Fact]
    public async Task GetKildeAsync_WhenTheKildeDoesNotExist_ThenNothingIsLogged()
    {
        // An address someone typed is an ordinary event, and would fill the host's log.
        var recorder = new RecordingLoggerProvider();

        Assert.Null(await Recorded(recorder, new MissingRoutes()).GetKildeAsync(Guid.NewGuid()));

        Assert.Empty(recorder.Entries);
    }

    [Fact]
    public async Task AddMuninExplorer_WhenClientsInTwoScopesMissTheSameRoute_ThenTheHostIsToldOnce()
    {
        var recorder = new RecordingLoggerProvider();
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(recorder));
        services.AddMuninExplorer(o => o.ApiBaseUrl = DefaultBaseAddress);
        services.AddHttpClient(LiveApi.ClientName)
            .ConfigurePrimaryHttpMessageHandler(() => StubHttpHandler.Status(HttpStatusCode.NotFound));

        using var provider = services.BuildServiceProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();

        foreach (var scope in new[] { first, second })
        {
            await Assert.ThrowsAsync<HttpRequestException>(
                () => scope.ServiceProvider.GetRequiredService<IMuninExplorerClient>().GetKilderAsync());
        }

        Assert.Single(recorder.Entries, entry => entry.Message.Contains("404 on api/explorer/kilder,", StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetKildeAsync_WhenTheApiFails_ThenItIsRethrown()
    {
        // A 500 is a fault the caller has to be able to tell apart from "not published".
        var client = WithStatus(HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetKildeAsync(Guid.NewGuid()));
    }

    // ------------------------------------------------------------------------------------ 429

    [Fact]
    public async Task GetKildeAsync_WhenTheApiRateLimits_ThenItsOwnExceptionCarriesTheRetryAfter()
    {
        var client = Client(StubHttpHandler.RateLimited(TimeSpan.FromSeconds(30)));

        var refused = await Assert.ThrowsAsync<MuninExplorerRateLimitedException>(
            () => client.GetKildeAsync(Guid.NewGuid()));

        Assert.Equal(TimeSpan.FromSeconds(30), refused.RetryAfter);
    }

    [Fact]
    public async Task GetKildeAsync_WhenARateLimitCarriesNoRetryAfter_ThenTheWaitIsUnknownRatherThanZero()
    {
        // The header is optional and a proxy can drop it. Null says "we were not told"; a zero
        // would say "go now", which is the one thing a throttled caller must not read.
        var client = Client(StubHttpHandler.RateLimited());

        var refused = await Assert.ThrowsAsync<MuninExplorerRateLimitedException>(
            () => client.GetKildeAsync(Guid.NewGuid()));

        Assert.Null(refused.RetryAfter);
    }

    [Fact]
    public async Task GetKildeAsync_WhenARetryAfterIsAnHttpDate_ThenItIsReadAsTheWaitItImplies()
    {
        // Retry-After's other legal form, which is a parse and a subtraction rather than a value
        // handed over as it stands. Bounded rather than exact because the header carries whole
        // seconds and the clock moves between writing it and reading it.
        var client = Client(StubHttpHandler.RateLimitedUntil(DateTimeOffset.UtcNow.AddMinutes(10)));

        var refused = await Assert.ThrowsAsync<MuninExplorerRateLimitedException>(
            () => client.GetKildeAsync(Guid.NewGuid()));

        Assert.NotNull(refused.RetryAfter);
        Assert.InRange(refused.RetryAfter.Value, TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task GetKildeAsync_WhenAnHttpDateRetryAfterHasPassed_ThenTheWaitIsZeroRatherThanNegative()
    {
        // A reader whose clock runs behind the server's meets this on the first 429 they get, and a
        // negative TimeSpan travelling on the exception would print in a host's log as a wait that
        // ended before it began. Zero is the honest answer: nothing left to wait, as far as the
        // header said.
        var client = Client(StubHttpHandler.RateLimitedUntil(DateTimeOffset.UtcNow.AddMinutes(-1)));

        var refused = await Assert.ThrowsAsync<MuninExplorerRateLimitedException>(
            () => client.GetKildeAsync(Guid.NewGuid()));

        Assert.Equal(TimeSpan.Zero, refused.RetryAfter);
    }

    [Fact]
    public async Task SearchVariablesAsync_WhenTheApiRateLimits_ThenItThrowsInsteadOfReturningAnEmptyPage()
    {
        // The trap this whole change is about. A 404 maps to null and this method maps that null
        // on to an empty page, because a search with no hits is a normal answer — so the empty-page
        // branch is sitting right there, one status away, and it is the wrong answer for a 429: it
        // would tell the reader their search found nothing for a search that was never run, and
        // hide the throttling from everything that logs on exceptions.
        var client = Client(StubHttpHandler.RateLimited(TimeSpan.FromSeconds(5)));

        await Assert.ThrowsAsync<MuninExplorerRateLimitedException>(() => client.SearchVariablesAsync("tale"));
    }

    [Fact]
    public async Task GetKilderAsync_WhenTheApiRateLimits_ThenItThrowsInsteadOfReturningAnEmptyList()
    {
        // The same trap in the shape the collection endpoints take it: 404 comes back as [], which
        // reads as "the catalogue has no kilder" rather than "we were not allowed to ask".
        var client = Client(StubHttpHandler.RateLimited());

        await Assert.ThrowsAsync<MuninExplorerRateLimitedException>(() => client.GetKilderAsync());
    }

    [Fact]
    public async Task GetFiltersAsync_WhenTheApiRateLimits_ThenItThrowsInsteadOfReturningEmptyFacets()
    {
        var client = Client(StubHttpHandler.RateLimited());

        await Assert.ThrowsAsync<MuninExplorerRateLimitedException>(() => client.GetFiltersAsync());
    }

    [Fact]
    public async Task SearchVariablesAsync_WhenTheApiRateLimits_ThenTheCallIsNotRetried()
    {
        // No resilience handler, no wait-and-try-again loop. The limit is counted per address and
        // helsedata's cluster reaches Munin as one, so retrying on a Retry-After would fire every
        // reader's component at the same instant and rebuild the same burst against the same
        // window. Exactly one request leaves for one call, whatever the API answered.
        var handler = StubHttpHandler.RateLimited(TimeSpan.FromSeconds(30));

        await Assert.ThrowsAsync<MuninExplorerRateLimitedException>(
            () => Client(handler).SearchVariablesAsync(null));

        Assert.Equal(1, handler.Calls);
    }

    // ------------------------------------------------------------------------------ URL building

    [Fact]
    public async Task GetKilderAsync_WhenSearchAndKildetypeAreSet_ThenBothAreSentAsQueryParameters()
    {
        var handler = StubHttpHandler.Ok("[]");

        await Client(handler).GetKilderAsync("hjerte og kar", "sentraltHelseregister");

        Assert.Equal("/api/explorer/kilder", handler.LastUri?.AbsolutePath);
        Assert.Equal("?search=hjerte%20og%20kar&kildeType=sentraltHelseregister", handler.LastUri?.Query);
    }

    [Fact]
    public async Task GetVariableIdsAsync_WhenSearchAndFilterAreSet_ThenBothAreSentAndTheSetIsRead()
    {
        var kilde = Guid.NewGuid();
        var id = Guid.NewGuid();
        var handler = StubHttpHandler.Ok($$"""{"ids":["{{id}}"],"tooMany":false,"maxIds":2000}""");

        var set = await Client(handler).GetVariableIdsAsync("hjerte og kar", new VariableFilter { KildeIds = [kilde] });

        Assert.Equal("/api/explorer/variables/ids", handler.LastUri?.AbsolutePath);
        Assert.Equal($"?search=hjerte%20og%20kar&kildeIds={kilde}", handler.LastUri?.Query);
        Assert.Equal([id], set.Ids);
        Assert.False(set.TooMany);
        Assert.Equal(2000, set.MaxIds);
    }

    [Fact]
    public async Task GetVariableIdsAsync_WhenTooMany_ThenTheEmptySetSaysSo()
    {
        var set = await WithJson("""{"ids":[],"tooMany":true,"maxIds":2000}""").GetVariableIdsAsync(null);

        Assert.Empty(set.Ids);
        Assert.True(set.TooMany);
    }

    [Fact]
    public async Task GetVariableIdsAsync_WhenTheApiHasNoSuchRoute_ThenItThrowsAndKeepsTheSearchOutOfTheMessage()
    {
        var thrown = await Assert.ThrowsAsync<HttpRequestException>(
            () => WithStatus(HttpStatusCode.NotFound).GetVariableIdsAsync("personnummer 12345"));

        Assert.Equal(HttpStatusCode.NotFound, thrown.StatusCode);
        Assert.DoesNotContain("12345", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetKilderAsync_WhenNoParametersAreSet_ThenNoQueryIsSent()
    {
        var handler = StubHttpHandler.Ok("[]");

        await Client(handler).GetKilderAsync();

        Assert.Equal("", handler.LastUri?.Query);
    }

    [Theory]
    [InlineData(SortField.Name, SortDirection.Ascending, "name", "asc")]
    [InlineData(SortField.Name, SortDirection.Descending, "name", "desc")]
    [InlineData(SortField.Code, SortDirection.Ascending, "kode", "asc")]
    [InlineData(SortField.Kilde, SortDirection.Ascending, "kilde", "asc")]
    [InlineData(SortField.Datasamling, SortDirection.Ascending, "datasamling", "asc")]
    [InlineData(SortField.Variabelgruppe, SortDirection.Descending, "variabelgruppe", "desc")]
    [InlineData(SortField.DataType, SortDirection.Ascending, "datatype", "asc")]
    [InlineData(SortField.Status, SortDirection.Ascending, "status", "asc")]
    [InlineData(SortField.DataPeriod, SortDirection.Descending, "dataperiode", "desc")]
    public async Task SearchVariablesAsync_WhenASortIsChosen_ThenTheApisOwnTokensAreSent(
        SortField field, SortDirection direction, string sort, string sortDir)
    {
        // The API takes these as free text and quietly falls back to its default order for anything
        // it does not recognise, so a wrong token would not fail — it would return a different order
        // than the UI says it is showing. Hence the tokens are pinned here.
        var handler = StubHttpHandler.Ok("{}");

        await Client(handler).SearchVariablesAsync(null, sort: field, direction: direction);

        Assert.Equal($"?rader=datasamling&page=1&size=25&sort={sort}&sortDir={sortDir}", handler.LastUri?.Query);
    }

    [Fact]
    public async Task SearchVariablesAsync_WhenEveryMemberIsAskedFor_ThenEachReachesTheWireWithATokenOfItsOwn()
    {
        // The theory above pins the SPELLING of each token; this pins that the list is the whole
        // enum and that no two members share an arm. A copy-pasted arm — `Status => "datatype"` —
        // sends a token the API does accept, so nothing fails and the column orders by the wrong
        // fact, which is the failure mode this whole switch is spelled out by hand to prevent.
        var tokens = new List<string>();

        foreach (var field in Enum.GetValues<SortField>().Where(field => field != SortField.Default))
        {
            var handler = StubHttpHandler.Ok("{}");

            // Descending, so a token that only goes out off the default direction still shows.
            await Client(handler).SearchVariablesAsync(null, sort: field, direction: SortDirection.Descending);

            var sent = handler.LastUri?.Query;

            Assert.NotNull(sent);

            var token = sent!.Split('&')
                .Single(part => part.StartsWith("sort=", StringComparison.Ordinal))["sort=".Length..];

            Assert.True(token.Length > 0, $"{field} sent an empty sort token");
            tokens.Add(token);
        }

        Assert.Equal(Enum.GetValues<SortField>().Length - 1, tokens.Distinct().Count());
    }

    [Fact]
    public void SortField_Always_ThenEveryMemberKeepsTheValueItShippedWith()
    {
        // A public contract from 1.0: a host may persist the integer, so a member is appended with
        // the next value and none moves (Fhi.Metadata-bgvdh).
        Assert.Equal(
            [(SortField.Default, 0), (SortField.Code, 1), (SortField.Kilde, 2), (SortField.Datasamling, 3),
             (SortField.Variabelgruppe, 4), (SortField.DataType, 5), (SortField.Status, 6),
             (SortField.DataPeriod, 7), (SortField.Name, 8)],
            Enum.GetValues<SortField>().Select(field => (field, (int)field)));
    }

    [Fact]
    public async Task SearchVariablesAsync_WhenTheDefaultOrderIsReversed_ThenOnlyTheDirectionIsSent()
    {
        // The default order has no token: `name` is the API's name sort since Fhi.Metadata-bgvdh,
        // so sending it here would reorder the list rather than reverse it.
        var handler = StubHttpHandler.Ok("{}");

        await Client(handler).SearchVariablesAsync(null, sort: SortField.Default, direction: SortDirection.Descending);

        Assert.Equal("?rader=datasamling&page=1&size=25&sortDir=desc", handler.LastUri?.Query);
    }

    [Fact]
    public async Task SearchVariablesAsync_WhenTheSortIsTheDefault_ThenNoSortParametersAreSent()
    {
        // The default order ascending is what the API does when neither parameter arrives, so
        // sending them would only make the URL longer — and a shorter URL caches better on a
        // public page.
        var handler = StubHttpHandler.Ok("{}");

        await Client(handler).SearchVariablesAsync(null);

        Assert.Equal("?rader=datasamling&page=1&size=25", handler.LastUri?.Query);
    }

    [Fact]
    public async Task SearchVariablesAsync_WhenAFilterIsGiven_ThenItsParametersAreSentAlongsideThePaging()
    {
        var handler = StubHttpHandler.Ok("{}");
        var kilde = Guid.NewGuid();

        await Client(handler).SearchVariablesAsync(
            "tale", new VariableFilter { KildeIds = [kilde], DataTypes = ["1"] });

        Assert.Equal($"?rader=datasamling&page=1&size=25&search=tale&kildeIds={kilde}&datatypes=1", handler.LastUri?.Query);
    }

    [Fact]
    public async Task SearchVariablesAsync_WhenTheFilterNarrowsNothing_ThenTheUrlIsTheOneAnUnfilteredSearchAlwaysHad()
    {
        // Filtering must not lengthen the URL of a search that is not filtered — a public page's
        // cache hit rate depends on the unfiltered request staying byte-identical.
        var handler = StubHttpHandler.Ok("{}");

        await Client(handler).SearchVariablesAsync(null, VariableFilter.None);

        Assert.Equal("?rader=datasamling&page=1&size=25", handler.LastUri?.Query);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenALanguageIsGiven_ThenItIsAskedForInThatLanguage()
    {
        // The datatype facet's name is resolved server side from editable master data, in the
        // request's culture. Without this header a component rendering in English is labelled in
        // Norwegian — and because the API's output cache is keyed on the resolved culture, it can
        // be served the other language's cached body outright.
        var handler = StubHttpHandler.Ok("{}");

        await Client(handler).GetFiltersAsync(language: "en");

        Assert.Equal(["en"], handler.LastAcceptLanguage);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenNoLanguageIsGiven_ThenNoneIsAskedFor()
    {
        // No header rather than a guessed one: the API has its own default, and inventing a
        // language here would override it with whatever the caller happened not to say.
        var handler = StubHttpHandler.Ok("{}");

        await Client(handler).GetFiltersAsync();

        Assert.Empty(handler.LastAcceptLanguage);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenTheLanguageIsBlank_ThenNoneIsAskedFor()
    {
        // An empty string is not a language. Sending it would produce a malformed header rather
        // than a default.
        var handler = StubHttpHandler.Ok("{}");

        await Client(handler).GetFiltersAsync(language: "   ");

        Assert.Empty(handler.LastAcceptLanguage);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenAFilterIsGiven_ThenTheCountsAreAskedForWithTheSameNarrowing()
    {
        // The counts are cross-filtered. Asking for them with different narrowing than the search
        // used is how a list and the numbers beside it end up describing two different selections.
        var handler = StubHttpHandler.Ok("{}");
        var kilde = Guid.NewGuid();

        await Client(handler).GetFiltersAsync("tale", new VariableFilter { KildeIds = [kilde] });

        Assert.Equal($"?rader=datasamling&search=tale&kildeIds={kilde}", handler.LastUri?.Query);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenOnlyAFilterIsGiven_ThenTheQuestionMarkIsStillWrittenOnce()
    {
        // The search parameter is what usually opens the query string; without it the filter has to
        // open it itself rather than appending to a URL that has no `?` yet.
        var handler = StubHttpHandler.Ok("{}");

        await Client(handler).GetFiltersAsync(filter: new VariableFilter { KildeType = "biobank" });

        Assert.Equal("?rader=datasamling&kildeType=biobank", handler.LastUri?.Query);
    }

    [Fact]
    public async Task SearchVariablesAsync_WhenASortFieldHasNoToken_ThenItFailsRatherThanFallingBack()
    {
        // The closed enum exists so the URL cannot ask for one order while the UI claims another.
        // A member added without a token here must therefore throw rather than quietly send `name`,
        // which is what a `_ => "name"` arm used to do.
        var handler = StubHttpHandler.Ok("{}");

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            Client(handler).SearchVariablesAsync(null, sort: (SortField)99));
    }

    [Fact]
    public async Task GetVariableAsync_WhenHistoricalVersionsAreWanted_ThenIncludeHistoricalIsSent()
    {
        var handler = StubHttpHandler.Status(HttpStatusCode.NotFound);
        var id = Guid.NewGuid();

        await Client(handler).GetVariableAsync(id, includeHistorical: true);

        Assert.Equal($"/api/explorer/variables/{id}", handler.LastUri?.AbsolutePath);
        Assert.Equal("?includeHistorical=true", handler.LastUri?.Query);
    }

    [Fact]
    public async Task GetVariableAsync_WhenHistoricalVersionsAreNotWanted_ThenNoQueryIsSent()
    {
        var handler = StubHttpHandler.Status(HttpStatusCode.NotFound);

        await Client(handler).GetVariableAsync(Guid.NewGuid());

        Assert.Equal("", handler.LastUri?.Query);
    }

    [Fact]
    public async Task GetVariableAsync_WhenADatasamlingIsNamed_ThenTheDetailIsAskedForFromIt()
    {
        // The row's own datasamling: without it the API answers the primary one's period and statistics.
        var handler = StubHttpHandler.Status(HttpStatusCode.NotFound);
        var id = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        await Client(handler).GetVariableAsync(id, includeHistorical: true, datasamling);

        Assert.Equal($"/api/explorer/variables/{id}", handler.LastUri?.AbsolutePath);
        Assert.Equal($"?includeHistorical=true&datasamlingId={datasamling}", handler.LastUri?.Query);
    }

    [Fact]
    public async Task GetVariableRowsAsync_WhenASearchIsGiven_ThenTheRowsRouteIsAskedWithTheSameNarrowing()
    {
        var kilde = Guid.NewGuid();
        var variable = Guid.NewGuid();
        var datasamling = Guid.NewGuid();
        var handler = StubHttpHandler.Ok(
            $$"""{"rader":[{"variabelId":"{{variable}}","datasamlingId":"{{datasamling}}"},{"variabelId":"{{variable}}","datasamlingId":null}],"tooMany":false,"maxRader":2000}""");

        var rows = await Client(handler).GetVariableRowsAsync("tale", new VariableFilter { KildeIds = [kilde] });

        Assert.Equal("/api/explorer/variables/rows", handler.LastUri?.AbsolutePath);
        Assert.Equal($"?search=tale&kildeIds={kilde}", handler.LastUri?.Query);
        Assert.Equal([new VariableDatasamlingKey(variable, datasamling), new VariableDatasamlingKey(variable, null)], rows.Rows);
        Assert.Equal(2000, rows.MaxRows);
    }

    [Fact]
    public async Task GetVariableRowsAsync_WhenTheApiHasNoSuchRoute_ThenItThrowsNotFound()
    {
        // An API older than the route: "Lagre alle" falls back to the ids on this, so it must not read as empty.
        var thrown = await Assert.ThrowsAsync<HttpRequestException>(
            () => WithStatus(HttpStatusCode.NotFound).GetVariableRowsAsync("personnummer 12345"));

        Assert.Equal(HttpStatusCode.NotFound, thrown.StatusCode);
        Assert.DoesNotContain("12345", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetKildeAsync_WhenTheBaseAddressHasAPath_ThenThePathIsKept()
    {
        // The relative URLs only stay under a hosted path if the base address keeps its trailing
        // slash — without it, "api/explorer/..." replaces the last segment instead of extending it.
        var handler = StubHttpHandler.Status(HttpStatusCode.NotFound);
        var id = Guid.NewGuid();

        await Client(handler, "https://helsedata.no/munin/").GetKildeAsync(id);

        Assert.Equal($"https://helsedata.no/munin/api/explorer/kilder/{id}", handler.LastUri?.ToString());
    }

    [Fact]
    public async Task GetKodeverkCodesAsync_WhenTheReferenceNeedsEscaping_ThenItStaysOnePathSegment()
    {
        // Both segments go into the path, and a reference is the catalogue's own text: V-AK sends
        // dotted OIDs, V-HK sends things like NCMP-NCSP-NCRP. A slash in one would otherwise be
        // read as a route separator, and the request would 404 for a link that does exist.
        var handler = StubHttpHandler.Status(HttpStatusCode.NotFound);
        var id = Guid.NewGuid();

        await Client(handler).GetKodeverkCodesAsync(id, "AdministrativtKodeverk", "2.16.578/1 1");

        Assert.Equal($"/api/explorer/variables/{id}/kodeverk/AdministrativtKodeverk/2.16.578%2F1%201/codes",
                     handler.LastUri?.AbsolutePath);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../..")]
    [InlineData("a/./b")]
    [InlineData("..\\..")]
    [InlineData("a\\..\\b")]
    public async Task GetKodeverkCodesAsync_WhenAReferenceCarriesADotSegment_ThenNothingIsSentAtAll(
        string reference)
    {
        // Escaping a slash is not enough on its own: a dot is unreserved, so EscapeDataString
        // leaves it alone, and percent-encoding it by hand changes nothing either — Uri unescapes
        // %2E and removes the dot segment afterwards. So a reference of ".." would walk out of the
        // codes endpoint and address something else on the same host with the bearer token
        // attached, and the only way to keep it from doing so is not to send it.
        //
        // The backslash forms are here for the same reason the guard splits on one: EscapeDataString
        // writes "\" as %5C, and a server that decodes the target before normalising it can resolve
        // that as a separator. The guard refuses any part that is nothing but dots, which is wider
        // than the "." and ".." that actually normalise — deliberately so, since no real reference
        // is all dots.
        var handler = StubHttpHandler.Status(HttpStatusCode.NotFound);

        var refused = await Assert.ThrowsAsync<ArgumentException>(() =>
            Client(handler).GetKodeverkCodesAsync(Guid.NewGuid(), "AdministrativtKodeverk", reference));

        Assert.Equal("kodeverkReference", refused.ParamName);
        Assert.Null(handler.LastUri);
    }

    [Fact]
    public async Task GetKodeverkCodesAsync_WhenTheTypeCarriesADotSegment_ThenItIsRefusedToo()
    {
        // The type is the API's own vocabulary and is three enum names today, but it is passed
        // through verbatim in the same way — one rule for both segments, not a rule for the one
        // that happens to be documented as free text.
        var handler = StubHttpHandler.Status(HttpStatusCode.NotFound);

        var refused = await Assert.ThrowsAsync<ArgumentException>(() =>
            Client(handler).GetKodeverkCodesAsync(Guid.NewGuid(), "..", "2336"));

        Assert.Equal("kodeverkType", refused.ParamName);
        Assert.Null(handler.LastUri);
    }

    [Fact]
    public async Task GetKodeverkCodesAsync_WhenAReferenceIsADottedOid_ThenItsDotsAreLeftReadable()
    {
        // The other half of the same rule. Only a segment that is nothing but dots normalises, so
        // an OID — which is most of what V-AK sends — keeps the spelling the catalogue published
        // rather than being turned into %2E noise in every log and network tab.
        var handler = StubHttpHandler.Status(HttpStatusCode.NotFound);
        var id = Guid.NewGuid();

        await Client(handler).GetKodeverkCodesAsync(id, "AdministrativtKodeverk", "2.16.578.1.12.4.1.1.7113");

        Assert.Equal($"/api/explorer/variables/{id}/kodeverk/AdministrativtKodeverk/2.16.578.1.12.4.1.1.7113/codes",
                     handler.LastUri?.AbsolutePath);
    }

    // ------------------------------------------------- wire cases the capture cannot pin

    [Fact]
    public async Task GetVariableByCodeAsync_WhenItsDatasamlingerCarryCodes_ThenEachCodeIsRead()
    {
        // The capture carries one plain code; the empty code and the absent field a shared link must survive are pinned here
        // (Fhi.Metadata-l9l2n.204).
        var detail = await WithJson($$"""
            {"id": "{{Guid.NewGuid()}}", "code": "V_KREG.S_SIDKRG", "alleDatasamlinger": [
              {"id": "{{Guid.NewGuid()}}", "name": "Sidekreft", "code": "K_KREG.SIDKRG"},
              {"id": "{{Guid.NewGuid()}}", "name": "Uleselig", "code": ""},
              {"id": "{{Guid.NewGuid()}}", "name": "Eldre Munin"}
            ]}
            """).GetVariableByCodeAsync("V_KREG.S_SIDKRG");

        Assert.Equal(["K_KREG.SIDKRG", "", null], detail!.AllDatasamlinger.Select(d => d.Code));
    }

    private const string InheritedFields = """
        {
          "Hjemmeside": {"value": "https://uit.no/research/tromsostudy", "sourceLevel": "kilde",
                         "sourceId": "b37d66c3-d2a4-4e58-b13e-12f96d38e9f3", "sourceName": "Tromsøundersøkelsen",
                         "sourceNameEn": "The Tromsø Study"},
          "OrgnrDataansvarlig": {"value": "974749025", "sourceLevel": "delkilde",
                                 "sourceId": "5c8e3d0e-6a2f-4d0b-9c1e-0f6a2b7d4e11", "sourceName": "Tromsø 7",
                                 "sourceNameEn": null}
        }
        """;

    private static void AssertInheritedFields(IReadOnlyDictionary<string, InheritedValue> inherited)
    {
        Assert.Equal(["Hjemmeside", "OrgnrDataansvarlig"], inherited.Keys.Order());
        var fromKilde = inherited["Hjemmeside"];
        Assert.Equal(("https://uit.no/research/tromsostudy", "kilde", "Tromsøundersøkelsen", "The Tromsø Study"),
                     (fromKilde.Value, fromKilde.SourceLevel, fromKilde.SourceName, fromKilde.SourceNameEn));
        Assert.Equal(Guid.Parse("b37d66c3-d2a4-4e58-b13e-12f96d38e9f3"), fromKilde.SourceId);
        var fromDelkilde = inherited["OrgnrDataansvarlig"];
        Assert.Equal(("974749025", "delkilde", "Tromsø 7"), (fromDelkilde.Value, fromDelkilde.SourceLevel, fromDelkilde.SourceName));
        Assert.Null(fromDelkilde.SourceNameEn);
    }

    [Fact]
    public async Task GetKildeAsync_WhenADelkildeInheritsFields_ThenEachValueAndItsSourceAreRead()
    {
        // The capture's delkilder inherit only from the kilde, and always with an English name, so the delkilde level and
        // the missing name are pinned here. (Fhi.Metadata-l9l2n.152)
        var kilde = await WithJson($$"""
            {"id": "{{Guid.NewGuid()}}", "delkilder": [
              {"id": "{{Guid.NewGuid()}}", "children": [{"id": "{{Guid.NewGuid()}}", "inheritedProperties": {{InheritedFields}}}]}
            ]}
            """).GetKildeAsync(Guid.NewGuid());

        AssertInheritedFields(kilde!.Delkilder.Single().Children.Single().InheritedProperties);
        Assert.Empty(kilde.Delkilder.Single().InheritedProperties);
    }

    [Fact]
    public async Task GetDatasamlingAsync_WhenItInheritsFields_ThenEachValueAndItsSourceAreRead()
    {
        // datasamling.json's datasamling inherits nothing, so its {} pins the wire name but not the value type.
        var datasamling = await WithJson($$"""{"id": "{{Guid.NewGuid()}}", "inheritedProperties": {{InheritedFields}}}""")
            .GetDatasamlingAsync(Guid.NewGuid());

        AssertInheritedFields(datasamling!.InheritedProperties);
    }

    [Fact]
    public async Task GetDatasamlingAsync_WhenTheDatasamlingIsTaggedWithMesh_ThenEachTermIsRead()
    {
        // datasamling.json's datasamling has no tags, so its [] pins the wire name but not the element's fields.
        var datasamling = await WithJson($$"""
            {"id": "{{Guid.NewGuid()}}", "meshTags": [{"deskriptorId": "D000690", "navn": "Amyotrofisk lateralsklerose",
              "navnEngelsk": "Amyotrophic Lateral Sclerosis", "harNorskNavn": true}]}
            """).GetDatasamlingAsync(Guid.NewGuid());

        var term = Assert.Single(datasamling!.MeshTags);
        Assert.Equal(("D000690", "Amyotrofisk lateralsklerose", "Amyotrophic Lateral Sclerosis", true),
                     (term.DescriptorId, term.Name, term.EnglishName, term.HasNorwegianName));
    }

    [Fact]
    public async Task GetDatasamlingAsync_WhenMeshTagsIsNullOrAbsent_ThenTheListIsEmpty()
    {
        var sentNull = await WithJson($$"""{"id": "{{Guid.NewGuid()}}", "meshTags": null}""").GetDatasamlingAsync(Guid.NewGuid());
        var absent = await WithJson($$"""{"id": "{{Guid.NewGuid()}}"}""").GetDatasamlingAsync(Guid.NewGuid());

        Assert.Empty(sentNull!.MeshTags);
        Assert.Empty(absent!.MeshTags);
    }

    [Fact]
    public async Task GetKildeHierarchyAsync_WhenAGroupNestsOthers_ThenTheChildrenAndBothHalvesOfTheOrderAreRead()
    {
        // hierarchy.json no longer holds a nested group or an unordered one, so both halves of int?
        // and the child list are pinned here against fixed names. (Fhi.Metadata-l9l2n.61)
        var hierarchy = await WithJson("""
            {
              "directDatasamlinger": [
                {
                  "name": "Tromsø5 - sample collection",
                  "variabelgrupper": [
                    {
                      "id": "6f1d4a5c-0000-4000-8000-000000000301",
                      "name": "Prøvetyper",
                      "presentationOrder": null,
                      "childVariabelgrupper": [
                        { "id": "6f1d4a5c-0000-4000-8000-000000000302", "name": "Plasma", "presentationOrder": 609 },
                        { "id": "6f1d4a5c-0000-4000-8000-000000000303", "name": "Serum", "presentationOrder": 647 }
                      ]
                    }
                  ]
                }
              ]
            }
            """).GetKildeHierarchyAsync(Guid.NewGuid());

        var sampleTypes = Assert.Single(Assert.Single(hierarchy!.DirectDatasamlinger).Variabelgrupper);
        Assert.Equal("Prøvetyper", sampleTypes.Name);
        Assert.Null(sampleTypes.PresentationOrder);
        Assert.Equal(["Plasma", "Serum"], sampleTypes.ChildVariabelgrupper.Select(group => group.Name));
        Assert.Equal([609, 647], sampleTypes.ChildVariabelgrupper.Select(group => group.PresentationOrder));
    }

    [Fact]
    public async Task GetFiltersAsync_WhenTheAnswerCarriesDatasamlinger_ThenEveryWireNameIsRead()
    {
        // filters.json carries the facet since Fhi.Metadata-c7bb6, but its values move with the
        // catalogue, so the wire names are pinned here against fixed ones. Every UI test builds
        // DatasamlingFacet in C# and would pass against a wrong name or a missed parent.
        var filters = await WithJson("""
            {
              "datasamlinger": [
                {
                  "id": "6f1d4a5c-0000-4000-8000-000000000101",
                  "name": "Tromsø 1",
                  "delkildeId": null,
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000001",
                  "count": 5,
                  "categories": ["ehds-cat:population-health-surveys", "RPDG"]
                },
                {
                  "id": "6f1d4a5c-0000-4000-8000-000000000102",
                  "name": "Fjerde runde",
                  "delkildeId": "6f1d4a5c-0000-4000-8000-000000000011",
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000001",
                  "count": 4,
                  "categories": []
                }
              ]
            }
            """).GetFiltersAsync();

        Assert.Equal(2, filters.Datasamlinger.Count);

        var straightOffItsKilde = filters.Datasamlinger[0];
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000101"), straightOffItsKilde.Id);
        Assert.Equal("Tromsø 1", straightOffItsKilde.Name);
        Assert.Null(straightOffItsKilde.DelkildeId);
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000001"), straightOffItsKilde.KildeId);
        Assert.Equal(5, straightOffItsKilde.Count);

        // Both tokens in the order they arrived, and both spellings the vocabulary mixes: a caller
        // matching on a prefix would drop the bare code, and one datasamling carries several.
        Assert.Equal(["ehds-cat:population-health-surveys", "RPDG"], straightOffItsKilde.Categories);

        // The parent that decides which level the panel draws it under.
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000011"), filters.Datasamlinger[1].DelkildeId);
        Assert.Empty(filters.Datasamlinger[1].Categories);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenADatasamlingCarriesNoCategoriesKey_ThenItReadsAsEmpty()
    {
        // An API predating the field (Fhi.Metadata-h8gry) sends no key at all, and a caller reads
        // Categories the same way against one of those as against one that sends it.
        var filters = await WithJson("""
            {
              "datasamlinger": [
                {
                  "id": "6f1d4a5c-0000-4000-8000-000000000103",
                  "name": "Uten feltet",
                  "delkildeId": null,
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000001",
                  "count": 3
                }
              ]
            }
            """).GetFiltersAsync();

        Assert.Empty(Assert.Single(filters.Datasamlinger).Categories);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenTheAnswerCarriesFilters_ThenEveryWireNameIsRead()
    {
        // The capture answers "filtere" empty, so nothing else reads FilterFacet: a name Munin
        // renames would land nowhere with nothing going red. Inline rather than in filters.json,
        // which is a capture and must not carry a row the API does not send. (Fhi.Metadata-0ecep)
        var filters = await WithJson("""
            {
              "filtere": [
                {
                  "id": "6f1d4a5c-0000-4000-8000-000000000301",
                  "name": "Rot",
                  "parentId": null,
                  "count": 7
                },
                {
                  "id": "6f1d4a5c-0000-4000-8000-000000000302",
                  "name": "Barn",
                  "parentId": "6f1d4a5c-0000-4000-8000-000000000301",
                  "count": 3
                }
              ]
            }
            """).GetFiltersAsync();

        Assert.Equal(2, filters.Filters.Count);

        var root = filters.Filters[0];
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000301"), root.Id);
        Assert.Equal("Rot", root.Name);
        Assert.Null(root.ParentId);
        Assert.Equal(7, root.Count);

        var nested = filters.Filters[1];
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000302"), nested.Id);
        Assert.Equal("Barn", nested.Name);
        Assert.Equal(root.Id, nested.ParentId);
        Assert.Equal(3, nested.Count);
    }

    // Inline because the capture answers both collections empty, and a hand-written row in it would
    // pin a payload the API does not send. One payload for every test below, so they cannot
    // disagree about the shape. (Fhi.Metadata-0ecep)
    private const string VariabelgruppeSurfaces = """
        {
          "variabelgrupper": [
            {
              "id": "6f1d4a5c-0000-4000-8000-000000000201",
              "name": "Bakgrunn",
              "parentId": null,
              "count": 12,
              "filter": "1",
              "global": true,
              "owners": [
                {
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000001",
                  "delkildeId": "6f1d4a5c-0000-4000-8000-000000000011",
                  "datasamlingId": "6f1d4a5c-0000-4000-8000-000000000101"
                }
              ]
            },
            {
              "id": "6f1d4a5c-0000-4000-8000-000000000202",
              "name": "Utdanning",
              "parentId": "6f1d4a5c-0000-4000-8000-000000000201",
              "count": 3,
              "global": false,
              "owners": [
                {
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000001",
                  "delkildeId": null,
                  "datasamlingId": "6f1d4a5c-0000-4000-8000-000000000102"
                }
              ]
            },
            {
              "id": "6f1d4a5c-0000-4000-8000-000000000203",
              "name": "Stamme uten egne variabler",
              "parentId": null,
              "count": 0,
              "filter": "2",
              "global": false,
              "owners": [
                {
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000002",
                  "delkildeId": null,
                  "datasamlingId": null
                }
              ]
            },
            {
              "id": "6f1d4a5c-0000-4000-8000-000000000204",
              "name": "Tilbudt under stammen",
              "parentId": "6f1d4a5c-0000-4000-8000-000000000203",
              "count": 7,
              "filter": null,
              "global": false,
              "owners": [
                {
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000002",
                  "delkildeId": "6f1d4a5c-0000-4000-8000-000000000012",
                  "datasamlingId": null
                }
              ]
            }
          ],
          "hierarkiVariabelgrupper": [
            {
              "id": "6f1d4a5c-0000-4000-8000-000000000201",
              "name": "Bakgrunn",
              "parentId": null,
              "count": 12,
              "filter": "1",
              "global": true,
              "owners": [
                {
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000001",
                  "delkildeId": "6f1d4a5c-0000-4000-8000-000000000011",
                  "datasamlingId": "6f1d4a5c-0000-4000-8000-000000000101"
                }
              ]
            },
            {
              "id": "6f1d4a5c-0000-4000-8000-000000000202",
              "name": "Utdanning",
              "parentId": "6f1d4a5c-0000-4000-8000-000000000201",
              "count": 3,
              "global": false,
              "owners": [
                {
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000001",
                  "delkildeId": null,
                  "datasamlingId": "6f1d4a5c-0000-4000-8000-000000000102"
                }
              ]
            },
            {
              "id": "6f1d4a5c-0000-4000-8000-000000000203",
              "name": "Stamme uten egne variabler",
              "parentId": null,
              "count": 0,
              "filter": "2",
              "global": false,
              "owners": [
                {
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000002",
                  "delkildeId": null,
                  "datasamlingId": null
                }
              ]
            },
            {
              "id": "6f1d4a5c-0000-4000-8000-000000000204",
              "name": "Tilbudt under stammen",
              "parentId": "6f1d4a5c-0000-4000-8000-000000000203",
              "count": 7,
              "filter": null,
              "global": false,
              "owners": [
                {
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000002",
                  "delkildeId": "6f1d4a5c-0000-4000-8000-000000000012",
                  "datasamlingId": null
                }
              ]
            },
            {
              "id": "6f1d4a5c-0000-4000-8000-000000000205",
              "name": "Kun i treet",
              "parentId": null,
              "count": 5,
              "filter": "2",
              "global": false,
              "owners": [
                {
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000002",
                  "delkildeId": "6f1d4a5c-0000-4000-8000-000000000012",
                  "datasamlingId": "6f1d4a5c-0000-4000-8000-000000000103"
                }
              ]
            }
          ]
        }
        """;

    private static Task<FilterOptions> VariabelgruppeSurfacesAsync() =>
        WithJson(VariabelgruppeSurfaces).GetFiltersAsync();

    [Fact]
    public async Task GetFiltersAsync_WhenTheAnswerCarriesVariabelgrupper_ThenEveryWireNameIsRead()
    {
        // Both collections answer empty in every environment probed so far, so the capture pins
        // none of these names and a renamed one would land nowhere with nothing going red — the
        // gap Fhi.Metadata-0ecep opened for the four names this facet had, now that it has seven.
        var filters = await VariabelgruppeSurfacesAsync();

        Assert.Equal(4, filters.Variabelgrupper.Count);
        Assert.Equal(5, filters.HierarchyVariabelgrupper.Count);

        var root = filters.Variabelgrupper[0];
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000201"), root.Id);
        Assert.Equal("Bakgrunn", root.Name);
        Assert.Null(root.ParentId);
        Assert.Equal(12, root.Count);
        Assert.Equal("1", root.Filter);
        Assert.True(root.Global);

        var placement = Assert.Single(root.Owners);
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000001"), placement.KildeId);
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000011"), placement.DelkildeId);
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000101"), placement.DatasamlingId);

        // The parent the caller rebuilds the group tree from, and the one row the tree has and the
        // standalone facet does not — read from the second collection with the same names.
        Assert.Equal(root.Id, filters.Variabelgrupper[1].ParentId);
        Assert.Equal("Kun i treet", filters.HierarchyVariabelgrupper[4].Name);
        Assert.Equal(5, filters.HierarchyVariabelgrupper[4].Count);
        Assert.False(filters.HierarchyVariabelgrupper[4].Global);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenAGroupCarriesOwners_ThenTheyAreReadApartFromItsParentId()
    {
        // ParentId is another GROUP and never the catalogue owner, so one property cannot answer
        // both: a group with no parent still hangs under a kilde, and a child hangs under a
        // different kilde from the one its parent's id could be mistaken for.
        var filters = await VariabelgruppeSurfacesAsync();

        var root = filters.Variabelgrupper[0];
        Assert.Null(root.ParentId);
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000001"), Assert.Single(root.Owners).KildeId);

        var child = filters.Variabelgrupper[3];
        var parentId = new Guid("6f1d4a5c-0000-4000-8000-000000000203");
        Assert.Equal(parentId, child.ParentId);
        Assert.NotEqual(parentId, Assert.Single(child.Owners).KildeId);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenAPlacementStopsAboveADatasamling_ThenTheShallowerShapesAreRead()
    {
        // The three shallower shapes a placement comes in — the full one is pinned above — all of
        // which a tree has to draw. A null is a level the placement does not reach rather than
        // missing data, and a sentinel id would hang the group off a folder that does not exist.
        var filters = await VariabelgruppeSurfacesAsync();

        var straightOffItsKilde = Assert.Single(filters.Variabelgrupper[1].Owners);
        Assert.Null(straightOffItsKilde.DelkildeId);
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000102"), straightOffItsKilde.DatasamlingId);

        var kildeOnly = Assert.Single(filters.Variabelgrupper[2].Owners);
        Assert.Null(kildeOnly.DelkildeId);
        Assert.Null(kildeOnly.DatasamlingId);
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000002"), kildeOnly.KildeId);

        var delkildeWithNoDatasamling = Assert.Single(filters.Variabelgrupper[3].Owners);
        Assert.Equal(new Guid("6f1d4a5c-0000-4000-8000-000000000012"), delkildeWithNoDatasamling.DelkildeId);
        Assert.Null(delkildeWithNoDatasamling.DatasamlingId);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenAGroupIsOptedOut_ThenItSurvivesTheReadAndIsNoStandaloneOption()
    {
        // The contract keeps every "2" group, because the tree draws them, and the boundary is the
        // property rather than which collection a row arrived in. (Fhi.Metadata-fbe3w)
        var filters = await VariabelgruppeSurfacesAsync();

        var treeOnly = filters.HierarchyVariabelgrupper.Single(g => g.Name == "Kun i treet");
        Assert.Equal("2", treeOnly.Filter);
        Assert.False(treeOnly.IsStandaloneFacetOption);
        Assert.DoesNotContain(filters.Variabelgrupper, g => g.Id == treeOnly.Id);

        // The one way an opted-out group reaches the standalone list: as the trunk an offered
        // descendant nests under, still carrying "2". A caller testing membership rather than the
        // property would draw it a checkbox; one dropping it would strand the child below it.
        var trunk = filters.Variabelgrupper[2];
        Assert.Equal("2", trunk.Filter);
        Assert.False(trunk.IsStandaloneFacetOption);
        Assert.Equal(trunk.Id, filters.Variabelgrupper[3].ParentId);
        Assert.True(filters.Variabelgrupper[3].IsStandaloneFacetOption);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenAGroupHasNoFilterValue_ThenItIsNullRatherThanTheOptOut()
    {
        // Three states, not two: "1", "2" and unset — the majority case, which means "no opinion"
        // and not "no". A bool or an enum here would collapse the third into one of the others and
        // withhold every unset group from the facet. Absent and explicitly null are both unset.
        var filters = await VariabelgruppeSurfacesAsync();

        var keyAbsent = filters.Variabelgrupper[1];
        Assert.Null(keyAbsent.Filter);
        Assert.True(keyAbsent.IsStandaloneFacetOption);

        var explicitlyNull = filters.Variabelgrupper[3];
        Assert.Null(explicitlyNull.Filter);
        Assert.True(explicitlyNull.IsStandaloneFacetOption);

        Assert.Equal("1", filters.Variabelgrupper[0].Filter);
        Assert.True(filters.Variabelgrupper[0].IsStandaloneFacetOption);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenTheVariabelgruppeCollectionsArriveAsExplicitNulls_ThenTheyAreReadAsEmpty()
    {
        // Both collections and the placements inside a row, on the terms every other collection on
        // every contract is read: an explicit null is nothing here, not a broken answer, and the
        // panel draws the facet it still has.
        var filters = await WithJson("""
            {
              "variabelgrupper": [
                {
                  "id": "6f1d4a5c-0000-4000-8000-000000000201",
                  "name": "Bakgrunn",
                  "count": 12,
                  "owners": null
                }
              ],
              "hierarkiVariabelgrupper": null
            }
            """).GetFiltersAsync();

        Assert.Empty(filters.HierarchyVariabelgrupper);
        Assert.Empty(Assert.Single(filters.Variabelgrupper).Owners);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenAnOlderApiSendsNoTreeKey_ThenTheTreeIsReadAsEmpty()
    {
        // An API from before Fhi.Metadata-aui6t omits the tree, and no capture does, so this is the
        // only place an absent tree is shown to read as empty rather than null.
        var filters = await WithJson("""{ "variabelgrupper": [] }""").GetFiltersAsync();

        Assert.Empty(filters.HierarchyVariabelgrupper);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenAKodeverkNameIsUnresolved_ThenTheRowIsReadWithANullName()
    {
        // navn is nullable because fhi.kodeverk can be unreachable, and no row in filters.json is
        // nameless since the re-capture, so only this says the null parses. The facet panel's OID
        // fallback for one is covered beside its sibling facets in VariableSearchTest.
        var filters = await WithJson("""
            {
              "administrativtKodeverk": [
                { "oid": "8485", "navn": null, "count": 2 },
                { "oid": "3101", "navn": "Kjønn", "count": 7 }
              ]
            }
            """).GetFiltersAsync();

        var unresolved = filters.AdministrativtKodeverk[0];
        Assert.Equal("8485", unresolved.Oid);
        Assert.Null(unresolved.Name);
        Assert.Equal(2, unresolved.Count);

        Assert.Equal("Kjønn", filters.AdministrativtKodeverk[1].Name);
    }

    // ------------------------------------------------- explicit nulls where a collection is due

    [Fact]
    public async Task GetVariableAsync_WhenACollectionArrivesAsAnExplicitNull_ThenItIsReadAsEmpty()
    {
        // The failure this closes: every collection on every contract is declared non-nullable
        // with an initialiser, and that initialiser only survives a key ABSENT from the payload.
        // An explicit null is written straight over it, and the first read of the result throws
        // while rendering — past the try/catch around the fetch, which on a Blazor Server host
        // takes the circuit and the page it is mounted in down.
        //
        // additionalProperties is the key the API has actually been seen doing it on, twice. The
        // three beside it are here because nothing marks them as incapable of it, and because the
        // point of handling this on the serialiser rather than at a read site is that it covers
        // the keys nobody has read yet.
        var detail = await WithJson("""
            {
              "id": "6f1d4a5c-0000-4000-8000-000000000002",
              "code": "V_ALS.F1.ALSFRSR1TALE",
              "additionalProperties": null,
              "propertyMetadata": null,
              "versjoner": null,
              "statistikker": [
                { "code": "ALSFRSR1Tale", "additionalProperties": null }
              ]
            }
            """).GetVariableAsync(Guid.NewGuid());

        Assert.NotNull(detail);
        Assert.Empty(detail.AdditionalProperties);
        Assert.Empty(detail.PropertyMetadata);
        Assert.Empty(detail.Versions);
        Assert.Empty(detail.Statistics[0].AdditionalProperties);
    }

    [Fact]
    public async Task SearchVariablesAsync_WhenTheItemsArriveAsAnExplicitNull_ThenThePageIsEmptyRatherThanBroken()
    {
        // The same rule one level up: a page is a collection too, and the count beside it is still
        // read. Nothing is inferred from the null except that there is nothing in it.
        var page = await WithJson("""
            { "items": null, "totalCount": 0, "page": 1, "pageSize": 25, "totalPages": 0 }
            """).SearchVariablesAsync(null);

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
    }

    [Fact]
    public async Task GetFiltersAsync_WhenADatasamlingsCategoriesArriveAsAnExplicitNull_ThenTheyAreReadAsEmpty()
    {
        // The same rule on a facet row, where a caller reads Categories per row in a loop with no
        // obvious place for a null check. Nothing about this list is special — what keeps every
        // contract collection in a shape the converter matches is NullAsEmptyCollectionsTest.
        var filters = await WithJson("""
            {
              "datasamlinger": [
                {
                  "id": "6f1d4a5c-0000-4000-8000-000000000104",
                  "name": "Med eksplisitt null",
                  "delkildeId": null,
                  "kildeId": "6f1d4a5c-0000-4000-8000-000000000001",
                  "count": 2,
                  "categories": null
                }
              ]
            }
            """).GetFiltersAsync();

        Assert.Empty(Assert.Single(filters.Datasamlinger).Categories);
    }

    [Fact]
    public void Json_WhenAContractIsWrittenBack_ThenItsCollectionsAreStillArraysAndObjects()
    {
        // The converter has a write half, and the way to get it wrong is to hand the value back to
        // the serialiser as the interface it was just resolved for — which resolves the same
        // converter again and recurses until the stack ends. That much ShapeDrift would already
        // catch: it serialises every deserialised contract with these same options, on eight
        // fixtures, in every CI run, so the recursion would take those down rather than wait for a
        // future caller.
        //
        // What it would not catch is what this pins: ShapeDrift only diffs our output against the
        // live body, so a write half that emitted the right kinds with the wrong keys, or a
        // dictionary written as an array, reads as drift in the API rather than as a bug here. This
        // says what the bytes are.
        var detail = new VariableDetail
        {
            Code = "V_ALS.F1.ALSFRSR1TALE",
            AdditionalProperties = new Dictionary<string, string?> { ["Kommentar"] = "noe" },
            Statistics = [new Statistic { Code = "ALSFRSR1Tale" }]
        };

        var json = JsonSerializer.Serialize(detail, MuninExplorerClient.Json);

        Assert.Contains("\"additionalProperties\":{\"Kommentar\":\"noe\"}", json);
        Assert.Contains("\"statistikker\":[{", json);

        var read = JsonSerializer.Deserialize<VariableDetail>(json, MuninExplorerClient.Json)!;

        Assert.Equal("noe", read.AdditionalProperties["Kommentar"]);
        Assert.Equal("ALSFRSR1Tale", read.Statistics[0].Code);
    }

    [Fact]
    public async Task GetKildeAsync_WhenMuninSendsAnExplicitNullTimestamp_ThenTheKildeStillReads()
    {
        // Munin declares these columns nullable and sends explicit nulls for dates elsewhere —
        // kodeverk codes do it for gyldigFra. On a non-nullable property that throws inside
        // ReadFromJsonAsync, and the caller loses the whole kilde rather than one field.
        var kilde = await WithJson("""
            {"id":"8ec4c2c4-662d-47a5-a946-f1086a014070","code":"K_ALS","navn":"Als registeret",
             "opprettet":null,"sistOppdatert":null}
            """).GetKildeAsync(Guid.NewGuid());

        Assert.NotNull(kilde);
        Assert.Equal("K_ALS", kilde.Code);
        Assert.Null(kilde.LastUpdated);
        Assert.Null(kilde.Created);
    }

    /// <summary>A property of the shape these carried before Fhi.Metadata-se0by.</summary>
    private sealed record NonNullableTimestamp
    {
        [JsonPropertyName("sistOppdatert")] public DateTimeOffset LastUpdated { get; init; }
    }

    [Fact]
    public void Deserialize_WhenAnExplicitNullMeetsANonNullableDate_ThenItThrowsRatherThanDefaulting()
    {
        // The mechanism, demonstrated once: System.Text.Json refuses a null for a value type, and
        // the refusal is an exception out of the whole read rather than a default in one field.
        // What it does NOT do is pin the contracts — that is the sweep below. (Fhi.Metadata-se0by)
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<NonNullableTimestamp>(
            """{"sistOppdatert":null}""", MuninExplorerClient.Json));
    }

    [Fact]
    public void Deserialize_WhenMuninSendsAnExplicitNull_ThenEveryContractTimestampReadsItAsAbsent()
    {
        // The sweep, in the shape NullAsEmptyCollectionsTest uses for collections and for its
        // reason: a spot check leaves the next property added in the position all of these were in.
        // A read-back loop sat here too and could only ever agree — null into Nullable<T> with no
        // converter is null — while breaking the day a contract gains a required member. The real
        // read is GetKildeAsync_WhenMuninSendsAnExplicitNullTimestamp above.
        var offenders = TimestampProperties()
            .Where(p => Nullable.GetUnderlyingType(p.PropertyType) is null)
            .Select(p => $"{p.DeclaringType!.Name}.{p.Name}")
            .ToList();

        Assert.Equal([], offenders);

    }

    /// <summary>Every date property on every type this package deserialises.</summary>
    /// <remarks>
    /// Two arms, because neither alone is what "deserialised" means. The attribute reaches the
    /// client's own internal response bodies and any sub-namespace; the namespace reaches a property
    /// that binds by the camelCase policy without carrying one, which the attribute arm cannot see.
    /// <c>DateTime</c> is swept beside <c>DateTimeOffset</c> because it refuses a null identically.
    /// </remarks>
    private static IReadOnlyList<PropertyInfo> TimestampProperties() =>
        [.. typeof(IMuninExplorerClient).Assembly
            .GetTypes()
            .Where(type => !typeof(Exception).IsAssignableFrom(type))
            .SelectMany(type => type.GetProperties(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            .Where(property => property.GetMethod is not null && IsDate(property.PropertyType)
                               && (property.GetCustomAttribute<JsonPropertyNameAttribute>() is not null
                                   || property.DeclaringType!.Namespace
                                       == typeof(IMuninExplorerClient).Namespace))];

    private static bool IsDate(Type type) =>
        (Nullable.GetUnderlyingType(type) ?? type) is var bare
        && (bare == typeof(DateTimeOffset) || bare == typeof(DateTime)
            || bare == typeof(DateOnly) || bare == typeof(TimeOnly));
}
