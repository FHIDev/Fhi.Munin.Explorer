using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using static Fhi.Munin.Explorer.Tests.SortHeader;

namespace Fhi.Munin.Explorer.Tests;

// Held-out tests for what a reader sees after a kept press or a retried link (Fhi.Metadata-l9l2n.258).
public class TryAgainHeldOutTest : ExplorerTestContext
{
    private const string Focus = "Blazor._internal.domWrapper.focus";
    private const string LinkSentence = "Kunne ikke hente det lenken viser til nå.";
    private const string ListSentence = "Kunne ikke laste kilder";

    private static readonly Guid KildeId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid VariableId = Guid.Parse("7a1f0c4e-2b8d-4e5a-9c3f-1d2e3f4a5b6c");

    /// <summary>Rows named after the search that asked for them; the counts, and the rows on request, are held.</summary>
    private sealed class SearchClient : EmptyMuninExplorerClient
    {
        private readonly TaskCompletionSource _filters = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _rows = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool HoldFilters { get; init; } = true;

        public bool HoldRows { get; set; }

        /// <summary>The next rows call fails, and the ones after it do not.</summary>
        public bool FailNext { get; set; }

        public List<string?> Searches { get; } = [];

        public void AnswerFilters() => _filters.TrySetResult();

        public void AnswerRows() => _rows.TrySetResult();

        public override Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConditionField>>(
                [new() { Field = "navn", Type = "tekst", Operators = ["inneholder"] }]);

        public override async Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Searches.Add(search);

            if (HoldRows)
            {
                await _rows.Task;
            }

            if (FailNext)
            {
                FailNext = false;
                throw new HttpRequestException("nede");
            }

            return new Page<VariableSummary>
            {
                Items = [new() { Id = Guid.NewGuid(), Code = "K", PreferredTerm = $"treff for «{search}»", KildeName = "Kilde" }],
                TotalCount = 60,
                PageNumber = page,
                Size = 20,
                TotalPages = 3,
            };
        }

