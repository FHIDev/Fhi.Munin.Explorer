using System.Text.Json;
using System.Text.Json.Serialization;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// Every field the API sends has somewhere to land.
/// </summary>
/// <remarks>
/// Deserialising normally ignores a property the contract does not know about, so a field added in
/// Munin — or one missed when these records were written — disappears silently. Reading the same
/// captured responses with unmapped members disallowed turns that into a failing test. The
/// exception message names the offending property, which is the fix.
/// <para>
/// Re-capture the files under <c>Testdata/</c> from the live API when Munin's explorer changes;
/// this test is what tells you the contracts have to change too.
/// </para>
/// <para>
/// What it cannot tell you is whether those captures are still what the API serves — they are a
/// snapshot, and the API is in another repository. <see cref="ContractDriftTest"/> is the nightly
/// half that asks the live API the same question.
/// </para>
/// </remarks>
public class ContractCoverageTest
{
    private static readonly JsonSerializerOptions Strict = new(MuninExplorerClient.Json)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private static void Covers<T>(string fixture) =>
        Assert.NotNull(JsonSerializer.Deserialize<T>(TestData.Read(fixture), Strict));

    [Fact]
    public void VariableSearch_WhenReadFromARealResponse_ThenEveryFieldIsCovered() =>
        Covers<Page<VariableSummary>>("variables.json");

    [Fact]
    public void VariableRows_WhenReadFromTheDocumentedResponse_ThenEveryFieldIsCovered()
    {
        // Inline: GET variables/rows answers only behind "Lagre alle", and its shape is PR 2's
        // ExplorerVariabelRaderResult (Fhi.Metadata-d07al.1).
        var rows = JsonSerializer.Deserialize<VariableRowSet>(
            """
            {
              "rader": [
                { "variabelId": "bc8a6515-af36-44d0-aa10-b498813327b4", "datasamlingId": "0c027ce6-2994-45bf-99ec-facad3d1703e" },
                { "variabelId": "83ced574-6d32-447e-ad65-c54c63327476", "datasamlingId": null }
              ],
              "tooMany": false,
              "maxRader": 2000
            }
            """,
            Strict);

        Assert.Equal(2, rows!.Rows.Count);
        Assert.Null(rows.Rows[1].DatasamlingId);
    }

    [Fact]
    public void DetailFromADatasamling_WhenEachDatasamlingCarriesItsPeriod_ThenItIsCovered()
    {
        // Inline for the open end: the capture's one alleDatasamlinger entry has both dataFrom and dataTo.
        var detail = JsonSerializer.Deserialize<VariableDetail>(
            """
            {
              "alleDatasamlinger": [
                {
                  "id": "0c027ce6-2994-45bf-99ec-facad3d1703e",
                  "name": "Lungekreft",
                  "validFrom": "2020-01-01T00:00:00",
                  "validTo": null,
                  "dataFrom": "2002-01-01T00:00:00",
                  "dataTo": null
                }
              ]
            }
            """,
            Strict);

        Assert.Equal(2002, detail!.AllDatasamlinger.Single().DataFrom?.Year);
    }

    [Fact]
    public void UnresolvedListItem_WhenTheApiOffersItsCandidates_ThenEveryFieldIsCovered()
    {
        // An item saved before items named a datasamling, whose variable has several; the capture holds none.
        var item = JsonSerializer.Deserialize<VariableListItem>(
            """
            {
              "variabelId": "bc8a6515-af36-44d0-aa10-b498813327b4",
              "itemId": "5d0e2b71-94c3-4a8f-b1e6-7c2f9a3d4e15",
              "datasamlingId": null,
              "datasamlingCode": null,
              "candidateDatasamlinger": [
                { "id": "0c027ce6-2994-45bf-99ec-facad3d1703e", "name": "Lungekreft" },
                { "id": "4411873c-0367-4334-a7cf-8e763c8e3490", "name": "Livmorhals" }
              ]
            }
            """,
            Strict);

        Assert.Equal(["Lungekreft", "Livmorhals"], item!.CandidateDatasamlinger.Select(c => c.Name));
    }

