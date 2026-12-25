using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Xunit.Sdk;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// Proves the nightly job can tell drift from data, without needing the API to break first.
/// </summary>
/// <remarks>
/// The scheduled contract test is only worth having if a real mismatch fails it and a normal
/// night does not, and neither half can be demonstrated by waiting. So each half is done here to
/// a payload we captured from the live API and then broke on purpose — a field added, a field
/// renamed, a field withdrawn — with the untouched payload as the control.
/// <para>
/// These run on every commit. Nothing here leaves the machine: they are what keeps
/// <see cref="ShapeDrift"/> honest between nights, and the last two drive the whole nightly path —
/// the real client, the recording, the comparison, the failure — against a stub.
/// </para>
/// </remarks>
public class ShapeDriftTest
{
    [Fact]
    public void Between_WhenACapturedVariableSearchIsUnchanged_ThenNothingDrifts() =>
        Assert.Empty(DriftIn<Page<VariableSummary>>(Load("variables.json")));

    [Fact]
    public void Between_WhenACapturedKildeListIsUnchanged_ThenNothingDrifts() =>
        // Also the free-form additionalProperties bag, whose keys differ from kilde to kilde. A
        // comparison that read those as fields would report every kilde as drift.
        Assert.Empty(DriftIn<IReadOnlyList<KildeSummary>>(Load("kilder.json")));

    [Fact]
    public void Between_WhenACapturedKildeIsUnchanged_ThenNothingDrifts() =>
        Assert.Empty(DriftIn<KildeDetail>(Load("kilde-med-delkilder.json")));

    [Fact]
    public void Between_WhenACapturedVariableIsUnchanged_ThenNothingDrifts() =>
        Assert.Empty(DriftIn<VariableDetail>(Load("variable.json")));

    [Fact]
    public void Between_WhenACapturedFilterSetIsUnchanged_ThenNothingDrifts() =>
        // Including datakategorier, which the contracts gained because the first nightly run found
        // the API already sending it. The capture was re-taken with it, so this is what proves the
        // wire names and types were read off the live payload correctly rather than guessed.
        Assert.Empty(DriftIn<FilterOptions>(Load("filters.json")));

    [Fact]
    public void Between_WhenACapturedKildeWithParsedOptionsIsUnchanged_ThenNothingDrifts() =>
        // The other half of the same addition: options is the parsed, language-resolved twin of
        // optionsJson, which this package used to tell callers to parse themselves.
        Assert.Empty(DriftIn<KildeDetail>(Load("kilde.json")));

    [Fact]
    public void Between_WhenACapturedKildeHierarchyIsUnchanged_ThenNothingDrifts() =>
        Assert.Empty(DriftIn<KildeHierarchy>(Load("hierarchy.json")));

    [Fact]
    public void Between_WhenACapturedDatasamlingIsUnchanged_ThenNothingDrifts() =>
        Assert.Empty(DriftIn<DatasamlingDetail>(Load("datasamling.json")));

    [Fact]
    public void Between_WhenACapturedTimelineIsUnchanged_ThenNothingDrifts() =>
        // The eighth and last shape. One control for every endpoint ContractDriftTest checks
        // nightly, and that is the count to keep: a shape with no control here can only be found
        // to be a false positive at 04:17 UTC, as a red scheduled run that files an issue telling
        // somebody to go and fix a DTO that was never wrong — and a nightly job people stop
        // believing is a nightly job people stop reading. ContractCoverageTest does not stand in
        // for these: it asks whether every wire field has somewhere to land, not whether the
        // contract declares anything the payload does not, or reads a field as the wrong kind.
        Assert.Empty(DriftIn<IReadOnlyList<VariableVersion>>(Load("timeline.json")));

    [Fact]
    public void Between_WhenCapturedConditionFieldsAreUnchanged_ThenNothingDrifts() =>
        Assert.Empty(DriftIn<IReadOnlyList<ConditionField>>(Load("vilkar.json")));

    [Fact]
    public void Between_WhenTheApiHasNotCaughtUpWithTheContract_ThenNothingDrifts()
    {
        // An API older than the code reading it: the datakategori facet is taken away, so the
        // contract declares an empty list where the payload has nothing. That is the case the
        // comparison must let through, or the job cries drift over a deployment merely behind.
        var live = Load("filters.json");
        RemoveOrFail(live.AsObject(), "filters.json", "datakategorier");

        Assert.Empty(DriftIn<FilterOptions>(live));
    }

    [Fact]
    public void Between_WhenTheApiAddsAFieldTheContractDoesNotKnow_ThenItDrifts()
    {
        var live = Load("kilder.json");
        live[0]!["nyttFelt"] = "something nobody has modelled";

        var finding = Assert.Single(DriftIn<IReadOnlyList<KildeSummary>>(live));

        Assert.Contains("nyttFelt", finding, StringComparison.Ordinal);
    }

