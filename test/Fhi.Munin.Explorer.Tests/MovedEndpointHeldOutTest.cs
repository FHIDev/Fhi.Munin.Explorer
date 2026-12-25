using System.Net;
using Fhi.Munin.Explorer.Contracts;
using Xunit.Sdk;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>A 404 from a route Munin always serves is drift, never an outage (Fhi.Metadata-l9l2n.260).</summary>
public class MovedEndpointHeldOutTest
{
    public static TheoryData<string> Routes() =>
        ["search", "filters", "kilder", "property-names", "mesh", "my-lists"];

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task RoundTripAsync_WhenARouteAnswers404_ThenItFailsWith404AndNotTheOutageMarker(string route)
    {
        using var api = LiveApiConnection.Open(StubHttpHandler.Status(HttpStatusCode.NotFound), token: "t");

        var failure = await Assert.ThrowsAnyAsync<XunitException>(() => api.RoundTripAsync(Call(route)));

        AssertDriftNotOutage(failure);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task FetchAsync_WhenARouteAnswers404_ThenItFailsWith404AndNotTheOutageMarker(string route)
    {
        using var api = LiveApiConnection.Open(StubHttpHandler.Status(HttpStatusCode.NotFound), token: "t");

        var failure = await Assert.ThrowsAnyAsync<XunitException>(() => api.FetchAsync(Call(route)));

        AssertDriftNotOutage(failure);
    }

    [Fact]
    public async Task FetchAsync_WhenNothingAnswers_ThenTheMessageCarriesTheOutageMarker()
    {
        using var api = LiveApiConnection.Open(StubHttpHandler.Throwing(new HttpRequestException("No such host.")));

        var failure = await Assert.ThrowsAnyAsync<XunitException>(
            () => api.FetchAsync(client => client.GetKilderAsync()));

        Assert.Contains(LiveApi.UnreachableMarker, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RoundTripAsync_WhenNothingAnswers_ThenTheMessageCarriesTheOutageMarker()
    {
        using var api = LiveApiConnection.Open(StubHttpHandler.Throwing(new HttpRequestException("No such host.")));

        var failure = await Assert.ThrowsAnyAsync<XunitException>(
            () => api.RoundTripAsync(client => client.GetKilderAsync()));

        Assert.Contains(LiveApi.UnreachableMarker, failure.Message, StringComparison.Ordinal);
    }

    private static void AssertDriftNotOutage(XunitException failure)
    {
        Assert.Contains("404", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(LiveApi.UnreachableMarker, failure.Message, StringComparison.Ordinal);
    }

    private static Func<IMuninExplorerClient, Task<object>> Call(string route) => route switch
    {
        "search" => async client => await client.SearchVariablesAsync("alder"),
        "filters" => async client => await client.GetFiltersAsync(),
        "kilder" => async client => await client.GetKilderAsync(),
        "property-names" => async client => await client.GetKildePropertyMetadataAsync(),
        "mesh" => async client => await client.SearchMeshTermsAsync("diabetes"),
        "my-lists" => async client => await client.GetMyListsAsync(),
        _ => throw new ArgumentOutOfRangeException(nameof(route), route, null),
    };
}