    [Fact]
    public void Filters_WhenReadFromARealResponse_ThenEveryFieldIsCovered() =>
        Covers<FilterOptions>("filters.json");

    [Fact]
    public void VariabelgruppeSurfaces_WhenReadFromTheDocumentedResponse_ThenEveryFieldIsCovered() =>
        // Inline rather than from a fixture: both collections answer empty in every environment
        // probed so far, so a field added to the facet lands nowhere in filters.json — and a row
        // written into that capture would pin a payload the API does not send. (Fhi.Metadata-0ecep)
        Assert.NotNull(JsonSerializer.Deserialize<FilterOptions>(
            """
            {
              "variabelgrupper": [
                {
                  "id": "8e4507de-d725-4471-aeb9-97999cf411ce",
                  "name": "Gruppe tilbudt",
                  "parentId": null,
                  "count": 1,
                  "filter": "1",
                  "global": false,
                  "owners": [
                    {
                      "kildeId": "c368f9fb-2fbc-43c2-b0ba-c6db2b1d2f68",
                      "delkildeId": null,
                      "datasamlingId": "25acaea1-6ba9-4417-b514-e014e4b53011",
                      "count": 1
                    }
                  ]
                }
              ],
              "hierarkiVariabelgrupper": [
                {
                  "id": "09489d56-c805-420f-898b-211a335724b8",
                  "name": "Gruppe opt-out",
                  "parentId": null,
                  "count": 1,
                  "filter": "2",
                  "global": false,
                  "owners": [
                    {
                      "kildeId": "c368f9fb-2fbc-43c2-b0ba-c6db2b1d2f68",
                      "delkildeId": "c1cc6266-ac04-4e7c-8b33-427dbb9d6871",
                      "datasamlingId": "f9262831-e1a9-405f-8599-0d0eb6e9b8ed",
                      "count": 1
                    }
                  ]
                }
              ],
              "totalCount": 3
            }
            """,
            Strict));

    [Fact]
    public void PropertyMetadata_WhenTheApiNamesTheSectionsOwnOrder_ThenItIsCovered()
    {
        // Inline for the reason the facet above is: runa has the placements but not yet the build
        // that serialises groupSortOrder, so every capture under Testdata/ predates the field and a
        // row written into one would pin a payload the API does not send. (Fhi.Metadata-35w0p.19)
        var entry = JsonSerializer.Deserialize<PropertyMetadataEntry>(
            """
            {
              "key": "Beskrivelse",
              "displayNameTranslations": { "no": "Beskrivelse" },
              "groupTranslations": { "no": "Om registeret" },
              "groupKey": "om-registeret",
              "groupSortOrder": 1000,
              "sortOrder": 1001,
              "type": "Text",
              "optionsJson": "[]",
              "options": []
            }
            """,
            Strict);

        Assert.Equal(1000, entry!.GroupSortOrder);
    }

    /// <summary>A detail payload carrying nothing but the collection this pins.</summary>
    /// <remarks>
    /// Wrapped in the containing object rather than read as a bare array, so <c>sections</c> itself
    /// is pinned as well as the four names inside a row.
    /// </remarks>
    private const string SectionsPayload =
        """
        {
          "sections": [
            {
              "groupKey": "innhold",
              "groupTranslations": { "no": "Innhold", "en": "Content" },
              "groupSortOrder": 2000,
              "isBuiltIn": false
            },
            {
              "groupKey": "datasamlinger",
              "groupTranslations": { "no": "Datasamlinger", "en": "Data collections" },
              "groupSortOrder": 3000,
              "isBuiltIn": true
            }
          ]
        }
        """;