    [Fact]
    public void Between_WhenTheApiRenamesAField_ThenBothHalvesAreReported()
    {
        var live = Load("variables.json");
        var first = live["items"]![0]!.AsObject();
        var renamed = first["preferredTerm"]!.DeepClone();

        first.Remove("preferredTerm");
        first["foretrukketTerm"] = renamed;

        var drift = DriftIn<Page<VariableSummary>>(live);

        // A rename is the one that hurts most and looks least like anything: the page keeps
        // rendering, with an empty heading where the name was. Both halves are reported because
        // either one alone reads as something else — an added field, or a withdrawn one.
        Assert.Equal(2, drift.Count);
        Assert.Contains(drift, finding => finding.Contains("foretrukketTerm", StringComparison.Ordinal));
        Assert.Contains(drift, finding => finding.Contains("preferredTerm", StringComparison.Ordinal));
    }

    [Fact]
    public void Between_WhenTheApiStopsSendingAFieldTheContractRequires_ThenItDrifts()
    {
        var live = Load("kilder.json");
        live[0]!.AsObject().Remove("code");

        var finding = Assert.Single(DriftIn<IReadOnlyList<KildeSummary>>(live));

        Assert.Contains("code", finding, StringComparison.Ordinal);
    }

    [Fact]
    public void Between_WhenTheApiStopsSendingAnOptionalField_ThenNothingDrifts()
    {
        var live = Load("kilder.json");
        RemoveOrFail(live[0]!.AsObject(), "kilder.json[0]", "kortNavn");

        // The counterpart to the test above, and the reason it is worth stating twice: whether a
        // withdrawn field is drift depends on whether the contract had anywhere to put "absent".
        Assert.Empty(DriftIn<IReadOnlyList<KildeSummary>>(live));
    }

    [Fact]
    public void Between_WhenTheApiStopsSendingACollectionAltogether_ThenNothingDrifts()
    {
        var live = Load("kilde-med-delkilder.json");
        RemoveOrFail(live.AsObject(), "kilde-med-delkilder.json", "delkilder");

        // What the rule above costs, written down rather than left to be found out. An empty list
        // is how this contract says "none", so a collection withdrawn wholesale reads exactly like
        // one that happens to be empty, and this kilde losing its four delkilder passes. The
        // remarks on ShapeDrift argue why that trade is the right way round; if the argument stops
        // holding, this is the test that has to change with it.
        Assert.Empty(DriftIn<KildeDetail>(live));
    }

    [Fact]
    public void Between_WhenTheApiSendsACollectionAsNull_ThenNothingDrifts()
    {
        var live = Load("kilde-med-delkilder.json");
        live["delkilder"] = null;
        live["additionalProperties"] = null;

        // The control for the direction the null-as-empty converter opened, one list and one bag:
        // the API sends the key with an explicit null, the client reads it as the empty collection
        // the payload means by it, and the round trip writes [] and {} where the live body had
        // null. The contract holds exactly what was sent and renders it exactly as an omitted key,
        // so this is not drift — but the kinds differ, and the comparison has to be told that.
        //
        // Without the tolerance in Compare this fails with two findings, and it would fail at 04:17
        // UTC instead: additionalProperties is the key the Explorer API has actually been seen
        // sending as null, so the first night after that converter shipped, the nightly job would
        // have filed an issue about a payload the package handles by design. The test above is the
        // neighbour it belongs beside — a collection withdrawn wholesale and a collection sent as
        // null are the same "nothing here" from two directions.
        Assert.Empty(DriftIn<KildeDetail>(live));
    }

