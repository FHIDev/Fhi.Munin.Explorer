using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// The two components that put explorer state in a host's address bar, and the promise that makes
/// them worth shipping: the host writes none of this itself and loses nothing by mounting them.
/// </summary>
/// <remarks>
/// Every failure here is silent in a browser. A key that is written where it should have been left
/// alone erases a parameter nobody notices until a campaign link stops attributing; a mount at the
/// wrong render mode draws a working explorer whose URL simply never moves. So the assertions are
/// on what reached <c>history.replaceState</c>, not on what the page looks like.
/// </remarks>
public class UrlStateComponentTest : ExplorerTestContext
{
    [Theory]
    [InlineData("nb", "/variabler")]
    [InlineData("en", "/en/variables")]
    public void CollectionLink_WhenOpenedFromKilder_ThenItUsesTheHostPathAndOnlyTheCurrentCollection(
        string language, string path)
    {
        var kilde = Guid.NewGuid();
        var collection = Guid.NewGuid();
        Services.AddSingleton<NavigationManager>(new BasedNavigationManager(
            "http://localhost/optimizely/", $"http://localhost/optimizely/kilder?kilde={kilde}&datasamling={collection}"));
        Services.AddSingleton<IMuninExplorerClient>(new OneKildeClient(kilde, collection));
        Prepare();
        var cut = Render<KildeExplorer>(b => b.Add(c => c.VariableExplorerPath, path)
            .Add(c => c.Language, language));

        var view = cut.FindComponent<DatasamlingView>();
        Assert.Equal($"http://localhost/optimizely{path}?datasamlingIds={collection}", view.Instance.VariablesHref);
        Assert.Equal(view.Instance.VariablesHref,
            cut.Find(".munin-explorer-datasamling > .munin-explorer-page__actions a").GetAttribute("href"));
        Assert.Equal($"/optimizely/kilder?kilde={kilde}", view.Instance.KildeHref!(kilde));

        cut.Render(b => b.Add(c => c.VariableExplorerPath, "/moved"));
        Assert.Equal($"http://localhost/optimizely/moved?datasamlingIds={collection}",
            cut.FindComponent<DatasamlingView>().Instance.VariablesHref);
        cut.Render(b => b.Add(c => c.VariableExplorerPath, " "));
        Assert.Null(cut.FindComponent<DatasamlingView>().Instance.VariablesHref);
    }

    [Fact]
    public void CollectionLink_WhenOpenedFromVariables_ThenItPreservesOtherFacetsAndResetsDetailAndPage()
    {
        var collection = Guid.NewGuid();
        var oldCollection = Guid.NewGuid();
        var variable = Guid.NewGuid();
        RenderExplorer($"http://localhost/variables?search=test&page=3&variabelId={variable}&datasamlingIds={oldCollection}&dataTypes=1&lang=en", out var cut);

        var href = cut.FindComponent<VariableSearch>().Instance.DatasamlingVariablesHref!(collection);
        var state = ExplorerUrlState.Parse(new Uri(new Uri("http://localhost"), href).Query);

        Assert.Equal([collection], state.Filter.DatasamlingIds);
        Assert.Equal(["1"], state.Filter.DataTypes);
        Assert.Equal("test", state.Search);
        Assert.Equal(1, state.Page);
        Assert.Null(state.SelectedVariableId);
        Assert.Contains("lang=en", href);
    }

    [Fact]
    public void CollectionLink_WhenTheTreeTicksWereOred_ThenTheLinkAndsTheCollectionWithTheOtherTicks()
    {
        // «This datasamling's variabler» narrows; an OR would add the whole kilde (Fhi.Metadata-emsc0.1.1).
        var kilde = Guid.NewGuid();
        var collection = Guid.NewGuid();
        RenderExplorer($"http://localhost/variables?kildeIds={kilde}&datasamlingIds={Guid.NewGuid()}&treeTicks=or", out var cut);

        var href = cut.FindComponent<VariableSearch>().Instance.DatasamlingVariablesHref!(collection);
        var state = ExplorerUrlState.Parse(new Uri(new Uri("http://localhost"), href).Query);

        Assert.Equal([kilde], state.Filter.KildeIds);
        Assert.Equal([collection], state.Filter.DatasamlingIds);
        Assert.False(state.Filter.OrTreeTicks);
        Assert.DoesNotContain("treeTicks", href, StringComparison.Ordinal);
    }

    private const string ReplaceState = "history.replaceState";

    /// <summary>Cleared by the one test that mounts a component the way a host must not.</summary>
    private bool _interactive = true;