    [Fact]
    public void Sections_WhenTheApiOrdersThePagesSections_ThenEveryWireNameIsCovered()
    {
        // Inline for the reason above: the sections collection reached Munin after every capture
        // under Testdata/ was taken, so the strict read of those captures cannot see this field at
        // all. Worth pinning rather than trusting to the record's own names, because three of the
        // four wire names inside a row are spelled "group…" and the C# ones are not.
        // (Fhi.Metadata-35w0p.22)
        var kilde = JsonSerializer.Deserialize<KildeDetail>(SectionsPayload, Strict);

        Assert.NotNull(kilde);

        var sections = kilde.Sections;

        Assert.Equal(["innhold", "datasamlinger"], sections.Select(section => section.Key));
        Assert.Equal([2000, 3000], sections.Select(section => section.SortOrder));
        Assert.Equal([false, true], sections.Select(section => section.IsBuiltIn));
        Assert.Equal("Content", sections[0].Translations["en"]);
    }

    [Fact]
    public void Sections_WhenTheOtherTwoDetailEndpointsSendThem_ThenTheyArriveThereToo()
    {
        // All three endpoints carry the collection, so all three can lose it to one mistyped
        // property name — and each fails alone, since each spells the name in its own record.
        Assert.Equal(2, JsonSerializer.Deserialize<DatasamlingDetail>(SectionsPayload, Strict)!.Sections.Count);
        Assert.Equal(2, JsonSerializer.Deserialize<VariableDetail>(SectionsPayload, Strict)!.Sections.Count);
    }

    [Fact]
    public void KildeList_WhenReadFromARealResponse_ThenEveryFieldIsCovered() =>
        Covers<IReadOnlyList<KildeSummary>>("kilder.json");

    [Fact]
    public void KildeDetail_WhenReadFromARealResponse_ThenEveryFieldIsCovered() =>
        Covers<KildeDetail>("kilde.json");

    [Fact]
    public void KildeDetailWithDelkilder_WhenReadFromARealResponse_ThenEveryFieldIsCovered() =>
        // Most kilder have no delkilder at all, so the nested branch of the contract would
        // otherwise never be exercised. This one is a study series with one delkilde per wave.
        Covers<KildeDetail>("kilde-med-delkilder.json");

    [Fact]
    public void KildeHierarchy_WhenReadFromARealResponse_ThenEveryFieldIsCovered() =>
        Covers<KildeHierarchy>("hierarchy.json");

    [Fact]
    public void DatasamlingDetail_WhenReadFromARealResponse_ThenEveryFieldIsCovered() =>
        Covers<DatasamlingDetail>("datasamling.json");

    [Fact]
    public void DatasamlingDetail_WhenTheCaptureIsRoundTripped_ThenSistOppdatertKildesystemComesBackAsItWasSent()
    {
        // The strict read above passes for a field sent as null too, and would pass after a rename
        // that left both sides nullable. Round-tripping the captured value pins the wire name offline,
        // and that DateOnly writes back no time the API never sent.
        const string field = "sistOppdatertKildesystem";
        var captured = JsonDocument.Parse(TestData.Read("datasamling.json")).RootElement.GetProperty(field);

        Assert.Equal(JsonValueKind.String, captured.ValueKind);

        var datasamling = JsonSerializer.Deserialize<DatasamlingDetail>(TestData.Read("datasamling.json"), MuninExplorerClient.Json);
        var written = JsonDocument.Parse(JsonSerializer.Serialize(datasamling, MuninExplorerClient.Json))
            .RootElement.GetProperty(field);

        Assert.Equal(captured.GetString(), written.GetString());
    }

