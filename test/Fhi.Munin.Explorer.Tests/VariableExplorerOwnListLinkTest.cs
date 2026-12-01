using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// <c>?listeId=</c> on the composed explorer (Fhi.Metadata-9huq2.61): the link helsedata's application form makes back
/// to one of a reader's lists. The address is the half the list view's own tests cannot see.
/// </summary>
public class VariableExplorerOwnListLinkTest : ExplorerTestContext
{
    private static readonly Guid FirstList = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SecondList = new("22222222-2222-2222-2222-222222222222");

    private sealed class TwoListsClient : EmptyMuninExplorerClient
    {
        public int Searches { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Searches++;

            return base.SearchVariablesAsync(search, filter, page, pageSize, sort, direction, cancellationToken);
        }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
            [
                new VariableList { Id = FirstList, Name = "Mine hjertevariabler" },
                new VariableList { Id = SecondList, Name = "Til søknaden" },
            ]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [],
                TotalCount = 0,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });
    }

    private readonly TwoListsClient _client = new();

    private IRenderedComponent<VariableExplorer> RenderAt(
        string query, bool signedIn = true, bool browserList = false, string[]? declined = null)
    {
        Services.AddSingleton<IMuninExplorerClient>(_client);
        Services.AddSingleton(new CodePickerSwitch(browserList));
        Services.AddScoped<VariableListState>();
        SetRendererInfo(new RendererInfo("Server", true));
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/" + query);

        return Render<VariableExplorer>(p => p
            .Add(c => c.IsAuthenticated, signedIn)
            .Add(c => c.Language, "no")
            .Add(c => c.DeclinedKeys, declined));
    }

    /// <summary>The address the explorer last wrote, or null when it wrote none.</summary>
    private string? LastWritten() =>
        JSInterop.Invocations
            .Where(i => i.Identifier is "history.replaceState" or "history.pushState")
            .Select(i => i.Arguments[2]?.ToString())
            .LastOrDefault();

    private static bool ListTabSelected(IRenderedComponent<VariableExplorer> cut) =>
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").GetAttribute("aria-selected") == "true";

    [Fact]
    public void Render_WhenTheLinkedListIsTheReaders_ThenItOpensAndTheIdLeavesTheAddress()
    {
        // Left in the address, a link the reader copies later would carry a private list's id to whoever gets it.
        var cut = RenderAt($"?listeId={SecondList}");

        cut.WaitForAssertion(() =>
        {
            Assert.True(ListTabSelected(cut));
            Assert.Contains("Til søknaden", cut.Find("[id^='munin-explorer-list-heading-']").TextContent, StringComparison.Ordinal);
            Assert.DoesNotContain("listeId", LastWritten() ?? "listeId", StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void Render_WhenTheReaderIsSignedOut_ThenTheyAreAskedToSignInAndTheIdStays()
    {
        // The host's sign-in returns to this address, so the id has to be in it for the list to open afterwards.
        var cut = RenderAt($"?listeId={SecondList}", signedIn: false);

        cut.WaitForAssertion(() => Assert.Contains(
            "Logg inn for å åpne variabellisten lenken viser til.", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Logg inn for å lage og bruke egne variabellister.", cut.Markup, StringComparison.Ordinal);
        Assert.Contains($"listeId={SecondList}", LastWritten() ?? $"listeId={SecondList}", StringComparison.Ordinal);
    }

    [Fact]
    public void Render_WhenTheHostDeclinesListeId_ThenTheLinkOpensNothingAndTheKeyStaysTheHosts()
    {
        // Declining is the only way a host with a parameter of its own by this name keeps it: a read here would open
        // the list tab, and a write would take the host's value out of its address.
        var cut = RenderAt($"?listeId={SecondList}", declined: ["listeId"]);
        cut.WaitForAssertion(() => Assert.Contains("history.replaceState", JSInterop.Invocations.Select(i => i.Identifier)));
        Assert.False(ListTabSelected(cut));

        cut.Find("input[type=search], input[type=text]").Change("alder");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("search=alder", LastWritten() ?? "", StringComparison.Ordinal));
        Assert.Contains($"listeId={SecondList}", LastWritten(), StringComparison.Ordinal);
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click();
        cut.WaitForAssertion(() =>
            Assert.Contains("Mine hjertevariabler", cut.Find("[id^='munin-explorer-list-heading-']").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void Render_WhenTheKeyHoldsNoListId_ThenNothingOpensAndTheValueLeavesTheAddress()
    {
        // The README and the host note tell a host with its own parameter that an undeclined value is dropped when it is no GUID.
        var cut = RenderAt("?listeId=hosts-own-value&utm_source=brev");

        cut.Find("input[type=search], input[type=text]").Change("alder");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("search=alder", LastWritten() ?? "", StringComparison.Ordinal));
        Assert.Contains("utm_source=brev", LastWritten(), StringComparison.Ordinal);
        Assert.DoesNotContain("listeId", LastWritten(), StringComparison.OrdinalIgnoreCase);
        Assert.False(ListTabSelected(cut));
    }

    [Fact]
    public void Render_WhenASignedOutReaderGoesBackToTheSearch_ThenTheLinkDoesNotPullThemBack()
    {
        // Signed out the id stands for the whole visit, so a follow on every render would keep snapping the tab back.
        var cut = RenderAt($"?listeId={SecondList}", signedIn: false, browserList: true);
        cut.WaitForAssertion(() => Assert.True(ListTabSelected(cut)));

        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Søkeresultat").Click();
        cut.Render();

        Assert.False(ListTabSelected(cut));
    }

    [Fact]
    public void Render_WhenBackReturnsASignedOutReaderToAnAddressWithTheId_ThenTheTabStaysOnTheResults()
    {
        // Signed out the id stays in every entry the explorer writes, so a remount that followed it again would put the
        // reader on the list each time they went Back to their results.
        var cut = RenderAt($"?listeId={SecondList}", signedIn: false, browserList: true);
        cut.WaitForAssertion(() => Assert.True(ListTabSelected(cut)));
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Søkeresultat").Click();

        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost/?search=alder&listeId={SecondList}");

        cut.WaitForAssertion(() => Assert.Contains("alder", cut.Find("input[type=search], input[type=text]").GetAttribute("value") ?? "", StringComparison.Ordinal));
        Assert.False(ListTabSelected(cut));
    }

    [Fact]
    public void Render_WhenBackReturnsToAnEarlierLinkAfterASecondOne_ThenNeitherIsFollowedAgain()
    {
        // A marker holding only the last id would follow the first link again on the way Back past the second.
        var cut = RenderAt($"?listeId={SecondList}");
        cut.WaitForAssertion(() => Assert.DoesNotContain("listeId", LastWritten() ?? "listeId", StringComparison.OrdinalIgnoreCase));
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"http://localhost/?listeId={FirstList}");
        cut.WaitForAssertion(() =>
            Assert.Contains("Mine hjertevariabler", cut.Find("[id^='munin-explorer-list-heading-']").TextContent, StringComparison.Ordinal));
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Søkeresultat").Click();

        navigation.NavigateTo($"http://localhost/?search=alder&listeId={SecondList}");

        cut.WaitForAssertion(() => Assert.Contains("alder", cut.Find("input[type=search], input[type=text]").GetAttribute("value") ?? "", StringComparison.Ordinal));
        Assert.False(ListTabSelected(cut));
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click();
        cut.WaitForAssertion(() =>
            Assert.Contains("Mine hjertevariabler", cut.Find("[id^='munin-explorer-list-heading-']").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void Render_WhenBackReachesAnEntryWithAUsedListeId_ThenTheIdLeavesTheAddressAgain()
    {
        // After Back the id stays until the explorer rewrites the entry; a search is such a rewrite and must take it out.
        var cut = RenderAt($"?listeId={SecondList}");
        cut.WaitForAssertion(() => Assert.DoesNotContain("listeId", LastWritten() ?? "listeId", StringComparison.OrdinalIgnoreCase));
        var writes = JSInterop.Invocations.Count(i => i.Identifier is "history.replaceState" or "history.pushState");

        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost/?search=alder&listeId={SecondList}");
        cut.WaitForAssertion(() => Assert.Contains("alder", cut.Find("input[type=search], input[type=text]").GetAttribute("value") ?? "", StringComparison.Ordinal));
        cut.Find("input[type=search], input[type=text]").Change("alder ved");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(JSInterop.Invocations.Count(i => i.Identifier is "history.replaceState" or "history.pushState") > writes);
            Assert.DoesNotContain("listeId", LastWritten() ?? "listeId", StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void Render_WhenBackReachesAnEntryWithAUsedListeId_ThenNothingIsWrittenUntilTheReaderActs()
    {
        // A write at once would land on whatever entry a quick Forward has reached by then (Fhi.Metadata-9huq2.66).
        var cut = RenderAt($"?listeId={SecondList}");
        cut.WaitForAssertion(() => Assert.DoesNotContain("listeId", LastWritten() ?? "listeId", StringComparison.OrdinalIgnoreCase));
        var writes = JSInterop.Invocations.Count(i => i.Identifier is "history.replaceState" or "history.pushState");

        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost/?search=alder&listeId={SecondList}");
        cut.WaitForAssertion(() => Assert.Contains("alder", cut.Find("input[type=search], input[type=text]").GetAttribute("value") ?? "", StringComparison.Ordinal));
        cut.Render();

        Assert.Equal(writes, JSInterop.Invocations.Count(i => i.Identifier is "history.replaceState" or "history.pushState"));
    }

    [Fact]
    public void Render_WhenTheReaderFollowsAFragmentLinkAfterBackKeptAUsedListeId_ThenNothingIsMountedOrWrittenAgain()
    {
        // The id stays in the address after Back, so a #section link there names the same view and must not reload it.
        var cut = RenderAt($"?listeId={SecondList}");
        cut.WaitForAssertion(() => Assert.DoesNotContain("listeId", LastWritten() ?? "listeId", StringComparison.OrdinalIgnoreCase));
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"http://localhost/?search=alder&listeId={SecondList}");
        cut.WaitForAssertion(() => Assert.Contains("alder", cut.Find("input[type=search], input[type=text]").GetAttribute("value") ?? "", StringComparison.Ordinal));
        cut.Render();
        var searches = _client.Searches;
        var writes = JSInterop.Invocations.Count(i => i.Identifier is "history.replaceState" or "history.pushState");

        navigation.NavigateTo($"http://localhost/?search=alder&listeId={SecondList}#seksjon");
        cut.Render();

        Assert.Equal(searches, _client.Searches);
        Assert.Equal(writes, JSInterop.Invocations.Count(i => i.Identifier is "history.replaceState" or "history.pushState"));
    }
}