    /// <summary>
    /// The render mode both components require, and the loose JS runtime that lets
    /// <c>history.replaceState</c> through.
    /// </summary>
    /// <remarks>
    /// Called after the client is registered rather than from the constructor: bUnit seals its
    /// service collection the first time anything is resolved from it, and setting the renderer
    /// info resolves the renderer.
    /// </remarks>
    private void Prepare()
    {
        Services.AddSingleton<IJSRuntime>(_history = new HistoryRecorder(JSInterop.JSRuntime));
        SetRendererInfo(new RendererInfo(_interactive ? "Server" : "Static", _interactive));
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    /// <summary>Records what the explorer asked the API for, which is what a link has to restore.</summary>
    private sealed class RecordingClient : EmptyMuninExplorerClient
    {
        public string? LastSearch { get; private set; }

        public VariableFilter? LastFilter { get; private set; }

        public int LastPage { get; private set; }

        public int LastPageSize { get; private set; }

        public SortField LastSort { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            LastSearch = search;
            LastFilter = filter;
            LastPage = page;
            LastPageSize = pageSize;
            LastSort = sort;

            return Task.FromResult(new Page<VariableSummary>
            {
                Items = [],
                TotalCount = 0,
                PageNumber = page,
                Size = pageSize,
                TotalPages = 0,
            });
        }
    }

    private HistoryRecorder? _history;

    /// <summary>The last URL the component wrote, or null when it never wrote one.</summary>

    private string? Mirrored() =>
        _history?.Written.LastOrDefault();

    /// <summary>
    /// Registers the client, puts the browser at <paramref name="url"/>, and renders.
    /// </summary>
    /// <remarks>
    /// In that order, and not by accident: bUnit seals its service collection the first time
    /// anything is resolved from it, and reaching for the NavigationManager is a resolve.
    /// </remarks>
    private RecordingClient RenderExplorer(
        string url,
        out IRenderedComponent<VariableExplorer> cut,
        Action<ComponentParameterCollectionBuilder<VariableExplorer>>? parameters = null)
    {
        var client = new RecordingClient();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Prepare();
        Navigation.NavigateTo(url);
        cut = Render<VariableExplorer>(b => parameters?.Invoke(b));

        return client;
    }

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    [Fact]
    public void Restore_WhenALinkCarriesASearch_ThenTheExplorerOpensOnItWithNoHostCode()
    {
        // The whole claim, in one test: a host mounts the component and nothing else, and a shared
        // link opens the search it was copied from.
        var client = RenderExplorer(
            "http://localhost/?search=svelging&page=3&pageSize=50&sort=Kilde&kildeType=biobank", out _);

        Assert.Equal("svelging", client.LastSearch);
        Assert.Equal(3, client.LastPage);
        Assert.Equal(50, client.LastPageSize);
        Assert.Equal(SortField.Kilde, client.LastSort);
        Assert.Equal("biobank", client.LastFilter?.KildeType);
    }

    [Fact]
    public void Mirror_WhenTheReaderSearches_ThenTheAddressBarFollows()
    {
        RenderExplorer("http://localhost/", out var cut);

        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        Assert.Equal("/?search=svelging", Mirrored());
    }

    [Fact]
    public void Mirror_WhenTheHostMountsTheExplorerUnderASubPath_ThenTheMirroredUrlKeepsThatPath()
    {
        // replaceState resolves a relative URL against the document's <base href>, not against the
        // page being viewed. A mirrored "?search=" would therefore land wherever that href points —
        // the app root on most hosts, its path base on others — and never on this page.
        RenderExplorer("http://localhost/MuninRuna", out var cut);

        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        Assert.Equal("/MuninRuna?search=svelging", Mirrored());
    }

    [Fact]
    public void Mirror_WhenTheHostHasParametersOfItsOwn_ThenTheySurviveAChange()
    {
        // The failure the 90-line sample wrapper had and nothing caught: it wrote "?" + its own
        // query, so the first render after load dropped every parameter the host cared about.
        RenderExplorer("http://localhost/?utm_source=nyhetsbrev&search=svelging", out var cut);

        cut.Find(".searchbox__freetext").Change("diabetes");
        cut.Find("form").Submit();

        Assert.Equal("/?utm_source=nyhetsbrev&search=diabetes", Mirrored());
    }

    [Fact]
    public void Mirror_WhenAKeyIsDeclined_ThenItIsNeitherReadNorRewritten()
    {
        // A host whose page already means something else by ?search=. Declining it does not take
        // the search box away — it keeps that word out of the link, and leaves the host's own
        // meaning of the parameter exactly where it was.
        var client = RenderExplorer(
            "http://localhost/?search=hostens+egen&page=2", out var cut,
            b => b.Add(c => c.DeclinedKeys, ["search"]));

        Assert.Null(client.LastSearch);
        Assert.Equal(2, client.LastPage);

        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        var mirrored = Mirrored();

        Assert.Contains("search=hostens+egen", mirrored, StringComparison.Ordinal);
        Assert.DoesNotContain("svelging", mirrored, StringComparison.Ordinal);
    }

    [Fact]
    public void DeclinedKeys_WhenItNamesAKeyThatIsNotDeclinable_ThenItSaysSoRatherThanDoingNothing()
    {
        // A facet key cannot be declined — half a filter in a URL describes a search nobody is
        // looking at — and a typo is the same mistake. Both would otherwise be silent.
        var thrown = Assert.Throws<ArgumentException>(
            () => RenderExplorer("http://localhost/", out _, b => b.Add(c => c.DeclinedKeys, ["kildeIds"])));

        Assert.Contains("kildeIds", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Mount_WhenItIsPrerendered_ThenItFailsLoudlyRatherThanSilentlyNeverFollowing()
    {
        // The trap this component exists to close. Prerendered, nothing calls into the browser and
        // no callback fires: the page renders, the URL never moves, and there is nothing to search
        // for. An exception on initialisation names the render mode to change instead.
        _interactive = false;

        var thrown = Assert.Throws<InvalidOperationException>(
            () => RenderExplorer("http://localhost/", out _));

        Assert.Contains("render-mode=\"Server\"", thrown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Mirror_WhenNothingIsSet_ThenTheQueryIsClearedRatherThanLeftBehind()
    {
        // Assigning "" to replaceState leaves the previous query in place, so the path itself is
        // what clears it — and it is the mounted path, PathBase included, not "/".
        RenderExplorer("http://localhost/app/variabler?search=svelging", out var cut);

        cut.Find(".searchbox__freetext").Change("");
        cut.Find("form").Submit();

        Assert.Equal("/app/variabler", Mirrored());
    }

    [Fact]
    public void Mirror_WhenTheStateHasNotChanged_ThenTheAddressBarIsNotWrittenTwice()
    {
        RenderExplorer("http://localhost/?search=svelging", out var cut);

        var written = JSInterop.Invocations[ReplaceState].Count;

        cut.Render();

        Assert.Equal(written, JSInterop.Invocations[ReplaceState].Count);
    }

    [Fact]
    public void Mirror_WhenTheReaderChangesTheView_ThenNoHistoryEntryIsPushed()
    {
        // pushState would make every filter change a step the reader has to walk back through
        // before they can leave the site.
        RenderExplorer("http://localhost/", out var cut);

        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        Assert.NotEmpty(JSInterop.Invocations[ReplaceState]);
        Assert.Empty(JSInterop.Invocations["history.pushState"]);
    }

    private static VariableSummary Variable(Guid id, string name) => new()
    {
        Id = id,
        Code = "V_ALS.F1." + name,
        PreferredTerm = name,
        KildeName = "Als registeret",
    };

    /// <summary>One page of two variables, so there is a row to open and one to leave closed.</summary>
    private sealed class TwoVariableClient(TaskCompletionSource? sorted = null) : EmptyMuninExplorerClient
    {
        public static readonly Guid SpeechId = Guid.NewGuid();

        public static readonly Guid SalivaId = Guid.NewGuid();

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            sort != SortField.Default && sorted is { } gate
                ? gate.Task.ContinueWith(_ => Page(pageSize), TaskScheduler.Default)
                : Task.FromResult(Page(pageSize));

        private static Page<VariableSummary> Page(int pageSize) => new()
        {
            Items = [Variable(SpeechId, "1. Tale"), Variable(SalivaId, "2. Spyttsekresjon")],
            TotalCount = 2,
            PageNumber = 1,
            Size = pageSize,
            TotalPages = 1,
        };

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail
            {
                Id = id,
                PreferredTerm = id == SpeechId ? "1. Tale" : "2. Spyttsekresjon",
                // One fact, so the whole variable has a section and its contents nav a link to test.
                KildeName = "Als registeret",
            });
    }

    /// <summary>One variable as two rows, from Lungekreft and from Livmorhals (Fhi.Metadata-d07al.1).</summary>
    private sealed class TwoRowClient : EmptyMuninExplorerClient
    {
        public static readonly Guid VariableId = Guid.NewGuid();
        public static readonly Guid Lungekreft = Guid.NewGuid();
        public static readonly Guid Livmorhals = Guid.NewGuid();

        private static VariableSummary Row(Guid datasamling, string name) => new()
        {
            Id = VariableId,
            RowKey = $"{VariableId}:{datasamling}",
            Code = "V_KREG.S_DATOOPRPRIMAR",
            PreferredTerm = "Operasjonsdato for primærtumor",
            DatasamlingId = datasamling,
            DatasamlingName = name,
        };

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new Page<VariableSummary>
            {
                Items = [Row(Lungekreft, "Lungekreft"), Row(Livmorhals, "Livmorhals")],
                TotalCount = 2,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            });

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Operasjonsdato for primærtumor" });
    }

    [Fact]
    public void Selection_WhenTheReaderOpensTheSecondRowOfAVariable_ThenTheLinkNamesItsDatasamling()
    {
        Services.AddSingleton<IMuninExplorerClient>(new TwoRowClient());
        Services.AddScoped<VariableListState>();
        Prepare();
        Navigation.NavigateTo("http://localhost/variabler");
        var cut = Render<VariableExplorer>();

        Rows(cut)[1].Click();

        Assert.Equal(
            $"/variabler?variabelId={TwoRowClient.VariableId}&datasamlingId={TwoRowClient.Livmorhals}", Mirrored());
    }

    [Fact]
    public void Selection_WhenALinkNamesTheVariableAndItsDatasamling_ThenOnlyThatRowIsShownOpen()
    {
        // The shared variable link: the other datasamling's row of the same code is left out until «Vis alle treff».
        Services.AddSingleton<IMuninExplorerClient>(new TwoRowClient());
        Services.AddScoped<VariableListState>();
        Prepare();
        Navigation.NavigateTo(
            $"http://localhost/variabler?variabelId={TwoRowClient.VariableId}&datasamlingId={TwoRowClient.Livmorhals}");
        var cut = Render<VariableExplorer>();

        Assert.Equal(["true"], Rows(cut).Select(r => r.GetAttribute("aria-expanded")));
    }

    [Fact]
    public void Selection_WhenAnOlderLinkNamesOnlyTheVariable_ThenItsFirstRowOpensAndTheLinkGainsTheDatasamling()
    {
        Services.AddSingleton<IMuninExplorerClient>(new TwoRowClient());
        Services.AddScoped<VariableListState>();
        Prepare();
        Navigation.NavigateTo($"http://localhost/variabler?variabelId={TwoRowClient.VariableId}");
        var cut = Render<VariableExplorer>();

        Assert.Equal(["true", "false"], Rows(cut).Select(r => r.GetAttribute("aria-expanded")));
        Assert.Equal(
            $"/variabler?variabelId={TwoRowClient.VariableId}&datasamlingId={TwoRowClient.Lungekreft}", Mirrored());
    }

    /// <inheritdoc cref="RenderExplorer"/>
    private IRenderedComponent<VariableExplorer> RenderVariables(
        string url,
        Action<ComponentParameterCollectionBuilder<VariableExplorer>>? parameters = null,
        TwoVariableClient? client = null)
    {
        Services.AddSingleton<IMuninExplorerClient>(client ?? new TwoVariableClient());
        Services.AddScoped<VariableListState>();
        Prepare();
        Navigation.NavigateTo(url);

        return Render<VariableExplorer>(b => parameters?.Invoke(b));
    }

    /// <summary>The rows' name buttons, the disclosures that open a variable's panel.</summary>
    private static IReadOnlyList<IElement> Rows(IRenderedComponent<VariableExplorer> cut) =>
        cut.FindAll("ul.munin-explorer-data-list button.munin-explorer-dataitem-main__name");

    [Theory]
    [InlineData(SortField.Code, "code")]
    [InlineData(SortField.Status, "status")]
    public void Restore_WhenALinkSortsOnAColumnThatStartsOff_ThenThatColumnIsShownCarryingAriaSort(
        SortField sort, string key)
    {
        // The link as ExplorerUrlState itself writes it, so a change to the token breaks this
        // rather than leaving it testing a spelling nothing produces. (Fhi.Metadata-jqarq)
        var query = new ExplorerUrlState { Sort = sort }.ToQueryString();

        var cut = RenderVariables($"http://localhost/?{query}");

        var sorted = Assert.Single(cut.FindAll("[aria-sort]"));

        Assert.Contains($"munin-explorer-dataitem-header__{key}", sorted.ClassList);
        Assert.Equal("ascending", sorted.GetAttribute("aria-sort"));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void Save_WhenTheHostSaysWhoTheReaderIs_ThenItReachesTheExplorerRatherThanBeingDropped(
        bool signedIn, int buttons)
    {
        // Signed out the button is absent either way, which is why this was invisible: the wrapper
        // declared no IsAuthenticated at all, so mounting it cost every host its saved lists and
        // the host could not put it back. (Fhi.Metadata-l1f2s)
        var cut = RenderVariables("http://localhost/variabler", b => b.Add(c => c.IsAuthenticated, signedIn));

        // The save button is in the open panel since Fhi.Metadata-35w0p.78.
        Rows(cut)[0].Click();

        Assert.Equal(buttons, cut.FindAll(".munin-explorer-detail button[aria-pressed]").Count);
    }

    [Fact]
    public void Heading_WhenTheHostSetsTheLevel_ThenItReachesTheExplorerToo()
    {
        // The level that keeps a page outline unbroken is only knowable at the mount site, and a
        // wrapper that swallowed it would force an h2 under whatever the host's last heading was.
        var cut = RenderVariables("http://localhost/variabler", b => b.Add(c => c.HeadingLevel, 3));

        Assert.Equal("Variabelutforsker", cut.Find("h3").TextContent);
    }

    [Fact]
    public void Selection_WhenTheReaderOpensAVariable_ThenThereIsSomethingToCopy()
    {
        var cut = RenderVariables("http://localhost/variabler");

        Rows(cut)[0].Click();

        Assert.Equal($"/variabler?variabelId={TwoVariableClient.SpeechId}", Mirrored());
    }

    [Fact]
    public void Variables_WhenTheWholeVariableIsOpened_ThenTheContentsNavPointsAtTheAddressTheMirrorWrote()
    {
        // The mirror image of the kilder test below, and the harder half of the bead: the mirror
        // moves the address bar with history.replaceState, so NavigationManager.Uri is still
        // /variabler and a link built from it would drop the ?variabelId= and reload the search.
        var cut = RenderVariables("http://localhost/variabler");

        Rows(cut)[0].Click();
        Whole(cut).Click();

        var contents = cut.FindAll(".munin-explorer-page__toc a");

        Assert.NotEmpty(contents);
        Assert.All(contents, link => Assert.StartsWith(
            Mirrored() + "#", link.GetAttribute("href"), StringComparison.Ordinal));
        Assert.Equal($"/variabler?variabelId={TwoVariableClient.SpeechId}", Mirrored());
    }

    /// <summary>The open panel's "Vis hele variabelen" button, which swaps the list for the view.</summary>
    /// <remarks>
    /// By its words rather than by index, as VariableSearchTest finds it: it is drawn after the
    /// owner toggles in the same block, so a rename fails here rather than moving the press.
    /// </remarks>
    private static IElement Whole(IRenderedComponent<VariableExplorer> cut) =>
        cut.FindAll(".munin-explorer-detail > button")
           .Single(b => b.TextContent.Contains("hele variabelen", StringComparison.Ordinal));

    [Fact]
    public void Selection_WhenALinkCarriesAVariable_ThenItOpensWithTheSearchAroundItIntact()
    {
        var cut = RenderVariables(
            $"http://localhost/variabler?search=svelging&variabelId={TwoVariableClient.SalivaId}");

        Assert.Equal("true", Rows(cut)[1].GetAttribute("aria-expanded"));
        Assert.NotEmpty(cut.FindAll(".munin-explorer-detail"));
    }

    [Fact]
    public void Selection_WhenAHostDeclinesTheVariableKey_ThenItsOwnValueIsLeftWhereItIs()
    {
        // Declinable for the reason ?search= is: a host with a variable page of its own may already
        // mean something by ?variabelId=. Declining it does not close the panel, only keep it out
        // of the link.
        var cut = RenderVariables("http://localhost/variabler?variabelId=vertens-egen",
                                  b => b.Add(c => c.DeclinedKeys, ["variabelId"]));

        Rows(cut)[0].Click();

        Assert.NotEmpty(cut.FindAll(".munin-explorer-detail"));
        Assert.Equal("/variabler?variabelId=vertens-egen", Mirrored());
    }

    [Fact]
    public void Selection_WhenAHostDeclinesTheInstrumentKey_ThenItsOwnValueIsLeftWhereItIs()
    {
        // Declining this one cannot leave the link alone the way ?variabelId= can: the whole of an
        // instrument address is that single key, so an href built anyway would be the page the
        // reader is on, carrying the host's own value back out. None is offered instead.
        var cut = RenderVariables("http://localhost/variabler?instrumentId=vertens-egen",
                                  b => b.Add(c => c.DeclinedKeys, ["instrumentId"]));

        Assert.Null(cut.FindComponent<VariableSearch>().Instance.InstrumentHref);
        Assert.Equal("/variabler?instrumentId=vertens-egen", Mirrored());
    }

    [Fact]
    public void Selection_WhenTheReaderLeavesAnInstrument_ThenTheKeyGoesRatherThanGoingStale()
    {
        // The address a shared link carries opens the page; leaving has to take the key back out,
        // for the reason a closed variable's does. The rest of the view is untouched, because
        // nothing under the instrument was ever torn down.
        var instrument = Guid.NewGuid();
        var cut = RenderVariables($"http://localhost/variabler?search=svelging&instrumentId={instrument}");

        Assert.Equal($"/variabler?search=svelging&instrumentId={instrument}", Mirrored());

        cut.Find(".munin-explorer-drilldown button").Click();

        Assert.Equal("/variabler?search=svelging", Mirrored());
    }

    [Fact]
    public void Selection_WhenTheReaderClosesTheVariable_ThenTheKeyGoesRatherThanGoingStale()
    {
        // A URL still naming a closed variable sends the next reader somewhere the sender was not.
        var cut = RenderVariables(
            $"http://localhost/variabler?search=svelging&variabelId={TwoVariableClient.SpeechId}");

        Rows(cut)[0].Click();

        Assert.Equal("/variabler?search=svelging", Mirrored());
    }

    /// <summary>A navigation manager mounted under a path base, which bUnit's own cannot be.</summary>
    private sealed class BasedNavigationManager : NavigationManager
    {
        public BasedNavigationManager(string baseUri, string uri) => Initialize(baseUri, uri);

        /// <summary>Where the component asked to go, absolute, or null if it never asked.</summary>
        public string? Went { get; private set; }

        protected override void NavigateToCore(string uri, bool forceLoad) => Went = ToAbsoluteUri(uri).ToString();
    }

    /// <summary>
    /// A row in the kilde list. <paramref name="datasamlinger"/> is what decides whether it has a
    /// drawer at all — <c>KildeSearch.CanExpand</c> draws no toggle on a kilde with none.
    /// </summary>
    // Twelve variables a datasamling, as OneKildeClient's detail carries: a kilde at 0 draws no drawer link (l9l2n.184).
    private static KildeSummary Kilde(Guid id, string name, int datasamlinger = 0, string code = "") =>
        new() { Id = id, Name = name, Code = code, DatasamlingCount = datasamlinger, TotalVariables = 12 * datasamlinger };

    /// <summary>Answers with one kilde, so there is a row to open and a selection to hand over.</summary>
    /// <remarks>
    /// And one datasamling under it, because the drill-in Kelda offers out of a kilde is a link
    /// this component builds the address for — the tree has to have a node to hang it on.
    /// </remarks>
    private sealed class OneKildeClient(
        Guid id, Guid? datasamling = null, bool expandable = false, string code = "", bool resolves = true,
        TaskCompletionSource<Guid?>? held = null, Queue<TaskCompletionSource<Guid?>>? lookups = null,
        string? datasamlingCode = null, (Guid Id, string Code)? second = null)
        : EmptyMuninExplorerClient
    {
        public int DetailFetches { get; private set; }

        public Guid? LastDetailId { get; private set; }

        public bool DetailFails { get; set; }

        public override Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
            string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KildeSummary>>([Kilde(id, "Als registeret", expandable ? 1 : 0, code)]);

        public override Task<Guid?> FindKildeIdByCodeAsync(string linkCode, CancellationToken cancellationToken = default) =>
            lookups is { Count: > 0 } ? lookups.Dequeue().Task : held?.Task ?? Task.FromResult<Guid?>(
                resolves && code.Length > 0 && (string.Equals(linkCode, code[2..], StringComparison.OrdinalIgnoreCase) || string.Equals(linkCode, code, StringComparison.OrdinalIgnoreCase)) ? id : null);

        public override Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default)
        {
            DetailFetches++;
            LastDetailId = id;
            return DetailFails ? Task.FromException<KildeDetail?>(new HttpRequestException("503")) : Task.FromResult<KildeDetail?>(new KildeDetail
            {
                Id = id,
                Code = code,
                PreferredTerm = "Als registeret",
                Datasamlinger = datasamling is { } coded && datasamlingCode is not null
                    ? second is { } other
                        ? [new() { Id = coded, Code = datasamlingCode, Name = "Inklusjon", VariableCount = 12 },
                           new() { Id = other.Id, Code = other.Code, Name = "Oppfølging", VariableCount = 3 }]
                        : [new() { Id = coded, Code = datasamlingCode, Name = "Inklusjon", VariableCount = 12 }]
                    : expandable ? [new() { Name = "Inklusjon", VariableCount = 12 }] : [],
            });
        }

        public override Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeHierarchy?>(datasamling is { } open
                ? new KildeHierarchy
                {
                    KildeId = id,
                    DirectDatasamlinger = [new() { Id = open, Name = "Inklusjon" }]
                }
                : new KildeHierarchy { KildeId = id });

        /// <remarks>
        /// Named parent and all: <c>KildeSearch.DatasamlingTrail</c> drops the middle step when
        /// <c>parentKildeNavn</c> is blank, and a one-crumb trail asserts only the list's address.
        /// </remarks>
        public override Task<DatasamlingDetail?> GetDatasamlingAsync(Guid collectionId, CancellationToken cancellationToken = default) =>
            Task.FromResult<DatasamlingDetail?>(new()
            {
                Id = collectionId,
                Code = "K_ALS.INKLUSJON",
                PreferredTerm = "Inklusjon",
                ParentKildeName = "Als registeret",
                ParentKildeId = id,
                VariableCount = 12,
            });
    }

    /// <summary>The kildeutforsker at <paramref name="url"/>, over a kilde with one datasamling.</summary>
    private IRenderedComponent<KildeExplorer> RenderKilder(Guid kilde, Guid datasamling, string url)
    {
        Services.AddSingleton<IMuninExplorerClient>(new OneKildeClient(kilde, datasamling));
        Prepare();
        Navigation.NavigateTo(url);

        return Render<KildeExplorer>();
    }

    /// <inheritdoc cref="RenderExplorer"/>
    private IRenderedComponent<KildeExplorer> RenderKilder(
        Guid id, string url,
        Action<ComponentParameterCollectionBuilder<KildeExplorer>>? parameters = null)
    {
        Services.AddSingleton<IMuninExplorerClient>(new OneKildeClient(id));
        Prepare();
        Navigation.NavigateTo(url);

        return Render<KildeExplorer>(b => parameters?.Invoke(b));
    }

    // Back and Forward (Fhi.Metadata-l9l2n.124): opening a kilde or a variable from the list is a
    // history entry of its own; filters, order and paging still replace the one they are on.

    private int Pushes() => JSInterop.Invocations["history.pushState"].Count;

    private int Backs() => JSInterop.Invocations["history.back"].Count;

    [Fact]
    public void History_WhenAKildeIsOpenedFromTheList_ThenItIsANewEntryAndClosingItIsBack()
    {
        var id = Guid.NewGuid();
        var cut = RenderKilder(id, "http://localhost/kilder");

        cut.Find(".munin-explorer-kilder__name").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, Pushes()));
        Assert.Equal($"/kilder?kilde={id}", JSInterop.Invocations["history.pushState"][^1].Arguments[2]);

        cut.Find(".munin-explorer-kilder__back").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, Backs()));
        Assert.Equal(1, Pushes());
    }

    [Fact]
    public void History_WhenAKildeArrivedInTheAddress_ThenClosingItReplacesRatherThanLeavingThePage()
    {
        // Nothing was pushed here, so the entry before it may be another site: Back would leave.
        var id = Guid.NewGuid();
        var cut = RenderKilder(id, $"http://localhost/kilder?kilde={id}");

        cut.Find(".munin-explorer-kilder__back").Click();

        cut.WaitForAssertion(() => Assert.Equal("/kilder", Mirrored()));
        Assert.Equal(0, Backs());
        Assert.Equal(0, Pushes());
    }

    // A CMS host mounts KildeExplorer, which dropped the level a page without a heading of its own needs: the explorer's
    // title is then the page's h1 and the open kilde one below (Fhi.Metadata-l9l2n.135).
    [Theory]
    [InlineData(null, "H2", 3)]
    [InlineData(1, "H1", 2)]
    public void HeadingLevel_WhenAHostPassesIt_ThenTheTitleAndTheOpenKildeFollow(int? level, string titleTag, int kildeLevel)
    {
        var id = Guid.NewGuid();
        var cut = RenderKilder(id, $"http://localhost/kilder?kilde={id}",
            b =>
            {
                if (level is { } given)
                {
                    b.Add(c => c.HeadingLevel, given);
                }
            });

        cut.WaitForAssertion(() => Assert.Equal(kildeLevel, cut.FindComponent<KildeView>().Instance.HeadingLevel));
        var titleId = cut.Find("[aria-labelledby]").GetAttribute("aria-labelledby");
        Assert.Equal(titleTag, cut.Find($"#{titleId}").TagName);
        if (level == 1)
        {
            Assert.Single(cut.FindAll("h1")); // DetailToc's own headings are h2 whatever the level (Fhi.Metadata-l9l2n.136)
        }
    }

    [Fact]
    public void History_WhenBackArrivesAtTheList_ThenTheKildeClosesAndForwardOpensItAgain()
    {
        var id = Guid.NewGuid();
        var cut = RenderKilder(id, "http://localhost/kilder");

        cut.Find(".munin-explorer-kilder__name").Click();
        cut.WaitForAssertion(() => Assert.Equal(1, Pushes()));

        Navigation.NavigateTo("http://localhost/kilder");
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".munin-explorer-drilldown")));

        Navigation.NavigateTo($"http://localhost/kilder?kilde={id}");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-drilldown")));
        Assert.Equal(1, Pushes());
    }

    [Fact]
    public void History_WhenALinkLeadsFromAnOpenedKildeToAnother_ThenClosingThatOneReplacesRatherThanGoingBack()
    {
        // Back from the second kilde would land on the first one, not the list.
        var id = Guid.NewGuid();
        var cut = RenderKilder(id, "http://localhost/kilder");

        cut.Find(".munin-explorer-kilder__name").Click();
        cut.WaitForAssertion(() => Assert.Equal(1, Pushes()));

        Navigation.NavigateTo($"http://localhost/kilder?kilde={Guid.NewGuid()}");
        cut.WaitForAssertion(() => cut.Find(".munin-explorer-kilder__back").Click());

        cut.WaitForAssertion(() => Assert.Equal("/kilder", Mirrored()));
        Assert.Equal(0, Backs());
    }

    [Fact]
    public void History_WhenAHostParameterArrivesOnAnOpenKildeWithNoMark_ThenClosingReplacesRatherThanGoingBack()
    {
        var id = Guid.NewGuid();
        var cut = RenderKilder(id, "http://localhost/kilder");

        cut.Find(".munin-explorer-kilder__name").Click();
        cut.WaitForAssertion(() => Assert.Equal(1, Pushes()));
        Navigation.NavigateTo($"http://localhost/kilder?kilde={id}&utm_source=x");
        cut.WaitForAssertion(() => cut.Find(".munin-explorer-kilder__back").Click());

        cut.WaitForAssertion(() => Assert.Equal("/kilder?utm_source=x", Mirrored()));
        Assert.Equal(0, Backs());
    }

    [Fact]
    public void History_WhenForwardReturnsToAKildeOpenedFromTheList_ThenClosingItIsBackAgain()
    {
        var id = Guid.NewGuid();
        var cut = RenderKilder(id, "http://localhost/kilder");

        cut.Find(".munin-explorer-kilder__name").Click();
        cut.WaitForAssertion(() => Assert.Equal(1, Pushes()));

        Navigation.NavigateTo("http://localhost/kilder");
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".munin-explorer-drilldown")));
        Navigation.NavigateTo(
            $"http://localhost/kilder?kilde={id}",
            new NavigationOptions { HistoryEntryState = UrlMirror.OpenedFromList });
        cut.WaitForAssertion(() => cut.Find(".munin-explorer-kilder__back").Click());

        cut.WaitForAssertion(() => Assert.Equal(1, Backs()));
    }

    [Fact]
    public void History_WhenForwardReturnsToACodedKildeOpenedFromTheList_ThenClosingItIsBackAgain()
    {
        // The entry the list pushed carries the code (?kilde=als), and Forward onto it is still one the list opened.
        var id = Guid.NewGuid();
        Services.AddSingleton<IMuninExplorerClient>(new OneKildeClient(id, code: "K_ALS"));
        Prepare();
        Navigation.NavigateTo("http://localhost/kilder");
        var cut = Render<KildeExplorer>();

        cut.Find(".munin-explorer-kilder__name").Click();
        cut.WaitForAssertion(() => Assert.Equal(1, Pushes()));
        cut.WaitForAssertion(() => Assert.Equal("/kilder?kilde=als", Mirrored()));
        Assert.Equal(1, Pushes());

        Navigation.NavigateTo("http://localhost/kilder");
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".munin-explorer-drilldown")));
        Navigation.NavigateTo(
            "http://localhost/kilder?kilde=als",
            new NavigationOptions { HistoryEntryState = UrlMirror.OpenedFromList });
        cut.WaitForAssertion(() => cut.Find(".munin-explorer-kilder__back").Click());

        cut.WaitForAssertion(() => Assert.Equal(1, Backs()));
    }

    private IRenderedComponent<KildeExplorer> RenderCoded(OneKildeClient client, string url)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Prepare();
        Navigation.NavigateTo(url);
        return Render<KildeExplorer>();
    }

    [Fact]
    public void Code_WhenTheResolverCannotConfirmIt_ThenTheAddressKeepsTheId()
    {
        // The interface's default resolver, or a Munin without the code route: a learned code alone is no working link.
        var id = Guid.NewGuid();
        var cut = RenderCoded(new OneKildeClient(id, code: "K_ALS", resolves: false), $"http://localhost/kilder?kilde={id}");

        cut.WaitForAssertion(() => Assert.Equal($"/kilder?kilde={id}", Mirrored()));
    }

    [Fact]
    public void Code_WhenItsLookupFails_ThenTheAddressStandsAndThePressOpensTheKilde()
    {
        // It was read as «not found», which says something of the kilde that nobody has answered (Fhi.Metadata-l9l2n.258).
        var id = Guid.NewGuid();
        TaskCompletionSource<Guid?> down = new(), up = new();
        down.SetException(new HttpRequestException("503"));
        up.SetResult(id);
        var cut = RenderCoded(new OneKildeClient(id, code: "K_ALS", lookups: new([down, up])), "http://localhost/kilder?kilde=als");

        var retry = cut.WaitForElement(".munin-explorer-retry");
        Assert.Contains("Kunne ikke hente det lenken viser til nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.EndsWith("?kilde=als", Navigation.Uri, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));

        retry.Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-drilldown")));
        Assert.Empty(cut.FindAll(".munin-explorer-retry"));

        // The button pressed is gone, so focus goes to what took its place rather than to the top of the page.
        // Read off the field: bUnit empties the reference's attribute once the element is drawn again.
        var region = typeof(KildeSearch).GetField("_detailRegion", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        cut.WaitForAssertion(() => Assert.Equal(
            ((ElementReference)region.GetValue(cut.FindComponent<KildeSearch>().Instance)!).Id,
            ((ElementReference)Assert.Single(JSInterop.Invocations["Blazor._internal.domWrapper.focus"]).Arguments[0]!).Id));
    }

    [Fact]
    public async Task Code_WhenTheLookupFailsAgain_ThenTheAlertSaysItIsTriedAndThenThatItFailed()
    {
        // The same sentence left standing is no change, so a screen reader would not hear the second failure.
        var id = Guid.NewGuid();
        TaskCompletionSource<Guid?> down = new(), again = new(TaskCreationOptions.RunContinuationsAsynchronously);
        down.SetException(new HttpRequestException("503"));
        var cut = RenderCoded(new OneKildeClient(id, code: "K_ALS", lookups: new([down, again])), "http://localhost/kilder?kilde=als");

        var press = cut.WaitForElement(".munin-explorer-retry").ClickAsync(new());

        Assert.Equal("Prøver igjen …", cut.Find("[role=alert] p").TextContent);
        Assert.Equal("true", cut.Find(".munin-explorer-retry").GetAttribute("aria-disabled"));

        again.SetException(new HttpRequestException("503"));
        await press;

        Assert.Contains("Kunne ikke hente det lenken viser til nå.", cut.Find("[role=alert] p").TextContent, StringComparison.Ordinal);
        Assert.Null(cut.Find(".munin-explorer-retry").GetAttribute("aria-disabled"));
        Assert.EndsWith("?kilde=als", Navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Kilder_WhenTheDatasamlingCannotBeLookedUp_ThenTheAddressStandsAndThePressOpensIt(bool kildeByCode)
    {
        // Read as «not found» before. A kilde already found is not asked for again: the queue answers its code once.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();
        TaskCompletionSource<Guid?> found = new();
        found.SetResult(kilde);
        var client = new OneKildeClient(
            kilde, datasamling, code: "K_ALS", resolves: false, lookups: new([found]), datasamlingCode: "K_ALS.INKLUSJON")
        {
            DetailFails = true,
        };
        var address = $"/kilder?kilde={(kildeByCode ? "als" : kilde)}&datasamling=K_ALS.INKLUSJON";
        var cut = RenderCoded(client, "http://localhost" + address);

        var retry = cut.WaitForElement(".munin-explorer-retry");
        Assert.Contains("Kunne ikke hente det lenken viser til nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.EndsWith(address, Navigation.Uri, StringComparison.Ordinal);
        Assert.Empty(cut.FindComponents<KildeSearch>());

        client.DetailFails = false;
        retry.Click();

        cut.WaitForAssertion(() => Assert.Equal(datasamling, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        Assert.Equal(kilde, cut.FindComponent<KildeSearch>().Instance.SelectedKildeId);
    }

    [Fact]
    public void Code_WhenAnIdLinkCarriesASection_ThenTheRewriteToTheCodeKeepsIt()
    {
        var id = Guid.NewGuid();
        var cut = RenderCoded(new OneKildeClient(id, code: "K_ALS"), $"http://localhost/kilder?kilde={id}#munin-explorer-metadata");

        cut.WaitForAssertion(() => Assert.Equal("/kilder?kilde=als#munin-explorer-metadata", Mirrored()));
    }

    [Fact]
    public void Code_WhenOnlyASectionIsAddedToAResolvedCode_ThenTheViewIsKept()
    {
        var id = Guid.NewGuid();
        var client = new OneKildeClient(id, code: "K_ALS");
        var cut = RenderCoded(client, "http://localhost/kilder?kilde=als");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-drilldown")));
        var fetches = client.DetailFetches;

        Navigation.NavigateTo("http://localhost/kilder?kilde=als#munin-explorer-metadata");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-drilldown")));
        Assert.Equal(fetches, client.DetailFetches);
    }

    [Fact]
    public void Code_WhenAnOlderLookupOfTheSameCodeLandsLast_ThenItDoesNotUndoTheNewerAnswer()
    {
        // ?kilde=als, Back, Forward to it again: two lookups of one code; the first ends in nothing, after the second opened.
        var id = Guid.NewGuid();
        TaskCompletionSource<Guid?> first = new(), second = new();
        var client = new OneKildeClient(id, code: "K_ALS", lookups: new([first, second]));
        var cut = RenderCoded(client, "http://localhost/kilder");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-kilder__name")));

        Navigation.NavigateTo("http://localhost/kilder?kilde=als");
        Navigation.NavigateTo("http://localhost/kilder");
        Navigation.NavigateTo("http://localhost/kilder?kilde=als");

        // The older lookup lands while the newer one is still out; only the newer may decide.
        cut.InvokeAsync(() => first.SetResult(null));
        cut.InvokeAsync(() => second.SetResult(id));

        // The fake answers any id, so the not-found path (an empty id) is told apart by what was fetched.
        cut.WaitForAssertion(() => Assert.Equal(id, client.LastDetailId));
        Assert.NotEmpty(cut.FindAll(".munin-explorer-drilldown"));
    }

    [Fact]
    public void Code_WhenAHostParameterIsAddedToTheFullCodeTheLinkUsed_ThenTheViewIsKept()
    {
        // Opened as ?kilde=K_ALS, the address then shows als; the host still builds on K_ALS, which names the same kilde.
        var id = Guid.NewGuid();
        var client = new OneKildeClient(id, code: "K_ALS");
        var cut = RenderCoded(client, "http://localhost/kilder?kilde=K_ALS");
        cut.WaitForAssertion(() => Assert.Equal("/kilder?kilde=als", Mirrored()));
        var fetches = client.DetailFetches;

        Navigation.NavigateTo("http://localhost/kilder?kilde=K_ALS&utm_source=x");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-drilldown")));
        Assert.Equal(fetches, client.DetailFetches);
    }

    [Fact]
    public void Code_WhenTheReaderLeavesBeforeItResolves_ThenTheLateAnswerOpensNothing()
    {
        var id = Guid.NewGuid();
        var held = new TaskCompletionSource<Guid?>();
        var cut = RenderCoded(new OneKildeClient(id, code: "K_ALS", held: held), "http://localhost/kilder");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-kilder__name")));

        Navigation.NavigateTo("http://localhost/kilder?kilde=als");
        Navigation.NavigateTo("http://localhost/kilder");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-kilder__name")));
        cut.InvokeAsync(() => held.SetResult(id));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-kilder__name")));
        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));
        Assert.DoesNotContain("kilde=", Mirrored() ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void History_WhenAVariableIsOpenedFromTheList_ThenItIsANewEntryAndCollapsingItIsBack()
    {
        var cut = RenderVariables("http://localhost/variabler");

        Rows(cut)[0].Click();

        cut.WaitForAssertion(() => Assert.Equal(1, Pushes()));
        Assert.Equal($"/variabler?variabelId={TwoVariableClient.SpeechId}", Mirrored());

        Rows(cut)[0].Click();

        cut.WaitForAssertion(() => Assert.Equal(1, Backs()));
    }

    [Fact]
    public void History_WhenAVariableArrivedInTheAddress_ThenCollapsingItReplacesRatherThanLeavingThePage()
    {
        var cut = RenderVariables($"http://localhost/variabler?variabelId={TwoVariableClient.SpeechId}");

        cut.WaitForAssertion(() => Assert.Equal("true", Rows(cut)[0].GetAttribute("aria-expanded")));
        Rows(cut)[0].Click();

        cut.WaitForAssertion(() => Assert.Equal("/variabler", Mirrored()));
        Assert.Equal(0, Backs());
        Assert.Equal(0, Pushes());
    }

    [Fact]
    public void History_WhenTheListIsSortedWhileAVariableIsOpen_ThenCollapsingKeepsTheSortRatherThanGoingBack()
    {
        // Back would return to the entry pushed with the old order and undo the sort.
        var cut = RenderVariables("http://localhost/variabler");

        Rows(cut)[0].Click();
        cut.WaitForAssertion(() => Assert.Equal(1, Pushes()));

        cut.Find(".munin-explorer-dataitem-header__name .munin-explorer-dataitem-header__button").Click();
        cut.WaitForAssertion(() => Assert.Contains("sort=", Mirrored(), StringComparison.Ordinal));

        Rows(cut)[0].Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("variabelId", Mirrored(), StringComparison.Ordinal));
        Assert.Contains("sort=", Mirrored(), StringComparison.Ordinal);
        Assert.Equal(0, Backs());
    }

    [Fact]
    public void History_WhenTheHostDeclinesTheVariableKey_ThenOpeningPushesNothingAndCollapsingDoesNotGoBack()
    {
        var cut = RenderVariables("http://localhost/variabler", b => b.Add(c => c.DeclinedKeys, ["variabelId"]));

        Rows(cut)[0].Click();
        cut.WaitForAssertion(() => Assert.Equal("true", Rows(cut)[0].GetAttribute("aria-expanded")));
        Rows(cut)[0].Click();
        cut.WaitForAssertion(() => Assert.Equal("false", Rows(cut)[0].GetAttribute("aria-expanded")));

        Assert.Equal(0, Pushes());
        Assert.Equal(0, Backs());
    }

    [Fact]
    public void History_WhenTheListIsSortedUnderAnOpenVariable_ThenTheEntryLosesItsMarkSoForwardCannotGoBackOverTheSort()
    {
        var cut = RenderVariables("http://localhost/variabler");

        Rows(cut)[0].Click();
        cut.WaitForAssertion(() => Assert.Equal(1, Pushes()));
        cut.Find(".munin-explorer-dataitem-header__name .munin-explorer-dataitem-header__button").Click();

        cut.WaitForAssertion(() => Assert.Contains("sort=", Mirrored(), StringComparison.Ordinal));
        Assert.Null(JSInterop.Invocations["history.replaceState"][^1].Arguments[0]);
    }

    [Fact]
    public void History_WhenAHostParameterArrivesOnAnOpenVariableWithNoMark_ThenCollapsingReplacesRatherThanGoingBack()
    {
        var cut = RenderVariables("http://localhost/variabler");

        Rows(cut)[0].Click();
        cut.WaitForAssertion(() => Assert.Equal(1, Pushes()));
        Navigation.NavigateTo($"http://localhost/variabler?variabelId={TwoVariableClient.SpeechId}&utm_source=x");
        cut.WaitForAssertion(() => Assert.Equal("true", Rows(cut)[0].GetAttribute("aria-expanded")));

        Rows(cut)[0].Click();

        cut.WaitForAssertion(() => Assert.Equal("false", Rows(cut)[0].GetAttribute("aria-expanded")));
        Assert.Equal(0, Backs());
    }

    [Fact]
    public async Task History_WhenASortLeftRunningFinishesAfterBack_ThenItDoesNotWriteOverTheRestoredList()
    {
        // The search Back remounted still has the sort's request out; when it lands it must not
        // reach the explorer's new state.
        var sorted = new TaskCompletionSource();
        var cut = RenderVariables("http://localhost/variabler", client: new TwoVariableClient(sorted));

        Rows(cut)[0].Click();
        cut.WaitForAssertion(() => Assert.Equal(1, Pushes()));
        cut.Find(".munin-explorer-dataitem-header__name .munin-explorer-dataitem-header__button").Click();
        Navigation.NavigateTo("http://localhost/variabler");
        cut.WaitForAssertion(() => Assert.Equal("false", Rows(cut)[0].GetAttribute("aria-expanded")));

        sorted.SetResult();
        await cut.InvokeAsync(() => { });
        cut.Render();

        Assert.DoesNotContain("sort=", Mirrored() ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void History_WhenBackArrivesAtTheVariableList_ThenTheRowIsClosedAgain()
    {
        // VariableSearch reads the open row once, so the explorer remounts it on the address (Fhi.Metadata-l9l2n.124).
        var cut = RenderVariables("http://localhost/variabler");

        Rows(cut)[0].Click();
        cut.WaitForAssertion(() => Assert.Equal("true", Rows(cut)[0].GetAttribute("aria-expanded")));

        Navigation.NavigateTo("http://localhost/variabler");

        cut.WaitForAssertion(() => Assert.Equal("false", Rows(cut)[0].GetAttribute("aria-expanded")));
    }

    [Fact]
    public void Kilder_WhenALinkCarriesAKilde_ThenThatKildeIsOpen()
    {
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, $"http://localhost/kilder?kilde={id}");

        Assert.NotEmpty(cut.FindAll(".munin-explorer-drilldown"));
    }

    [Fact]
    public void Kilder_WhenALinkCarriesADatasamlingBesideItsKilde_ThenItOpensAndTheAddressKeepsBoth()
    {
        // The whole claim of ?datasamling=: a link pasted into a fresh tab lands on the same page,
        // and the address it rewrites still names the kilde the reader can go back out to.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?kilde={kilde}&datasamling={datasamling}");

        Assert.NotEmpty(cut.FindAll(".munin-explorer-datasamling"));
        Assert.Equal($"/kilder?kilde={kilde}&datasamling={datasamling}", Mirrored());
    }

    // Helsedata links to a datasamling by its code, the same link in test and prod (Fhi.Metadata-l9l2n.171).
    [Theory]
    [InlineData("K_ALS.INKLUSJON")]
    [InlineData("k_als.inklusjon")]
    public void Kilder_WhenALinkNamesTheDatasamlingByItsCode_ThenItOpensAndTheAddressKeepsTheCode(string linked)
    {
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();
        var cut = RenderCoded(new OneKildeClient(kilde, datasamling, datasamlingCode: "K_ALS.INKLUSJON"),
                              $"http://localhost/kilder?kilde={kilde}&datasamling={linked}");

        cut.WaitForAssertion(() => Assert.Equal(datasamling, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        cut.WaitForAssertion(() => Assert.Equal($"/kilder?kilde={kilde}&datasamling={linked}", Mirrored()));
    }

    [Fact]
    public void Kilder_WhenBothKeysAreCodes_ThenTheKildeAndThenItsDatasamlingOpen()
    {
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();
        var cut = RenderCoded(new OneKildeClient(kilde, datasamling, code: "K_ALS", datasamlingCode: "K_ALS.INKLUSJON"),
                              "http://localhost/kilder?kilde=als&datasamling=K_ALS.INKLUSJON");

        cut.WaitForAssertion(() => Assert.Equal(datasamling, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        cut.WaitForAssertion(() => Assert.Equal("/kilder?kilde=als&datasamling=K_ALS.INKLUSJON", Mirrored()));
    }

    [Fact]
    public void Kilder_WhenTheDatasamlingCodeNamesNone_ThenTheNotFoundViewAndTheAddressKeepsWhatWasTyped()
    {
        // The kilde's one datasamling has another code; a Munin without the field sends null, which matches nothing either.
        var kilde = Guid.NewGuid();
        var cut = RenderCoded(new OneKildeClient(kilde, Guid.NewGuid(), datasamlingCode: "K_ALS.INKLUSJON"),
                              $"http://localhost/kilder?kilde={kilde}&datasamling=K_ALS.UKJENT");

        cut.WaitForAssertion(() => Assert.Equal(Guid.Empty, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        cut.WaitForAssertion(() => Assert.Equal($"/kilder?kilde={kilde}&datasamling=K_ALS.UKJENT", Mirrored()));
    }

    [Fact]
    public void Kilder_WhenANavigationArrivesWithADatasamlingCode_ThenItOpensWithoutAReload()
    {
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();
        var client = new OneKildeClient(kilde, datasamling, datasamlingCode: "K_ALS.INKLUSJON");
        var cut = RenderCoded(client, "http://localhost/kilder");
        var before = Mirrored();

        Navigation.NavigateTo($"http://localhost/kilder?kilde={kilde}&datasamling=k_als.inklusjon");

        cut.WaitForAssertion(() => Assert.Equal(datasamling, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        // The browser already shows the address it navigated to: nothing is written over it, neither the id nor a dropped key.
        Assert.Equal(before, Mirrored());
        Assert.Equal(1, client.DetailFetches);
    }

    [Fact]
    public void Kilder_WhenBackLeadsToAnotherDatasamlingCodeOfTheSameKilde_ThenThatOneOpens()
    {
        // A resolved code must not stand in for a different one under the same kilde.
        var kilde = Guid.NewGuid();
        var inklusjon = Guid.NewGuid();
        var oppfolging = Guid.NewGuid();
        var cut = RenderCoded(
            new OneKildeClient(kilde, inklusjon, datasamlingCode: "K_ALS.INKLUSJON", second: (oppfolging, "K_ALS.OPPFOLGING")),
            $"http://localhost/kilder?kilde={kilde}&datasamling=K_ALS.INKLUSJON");
        cut.WaitForAssertion(() => Assert.Equal(inklusjon, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));

        Navigation.NavigateTo($"http://localhost/kilder?kilde={kilde}&datasamling=K_ALS.OPPFOLGING");

        cut.WaitForAssertion(() => Assert.Equal(oppfolging, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
    }

    [Fact]
    public void Kilder_WhenAHostParameterIsAddedToALinkWhereBothKeysAreCodes_ThenTheViewIsKeptWithoutAnotherLookup()
    {
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();
        var client = new OneKildeClient(kilde, datasamling, code: "K_ALS", datasamlingCode: "K_ALS.INKLUSJON");
        var cut = RenderCoded(client, "http://localhost/kilder?kilde=als&datasamling=K_ALS.INKLUSJON");
        cut.WaitForAssertion(() => Assert.Equal(datasamling, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        var fetches = client.DetailFetches;

        Navigation.NavigateTo("http://localhost/kilder?kilde=als&datasamling=K_ALS.INKLUSJON&utm_source=x");

        cut.WaitForAssertion(() => Assert.Equal("/kilder?utm_source=x&kilde=als&datasamling=K_ALS.INKLUSJON", Mirrored()));
        Assert.Equal(datasamling, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId);
        Assert.Equal(fetches, client.DetailFetches);
    }

    [Fact]
    public void Kilder_WhenAHostParameterIsAddedToAResolvedDatasamlingCode_ThenTheViewIsKept()
    {
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();
        var client = new OneKildeClient(kilde, datasamling, datasamlingCode: "K_ALS.INKLUSJON");
        var cut = RenderCoded(client, $"http://localhost/kilder?kilde={kilde}&datasamling=K_ALS.INKLUSJON");
        cut.WaitForAssertion(() => Assert.Equal(datasamling, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        var fetches = client.DetailFetches;

        Navigation.NavigateTo($"http://localhost/kilder?kilde={kilde}&datasamling=K_ALS.INKLUSJON&utm_source=x");

        cut.WaitForAssertion(() => Assert.Equal($"/kilder?utm_source=x&kilde={kilde}&datasamling=K_ALS.INKLUSJON", Mirrored()));
        Assert.Equal(datasamling, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId);
        Assert.Equal(fetches, client.DetailFetches);
    }

    [Fact]
    public void Kilder_WhenTheKildeCodeNamesNoneBesideADatasamlingCode_ThenTheKildeIsNotFoundAndNoDatasamlingOpens()
    {
        var cut = RenderCoded(new OneKildeClient(Guid.NewGuid(), Guid.NewGuid(), code: "K_ALS", datasamlingCode: "K_ALS.INKLUSJON"),
                              "http://localhost/kilder?kilde=ukjent&datasamling=K_ALS.INKLUSJON");

        cut.WaitForAssertion(() => Assert.Equal(Guid.Empty, cut.FindComponent<KildeSearch>().Instance.SelectedKildeId));
        Assert.Null(cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId);
    }

    // Every form a host's link may take opens the same datasamling, and keeps it open (Fhi.Metadata-l9l2n.173).
    [Theory]
    [InlineData("id", "id")]
    [InlineData("id", "K_ALS.INKLUSJON")]
    [InlineData("als", "id")]
    [InlineData("als", "K_ALS.INKLUSJON")]
    [InlineData("k_als", "id")]
    [InlineData("k_als", "K_ALS.INKLUSJON")]
    [InlineData("K_ALS", "k_als.inklusjon")]
    [InlineData("ALS", "K_ALS.INKLUSJON")]
    [InlineData("als", "ALS.INKLUSJON")]
    [InlineData("k_als", "als.inklusjon")]
    [InlineData("id", "ALS.INKLUSJON")]
    public void Kilder_WhenALinkNamesTheKildeAndTheDatasamlingInAnyForm_ThenThatDatasamlingOpensAndStaysOpen(
        string kildeForm, string datasamlingForm)
    {
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();
        var kildeValue = kildeForm == "id" ? kilde.ToString() : kildeForm;
        var datasamlingValue = datasamlingForm == "id" ? datasamling.ToString() : datasamlingForm;
        var cut = RenderCoded(new OneKildeClient(kilde, datasamling, code: "K_ALS", datasamlingCode: "K_ALS.INKLUSJON"),
                              $"http://localhost/kilder?kilde={kildeValue}&datasamling={datasamlingValue}");

        cut.WaitForAssertion(() =>
        {
            var search = cut.FindComponent<KildeSearch>().Instance;
            Assert.Equal(kilde, search.SelectedKildeId);
            Assert.Equal(datasamling, search.SelectedDatasamlingId);
        });
        // Settled: the kilde's short form confirmed and written, and the datasamling still open in the form it came in.
        cut.WaitForAssertion(() => Assert.Equal($"/kilder?kilde=als&datasamling={datasamlingValue}", Mirrored()));
        Assert.Equal(datasamling, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId);
    }

    [Fact]
    public void Kilder_WhenBackSpellsTheOpenDatasamlingWithoutThePrefix_ThenTheViewIsKeptWithoutAnotherLookup()
    {
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();
        var client = new OneKildeClient(kilde, datasamling, datasamlingCode: "K_ALS.INKLUSJON");
        var cut = RenderCoded(client, $"http://localhost/kilder?kilde={kilde}&datasamling=K_ALS.INKLUSJON");
        cut.WaitForAssertion(() => Assert.Equal(datasamling, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        var fetches = client.DetailFetches;
        var arrival = cut.FindComponent<KildeSearch>().Instance;

        Navigation.NavigateTo($"http://localhost/kilder?kilde={kilde}&datasamling=ALS.INKLUSJON");

        cut.WaitForAssertion(() => Assert.Equal(datasamling, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        Assert.Same(arrival, cut.FindComponent<KildeSearch>().Instance);
        Assert.Equal(fetches, client.DetailFetches);
    }

    [Fact]
    public void Kilder_WhenTheDatasamlingCodeRepeatsThePrefixInside_ThenTheNotFoundViewAndTheAddressKeepsWhatWasTyped()
    {
        var kilde = Guid.NewGuid();
        var cut = RenderCoded(new OneKildeClient(kilde, Guid.NewGuid(), code: "K_ALS", datasamlingCode: "K_ALS.INKLUSJON"),
                              "http://localhost/kilder?kilde=als&datasamling=K_ALS.K_INKLUSJON");

        cut.WaitForAssertion(() => Assert.Equal(Guid.Empty, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        cut.WaitForAssertion(() => Assert.Equal("/kilder?kilde=als&datasamling=K_ALS.K_INKLUSJON", Mirrored()));
    }

    [Fact]
    public void Kilder_WhenALinkCarriesADatasamlingAndNoKilde_ThenItIsDroppedFromTheAddress()
    {
        // A datasamling opens in place of the kilde it belongs to, so one named on its own is a
        // view with no way back out. Dropped rather than opened, and the address says so.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?datasamling={datasamling}");

        Assert.Empty(cut.FindAll(".munin-explorer-datasamling"));
        Assert.Equal("/kilder", Mirrored());
    }

    [Fact]
    public void Kilder_WhenAKildeIsOpen_ThenItsTreesRouteCarriesBothKeysAndTheHostsOwnParameter()
    {
        // The one thing KildeSearch cannot work out for itself: which keys the address carries.
        // A link that dropped the host's own parameter would erase it on the drill-in.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?utm_source=nyhetsbrev&kilde={kilde}");

        Assert.Equal(
            $"/kilder?utm_source=nyhetsbrev&kilde={kilde}&datasamling={datasamling}",
            cut.Find("a.munin-explorer-hierarchy__open").GetAttribute("href"));
    }

    [Fact]
    public void Kilder_WhenTheReaderSortedBeforeOpeningAKilde_ThenTheBreadcrumbBackToTheListKeepsThatOrder()
    {
        // The trail's one new address, and the claim its doc makes: the crumb is built when it is
        // pressed, not when the component mounted, so it carries the order the reader left the list
        // in. One that silently re-sorted would undo work the word "Kildeutforsker" never mentions.
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, "http://localhost/kilder?utm_source=nyhetsbrev");

        Sort(cut, KildeSortOrder.Name);
        Sort(cut, KildeSortOrder.Name);

        cut.Find(".munin-explorer-kilder__name").Click();

        Assert.Equal(
            "/kilder?utm_source=nyhetsbrev&sort=Name&sortDir=Descending",
            cut.Find("nav.breadcrumbs a").GetAttribute("href"));
    }

    [Fact]
    public void Kilder_WhenADatasamlingIsOpen_ThenEachCrumbDropsTheKeysBelowItAndKeepsTheHostsOwn()
    {
        // Two steps in is the deepest the trail has to climb out of, and each crumb drops a
        // different amount: the kilde step keeps the key the list step drops, and a step that
        // dropped neither would send the reader back into the drill-in they pressed it to leave.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(
            kilde, datasamling, $"http://localhost/kilder?utm_source=nyhetsbrev&kilde={kilde}&datasamling={datasamling}");

        var trail = cut.FindAll("nav.breadcrumbs a");

        Assert.Equal("/kilder?utm_source=nyhetsbrev", trail[0].GetAttribute("href"));
        Assert.Equal($"/kilder?utm_source=nyhetsbrev&kilde={kilde}", trail[1].GetAttribute("href"));
    }

    [Fact]
    public void Kilder_WhenNothingButTheOpenKildeIsInTheAddress_ThenTheListCrumbIsThePathWithNoQueryAtAll()
    {
        // The first caller that can hand UrlMirror.Address an empty query: with no host key and the
        // catalogue's own order, every key the list crumb would write is at its default, and the
        // branch that answers it is the only one that must not leave a bare "?" behind.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?kilde={kilde}&datasamling={datasamling}");

        var trail = cut.FindAll("nav.breadcrumbs a");

        Assert.Equal("/kilder", trail[0].GetAttribute("href"));
        Assert.Equal($"/kilder?kilde={kilde}", trail[1].GetAttribute("href"));
    }

    [Fact]
    public void Kilder_WhenTheReaderOpensAKildeUnderASubPath_ThenOnlyTheQueryChanges()
    {
        // The same trap as the variable explorer's, asserted while the state is set rather than
        // after it is cleared: the clear branch has always written the path and hides this.
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, "http://localhost/MuninKelda");

        cut.Find(".munin-explorer-kilder__name").Click();

        Assert.Equal($"/MuninKelda?kilde={id}", Mirrored());
    }

    [Fact]
    public void Kilder_WhenAKildeIsOpenedFromTheList_ThenTheContentsNavPointsAtTheAddressTheMirrorWrote()
    {
        // The half of Fhi.Metadata-l9l2n.114 that NavigationManager cannot answer. The mirror moves
        // the address bar with history.replaceState and Blazor is never told, so NavigationManager
        // .Uri is still /MuninKelda: a contents link built from it would drop the ?kilde= the
        // reader is on and reload the front page, which is the trap the bead names.
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, "http://localhost/MuninKelda");

        cut.Find(".munin-explorer-kilder__name").Click();

        var contents = cut.FindAll(".munin-explorer-page__toc a");

        Assert.NotEmpty(contents);
        Assert.All(contents, link => Assert.StartsWith(
            Mirrored() + "#", link.GetAttribute("href"), StringComparison.Ordinal));
        Assert.Equal($"/MuninKelda?kilde={id}", Mirrored());
    }

    [Fact]
    public void Kilder_WhenTheReaderClosesTheKilde_ThenThePathTheyArrivedOnComesBackWithItsPathBase()
    {
        // Trap 2, which is invisible locally: replaceState writes an absolute path, so a component
        // that cleared the query by writing "/" would send a reader behind a reverse proxy — which
        // is where helsedata runs — out of the application entirely.
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, $"http://localhost/optimizely/kilder?kilde={id}");

        Assert.Equal("/optimizely/kilder", TrailBack(cut));
    }

    [Fact]
    public void Kilder_WhenALinkCarriesASearchBesideAKilde_ThenClosingTheKildeKeepsTheSearch()
    {
        // ?search= is owned since Fhi.Metadata-nvf2w, and KildeSearch hands it back through
        // SearchChanged, so the search the link arrived with is still written after the drill-in.
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, $"http://localhost/kilder?search=als&kilde={id}");

        Assert.Equal("/kilder?search=als", TrailBack(cut));
    }

    /// <summary>Sort the list the way a reader does: press the column's own heading.</summary>
    /// <remarks>
    /// By the Norwegian word on screen, since these tests mount in the default language. The
    /// heading IS the control now — there is no «Sorter etter» select any more
    /// (Fhi.Metadata-l9l2n.88).
    /// </remarks>
    private static void Sort(IRenderedComponent<KildeExplorer> cut, KildeSortOrder order) =>
        cut.FindAll(".munin-explorer-kilder thead .munin-explorer-kilder__sort")
           .Single(button => button.TextContent.Trim().StartsWith(Heading(order), StringComparison.Ordinal))
           .Click();

    /// <summary>The heading over an order's column, which is the word the press looks for.</summary>
    private static string Heading(KildeSortOrder order) => order switch
    {
        KildeSortOrder.Name => "Navn",
        KildeSortOrder.Variables => "Variabler",
        KildeSortOrder.SourceUpdated => "Sist endret",
        KildeSortOrder.Established => "Opprettet",
        _ => throw new ArgumentOutOfRangeException(nameof(order), order, "This order has no column.")
    };

    /// <summary>Turn one of the picker's columns on, so its heading is there to be pressed.</summary>
    private static void ShowColumn(IRenderedComponent<KildeExplorer> cut, string label) =>
        cut.FindAll("[aria-labelledby^='munin-explorer-columns-toggle-'] .munin-explorer-list-menu__check")
           .Single(item => item.TextContent.Contains(label, StringComparison.Ordinal))
           .QuerySelector("input[type=checkbox]")!
           .Change(true);

    /// <summary>The order the table says it is in, read off the one cell carrying aria-sort.</summary>
    private static string? Sorted(IRenderedComponent<KildeExplorer> cut) =>
        cut.FindAll(".munin-explorer-kilder thead th[aria-sort]").SingleOrDefault()?.GetAttribute("aria-sort");

    /// <summary>The column the table says it is sorted on, or null when it is in catalogue order.</summary>
    private static string? SortedColumn(IRenderedComponent<KildeExplorer> cut) =>
        cut.FindAll(".munin-explorer-kilder thead th[aria-sort]").SingleOrDefault()?.TextContent.Trim();

    [Theory]
    [InlineData(KildeSortOrder.Name)]
    [InlineData(KildeSortOrder.Variables)]
    [InlineData(KildeSortOrder.SourceUpdated)]
    [InlineData(KildeSortOrder.Established)]
    public void Kilder_WhenTheReaderSortsTheList_ThenTheOrderIsInTheUrlAndComesBackFromIt(KildeSortOrder order)
    {
        // The round trip, both halves in one test and per order: writing a token the component
        // cannot read back is a link that silently opens on the wrong order, and the two halves are
        // written in different files. So this presses the heading, reads what reached replaceState,
        // and mounts a second explorer on exactly that URL.
        var id = Guid.NewGuid();

        var chosen = RenderKilder(id, "http://localhost/kilder");

        // Sist endret is behind the column picker, so its heading is not on screen to be pressed
        // until the reader turns the column on.
        if (order == KildeSortOrder.SourceUpdated)
        {
            ShowColumn(chosen, "Sist endret");
        }

        Sort(chosen, order);

        // No sortDir either way: the first press lands on the direction the column runs by default,
        // and that is the one the URL leaves unsaid. The column the reader turned on rides beside it.
        Assert.Equal(
            order == KildeSortOrder.SourceUpdated
                ? $"/kilder?sort={order}&columns=kildetype&columns=datasamlinger&columns=variabler&columns=sistEndret"
                : $"/kilder?sort={order}",
            Mirrored());

        // Mounted afresh on the URL the first one wrote, which is what a reload is. The client is
        // registered already, so this goes through Render rather than through RenderKilder — bUnit
        // seals its service collection the moment anything resolves from it.
        Navigation.NavigateTo($"http://localhost{Mirrored()}");

        var reloaded = Render<KildeExplorer>();

        // The column the reader turned on comes back with the address (Fhi.Metadata-nvf2w).
        var expected = KildeSearch.InitialDirection(order) == SortDirection.Ascending
            ? "ascending"
            : "descending";

        Assert.Equal(expected, Sorted(reloaded));
        Assert.StartsWith(Heading(order), SortedColumn(reloaded)!, StringComparison.Ordinal);
    }

    [Fact]
    public void Kilder_WhenTheReaderPressesTheSameHeadingTwice_ThenTheDirectionIsInTheUrlAndComesBackFromIt()
    {
        // The direction is half the state a heading holds, and it is the half that was not in the
        // URL before this bead: a link made on a descending column would open ascending, showing
        // the other end of the list under the same heading.
        var id = Guid.NewGuid();

        var chosen = RenderKilder(id, "http://localhost/kilder");

        Sort(chosen, KildeSortOrder.Name);

        // Ascending writes nothing on this column: it is the way Navn runs by default, and the URL
        // says only what somebody chose against the default.
        Assert.Equal("/kilder?sort=Name", Mirrored());

        Sort(chosen, KildeSortOrder.Name);

        Assert.Equal("/kilder?sort=Name&sortDir=Descending", Mirrored());

        Navigation.NavigateTo($"http://localhost{Mirrored()}");

        Assert.Equal("descending", Sorted(Render<KildeExplorer>()));
    }

    [Fact]
    public void Kilder_WhenALinkCarriesADirectionWithoutAnOrder_ThenItIsDroppedRatherThanKept()
    {
        // A direction beside the catalogue's own sequence describes the way a column runs that
        // nothing is sorted on. Dropped rather than carried, like any unreadable value of ours:
        // leaving it would hand on a link claiming the list is in an order it is not in.
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, "http://localhost/kilder?sortDir=Descending");

        Assert.Null(Sorted(cut));
        Assert.Equal("/kilder", Mirrored());
    }

    [Fact]
    public void Kilder_WhenALinkNamesTheDirectionTheColumnAlreadyRunsIn_ThenTheKeyIsTakenOffTheAddress()
    {
        // The write side omits what is at its default, so a link that spells the default out is one
        // this component would otherwise read, agree with and leave — and then rewrite on the next
        // render anyway, because Query never produces it. Ascending is Navn's default.
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, "http://localhost/kilder?sort=Name&sortDir=Ascending");

        Assert.Equal("ascending", Sorted(cut));
        Assert.Equal("/kilder?sort=Name", Mirrored());
    }

    [Theory]
    // Navn runs A–Å by default, so Descending is the one worth writing down; the three count and
    // date columns run the other way, so on those it is Ascending. Both are read and both survive.
    [InlineData("Name", "Descending", "descending")]
    [InlineData("Variables", "Ascending", "ascending")]
    public void Kilder_WhenALinkNamesADirectionTheColumnDoesNotRunInByDefault_ThenItSurvivesUntouched(
        string order, string direction, string aria)
    {
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, $"http://localhost/kilder?sort={order}&sortDir={direction}");

        Assert.Equal(aria, Sorted(cut));
        Assert.Equal($"/kilder?sort={order}&sortDir={direction}", Mirrored());

        // Again after a further render, because the write side omits the key by comparing against
        // the column's own default rather than against one constant: a comparison that matched the
        // wrong column would drop this key silently on the next render and not on the first.
        cut.Render();

        Assert.Equal(aria, Sorted(cut));
        Assert.Equal($"/kilder?sort={order}&sortDir={direction}", Mirrored());
    }

    /// <summary>The names down the table, which is the only place the order is actually visible.</summary>
    private static IReadOnlyList<string> RowNames(IRenderedComponent<KildeExplorer> cut) =>
        [.. cut.FindAll(".munin-explorer-kilder__name").Select(button => button.TextContent.Trim())];

    /// <summary>Three kilder in an order that is neither alphabetical nor its reverse.</summary>
    private sealed class ThreeKilderClient : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
            string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KildeSummary>>(
            [
                Kilde(Guid.NewGuid(), "Reseptregisteret"),
                Kilde(Guid.NewGuid(), "Als registeret"),
                Kilde(Guid.NewGuid(), "Barnediabetes"),
            ]);
    }

    /// <inheritdoc cref="RenderExplorer"/>
    private IRenderedComponent<KildeExplorer> RenderThreeKilder(string url)
    {
        Services.AddSingleton<IMuninExplorerClient>(new ThreeKilderClient());
        Prepare();
        Navigation.NavigateTo(url);

        return Render<KildeExplorer>();
    }

    [Fact]
    public void Kilder_WhenTheReaderSortsTheList_ThenTheRowsThemselvesMoveAndNotOnlyTheControl()
    {
        // Every other sort test here reads the control or the address bar back, and both would go
        // on agreeing with a component that never handed the order down to the table it draws.
        var cut = RenderThreeKilder("http://localhost/kilder");

        Assert.Equal(["Reseptregisteret", "Als registeret", "Barnediabetes"], RowNames(cut));

        Sort(cut, KildeSortOrder.Name);

        Assert.Equal(["Als registeret", "Barnediabetes", "Reseptregisteret"], RowNames(cut));
    }

    [Fact]
    public void Kilder_WhenALinkCarriesAnOrder_ThenTheRowsArriveInItOnTheFirstPaint()
    {
        // The other half of the same thread, and the half a control-only assertion cannot see: the
        // order has to reach KildeSearch's Order parameter before the child reads it, so a parent
        // that set its own field after that read would still show a control naming this order.
        var cut = RenderThreeKilder("http://localhost/kilder?sort=Name");

        Assert.Equal(["Als registeret", "Barnediabetes", "Reseptregisteret"], RowNames(cut));
    }

    [Fact]
    public void Kilder_WhenTheListIsInTheOrderItArrivedIn_ThenNothingIsWrittenToTheUrl()
    {
        // The catalogue's own order is the one every link made before this control existed carries,
        // so writing ?sort=Standard onto it would be this component changing links it did not make.
        // Nothing in the page returns to that order any more — the select that offered it is gone —
        // so what a clean URL means is the list untouched, which is what this pins.
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, "http://localhost/kilder");

        Assert.Null(Sorted(cut));
        Assert.Equal("/kilder", Mirrored());

        // And a press does write, so the line above is not a component that mirrors nothing at all.
        Sort(cut, KildeSortOrder.Name);

        Assert.Equal("/kilder?sort=Name", Mirrored());
    }

    [Fact]
    public void Kilder_WhenALinkCarriesBothAKildeAndAnOrder_ThenBothSurviveClosingTheKilde()
    {
        // The two keys are written by one method, and a component that rebuilt the query from the
        // kilde alone would drop the order the moment the reader pressed Back — which reads as the
        // list resetting itself for no reason.
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, $"http://localhost/kilder?kilde={id}&sort=Variables");

        Assert.Equal("/kilder?sort=Variables", TrailBack(cut));
    }

    [Theory]
    // Enum.TryParse alone accepts any number, so 999 would arrive as an order no arm covers.
    [InlineData("999")]
    [InlineData("Flest variabler")]
    [InlineData("")]
    public void Kilder_WhenALinkCarriesAnOrderNobodyDefined_ThenTheListOpensInTheOrderItArrivedIn(string token)
    {
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, $"http://localhost/kilder?sort={Uri.EscapeDataString(token)}");

        Assert.Null(Sorted(cut));

        // And the unreadable token is taken off the address bar rather than carried: it is one of
        // ours, so leaving it would hand on a link that says the list is in an order it is not in.
        Assert.Equal("/kilder", Mirrored());
    }

    [Fact]
    public void Kilder_WhenALinkSpellsTheOrderInAnotherCase_ThenItIsStillRead()
    {
        // ExplorerUrlState parses its own enums case-insensitively, and a URL is typed by hand as
        // often as it is copied.
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, "http://localhost/kilder?SORT=variables");

        // Descending because Variabler is a count column and that is what it means with no
        // sortDir beside it — the case-insensitivity is what this test is about, not the way.
        Assert.Equal("descending", Sorted(cut));
        Assert.StartsWith("Variabler", SortedColumn(cut)!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t")]
    public void Kilder_WhenNoVariableExplorerPathIsGiven_ThenNoHandoverIsOffered(string? path)
    {
        // The package cannot know where a host mounted the other explorer, and a selection column
        // leading nowhere is worse than none.
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, "http://localhost/kilder", b => b.Add(c => c.VariableExplorerPath, path));

        Assert.Empty(cut.FindAll(".munin-explorer-kilder__select"));
    }

    [Fact]
    public void Kilder_WhenAVariableExplorerPathIsGiven_ThenTheSelectionColumnIsOffered()
    {
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, "http://localhost/kilder",
                               b => b.Add(c => c.VariableExplorerPath, "/"));

        Assert.NotEmpty(cut.FindAll(".munin-explorer-kilder__select"));
    }

    /// <summary>
    /// What a host's <c>Router</c> does to a standing circuit: the address moves and nothing
    /// reloads, which is the one event <c>KildeExplorer.Moved</c> exists for.
    /// </summary>
    /// <remarks>
    /// Every other test here navigates and <em>then</em> renders, which is the fresh-mount path a
    /// router-less host takes. Nothing below mounts anything after moving: the component is already
    /// standing, exactly as it is on helsedata once the circuit is up.
    /// </remarks>
    private void Move(string url) => Navigation.NavigateTo(url);

    // Out of an open kilde by the trail, the way back on a wide screen (Fhi.Metadata-esf2i, e4afs).
    private static string TrailBack<T>(IRenderedComponent<T> cut) where T : IComponent =>
        cut.Find("nav.breadcrumbs a").GetAttribute("href")!;

    /// <summary>Every navigation this test's browser has made, so one nobody asked for is visible.</summary>
    private int Moves => ((BunitNavigationManager)Navigation).History.Count;

    /// <summary>Two kilder, a datasamling under the first, for drilling in and coming back out.</summary>
    private sealed class TwoKilderClient(Guid first, Guid second, Guid datasamling) : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
            string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KildeSummary>>(
                [Kilde(first, "Als registeret"), Kilde(second, "Reseptregisteret")]);

        public override Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeDetail?>(new KildeDetail { Id = id, PreferredTerm = "Als registeret" });

        public override Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeHierarchy?>(new KildeHierarchy
            {
                KildeId = id,
                DirectDatasamlinger = id == first ? [new() { Id = datasamling, Name = "Inklusjon" }] : [],
            });

        public override Task<DatasamlingDetail?> GetDatasamlingAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<DatasamlingDetail?>(new() { Id = id, Code = "K_ALS.INKLUSJON", PreferredTerm = "Inklusjon" });
    }

    /// <inheritdoc cref="RenderExplorer"/>
    private IRenderedComponent<KildeExplorer> RenderTwoKilder(
        Guid first, Guid second, Guid datasamling, string url)
    {
        Services.AddSingleton<IMuninExplorerClient>(new TwoKilderClient(first, second, datasamling));
        Prepare();
        Navigation.NavigateTo(url);

        return Render<KildeExplorer>();
    }

    [Fact]
    public void Moved_WhenARouterInterceptsTheDrillIn_ThenTheStandingComponentDrawsWhatTheNewAddressNames()
    {
        // The whole of the second half of this change. Without it the address bar says
        // ?datasamling= and the view underneath is still the kilde, because the query is read at
        // initialisation and a router leaves the component standing.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?kilde={kilde}");

        Assert.Empty(cut.FindAll(".munin-explorer-datasamling"));

        Move($"/kilder?kilde={kilde}&datasamling={datasamling}");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-datasamling")));
    }

    [Fact]
    public void Moved_WhenTheReaderPressesBackOutOfADatasamling_ThenTheKildeIsDrawnAgainWithoutALoad()
    {
        // The other direction, and the reason a real link was chosen: Back has to mean what it
        // means everywhere else, and it arrives here as a LocationChanged and nothing else.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?kilde={kilde}&datasamling={datasamling}");

        Move($"/kilder?kilde={kilde}");

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".munin-explorer-datasamling"));
            Assert.NotEmpty(cut.FindAll(".munin-explorer-hierarchy"));
        });
    }

    [Fact]
    public void Moved_WhenOnlyTheDirectionChanges_ThenTheRowsTurnRoundRatherThanBeingTakenForANoOp()
    {
        // The direction is the fourth owned key and the newest, so it is the one a comparison
        // written for three would leave out — and then a Back onto the other half of a reader's own
        // sort would be swallowed as "nothing here moved" with the address bar saying otherwise.
        var cut = RenderThreeKilder("http://localhost/kilder?sort=Name");

        Assert.Equal(["Als registeret", "Barnediabetes", "Reseptregisteret"], RowNames(cut));

        Move("/kilder?sort=Name&sortDir=Descending");

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["Reseptregisteret", "Barnediabetes", "Als registeret"], RowNames(cut));
            Assert.Equal("descending", Sorted(cut));
        });
    }

    [Fact]
    public void Moved_WhenItReadsTheNewAddress_ThenItNavigatesNowhereItself()
    {
        // Every navigation clears the browser's forward list, so a reload issued from here would
        // take away the one thing a real link was chosen to keep — and one slipping in later
        // would leave every other assertion in this file passing.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?kilde={kilde}");

        var before = Moves;

        Move($"/kilder?kilde={kilde}&datasamling={datasamling}");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-datasamling")));

        // The reader's own move and nothing behind it.
        Assert.Equal(before + 1, Moves);
        Assert.Equal($"http://localhost/kilder?kilde={kilde}&datasamling={datasamling}", Navigation.Uri);
    }

    [Fact]
    public void Moved_WhenTheNavigationIsToAnotherPage_ThenThisOneLeavesItAlone()
    {
        // A host's Router raises LocationChanged for every page it serves, not only for this one.
        // Without the path guard the explorer would read another page's query as its own and
        // rewrite that page's address bar on the way out.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?kilde={kilde}&datasamling={datasamling}");

        var written = JSInterop.Invocations[ReplaceState].Count;

        Move($"/variabler?kilde={Guid.NewGuid()}");

        Assert.NotEmpty(cut.FindAll(".munin-explorer-datasamling"));
        Assert.Equal(written, JSInterop.Invocations[ReplaceState].Count);
        Assert.Equal($"/kilder?kilde={kilde}&datasamling={datasamling}", Mirrored());
    }

    [Fact]
    public void Moved_WhenOnlyTheHostsOwnParametersChange_ThenTheyAreCarriedForwardRatherThanPutBack()
    {
        // The early-return path, which is the one that looks harmless. The owned keys are equal, so
        // nothing is remounted — but the mirror holding the host's parameters has to be taken and
        // drawn anyway, or every later link and every later rewrite restores the dropped value.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?utm_source=a&kilde={kilde}");

        Move($"/kilder?utm_source=b&kilde={kilde}");

        // No render of the test's own: the component redraws on this path itself, because a host
        // with no Router raises LocationChanged without re-rendering the subtree and the links are
        // built from the mirror.
        Assert.Equal(
            $"/kilder?utm_source=b&kilde={kilde}&datasamling={datasamling}",
            cut.Find("a.munin-explorer-hierarchy__open").GetAttribute("href"));

        // And the next owned change writes the host's new value back rather than erasing it.
        Assert.Equal("/kilder?utm_source=b", TrailBack(cut));
    }

    [Fact]
    public void Moved_WhenAnOwnedKeyChangesToo_ThenTheHostsArrivingParametersAreTheOnesMirrored()
    {
        // The same refresh on the path that does redraw. A mirror left pinned to the mounting
        // address would put utm_source=a back the moment anything rewrote the URL.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?utm_source=a&kilde={kilde}");

        Move($"/kilder?utm_source=b&kilde={kilde}&datasamling={datasamling}");

        // The address the move named is already shown and not written again, so the claim is read
        // off the next write: it carries the host's new value.
        cut.WaitForAssertion(() => Assert.Contains("datasamling", cut.Markup, StringComparison.Ordinal));
        Assert.StartsWith("/kilder?utm_source=b", TrailBack(cut));
    }

    /// <summary>Whoever is listening for a navigation, read off the event itself.</summary>
    /// <remarks>
    /// <see cref="DetailToc"/> subscribes for its own reasons and needs the same read, so the
    /// reflection lives in one place — see <see cref="NavigationListeners"/> for why it is needed
    /// at all.
    /// </remarks>
    private static IReadOnlyList<object> Listeners(NavigationManager navigation) =>
        NavigationListeners.Of(navigation);

    [Fact]
    public void Moved_WhenTheComponentIsGone_ThenItIsNotStillListeningForNavigations()
    {
        // LocationChanged belongs to the host and outlives every component that touches it. A
        // handler left behind keeps this one alive with it, and reads the next page's address as
        // its own — silently, because rendering a disposed component does nothing at all.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?kilde={kilde}");

        var explorer = cut.Instance;

        Assert.Contains(explorer, Listeners(Navigation));

        // The call the renderer makes when a host's Router leaves the page, made directly: the
        // renderer's own DisposeComponents queues it and returns, which is a race from here.
        ((IDisposable)explorer).Dispose();

        Assert.DoesNotContain(explorer, Listeners(Navigation));
        Assert.Null(Record.Exception(() => Move($"/kilder?kilde={kilde}&datasamling={datasamling}")));
    }

    [Fact]
    public async Task Kilder_WhenAnotherKildeIsReportedWhileADatasamlingIsOpen_ThenTheDatasamlingGoesWithIt()
    {
        // Driven at the seam KildeChanged guards: SelectedKildeIdChanged is a public parameter and
        // says only which kilde is open. Nothing composed today raises it with a datasamling still
        // held here, so the assignment is an invariant — and this is what notices it going.
        var kilde = Guid.NewGuid();
        var datasamling = Guid.NewGuid();
        var second = Guid.NewGuid();

        var cut = RenderKilder(kilde, datasamling, $"http://localhost/kilder?kilde={kilde}&datasamling={datasamling}");
        var reported = cut.FindComponent<KildeSearch>().Instance.SelectedKildeIdChanged;

        await cut.InvokeAsync(() => reported.InvokeAsync(second));

        Assert.Equal($"/kilder?kilde={second}", Mirrored());
    }

    [Fact]
    public void Kilder_WhenAnotherKildeIsOpenedAfterComingBackOutOfADatasamling_ThenTheAddressCarriesNoDatasamling()
    {
        // The pair KildeChanged keeps in step. A datasamling id that outlived the kilde it belongs
        // to would sit in a field nothing draws, go into every address this component writes, and
        // be what Moved compares the next arriving one against.
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var datasamling = Guid.NewGuid();

        var cut = RenderTwoKilder(first, second, datasamling, $"http://localhost/kilder?kilde={first}");

        // In, and back out to the kilde, the way the two links in the markup go.
        Move($"/kilder?kilde={first}&datasamling={datasamling}");
        Move($"/kilder?kilde={first}");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-hierarchy")));

        Move(TrailBack(cut));

        cut.FindAll(".munin-explorer-kilder__name")[1].Click();

        Assert.Equal($"/kilder?kilde={second}", Mirrored());
    }

    [Fact]
    public void Kilder_WhenTheReaderHandsTheSelectionOver_ThenItArrivesAsTheFilterQueryTheOtherExplorerReads()
    {
        var id = Guid.NewGuid();

        var cut = RenderKilder(id, "http://localhost/kilder",
                               b => b.Add(c => c.VariableExplorerPath, "/variabler"));

        cut.Find(".munin-explorer-kilder__select input").Change(true);
        cut.FindAll("button").First(button => button.TextContent.Contains("Utforsk", StringComparison.Ordinal)).Click();

        Assert.Equal(
            $"http://localhost/variabler?kildeIds={id}",
            Navigation.Uri);
    }

    /// <summary>The kildeutforsker with its one row's drawer open, which is where the link sits.</summary>
    /// <remarks>
    /// Through <see cref="KildeExplorer"/> and not <c>KildeSearch</c> on purpose: the delegate under
    /// test is this component's, and a test handing a fabricated one to the child would stay green
    /// with the forwarding in the markup deleted. That mount is the only one helsedata has.
    /// </remarks>
    private IRenderedComponent<KildeExplorer> RenderOpenDrawer(
        Guid id, Action<ComponentParameterCollectionBuilder<KildeExplorer>>? parameters = null)
    {
        Services.AddSingleton<IMuninExplorerClient>(new OneKildeClient(id, expandable: true));
        Prepare();
        Navigation.NavigateTo("http://localhost/kilder");

        var cut = Render<KildeExplorer>(b => parameters?.Invoke(b));

        cut.Find(".munin-explorer-kilder__expand-toggle").Click();

        return cut;
    }

    [Fact]
    public void Kilder_WhenAVariableExplorerPathIsGiven_ThenAnOpenDrawerEndsInThatKildesVariables()
    {
        var id = Guid.NewGuid();

        var cut = RenderOpenDrawer(id, b => b.Add(c => c.VariableExplorerPath, "/variabler"));

        var link = Assert.Single(cut.Find(".munin-explorer-kilder__expanded").QuerySelectorAll("a"));

        // The one kilde whose drawer is open, in the query the other explorer reads — the same
        // address the ticked-set handover lands on, because both are off the one path.
        Assert.Equal($"http://localhost/variabler?kildeIds={id}", link.GetAttribute("href"));
    }

    [Fact]
    public void Kilder_WhenNoVariableExplorerPathIsGiven_ThenAnOpenDrawerEndsAtItsDatasamlinger()
    {
        // A CMS page with no «Variabelutforsker-side», so helsedata passes no path: no link rather than
        // one that lands on a page that host may not have — the same answer the selection column gives.
        var cut = RenderOpenDrawer(Guid.NewGuid());

        var panel = cut.Find(".munin-explorer-kilder__expanded");

        Assert.Empty(panel.QuerySelectorAll("a"));
        Assert.DoesNotContain("Vis alle variabler", panel.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Kilder_WhenTheHostMovesItsVariableExplorer_ThenTheOpenDrawersLinkMovesWithIt()
    {
        // The delegate closes over the path it was made against, so it is the re-making on a move
        // that keeps the href current: one held for good would write the path the host has since
        // left into the link the reader presses.
        var id = Guid.NewGuid();

        var cut = RenderOpenDrawer(id, b => b.Add(c => c.VariableExplorerPath, "/variabler"));

        cut.Render(b => b.Add(c => c.VariableExplorerPath, "/andre-variabler"));

        var link = Assert.Single(cut.Find(".munin-explorer-kilder__expanded").QuerySelectorAll("a"));

        Assert.Equal($"http://localhost/andre-variabler?kildeIds={id}", link.GetAttribute("href"));
    }

    [Fact]
    public void Kilder_WhenTheHostWithdrawsItsVariableExplorer_ThenADelegateAlreadyGivenOutKeepsItsPath()
    {
        // What closing over the path buys, and the only place it shows: the child holds the
        // delegate across renders, and one invoked after the parameter was cleared answers off the
        // path it was made against rather than off the host's own front page.
        var id = Guid.NewGuid();

        var cut = RenderOpenDrawer(id, b => b.Add(c => c.VariableExplorerPath, "/variabler"));

        var held = cut.FindComponent<KildeSearch>().Instance.KildeVariablesHref;

        cut.Render(b => b.Add(c => c.VariableExplorerPath, (string?)null));

        Assert.NotNull(held);
        Assert.Equal($"http://localhost/variabler?kildeIds={id}", held(id));
    }

    [Fact]
    public void Kilder_WhenTheHostIsMountedUnderAPathBase_ThenTheLinkStaysInsideTheApplication()
    {
        // The href's half of the handover's trap below: "/variabler" written into an anchor as it
        // stands resolves against the origin, which is the same address locally and outside the
        // application behind the reverse proxy helsedata runs behind.
        var id = Guid.NewGuid();

        Services.AddSingleton<NavigationManager>(new BasedNavigationManager(
            "http://localhost/optimizely/", "http://localhost/optimizely/kilder"));

        var cut = RenderOpenDrawer(id, b => b.Add(c => c.VariableExplorerPath, "/variabler"));

        var link = Assert.Single(cut.Find(".munin-explorer-kilder__expanded").QuerySelectorAll("a"));

        Assert.Equal($"http://localhost/optimizely/variabler?kildeIds={id}", link.GetAttribute("href"));
    }

    [Fact]
    public void Kilder_WhenTheHostIsMountedUnderAPathBase_ThenTheHandoverStaysInsideTheApplication()
    {
        // Closing a kilde has to put the path base back, and so does the handover: NavigateTo with
        // a leading slash resolves against the origin, not the application, so "/variabler" would
        // send the reader outside it. Identical locally, wrong behind the reverse proxy helsedata
        // runs behind — the same shape as the trap the mirror avoids by reading the circuit's URI.
        var id = Guid.NewGuid();
        var navigation = new BasedNavigationManager(
            "http://localhost/optimizely/", "http://localhost/optimizely/kilder");

        Services.AddSingleton<IMuninExplorerClient>(new OneKildeClient(id));
        Services.AddSingleton<NavigationManager>(navigation);
        Prepare();

        var cut = Render<KildeExplorer>(b => b.Add(c => c.VariableExplorerPath, "/variabler"));

        cut.Find(".munin-explorer-kilder__select input").Change(true);
        cut.FindAll("button").First(button => button.TextContent.Contains("Utforsk", StringComparison.Ordinal)).Click();

        Assert.StartsWith("http://localhost/optimizely/variabler?kildeIds=", navigation.Went, StringComparison.Ordinal);
    }

    // -----------------------------------------------------------------------------------------
    // The list's own state in the address: search, facets, ticks and columns (Fhi.Metadata-nvf2w).

    private static readonly Guid Als = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Barnediabetes = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Resept = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Inklusjon = Guid.Parse("44444444-4444-4444-4444-444444444444");

    /// <summary>
    /// Three kilder spread over two facets, so OR within one and AND across two give three
    /// different lists; Als has a datasamling to drill into.
    /// </summary>
    private sealed class FacetedKilderClient : EmptyMuninExplorerClient
    {
        private static KildeSummary Row(Guid id, string name, string kildetype, string processor) =>
            new()
            {
                Id = id,
                Name = name,
                Code = "",
                Kildetype = kildetype,
                DataProcessor = processor,
                IsActive = true,
                DatasamlingCount = 1,
            };

        public override Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
            string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KildeSummary>>(
            [
                Row(Als, "Als registeret", "sentraltHelseregister", "Folkehelseinstituttet"),
                Row(Barnediabetes, "Barnediabetesregisteret", "nasjonaltMedisinskKvalitetsregister", "St. Olavs hospital HF"),
                Row(Resept, "Reseptregisteret", "Biobank", "St. Olavs hospital HF"),
            ]);

        public override Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeDetail?>(new KildeDetail { Id = id, PreferredTerm = "Als registeret" });

        public override Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeHierarchy?>(new KildeHierarchy
            {
                KildeId = id,
                DirectDatasamlinger = [new() { Id = Inklusjon, Name = "Inklusjon" }],
            });

        public override Task<DatasamlingDetail?> GetDatasamlingAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<DatasamlingDetail?>(new()
            {
                Id = id,
                Code = "K_ALS.INKLUSJON",
                PreferredTerm = "Inklusjon",
                ParentKildeName = "Als registeret",
                ParentKildeId = Als,
                VariableCount = 12,
            });
    }

    private IRenderedComponent<KildeExplorer> RenderFaceted(string url, bool selectable = false)
    {
        Services.AddSingleton<IMuninExplorerClient>(new FacetedKilderClient());
        Prepare();
        Navigation.NavigateTo(url);

        return MountHere(selectable);
    }

    /// <summary>A second mount at the address the mirror last wrote, which is what a reload draws.</summary>
    private IRenderedComponent<KildeExplorer> MountFaceted(bool selectable = false)
    {
        Navigation.NavigateTo(Mirrored()!);

        return MountHere(selectable);
    }

    private IRenderedComponent<KildeExplorer> MountHere(bool selectable) =>
        Render<KildeExplorer>(b =>
        {
            if (selectable)
            {
                b.Add(c => c.VariableExplorerPath, "/variabler");
            }
        });

    private static IElement SearchField(IRenderedComponent<KildeExplorer> cut) =>
        cut.Find("input.searchbox__freetext");

    private static IElement FacetBox(IRenderedComponent<KildeExplorer> cut, string heading, string choice) =>
        cut.FindAll(".munin-explorer-filters__facets > details")
           .Single(facet => facet.QuerySelector("summary h4")!.TextContent.Trim() == heading)
           .QuerySelectorAll("li label")
           .First(label => label.TextContent.Trim().StartsWith(choice, StringComparison.Ordinal))
           .QuerySelector("input")!;

    private static IElement RowBox(IRenderedComponent<KildeExplorer> cut, string name) =>
        cut.FindAll(".munin-explorer-kilder tbody tr")
           .Single(row => row.QuerySelector("th button")!.TextContent.Trim() == name)
           .QuerySelector($".{HostClassNames.KilderSelect} input")!;

    private static IReadOnlyList<string> KilderHeaders(IRenderedComponent<KildeExplorer> cut) =>
        KildeColumns.Headers(cut.FindComponent<KildeSearch>());

    /// <summary>The query of the last address the mirror wrote, one decoded pair per entry.</summary>
    private IReadOnlyList<(string Key, string Value)> MirroredPairs() =>
        [.. new Uri(new Uri("http://localhost"), Mirrored()!).Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .Select(pair => (Uri.UnescapeDataString(pair[0]), pair.Length > 1 ? Uri.UnescapeDataString(pair[1]) : ""))];

    private static IReadOnlyList<(string Key, string Value)> Pairs(string href) =>
        [.. new Uri(new Uri("http://localhost"), href).Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .Select(pair => (Uri.UnescapeDataString(pair[0]), pair.Length > 1 ? Uri.UnescapeDataString(pair[1]) : ""))];

    [Fact]
    public void Kilder_WhenTheReaderCommitsASearch_ThenTheAddressCarriesItAndALinkRestoresIt()
    {
        var cut = RenderFaceted("http://localhost/kilder");

        SearchField(cut).Change("resept");

        Assert.Equal("/kilder?search=resept", Mirrored());

        var restored = MountFaceted();

        Assert.Equal("resept", SearchField(restored).GetAttribute("value"));
        Assert.Equal(["Reseptregisteret"], RowNames(restored));
    }

    [Fact]
    public void Kilder_WhenTheReaderClearsTheSearch_ThenTheKeyLeavesTheAddress()
    {
        var cut = RenderFaceted("http://localhost/kilder?search=resept");

        cut.Find(".munin-explorer-search__clear").Click();

        Assert.Equal("/kilder", Mirrored());
    }

    [Fact]
    public void Kilder_WhenTheReaderTicksFacetValues_ThenEachIsARepeatedKeyAndALinkRestoresThem()
    {
        var cut = RenderFaceted("http://localhost/kilder");

        FacetBox(cut, "Kildetype", "Sentralt helseregister").Change(true);
        FacetBox(cut, "Kildetype", "Nasjonalt medisinsk kvalitetsregister").Change(true);

        Assert.Equal(["Als registeret", "Barnediabetesregisteret"], RowNames(cut));

        FacetBox(cut, "Databehandler", "St. Olavs hospital HF").Change(true);

        Assert.Equal(
            [
                ("kildetype", "sentraltHelseregister"),
                ("kildetype", "nasjonaltMedisinskKvalitetsregister"),
                ("databehandler", "St. Olavs hospital HF"),
            ],
            MirroredPairs());

        var restored = MountFaceted();

        Assert.True(FacetBox(restored, "Kildetype", "Sentralt helseregister").HasAttribute("checked"));
        Assert.True(FacetBox(restored, "Kildetype", "Nasjonalt medisinsk kvalitetsregister").HasAttribute("checked"));
        Assert.True(FacetBox(restored, "Databehandler", "St. Olavs hospital HF").HasAttribute("checked"));
        Assert.False(FacetBox(restored, "Databehandler", "Folkehelseinstituttet").HasAttribute("checked"));

        // OR within kildetype leaves Als and Barnediabetes; AND with databehandler leaves one.
        Assert.Equal(["Barnediabetesregisteret"], RowNames(restored));
    }

    [Fact]
    public void Kilder_WhenTheReaderTicksTwoKilder_ThenSelectedIsRepeatedAndALinkRestoresTheTicks()
    {
        var cut = RenderFaceted("http://localhost/kilder", selectable: true);

        RowBox(cut, "Als registeret").Change(true);
        RowBox(cut, "Reseptregisteret").Change(true);

        Assert.Equal([("selected", Als.ToString()), ("selected", Resept.ToString())], MirroredPairs());

        var restored = MountFaceted(selectable: true);

        Assert.True(RowBox(restored, "Als registeret").HasAttribute("checked"));
        Assert.True(RowBox(restored, "Reseptregisteret").HasAttribute("checked"));
        Assert.False(RowBox(restored, "Barnediabetesregisteret").HasAttribute("checked"));
        Assert.Contains(restored.FindAll("p[role=status]"), line => line.TextContent.Trim() == "2 kilder valgt");
    }

    [Fact]
    public void Kilder_WhenTheReaderChangesTheColumns_ThenTheAddressCarriesTheSetAndDropsItAtTheDefaults()
    {
        var cut = RenderFaceted("http://localhost/kilder");
        var defaults = KilderHeaders(cut);

        KildeColumns.ToggleColumn(cut.FindComponent<KildeSearch>(), "Kode");
        KildeColumns.ToggleColumn(cut.FindComponent<KildeSearch>(), "Kildetype");

        Assert.Equal(
            [("columns", "kode"), ("columns", "datasamlinger"), ("columns", "variabler")],
            MirroredPairs());

        var chosen = KilderHeaders(cut);
        var restored = MountFaceted();

        Assert.Equal(chosen, KilderHeaders(restored));
        Assert.Contains("Kode", chosen);
        Assert.DoesNotContain("Kildetype", chosen);

        KildeColumns.ToggleColumn(cut.FindComponent<KildeSearch>(), "Kode");
        KildeColumns.ToggleColumn(cut.FindComponent<KildeSearch>(), "Kildetype");

        Assert.Equal(defaults, KilderHeaders(cut));
        Assert.Equal("/kilder", Mirrored());
    }

    [Fact]
    public void Kilder_WhenALinkHidesEveryOptionalColumn_ThenAnEmptyColumnsKeyIsKept()
    {
        var cut = RenderFaceted("http://localhost/kilder?columns=");

        Assert.DoesNotContain("Kildetype", KilderHeaders(cut));
        Assert.DoesNotContain(KilderHeaders(cut), header => header.StartsWith("Variabler", StringComparison.Ordinal));
        Assert.Equal("/kilder?columns=", Mirrored());
    }

    [Fact]
    public void Kilder_WhenALinkCarriesValuesThatDoNotParse_ThenTheyAreDroppedFromTheAddress()
    {
        var cut = RenderFaceted(
            "http://localhost/kilder?selected=not-a-guid&columns=kildetype&columns=datasamlinger&columns=variabler&kildetype=&search=%20");

        Assert.Equal(["Als registeret", "Barnediabetesregisteret", "Reseptregisteret"], RowNames(cut));
        Assert.Equal("/kilder", Mirrored());
    }

    [Fact]
    public void Kilder_WhenALinkRepeatsAKeyWithoutBound_ThenOnlyABoundedNumberIsKeptAndWrittenBack()
    {
        var ids = Enumerable.Range(0, UrlMirror.MaxValuesPerKey + 50).Select(_ => Guid.NewGuid()).ToList();
        var tooLong = new string('x', 201);

        var cut = RenderFaceted(
            "http://localhost/kilder?" + string.Join("&", ids.Select(id => $"selected={id}"))
            + $"&databehandler={tooLong}",
            selectable: true);

        var pairs = MirroredPairs();

        Assert.Equal(UrlMirror.MaxValuesPerKey, pairs.Count(pair => pair.Key == "selected"));
        Assert.DoesNotContain(pairs, pair => pair.Key == "databehandler");
    }

    /// <summary>Search, one facet and one tick, set by hand on the list, with a host key beside them.</summary>
    private IRenderedComponent<KildeExplorer> RenderWithListState()
    {
        var cut = RenderFaceted("http://localhost/kilder?utm_source=nyhetsbrev", selectable: true);

        SearchField(cut).Change("register");
        FacetBox(cut, "Kildetype", "Sentralt helseregister").Change(true);
        RowBox(cut, "Als registeret").Change(true);

        return cut;
    }

    private static void AssertCarriesTheList(string href)
    {
        var pairs = Pairs(href);

        Assert.Contains(("utm_source", "nyhetsbrev"), pairs);
        Assert.Contains(("search", "register"), pairs);
        Assert.Contains(("kildetype", "sentraltHelseregister"), pairs);
        Assert.Contains(("selected", Als.ToString()), pairs);
    }

    [Fact]
    public void Kilder_WhenAKildeIsOpenFromAWorkedList_ThenTheKilderCrumbCarriesTheListState()
    {
        var cut = RenderWithListState();

        cut.Find(".munin-explorer-kilder__name").Click();

        AssertCarriesTheList(cut.Find("nav.breadcrumbs a").GetAttribute("href")!);
    }

    [Fact]
    public void Kilder_WhenADatasamlingIsOpenFromAWorkedList_ThenTheWayBackToTheKildeCarriesTheListState()
    {
        var cut = RenderWithListState();

        cut.Find(".munin-explorer-kilder__name").Click();

        // The drill-in is a link; a Router host intercepts it, which is what Move stages.
        Move(cut.WaitForElement("a.munin-explorer-hierarchy__open").GetAttribute("href")!);

        var back = cut.WaitForElement(".munin-explorer-drilldown > a.hd-button-square");

        Assert.Contains("Tilbake", back.TextContent, StringComparison.Ordinal);
        AssertCarriesTheList(back.GetAttribute("href")!);
        Assert.Contains(("kilde", Als.ToString()), Pairs(back.GetAttribute("href")!));
    }

    [Fact]
    public void Kilder_WhenTheReaderHandsOverAndComesBack_ThenTheListIsRestoredFromTheAddress()
    {
        var cut = RenderWithListState();

        cut.FindAll("button").First(button => button.TextContent.Contains("Utforsk", StringComparison.Ordinal)).Click();

        // Browser Back reloads Kelda from the last address the mirror wrote.
        var restored = MountFaceted(selectable: true);

        Assert.Equal("register", SearchField(restored).GetAttribute("value"));
        Assert.True(FacetBox(restored, "Kildetype", "Sentralt helseregister").HasAttribute("checked"));
        Assert.True(RowBox(restored, "Als registeret").HasAttribute("checked"));
        Assert.Equal(["Als registeret"], RowNames(restored));
    }

    [Fact]
    public void Kilder_WhenTheListIsWorkedAndHandedOver_ThenNoWebStorageIsTouched()
    {
        var cut = RenderWithListState();

        KildeColumns.ToggleColumn(cut.FindComponent<KildeSearch>(), "Kode");
        cut.FindAll("button").First(button => button.TextContent.Contains("Utforsk", StringComparison.Ordinal)).Click();

        Assert.NotEmpty(JSInterop.Invocations[ReplaceState]);
        Assert.DoesNotContain(JSInterop.Invocations, call =>
            call.Identifier.Contains("sessionStorage", StringComparison.OrdinalIgnoreCase)
            || call.Identifier.Contains("localStorage", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Kilder_WhenKildeSearchIsMountedAlone_ThenItFiltersAsBeforeAndWritesNoAddress()
    {
        Services.AddSingleton<IMuninExplorerClient>(new FacetedKilderClient());
        Prepare();
        Navigation.NavigateTo("http://localhost/kilder");

        var cut = Render<KildeSearch>();

        cut.Find("input.searchbox__freetext").Change("register");
        cut.FindAll(".munin-explorer-filters__facets > details")
           .Single(facet => facet.QuerySelector("summary h4")!.TextContent.Trim() == "Kildetype")
           .QuerySelectorAll("li label")
           .First(label => label.TextContent.Trim().StartsWith("Sentralt helseregister", StringComparison.Ordinal))
           .QuerySelector("input")!
           .Change(true);

        Assert.Equal(["Als registeret"], [.. cut.FindAll(".munin-explorer-kilder__name").Select(b => b.TextContent.Trim())]);
        Assert.Empty(JSInterop.Invocations[ReplaceState]);
    }

    // -----------------------------------------------------------------------------------------
    // Datasamling marks in the address: ?selectedDatasamling=<kildeId>:<datasamlingId>, repeated
    // (Fhi.Metadata-75yov, innmeldt sak #6098).
    //
    // The address IS the session here. No selection is kept in Web Storage, and a mark that
    // outlived the link would be a selection the reader could not see they still had.

    private static readonly Guid MarkKildeOne = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid MarkKildeTwo = new("aaaaaaaa-0000-0000-0000-000000000002");

    private static readonly Guid MarkOneA = new("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly Guid MarkOneB = new("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly Guid MarkTwoA = new("bbbbbbbb-0000-0000-0000-000000000003");

    /// <summary>Two kilder with two datasamlinger each, so a mark under one is not every mark.</summary>
    private sealed class TwoDrawersClient : EmptyMuninExplorerClient
    {
        private static KildeSummary Row(Guid id, string name, int variables) =>
            new() { Id = id, Name = name, Code = "", IsActive = true, DatasamlingCount = 2, TotalVariables = variables };

        public override Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
            string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KildeSummary>>(
            [
                Row(MarkKildeOne, "Als registeret", 10),
                Row(MarkKildeTwo, "Dødsårsaksregisteret", 5),
            ]);

        public override Task<KildeDetail?> GetKildeAsync(
            Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeDetail?>(id == MarkKildeOne
                ? new KildeDetail
                {
                    Id = id,
                    PreferredTerm = "Als registeret",
                    Datasamlinger =
                    [
                        new() { Id = MarkOneA, Name = "Inklusjon", VariableCount = 7 },
                        new() { Id = MarkOneB, Name = "Oppfølging", VariableCount = 3 },
                    ],
                }
                : new KildeDetail
                {
                    Id = id,
                    PreferredTerm = "Dødsårsaksregisteret",
                    Datasamlinger = [new() { Id = MarkTwoA, Name = "Dødsfall", VariableCount = 5 }],
                });
    }

    private IRenderedComponent<KildeExplorer> RenderDrawers(string url)
    {
        Services.AddSingleton<IMuninExplorerClient>(new TwoDrawersClient());
        Prepare();
        Navigation.NavigateTo(url);

        return MountDrawers();
    }

    /// <summary>A second mount at the address the mirror last wrote, which is what Back reloads.</summary>
    private IRenderedComponent<KildeExplorer> MountDrawers()
    {
        if (Mirrored() is { } mirrored)
        {
            Navigation.NavigateTo(mirrored);
        }

        return Render<KildeExplorer>(b => b.Add(c => c.VariableExplorerPath, "/variabler"));
    }

    private static IElement DrawerRow(IRenderedComponent<KildeExplorer> cut, string name) =>
        cut.FindAll(".munin-explorer-kilder tbody tr")
           .Single(row => row.QuerySelector("th button")?.TextContent.Trim() == name);

    private static void OpenDrawer(IRenderedComponent<KildeExplorer> cut, string name) =>
        DrawerRow(cut, name).QuerySelector(".munin-explorer-kilder__expand-toggle")!.Click();

    private static IReadOnlyList<IElement> DrawerBoxes(IRenderedComponent<KildeExplorer> cut, Guid kilde) =>
        [.. cut.FindAll(".munin-explorer-kilder__expanded")
               .Single(panel => panel.Id?.EndsWith(kilde.ToString(), StringComparison.Ordinal) == true)
               .QuerySelectorAll("td.munin-explorer-kilde__datasamling-select input")];

    private static IElement DrawerBox(IRenderedComponent<KildeExplorer> cut, Guid kilde, string datasamling) =>
        DrawerBoxes(cut, kilde).Single(box => box.GetAttribute("aria-label") == $"Velg {datasamling}");

    private static IElement Handover(IRenderedComponent<KildeExplorer> cut) =>
        cut.Find(".munin-explorer-selection button.button-square--primary");

    [Fact]
    public void Kilder_WhenDatasamlingerAreMarkedUnderTwoKilder_ThenTheAddressCarriesBothAndTheHandoverSendsThem()
    {
        var cut = RenderDrawers("http://localhost/kilder");

        OpenDrawer(cut, "Als registeret");
        OpenDrawer(cut, "Dødsårsaksregisteret");
        DrawerBox(cut, MarkKildeOne, "Inklusjon").Change(true);
        DrawerBox(cut, MarkKildeTwo, "Dødsfall").Change(true);

        Assert.Equal(
            [
                ("selectedDatasamling", $"{MarkKildeOne}:{MarkOneA}"),
                ("selectedDatasamling", $"{MarkKildeTwo}:{MarkTwoA}"),
            ],
            MirroredPairs().Where(pair => pair.Key == "selectedDatasamling"));

        Handover(cut).Click();

        // Read back through the parser the other explorer reads it with, not by string comparison:
        // what has to hold is that the variable explorer opens on these collections and on no
        // kilde at all. kildeIds beside them would AND, and drop every variable pinned into
        // another kilde's datasamling.
        var filter = VariableFilter.Parse(new Uri(Navigation.Uri).Query);

        Assert.Equal([MarkOneA, MarkTwoA], filter.DatasamlingIds);
        Assert.Empty(filter.KildeIds);
        Assert.StartsWith("http://localhost/variabler?", Navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void Kilder_WhenAKildeIsTickedAndAnotherKildesDatasamlingIsMarked_ThenTheAddressOrsTheTwo()
    {
        // The ticked kilde travels as itself beside the one mark, ORed (Fhi.Metadata-9huq2.13).
        var cut = RenderDrawers("http://localhost/kilder");

        OpenDrawer(cut, "Als registeret");
        DrawerBox(cut, MarkKildeOne, "Inklusjon").Change(true);
        DrawerRow(cut, "Dødsårsaksregisteret").QuerySelector(".munin-explorer-kilder__select input")!.Change(true);

        Handover(cut).Click();

        var filter = VariableFilter.Parse(new Uri(Navigation.Uri).Query);

        Assert.Equal([MarkKildeTwo], filter.KildeIds);
        Assert.Equal([MarkOneA], filter.DatasamlingIds);
        Assert.True(filter.OrTreeTicks);
    }

    [Fact]
    public void Kilder_WhenTheMarkedAddressIsReloaded_ThenBothRowsOpenThemselvesWithTheMarksOn()
    {
        // What Back lands on. The rows open without a press because a mark inside a shut drawer is
        // a selection with nothing on screen saying so — and the count in the bar is what says how
        // many there are in total.
        var cut = RenderDrawers("http://localhost/kilder");

        OpenDrawer(cut, "Als registeret");
        OpenDrawer(cut, "Dødsårsaksregisteret");
        DrawerBox(cut, MarkKildeOne, "Inklusjon").Change(true);
        DrawerBox(cut, MarkKildeTwo, "Dødsfall").Change(true);

        var restored = MountDrawers();

        Assert.Equal(2, restored.FindAll(".munin-explorer-kilder__expanded").Count);
        Assert.True(DrawerBox(restored, MarkKildeOne, "Inklusjon").HasAttribute("checked"));
        Assert.True(DrawerBox(restored, MarkKildeTwo, "Dødsfall").HasAttribute("checked"));
        Assert.False(DrawerBox(restored, MarkKildeOne, "Oppfølging").HasAttribute("checked"));

        Assert.Equal("2 datasamlinger valgt",
                     restored.Find(".munin-explorer-selection p[role=status]").TextContent.Trim());
    }

    [Fact]
    public void Kilder_WhenTheAddressIsBare_ThenNothingIsMarkedAndNoWebStorageIsTouched()
    {
        // The discriminating half of the round trip above, and the whole of decision 1: the marks
        // are the address and nothing else. A component that remembered them anywhere would open
        // this page with somebody else's selection on it.
        var cut = RenderDrawers("http://localhost/kilder");

        OpenDrawer(cut, "Als registeret");

        Assert.All(DrawerBoxes(cut, MarkKildeOne), box => Assert.False(box.HasAttribute("checked")));
        Assert.Null(DrawerRow(cut, "Als registeret").QuerySelector("th p"));

        DrawerBox(cut, MarkKildeOne, "Inklusjon").Change(true);
        Handover(cut).Click();

        Assert.DoesNotContain(JSInterop.Invocations, call =>
            call.Identifier.Contains("sessionStorage", StringComparison.OrdinalIgnoreCase)
            || call.Identifier.Contains("localStorage", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Kilder_WhenAMarkIsUndone_ThenTheKeyLeavesTheAddressWithIt()
    {
        // A key at its default is not written — the rule every other key here follows — so a
        // shared link never claims a selection the sender had already dropped.
        var cut = RenderDrawers("http://localhost/kilder");

        OpenDrawer(cut, "Als registeret");
        DrawerBox(cut, MarkKildeOne, "Inklusjon").Change(true);

        Assert.Contains(("selectedDatasamling", $"{MarkKildeOne}:{MarkOneA}"), MirroredPairs());

        DrawerBox(cut, MarkKildeOne, "Inklusjon").Change(false);

        Assert.DoesNotContain(MirroredPairs(), pair => pair.Key == "selectedDatasamling");
    }

    [Fact]
    public void Kilder_WhenTheAddressCarriesNonsenseMarks_ThenTheyAreDroppedRatherThanDrawn()
    {
        // A query is whatever a stranger typed. A value that is not two ids names no datasamling
        // this catalogue has, and carrying it forward would write it back into every later link.
        var cut = RenderDrawers(
            "http://localhost/kilder?selectedDatasamling=not-a-pair"
            + $"&selectedDatasamling={MarkKildeOne}%3A{MarkOneA}"
            + $"&selectedDatasamling={MarkKildeOne}%3A{MarkOneA}");

        Assert.Equal([("selectedDatasamling", $"{MarkKildeOne}:{MarkOneA}")], MirroredPairs());
        Assert.True(DrawerBox(cut, MarkKildeOne, "Inklusjon").HasAttribute("checked"));
    }

    // -----------------------------------------------------------------------------------------
    // Open rows in the address: ?expanded=<kildeId>, repeated (Fhi.Metadata-95j8b). Back reloads
    // the last address the mirror wrote, so a row kept only in the component came back shut.

    [Fact]
    public void Kilder_WhenTheReaderOpensARow_ThenTheAddressCarriesItAndBackReopensIt()
    {
        var cut = RenderDrawers("http://localhost/kilder");

        OpenDrawer(cut, "Dødsårsaksregisteret");

        Assert.Equal([("expanded", MarkKildeTwo.ToString())], MirroredPairs());

        var restored = MountDrawers();

        var panel = Assert.Single(restored.FindAll(".munin-explorer-kilder__expanded"));
        Assert.EndsWith(MarkKildeTwo.ToString(), panel.Id, StringComparison.Ordinal);
        Assert.Equal("Vis alle variabler i Dødsårsaksregisteret",
                     panel.QuerySelector("a.button-square--ghost-blue")!.TextContent.Trim());
        Assert.Equal("true", DrawerRow(restored, "Dødsårsaksregisteret")
            .QuerySelector(".munin-explorer-kilder__expand-toggle")!.GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Kilder_WhenTheReaderClosesARow_ThenItsIdLeavesTheAddress()
    {
        var cut = RenderDrawers($"http://localhost/kilder?expanded={MarkKildeOne}&expanded={MarkKildeTwo}");

        Assert.Equal(2, cut.FindAll(".munin-explorer-kilder__expanded").Count);

        OpenDrawer(cut, "Als registeret");

        Assert.Equal([("expanded", MarkKildeTwo.ToString())], MirroredPairs());

        OpenDrawer(cut, "Dødsårsaksregisteret");

        Assert.Equal("/kilder", Mirrored());
    }

    [Fact]
    public void Kilder_WhenALinkNamesRowsTheListDoesNotHave_ThenTheyAreDroppedQuietly()
    {
        var cut = RenderDrawers($"http://localhost/kilder?expanded=not-a-guid&expanded={Guid.NewGuid()}&expanded={MarkKildeOne}");

        var panel = Assert.Single(cut.FindAll(".munin-explorer-kilder__expanded"));
        Assert.EndsWith(MarkKildeOne.ToString(), panel.Id, StringComparison.Ordinal);

        // Out of the address as well: an id that opened nothing would ride along in every later link.
        Assert.Equal([("expanded", MarkKildeOne.ToString())], MirroredPairs());
    }

    [Fact]
    public void Kilder_WhenALinkMarksAndOpensMoreRowsThanTheCap_ThenTwentyOpenBetweenThemAndTheScrollWaitsForAll()
    {
        // Every row the address opens is a fetch against the shared rate limit, and marks and open
        // rows are one budget: twelve marked and twenty named open is twenty fetches, not thirty-two.
        var client = new ManyDrawersClient(30);
        Services.AddSingleton<IMuninExplorerClient>(client);
        Prepare();
        var module = PlanExplorerModule();

        var marks = client.Ids.Take(12).Select(id => $"selectedDatasamling={id}%3A{Guid.NewGuid()}");
        var open = client.Ids.Skip(10).Select(id => $"expanded={id}");
        Navigation.NavigateTo("http://localhost/kilder?" + string.Join("&", marks.Concat(open)));

        var cut = Render<KildeExplorer>(b => b.Add(c => c.VariableExplorerPath, "/variabler"));

        cut.WaitForAssertion(() => Assert.Equal(1, client.Waiting));
        Assert.Empty(module.Invocations["restoreScroll"]);

        client.Release();

        cut.WaitForAssertion(() => Assert.Single(module.Invocations["restoreScroll"]));
        Assert.Equal(20, client.Fetched);
        Assert.Equal(20, cut.FindAll(".munin-explorer-kilder__expanded").Count);
        Assert.Equal(
            [.. client.Ids.Take(20).Select(id => id.ToString())],
            MirroredPairs().Where(pair => pair.Key == "expanded").Select(pair => pair.Value));
    }

    /// <summary>A catalogue of <c>count</c> openable rows whose fetches wait until released.</summary>
    private sealed class ManyDrawersClient(int count) : EmptyMuninExplorerClient
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _fetched;
        private int _waiting;

        public IReadOnlyList<Guid> Ids { get; } =
            [.. Enumerable.Range(1, count).Select(at => new Guid($"cccccccc-0000-0000-0000-{at:D12}"))];

        public int Fetched => Volatile.Read(ref _fetched);

        public int Waiting => Volatile.Read(ref _waiting);

        public void Release() => _release.SetResult();

        public override Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
            string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KildeSummary>>(
            [
                .. Ids.Select((id, at) => new KildeSummary
                {
                    Id = id, Name = $"Kilde {at + 1:D2}", Code = "", IsActive = true, DatasamlingCount = 1,
                }),
            ]);

        public override async Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _fetched);
            Interlocked.Increment(ref _waiting);
            await _release.Task;
            Interlocked.Decrement(ref _waiting);

            return new KildeDetail
            {
                Id = id,
                PreferredTerm = id.ToString(),
                Datasamlinger = [new() { Id = Guid.NewGuid(), Name = "Datasamling", VariableCount = 1 }],
            };
        }
    }

    [Theory]
    [InlineData("no")]
    [InlineData("en")]
    public void Kilder_WhenTheSameLinkIsOpenedInEitherLanguage_ThenTheSameRowIsOpen(string language)
    {
        // Ids and not names, so a link sent from the Norwegian page opens the row on the English one.
        Services.AddSingleton<IMuninExplorerClient>(new TwoDrawersClient());
        Prepare();
        Navigation.NavigateTo($"http://localhost/kilder?expanded={MarkKildeOne}");

        var cut = Render<KildeExplorer>(b => b.Add(c => c.Language, language)
                                              .Add(c => c.VariableExplorerPath, "/variabler"));

        var panel = Assert.Single(cut.FindAll(".munin-explorer-kilder__expanded"));
        Assert.EndsWith(MarkKildeOne.ToString(), panel.Id, StringComparison.Ordinal);
        Assert.Equal($"http://localhost/variabler?kildeIds={MarkKildeOne}", panel.QuerySelector("a.button-square--ghost-blue")!.GetAttribute("href"));
    }

    [Fact]
    public void Kilder_WhenALinkOpensRows_ThenTheScrollIsPutBackOnceOverTheFirstOpenRow()
    {
        // Back lands here with the rows reopened from the address; without the restore call the
        // page sits wherever the browser left it, thousands of pixels above the row followed.
        var module = PlanExplorerModule();
        var cut = RenderDrawers($"http://localhost/kilder?expanded={MarkKildeTwo}&expanded={MarkKildeOne}");

        var first = cut.FindAll(".munin-explorer-kilder__expanded")
                       .Single(panel => panel.Id?.EndsWith(MarkKildeOne.ToString(), StringComparison.Ordinal) == true);
        var title = cut.Find("[id^='munin-explorer-title-']").Id;

        cut.WaitForAssertion(() => Assert.Equal(
            [first.Id],
            module.Invocations["restoreScroll"].Select(call => call.Arguments[0] as string)));
        Assert.Equal([title], module.Invocations["rememberScroll"].Select(call => call.Arguments[0] as string));

        OpenDrawer(cut, "Dødsårsaksregisteret");

        Assert.Single(module.Invocations["restoreScroll"]);
        Assert.Single(module.Invocations["rememberScroll"]);
    }

    [Fact]
    public void Kilder_WhenNoRowIsOpen_ThenNothingTouchesTheScrollUntilTheReaderOpensOne()
    {
        // A list opened fresh is the browser's to scroll; keeping a position starts with the first
        // open row, since that is the only state Back has to come back to.
        var module = PlanExplorerModule();
        var cut = RenderDrawers("http://localhost/kilder");

        Assert.Empty(module.Invocations["rememberScroll"]);

        OpenDrawer(cut, "Als registeret");

        var title = cut.Find("[id^='munin-explorer-title-']").Id;
        cut.WaitForAssertion(() => Assert.Equal(
            [title],
            module.Invocations["rememberScroll"].Select(call => call.Arguments[0] as string)));
        Assert.Empty(module.Invocations["restoreScroll"]);
    }
}