    [Fact]
    public void DatasamlingDetail_WhenTheCaptureIsRoundTripped_ThenOwnKildePropertiesComesBackAsItWasSent()
    {
        // The read ignores case, so only the written name pins the wire spelling.
        const string field = "ownKildeProperties";
        var captured = JsonDocument.Parse(TestData.Read("datasamling.json")).RootElement.GetProperty(field);

        var datasamling = JsonSerializer.Deserialize<DatasamlingDetail>(TestData.Read("datasamling.json"), MuninExplorerClient.Json);
        var written = JsonDocument.Parse(JsonSerializer.Serialize(datasamling, MuninExplorerClient.Json))
            .RootElement.GetProperty(field);

        Assert.Equal(captured.GetProperty("Hjemmeside").GetString(),
                     written.GetProperty("Hjemmeside").GetString());
    }

    [Fact]
    public void VariableDetail_WhenReadFromARealResponse_ThenEveryFieldIsCovered() =>
        Covers<VariableDetail>("variable.json");

    [Fact]
    public void VariableDetail_WhenTheCaptureIsRoundTripped_ThenHasUndertryktStatistikkComesBackAsItWasSent()
    {
        // The strict read above would pass with the field gone from the capture, and a renamed
        // property would still deserialise to the default false; the round trip pins both.
        const string field = "hasUndertryktStatistikk";
        var captured = JsonDocument.Parse(TestData.Read("variable.json")).RootElement.GetProperty(field);

        var variable = JsonSerializer.Deserialize<VariableDetail>(TestData.Read("variable.json"), MuninExplorerClient.Json);
        var written = JsonDocument.Parse(JsonSerializer.Serialize(variable, MuninExplorerClient.Json))
            .RootElement.GetProperty(field);

        Assert.Equal(captured.GetBoolean(), written.GetBoolean());
    }

    [Fact]
    public void VariableDetail_WhenTheApiNamesTheDelkilde_ThenBothFieldsAreCovered()
    {
        // Inline: variable.json predates Munin's delkildeId/delkildeName (Fhi.Metadata-gsf16), and
        // is still what an older API sends — so the capture also pins that both default to null.
        var named = JsonSerializer.Deserialize<VariableDetail>(
            """{ "delkildeId": "c1cc6266-ac04-4e7c-8b33-427dbb9d6871", "delkildeName": "Utlevering" }""", Strict)!;
        var older = JsonSerializer.Deserialize<VariableDetail>(TestData.Read("variable.json"), Strict)!;

        Assert.Equal(Guid.Parse("c1cc6266-ac04-4e7c-8b33-427dbb9d6871"), named.DelkildeId);
        Assert.Equal("Utlevering", named.DelkildeName);
        Assert.Null(older.DelkildeId);
        Assert.Null(older.DelkildeName);
    }

    [Fact]
    public void Timeline_WhenReadFromARealResponse_ThenEveryFieldIsCovered() =>
        Covers<IReadOnlyList<VariableVersion>>("timeline.json");

    [Fact]
    public void ConditionFields_WhenReadFromARealResponse_ThenEveryFieldIsCovered() =>
        Covers<IReadOnlyList<ConditionField>>("vilkar.json");

    [Fact]
    public void MyLists_WhenReadFromTheDocumentedResponse_ThenEveryFieldIsCovered() =>
        // Weaker evidence than the fixtures above it, and worth saying so. Every my/lists endpoint
        // is authenticated, so this payload could not be captured from the anonymous test API the
        // others came from — it is written from the API's own MyListDto, and the nightly
        // ContractDriftTest cannot reach these endpoints either, since checking them live would
        // mean holding an explorer session and creating and deleting real lists on a running
        // server. So what this pins is that VariableList reads the shape Munin's controller
        // declares, not that Munin still declares it. When the my/lists contract changes, this is
        // a file somebody has to remember to update rather than a build that notices.
        Covers<IReadOnlyList<VariableList>>("my-lists.json");