        public override async Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default)
        {
            if (HoldFilters)
            {
                await _filters.Task;
            }

            return new FilterOptions { DataTypes = [new() { Value = "1", DisplayName = "Tekst", Count = 3 }] };
        }
    }

    /// <summary>Answers the by-code lookup with what it is given, in turn.</summary>
    private sealed class VariableLinkClient(params Task<VariableDetail?>[] answers) : EmptyMuninExplorerClient, IMuninExplorerClient
    {
        private readonly Queue<Task<VariableDetail?>> _answers = new(answers);

        public int Lookups { get; private set; }

        public static VariableDetail Detail() => new()
        {
            Id = VariableId,
            Code = "V_HKR.KJONN",
            PreferredTerm = "Kjønn",
            KildeId = KildeId,
            KildeName = "Hjerte- og karregisteret",
            KildeShortName = "HKR",
            VersionStatus = "Active",
        };

        public Task<VariableDetail?> GetVariableByCodeAsync(string code, CancellationToken cancellationToken = default)
        {
            Lookups++;
            return _answers.Dequeue();
        }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(Detail());

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new Page<VariableSummary>
            {
                Items = [new() { Id = VariableId, Code = "V_HKR.KJONN", PreferredTerm = "Kjønn", KildeId = KildeId, KildeName = "HKR" }],
                TotalCount = 1,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });
    }

    private sealed class KildeLinkClient(params Task<Guid?>[] answers) : EmptyMuninExplorerClient
    {
        private readonly Queue<Task<Guid?>> _answers = new(answers);

        public int Lookups { get; private set; }

        public override Task<Guid?> FindKildeIdByCodeAsync(string code, CancellationToken cancellationToken = default)
        {
            Lookups++;
            return _answers.Dequeue();
        }

        public override Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
            string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KildeSummary>>([new() { Id = KildeId, Name = "Als registeret", Code = "K_ALS" }]);

        public override Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeDetail?>(new() { Id = id, Code = "K_ALS", PreferredTerm = "Als registeret" });

        public override Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeHierarchy?>(new() { KildeId = id });
    }

    private sealed class KildeListClient(params Task<IReadOnlyList<KildeSummary>>[] answers) : EmptyMuninExplorerClient
    {
        private readonly Queue<Task<IReadOnlyList<KildeSummary>>> _answers = new(answers);

        public override Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
            string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
            _answers.Dequeue();
    }

    private static Task<T> Down<T>() => Task.FromException<T>(new HttpRequestException("503"));

    private IRenderedComponent<VariableSearch> RenderSearch(SearchClient client, bool advanced = false)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton(new AdvancedSearchSwitch(advanced));
        return Render<VariableSearch>();
    }

    private static void WaitForRows(IRenderedComponent<VariableSearch> cut) =>
        cut.WaitForAssertion(() => Assert.Contains("treff for", cut.Markup, StringComparison.Ordinal));

    private static IElement Toggle(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("button[aria-expanded]").First(b => b.TextContent.StartsWith("Avansert søk", StringComparison.Ordinal));

    private static IReadOnlyList<IElement> TextRows(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll(".munin-explorer-advanced-search input[id$='-text']");

    private static IElement Press(IRenderedComponent<VariableSearch> cut, string name) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == name);

    [Fact]
    public async Task Turn_WhenAKeptOrderFollowsAKeptSearchThatFailed_ThenTheFailureAndItsButtonStandOverNoRows()
    {
        var client = new SearchClient();
        var cut = RenderSearch(client);
        WaitForRows(cut);

        ClickSort(cut, "Navn");
        cut.Find(".searchbox__freetext").Change("feber");
        cut.Find("form[role=search]").Submit();
        client.FailNext = true;
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.True(client.Searches.Count >= 2));
        await Task.Delay(250);
        await cut.InvokeAsync(() => { });

        Assert.Equal(["Prøv søket på nytt"], cut.FindAll("[role=alert] button").Select(b => b.TextContent.Trim()));
        Assert.DoesNotContain("treff for", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_WhenShowHitsWaitedForTheCountsAndThenFailed_ThenTheFormStillHoldsTheRow()
    {
        var client = new SearchClient();
        var cut = RenderSearch(client, advanced: true);
        WaitForRows(cut);
        Toggle(cut).Click();
        cut.WaitForElement(".munin-explorer-advanced-search input[id$='-text']").Change("blod");

        Press(cut, "Vis treff").Click();
        Assert.Single(client.Searches);
        client.FailNext = true;
        await cut.InvokeAsync(client.AnswerFilters);

        cut.WaitForAssertion(() => Assert.Equal(2, client.Searches.Count));
        await Task.Delay(250);
        Toggle(cut).Click();

        cut.WaitForElement(".munin-explorer-advanced-search input[id$='-text']");
        Assert.Equal(["blod"], TextRows(cut).Select(row => row.GetAttribute("value")));
    }

    [Fact]
    public async Task Open_WhenARowWasAddedWhileShowHitsWasOut_ThenTheFormHoldsItAfterTheSearchLands()
    {
        var client = new SearchClient { HoldFilters = false };
        var cut = RenderSearch(client, advanced: true);
        WaitForRows(cut);
        Toggle(cut).Click();
        cut.WaitForElement(".munin-explorer-advanced-search input[id$='-text']").Change("blod");
        client.HoldRows = true;
        Press(cut, "Vis treff").Click();

        Toggle(cut).Click();
        cut.WaitForAssertion(() => Assert.Single(TextRows(cut)));
        Press(cut, "Legg til betingelse").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, TextRows(cut).Count));
        TextRows(cut)[1].Change("feber");
        Toggle(cut).Click();
        await cut.InvokeAsync(client.AnswerRows);
        cut.WaitForAssertion(() =>
            Assert.Equal("false", cut.Find("fieldset.munin-explorer-filters").GetAttribute("aria-busy")));
        await Task.Delay(250);
        Toggle(cut).Click();

        cut.WaitForElement(".munin-explorer-advanced-search input[id$='-text']");
        Assert.Equal(["blod", "feber"], TextRows(cut).Select(row => row.GetAttribute("value")));
    }

    private IRenderedComponent<TExplorer> RenderLink<TExplorer>(IMuninExplorerClient client, string address)
        where TExplorer : IComponent
    {
        Services.AddSingleton(client);
        Services.AddScoped<VariableListState>();
        SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo(address);
        return Render<TExplorer>();
    }

    private int FocusCalls() => JSInterop.Invocations.Count(i => i.Identifier == Focus);

    [Fact]
    public async Task Retry_WhenTheKildeLinkOpensOnThePress_ThenFocusIsMovedIntoTheExplorer()
    {
        var client = new KildeLinkClient(Down<Guid?>(), Task.FromResult<Guid?>(KildeId));
        var cut = RenderLink<KildeExplorer>(client, "http://localhost/kilder?kilde=als");
        var retry = cut.WaitForElement(".munin-explorer-retry");
        var before = FocusCalls();

        await retry.ClickAsync(new());

        cut.WaitForElement(".munin-explorer-drilldown");
        cut.WaitForAssertion(() => Assert.True(FocusCalls() > before));
    }

    [Fact]
    public async Task Retry_WhenTheVariableLinkOpensOnThePress_ThenFocusIsMovedIntoTheExplorer()
    {
        var client = new VariableLinkClient(Down<VariableDetail?>(), Task.FromResult<VariableDetail?>(VariableLinkClient.Detail()));
        var cut = RenderLink<VariableExplorer>(client, "http://localhost/variabler?variabel=V_HKR.KJONN");
        var retry = cut.WaitForElement(".munin-explorer-retry");
        var before = FocusCalls();

        await retry.ClickAsync(new());

        cut.WaitForElement(".munin-explorer-detail");
        cut.WaitForAssertion(() => Assert.True(FocusCalls() > before));
    }

    [Fact]
    public async Task Retry_WhenTheLinkFailsAgainWithTheSameSentence_ThenTheAlertIsEmptyWhileItRunsAndHoldsItAfter()
    {
        var again = new TaskCompletionSource<VariableDetail?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new VariableLinkClient(Down<VariableDetail?>(), again.Task);
        var cut = RenderLink<VariableExplorer>(client, "http://localhost/variabler?variabel=V_HKR.KJONN");
        var retry = cut.WaitForElement(".munin-explorer-retry");
        Assert.Contains(LinkSentence, cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);

        var press = retry.ClickAsync(new());

        Assert.Equal(2, client.Lookups);
        cut.WaitForAssertion(() =>
            Assert.DoesNotContain(LinkSentence, cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        again.SetException(new HttpRequestException("503"));
        await press;

        cut.WaitForAssertion(() =>
            Assert.Contains(LinkSentence, cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Retry_WhenTheKildeListFailsAgainWithTheSameSentence_ThenTheAlertIsEmptyWhileItRunsAndHoldsItAfter()
    {
        var again = new TaskCompletionSource<IReadOnlyList<KildeSummary>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new KildeListClient(Down<IReadOnlyList<KildeSummary>>(), again.Task);
        Services.AddSingleton<IMuninExplorerClient>(client);
        var cut = Render<KildeSearch>();
        var retry = cut.Find("[role=alert] button");
        Assert.Contains(ListSentence, cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);

        var press = retry.ClickAsync(new());

        cut.WaitForAssertion(() =>
            Assert.DoesNotContain(ListSentence, cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        again.SetException(new HttpRequestException("503"));
        await press;

        cut.WaitForAssertion(() =>
            Assert.Contains(ListSentence, cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
    }
}