    [Fact]
    public void Between_WhenANumberStartsArrivingAsAString_ThenItDrifts()
    {
        var live = Load("variables.json");
        live["items"]![0]!["presentationOrder"] = "3";

        // Web defaults read a number out of a string without complaining, so this one deserialises
        // cleanly and would otherwise pass unnoticed until something sorted on it.
        var finding = Assert.Single(DriftIn<Page<VariableSummary>>(live));

        Assert.Contains("presentationOrder", finding, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RoundTripAsync_WhenTheApiSendsAFieldTheContractLacks_ThenTheNightlyJobFails()
    {
        var live = Load("kilder.json");
        live[0]!["nyttFelt"] = "something nobody has modelled";

        using var api = LiveApiConnection.Open(StubHttpHandler.Ok(live.ToJsonString()));

        // The whole nightly path, minus the network: the real client asks, the handler records,
        // the answer is compared, and the difference fails the build. This is the test that would
        // have to be deleted for a DTO/API mismatch to pass unnoticed.
        var failure = await Assert.ThrowsAnyAsync<XunitException>(
            () => api.RoundTripAsync(client => client.GetKilderAsync()));

        Assert.Contains("nyttFelt", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RoundTripAsync_WhenTheEndpointAnswers404_ThenTheNightlyJobFails()
    {
        using var api = LiveApiConnection.Open(StubHttpHandler.Status(HttpStatusCode.NotFound));

        // Keeps the status check above the comparison: a moved endpoint answers with no body, and without the check the run
        // fails on parsing nothing, which doesn't say that the endpoint moved. Asked for one kilde, because there the
        // client reads a 404 as «not found» and doesn't throw.
        var failure = await Assert.ThrowsAnyAsync<XunitException>(
            () => api.RoundTripAsync(client => client.GetKildeAsync(Guid.NewGuid())));

        Assert.Contains("404", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(LiveApi.UnreachableMarker, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RoundTripAsync_WhenARouteItselfAnswers404_ThenTheFailureIsNotCalledAnOutage()
    {
        using var api = LiveApiConnection.Open(StubHttpHandler.Status(HttpStatusCode.NotFound));

        // The client throws here, as it does when nothing answers. Told as an outage, a moved endpoint would send
        // whoever picks it up to look at the network.
        var failure = await Assert.ThrowsAnyAsync<XunitException>(
            () => api.RoundTripAsync(client => client.GetKilderAsync()));

        Assert.Contains("api/explorer/kilder answered 404", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(LiveApi.UnreachableMarker, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RoundTripAsync_WhenTheApiCannotBeReached_ThenTheFailureSaysSoRatherThanNamingDrift()
    {
        using var api = LiveApiConnection.Open(StubHttpHandler.Throwing(
            new HttpRequestException("No such host is known.")));

        // Nothing answered, so nothing was compared. Reported as drift anyway, this sends whoever
        // picks it up to edit DTOs that were never wrong, so what the message must not do is read
        // as a difference (Fhi.Metadata-ghxh4).
        var failure = await Assert.ThrowsAnyAsync<XunitException>(
            () => api.RoundTripAsync(client => client.GetKilderAsync()));

        Assert.Contains(LiveApi.UnreachableMarker, failure.Message, StringComparison.Ordinal);
        Assert.Contains(LiveApi.BaseUrl, failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("no longer matches", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RoundTripAsync_WhenTheConnectionTimesOut_ThenItIsReportedAsUnreachableToo()
    {
        // How an unroutable address presents: HttpClient gives up on the connect and it surfaces as
        // TaskCanceledException, not HttpRequestException. Catching only the obvious one would
        // leave the case that actually happens reported as drift.
        using var api = LiveApiConnection.Open(StubHttpHandler.Throwing(
            new TaskCanceledException(
                "The operation was canceled.",
                new TimeoutException("A connection could not be established within the configured ConnectTimeout."))));

        var failure = await Assert.ThrowsAnyAsync<XunitException>(
            () => api.RoundTripAsync(client => client.GetKilderAsync()));

        Assert.Contains(LiveApi.UnreachableMarker, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UnreachableMarker_WhenTheWorkflowLooksForIt_ThenTheScriptSpellsItTheSameWay()
    {
        // Written in C# and read by bash, so nothing but this test connects them: rename the
        // constant and the workflow silently goes back to calling every outage drift.
        var script = File.ReadAllText(Repo.In("scripts", "drift-failure-kind.sh"));

        Assert.Contains($"MARKER='{LiveApi.UnreachableMarker}'", script, StringComparison.Ordinal);
    }

    private static JsonNode Load(string fixture) =>
        JsonNode.Parse(TestData.Read(fixture))
        ?? throw new InvalidOperationException($"Test data '{fixture}' is not JSON.");

    /// <summary>
    /// Takes a field away and fails if it was not there to take, so a let-through case cannot go
    /// on passing once a re-capture has quietly made its removal a no-op.
    /// </summary>
    private static void RemoveOrFail(JsonObject holder, string source, string field) =>
        Assert.True(
            holder.Remove(field),
            $"{source} no longer carries {field}, so this case breaks nothing.");

    /// <summary>
    /// Runs a payload through the same two steps the nightly job does — deserialise with the
    /// client's own options, serialise straight back — and reports the shape difference.
    /// </summary>
    private static IReadOnlyList<string> DriftIn<T>(JsonNode live)
    {
        var json = live.ToJsonString();

        return ShapeDrift.Against(json, JsonSerializer.Deserialize<T>(json, MuninExplorerClient.Json));
    }
}