    [Fact]
    public void ImportedList_WhenReadFromTheDocumentedResponse_ThenEveryFieldIsCovered()
    {
        // Inline, not in my-lists.json: that file stays the captured response; the axe stub marks its second list imported in memory.
        // From Munin's MyListDto and MyListImportReportDto (Munin #7403); importSkippedCount and the skipped rows' codes
        // are Fhi.Metadata-9huq2.40's, not on Munin's main yet.
        var list = JsonSerializer.Deserialize<VariableList>(
            """
            {"id":"1f9d0b7e-3c14-4a2f-8f0b-2b6a4f1c9d31","name":"Fra helsedata","createdAt":"2026-11-10T08:00:00+00:00",
             "updatedAt":"2026-11-10T08:00:00+00:00","variableCount":4,"importedFrom":"helsedata-legacy",
             "importNotFoundCount":2,"importSkippedCount":1,"importReportDismissed":true}
            """, Strict)!;
        var report = JsonSerializer.Deserialize<ListImportReport>(
            """
            {"importedFrom":"helsedata-legacy","importedAt":"2026-11-10T08:00:00+00:00","dismissed":true,
             "notFound":[{"entryId":"5b1e7a2c-9d40-4f3e-8a61-0c2d9e7f4b18","index":0,"status":"ambiguous","variableCode":"V_X",
                          "dataCollectionCode":"DS","notes":"n","desiredDataFreeText":"d","skipped":null}],
             "skipped":[{"itemId":"5b1e7a2c-9d40-4f3e-8a61-0c2d9e7f4b18","variabelId":"1f9d0b7e-3c14-4a2f-8f0b-2b6a4f1c9d31",
                         "variableCode":"V_Y","dataCollectionCode":null,"fields":["notes","desiredData"]}]}
            """, Strict)!;

        Assert.Equal((2, 1), (list.ImportNotFoundCount, list.ImportSkippedCount));
        Assert.Equal(("helsedata-legacy", true), (list.ImportedFrom, list.ImportReportDismissed));
        Assert.Equal(("helsedata-legacy", true), (report.ImportedFrom, report.Dismissed));
        var notFound = Assert.Single(report.NotFound);
        Assert.Equal(("n", "d"), (notFound.Notes, notFound.DesiredDataFreeText));
        Assert.Empty(notFound.Skipped);
        Assert.Equal(2, Assert.Single(report.Skipped).Fields.Count);
    }

    [Fact]
    public void ImportedList_WhenTheApiPredatesTheSkippedCount_ThenItReadsAsUnknownRatherThanNone()
    {
        // 0 would mean "nothing left off", and the view would then never read the report that says otherwise.
        var list = JsonSerializer.Deserialize<VariableList>(
            """{"id":"1f9d0b7e-3c14-4a2f-8f0b-2b6a4f1c9d31","name":"L","importedFrom":"helsedata-legacy"}""", Strict)!;

        Assert.Null(list.ImportSkippedCount);
    }

    [Fact]
    public void DeserializeMyList_WhenTheApiSaysWhatTheListHoldsByKilde_ThenTheEndedFieldsAndKildeCodesAreRead()
    {
        // From Munin's MyListDto after Fhi.Metadata-9huq2.62 (Munin #7740); a strict read fails on a field left unmapped.
        var list = JsonSerializer.Deserialize<VariableList>(
            """
            {"id":"1f9d0b7e-3c14-4a2f-8f0b-2b6a4f1c9d31","name":"L","variableCount":3,
             "hasEndedVariables":true,"endedVariableCount":2,"kildeCodes":["K_ITDAR","K_ITMFR"]}
            """, Strict)!;

        Assert.Equal((true, 2), (list.HasEndedVariables, list.EndedVariableCount));
        Assert.Equal(["K_ITDAR", "K_ITMFR"], list.KildeCodes);
    }

    [Fact]
    public void DeserializeMyList_WhenMuninCouldNotReadTheKilder_ThenTheEndedFieldsStandAndKildeCodesIsEmpty()
    {
        // The shape Munin sends when only the kilde codes failed: each key is read on its own, not from its neighbours.
        var list = JsonSerializer.Deserialize<VariableList>(
            """
            {"id":"1f9d0b7e-3c14-4a2f-8f0b-2b6a4f1c9d31","name":"L","variableCount":3,
             "hasEndedVariables":true,"endedVariableCount":1,"kildeCodes":null}
            """, Strict)!;

        Assert.Equal((true, 1), (list.HasEndedVariables, list.EndedVariableCount));
        Assert.Empty(list.KildeCodes);
    }

    [Theory]
    [InlineData("""{"id":"1f9d0b7e-3c14-4a2f-8f0b-2b6a4f1c9d31","name":"L","variableCount":3}""")]
    [InlineData("""{"id":"1f9d0b7e-3c14-4a2f-8f0b-2b6a4f1c9d31","name":"L","variableCount":3,"hasEndedVariables":null,"endedVariableCount":null,"kildeCodes":null}""")]
    public void DeserializeMyList_WhenTheApiPredatesTheFieldsOrIsRebuildingItsCatalogue_ThenEndedIsUnknownAndKildeCodesIsEmpty(string json)
    {
        // An older Munin leaves the keys out, and one rebuilding its catalogue sends them null: neither may cost the lists.
        var list = JsonSerializer.Deserialize<VariableList>(json, Strict)!;

        Assert.Null(list.HasEndedVariables);
        Assert.Null(list.EndedVariableCount);
        Assert.Empty(list.KildeCodes);
    }

    [Fact]
    public void MyListVariables_WhenReadFromTheDocumentedResponse_ThenEveryFieldIsCovered() =>
        // Same caveat as above. Note that the envelope carries no totalPages, which is why the
        // client derives one — see MyListsClientTest, where that is pinned; the strict read here
        // would pass either way, because an absent member is not an unmapped one.
        Covers<Page<VariableListItem>>("my-list-variables.json");

    [Fact]
    public void KodeverkCodePage_WhenReadFromTheDocumentedResponse_ThenEveryFieldIsCovered()
    {
        // Inline: the API's ExplorerKodeverkCodePageDto and ExplorerKodeverkCodeCountDto (Munin #7095, #7134).
        Assert.NotNull(JsonSerializer.Deserialize<KodeverkCodePage>(
            """
            {"kodeverkType":"HelsefagligKodeverk","kodeverkReference":"ICD-10","totalt":1,"antallKoder":22141,"skip":0,"take":50,
             "koder":[{"verdi":"C34","navn":"Lunge","gyldigFra":null,"gyldigTil":null,"harUnderkoder":true,
                       "antall":12,"foreldre":["II","C30-C39"],"gruppe":false,"utgatt":false}]}
            """, Strict));
        Assert.Equal(3, JsonSerializer.Deserialize<KodeverkCodeCount>("""{"antall":3}""", Strict)!.Count);
    }

    [Fact]
    public void DesiredDataCodes_WhenReadFromTheDocumentedResponse_ThenEveryFieldIsCovered()
    {
        // Inline: the API's DesiredCodeView on a list item (Munin #7097, #7134).
        var item = JsonSerializer.Deserialize<VariableListItem>(
            """
            {"variabelId":"bc8a6515-af36-44d0-aa10-b498813327b4","desiredDataCodes":[
              {"kodeverkType":"HelsefagligKodeverk","kodeverkReference":"ICD-10","kind":"range","kode":"C30","til":"C39",
               "navn":"Nese","tilNavn":"Annet","utgatt":true,"antall":40,"kodeverkNavn":"ICD-10","foreldre":["II","C30-C39"]}]}
            """, Strict);
        Assert.True(Assert.Single(item!.DesiredDataCodes).Expired);
    }

    [Fact]
    public void KodeverkCodes_WhenReadFromARealResponse_ThenEveryFieldIsCovered() =>
        // The endpoint answers with an envelope, not with the bare array of codes it is easy to
        // assume from reading one — kodeverkType and kodeverkReference come back alongside them.
        Covers<KodeverkCodes>("kodeverk-codes.json");
}
