using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Logging;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// The kildeutforsker: the kilde list, the drill-in, and a link that reopens the kilde that was on
/// screen when it was copied.
/// </summary>
/// <remarks>
/// <para>
/// <b>The one component a host mounts.</b> <see cref="Language"/> is the whole of what it needs to
/// mount, and <see cref="VariableExplorerPath"/> turns on the way over to the variable explorer; the
/// name a host reaches for first is therefore the one that works, as it is for <see cref="VariableExplorer"/>.
/// <see cref="KildeSearch"/> stays public underneath for a host that wants to own its own query
/// string or lay the surface out itself.
/// </para>
/// <para>
/// The kildeutforsker's half of what <see cref="VariableExplorer"/> does for the variable side, and
/// much smaller because Kelda carries less: the open kilde, the datasamling or delkilde opened out of it and
/// the order the list is in are the parts of the view worth linking to, and there are no personal
/// lists to put behind a second tab. A link opens that kilde; closing it puts the reader back on
/// the path they arrived on, <c>PathBase</c> included, rather than on the site root.
/// </para>
/// <para>
/// <b>It reads and writes <c>?kilde=</c>, <c>?datasamling=</c>, <c>?sort=</c>,
/// <c>?sortDir=</c>, and the list's own state — <c>?search=</c>, one repeated key per facet
/// (<c>?kildetype=</c>, <c>?kategori=</c>, <c>?tilgangsniva=</c>, <c>?databehandler=</c>),
/// <c>?columns=</c>, <c>?selected=</c>, <c>?selectedDatasamling=</c> and <c>?expanded=</c>, and <c>?delkilde=</c> with
/// <c>MuninExplorer:Features:DelkildePage</c> on — and nothing else.</b> A
/// host's own parameters are carried through untouched, and the list state rides on every link
/// this component builds, so a round trip away from the list and back finds it as it was left
/// (Fhi.Metadata-nvf2w). <c>?sort=</c> is omitted while the list is in the order the catalogue
/// sent it, so a link made before this component could sort still opens the same page, and
/// <c>?sortDir=</c> is omitted with it and wherever the column runs the way
/// <see cref="KildeSearch.InitialDirection"/> says it runs — so a link made while the select
/// offered the orders still opens the end of the list it named.
/// </para>
/// <para>
/// <b>A fragment is kept, never written.</b> The section a reader jumped to — <c>#munin-explorer-metadata</c>, say
/// — survives every rewrite while the view it names is the one on screen, so the address bar stays
/// a link worth copying, and a press moving to a different kilde, datasamling, order or list state
/// drops it. A navigation is the other case, because <see cref="Moved"/> builds a fresh mirror from
/// the arriving address: the fragment on that one is honoured in its turn, which is what lets Back
/// return to the section it came from. No link this component builds carries a fragment taken from
/// the address, because an id naming a section of the view being left names nothing in the view a
/// link opens.
/// </para>
/// <para>
/// <b>Opening a datasamling is a link.</b> That is what buys middle-click, Ctrl+click and working
/// Back and Forward buttons in a package with no router of its own. A host with no router follows
/// it as an ordinary page load; a host with a <c>Router</c> intercepts the press, and this
/// component reads the new address itself rather than leaving it ahead of the view — see
/// <c>Moved</c>. Either way the kilde's hierarchy comes back collapsed.
/// </para>
/// <para>
/// <b>It must be mounted interactively</b> — <c>render-mode="Server"</c> in a legacy Blazor Server
/// host, <c>@rendermode</c> with <c>prerender: false</c> in a modern one — and it throws on
/// initialisation if it is not. This component is where that mattered first: an
/// <see cref="EventCallback"/> created in a statically rendered parent serialises to an empty
/// delegate, so a host wrapper raising <see cref="KildeSearch.SelectedKildeIdChanged"/> across
/// that boundary was silently dead. The callbacks are created inside this component instead, which
/// is why <see cref="VariableExplorerPath"/> is a path and not a delegate.
/// </para>
/// </remarks>
public sealed partial class KildeExplorer : ComponentBase, IDisposable
{
    /// <summary>The query key this component owns: the id of the kilde the reader has open.</summary>
    public const string QueryKey = "kilde";

    /// <summary>
    /// The datasamling key: the one the reader opened out of that kilde.
    /// </summary>
    /// <remarks>
    /// Beside <see cref="QueryKey"/> rather than instead of it, so the address names the whole path
    /// the reader walked: closing the datasamling, refreshing, and pressing Back all have the kilde
    /// to return to. It is therefore only honoured with a kilde — <c>?datasamling=</c> on its own
    /// names a page this explorer has no way back out of, and is dropped from the address bar on
    /// the first render.
    /// </remarks>
    public const string DatasamlingQueryKey = "datasamling";

    /// <summary>The delkilde key: the id of the one opened out of that kilde, dropped beside a datasamling.</summary>
    /// <remarks>Owned only with <c>MuninExplorer:Features:DelkildePage</c> on; off, it is the host's own parameter.</remarks>
    public const string DelkildeQueryKey = "delkilde";

    /// <summary>The order key: the order the kilde list is in.</summary>
    /// <remarks>
    /// <c>sort</c>, spelled and read exactly as <see cref="ExplorerUrlState"/> spells it, and
    /// carrying a <see cref="KildeSortOrder"/> member's own name. The catalogue's own order is
    /// never written, so a link made before this component could sort still means what it did.
    /// <para>
    /// It is a name a host may plausibly already mean something by, as <c>page</c> and
    /// <c>search</c> are on the variable side. There is no declining it here — <c>?sort=</c> is
    /// read and rewritten whatever else on the page means by it — so a host with a sort of its own
    /// on this page mounts <see cref="KildeSearch"/> and owns the query string itself.
    /// </para>
    /// </remarks>
    public const string OrderQueryKey = "sort";

    /// <summary>The direction key: which way the sorted column runs.</summary>
    /// <remarks>
    /// <c>sortDir</c>, spelled and read exactly as <see cref="ExplorerUrlState"/> spells it, and
    /// carrying a <see cref="SortDirection"/> member's own name. Written only beside a named order,
    /// and only when the column is not running the way it runs by default — a direction without an
    /// order describes nothing, and one that repeats the default says nothing either.
    /// <para>
    /// That default is the column's own and not ascending for all four, which is what keeps
    /// <c>?sort=Variables</c> meaning most-variables-first as it did in 0.1.0-alpha.11, where the
    /// select offering it was labelled "Flest variabler". See
    /// <see cref="KildeSearch.InitialDirection"/>; the variable side, whose direction has been in
    /// its own URL since it could be sorted at all, has no such history to keep and omits
    /// <c>sortDir</c> on ascending alone.
    /// </para>
    /// </remarks>
    public const string DirectionQueryKey = "sortDir";

    /// <summary>The search key: the term the list is narrowed by, trimmed.</summary>
    /// <remarks>
    /// Munin's Kelda's spelling. A value longer than the search field accepts is dropped on read.
    /// </remarks>
    public const string SearchQueryKey = "search";

    /// <summary>The columns key: which optional columns are on screen, repeated once per column.</summary>
    /// <remarks>
    /// Munin's Kelda's rule: absent is the default set, present and empty is every optional column
    /// hidden, and the key is dropped when the choice is the default set again. Values are
    /// <see cref="KildeSearch.ColumnKeys"/>; an unknown one is dropped on read.
    /// </remarks>
    public const string ColumnsQueryKey = "columns";

    /// <summary>The ticks key: one kilde id per ticked row, repeated.</summary>
    /// <remarks>An id that does not parse is dropped on read.</remarks>
    public const string TickedQueryKey = "selected";

    /// <summary>The marks key: one <c>&lt;kildeId&gt;:&lt;datasamlingId&gt;</c> per marked
    /// datasamling, repeated.</summary>
    /// <remarks>
    /// Beside <see cref="TickedQueryKey"/> rather than folded into it: the two selections are
    /// independent, and a reader can hold both at once. The kilde half is the top-level row that
    /// owns the panel the mark was made in — also for a datasamling under a delkilde — so the list
    /// can open that row and count its marks without fetching anything first. A value that is not
    /// a pair of ids is dropped on read.
    /// <para>
    /// The address is the whole of the session: no selection is kept in <c>sessionStorage</c> or
    /// <c>localStorage</c>, so a bare address opens an unmarked list and the marks last exactly as
    /// long as the link that carries them. Only the list's scroll position is kept, per tab, as
    /// <see cref="KildeSearch.ExpandedKildeIds"/> says. (Fhi.Metadata-75yov)
    /// </para>
    /// </remarks>
    public const string MarkedQueryKey = "selectedDatasamling";

    /// <summary>The open rows key: one kilde id per row whose datasamlinger are open, repeated.</summary>
    /// <remarks>
    /// Ids rather than names, so one link opens the same rows in either language, and written with
    /// <c>history.replaceState</c> like every other key, so opening a row adds no step to Back. An
    /// id that does not parse is dropped on read. (Fhi.Metadata-95j8b)
    /// </remarks>
    public const string ExpandedQueryKey = "expanded";

    /// <summary>The longest search or facet value a link may carry: the search field's own <c>maxlength</c>.</summary>
    private const int MaxSearchLength = 200;

    [Inject] private NavigationManager Navigation { get; set; } = default!;

    [Inject] private IJSRuntime JS { get; set; } = default!;

    [Inject] private IMuninExplorerClient Client { get; set; } = default!;

    /// <inheritdoc cref="KildeSearch.Language"/>
    [Parameter] public string Language { get; set; } = "no";

    /// <inheritdoc cref="KildeSearch.ShowAccessAndPrices"/>
    /// <remarks>
    /// Declared here as well as on <see cref="KildeSearch"/>, and forwarded, because this is the
    /// mount a CMS host names: a parameter the mounted type does not declare is dropped before it
    /// is set, silently and with everything still compiling.
    /// </remarks>
    [Parameter] public bool ShowAccessAndPrices { get; set; }

    /// <inheritdoc cref="KildeSearch.Lede"/>
    /// <remarks>
    /// Declared here as well as on <see cref="KildeSearch"/>, and forwarded, for the reason
    /// <see cref="ShowAccessAndPrices"/> is.
    /// </remarks>
    [Parameter] public string? Lede { get; set; }

    /// <inheritdoc cref="KildeView.OpenDataWithoutPage"/>
    /// <remarks>Passed down to every kilde page this mount opens; a CMS host fills it from a page field.</remarks>
    [Parameter] public string? OpenDataWithoutPage { get; set; }

    /// <inheritdoc cref="VariableSearch.TitleTemplate"/>
    [Parameter] public string? TitleTemplate { get; set; }

    /// <inheritdoc cref="KildeSearch.HeadingLevel"/>
    /// <remarks>
    /// Declared here and forwarded, for the reason <see cref="ShowAccessAndPrices"/> is: a host whose page has no heading
    /// of its own passes 1, so the explorer's title is the page's h1 (Fhi.Metadata-l9l2n.135).
    /// </remarks>
    [Parameter] public int HeadingLevel { get; set; } = 2;

    /// <summary>
    /// Where the host mounted <see cref="VariableSearch"/>, so the chosen kilder can be handed
    /// over to it. Leave it null and neither way over is offered: no selection column, and no link
    /// on out of an expanded row.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two gestures reach that page and both are off this one path, so a host cannot end up with
    /// them pointing at different variable explorers: the selection handover, which carries the
    /// kilder the reader ticked, and <see cref="KildeSearch.KildeVariablesHref"/>, the link an
    /// expanded row ends in, which carries the one kilde whose drawer is open.
    /// </para>
    /// <para>
    /// The one thing only the host knows, and the reason it is a string: a delegate given to this
    /// component by a statically rendered parent would arrive empty. The handover is a full page
    /// load, because this package has no router and cannot know whether the host has one.
    /// </para>
    /// <para>
    /// <b>Relative to the application, not to the domain.</b> <c>"variabler"</c> and
    /// <c>"/variabler"</c> both mean the same page of your application; the leading slash does not
    /// send the reader to the domain root, because this resolves against
    /// <see cref="NavigationManager.BaseUri"/> so that a host mounted under a path base keeps it. A
    /// full URL is taken as given, for the host whose other explorer is in another application.
    /// </para>
    /// <para>
    /// <b>Null is a valid setup, and draws neither the selection column nor the links.</b>
    /// helsedata's <c>BlazorComponentPage</c> passes this from the page's «Variabelutforsker-side»
    /// reference, resolved in the reader's content language so an English reader lands on the English
    /// variable explorer, and shows its editor a hint in edit mode while that field is empty. A
    /// default such as <c>"variabler"</c> would be worse than null: a host with no variable explorer
    /// would get a column and a link to a page it does not have.
    /// </para>
    /// </remarks>
    [Parameter] public string? VariableExplorerPath { get; set; }

    private Guid? _selectedKildeId;

    private Guid? _selectedDatasamlingId;

    private Guid? _selectedDelkildeId;

    private bool DelkildePages => Services.GetService<DelkildePageSwitch>()?.On == true;

    private KildeSortOrder _order;

    private SortDirection _direction;

    private string? _search;

    private IReadOnlyDictionary<string, IReadOnlyList<string>>? _facets;

    private IReadOnlyList<Guid>? _ticked;

    private IReadOnlyList<string>? _marked;

    private IReadOnlyList<Guid>? _expanded;

    private IReadOnlyList<string>? _columns;

    private UrlMirror _mirror = default!;

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private ILogger? _log;
    private ILogger? Log => _log ??= ExplorerLog.For<KildeExplorer>(Services);

    // A link may name the kilde by its code (?kilde=dar, Fhi.Metadata-9huq2.12): the code waits here until the API names
    // its id, and a code that names nothing stays in the address as typed, over the not-found view.
    private readonly KildeCodeBook _codes = new();
    private string? _pendingCode;
    private string? _missingCode;

    // A datasamling named by its code (Fhi.Metadata-l9l2n.171): waiting for the kilde to be read, the one it opened, or
    // the code that named none, written back as the reader typed it.
    private string? _pendingDatasamlingCode;
    private (Guid Kilde, Guid Id, string Code)? _datasamlingCode;
    private string? _missingDatasamlingCode;

    // Every arrival takes a number; only the lookup of the latest one may land, though two may ask for the same code.
    private int _arrivalGeneration;

    /// <summary>
    /// How many times the address has moved under a standing circuit, which is the key
    /// <see cref="KildeSearch"/> is mounted under.
    /// </summary>
    /// <remarks>
    /// A counter rather than the state itself, because the two do not change together: opening a
    /// kilde from the list is this component's own field moving with no navigation behind it, and
    /// keying on that would throw away the list and the fetch the reader is already watching.
    /// </remarks>
    private int _arrival;

    /// <summary>Held rather than written into the markup — see <see cref="DatasamlingHref"/>.</summary>
    private Func<Guid?, string>? _address;

    /// <summary>The kilde list's own address, held for <see cref="_address"/>'s reason.</summary>
    private Func<string>? _listAddress;

    private Func<Guid, string>? _kildeDetailAddress;

    private Func<Guid, string> KildeDetailHref =>
        _kildeDetailAddress ??= id => _mirror.Address(Query(id, null));

    /// <summary>The variable explorer's address, held for <see cref="_address"/>'s reason.</summary>
    private Func<Guid, string>? _variablesAddress;
    private Func<Guid, string>? _collectionVariablesAddress;
    private Func<Guid, string>? _delkildeVariablesAddress;

    /// <summary>The path <see cref="_variablesAddress"/> was made against, so a moved one is seen.</summary>
    private string? _variablesPath;

    private EventCallback<IReadOnlyList<Guid>> Handover =>
        string.IsNullOrWhiteSpace(VariableExplorerPath)
            ? default
            : EventCallback.Factory.Create<IReadOnlyList<Guid>>(this, ExploreVariables);

    /// <summary>The marks' own way over, wired on the same one path <see cref="Handover"/> is.</summary>
    private EventCallback<VariableFilter> SelectionHandover =>
        string.IsNullOrWhiteSpace(VariableExplorerPath)
            ? default
            : EventCallback.Factory.Create<VariableFilter>(this, ExploreSelection);

    protected override void OnInitialized()
    {
        InteractiveMount.Require(RendererInfo.IsInteractive, nameof(KildeExplorer));

        _mirror = new UrlMirror(Navigation, JS, Owns);
        (_selectedKildeId, _selectedDatasamlingId, _selectedDelkildeId, _order, _direction) = Read(_mirror);
        (_search, _facets, _ticked, _marked, _expanded, _columns) = ReadList(_mirror);
        _pendingCode = LinkCode(_mirror);
        _pendingDatasamlingCode = DatasamlingLinkCode(_mirror);

        Navigation.LocationChanged += Moved;
        _codes.Learned += CodeLearned;
    }

    protected override Task OnInitializedAsync() => ResolvePendingAsync();

    // A lookup that failed says nothing about the kilde, so the link and its address stay for another try.
    private Exception? _lookupFailure;
    private bool _lookingUp;

    /// <summary>Look up what the address names by code; false when a later arrival took over or the lookup failed.</summary>
    private async Task<bool> ResolvePendingAsync()
    {
        var generation = _arrivalGeneration;
        if (_pendingCode is { } code)
        {
            if (!await ResolveCodeAsync(code))
            {
                return false;
            }

            generation = _arrivalGeneration;
        }

        return _pendingDatasamlingCode is not { } datasamling || await ResolveDatasamlingCodeAsync(datasamling, generation);
    }

    private async Task RetryLinkAsync()
    {
        if (_lookingUp || _lookupFailure is null)
        {
            return;
        }

        if (await ResolvePendingAsync())
        {
            _mirroredSelection = (_selectedKildeId, _selectedDatasamlingId);
            _focusOpened = true;
        }
    }

    // The button pressed leaves with the lookup, so focus goes to the view that took its place, once that is drawn.
    private KildeSearch? _opened;
    private bool _focusOpened;

    private bool LookupFailed(Exception failure)
    {
        _lookingUp = false;
        _lookupFailure = failure;
        return false;
    }

    /// <summary>The datasamling key when it is a code rather than an id, beside a kilde key, else null.</summary>
    private static string? DatasamlingLinkCode(UrlMirror mirror) =>
        mirror.Value(QueryKey) is not null
        && mirror.Value(DatasamlingQueryKey) is { } value && !Guid.TryParse(value, out _)
        && KildeCodes.IsDatasamlingLinkCode(value)
            ? value.Trim()
            : null;

    /// <summary>Open the datasamling of the open kilde that <paramref name="code"/> names, or the not-found view.</summary>
    // generation is the arrival's, taken before any await of its own, so a superseded chain cannot clear a newer one.
    private async Task<bool> ResolveDatasamlingCodeAsync(string code, int generation)
    {
        Guid? id = null;
        Exception? failure = null;
        _lookingUp = true;
        if (_selectedKildeId is { } kilde && kilde != Guid.Empty)
        {
            try
            {
                id = (await Client.GetKildeAsync(kilde)) is { } detail ? DatasamlingByCode(detail, code)?.Id : null;
            }
            catch (MuninExplorerRateLimitedException ex)
            {
                Log?.LogWarning(ex, "the rate limiter refused the datasamling code in the address for kilde {KildeId}", kilde);
                failure = ex;
            }
            catch (Exception ex)
            {
                Log?.LogError(ex, "could not resolve the datasamling code in the address for kilde {KildeId}", kilde);
                failure = ex;
            }
        }

        if (generation != _arrivalGeneration || _pendingDatasamlingCode != code)
        {
            return false;
        }

        if (failure is not null)
        {
            return LookupFailed(failure);
        }

        _lookingUp = false;
        _lookupFailure = null;
        _pendingDatasamlingCode = null;
        _datasamlingCode = id is { } found && _selectedKildeId is { } under ? (under, found, code) : null;
        _missingDatasamlingCode = id is null ? code : null;
        _selectedDatasamlingId = _selectedKildeId is { } open && open != Guid.Empty ? id ?? Guid.Empty : null;
        return true;
    }

    // Codes compare folded and with or without «K_», as a kilde code does; a datasamling may sit under a delkilde at any depth.
    internal static KildeDatasamling? DatasamlingByCode(KildeDetail detail, string code)
    {
        static IEnumerable<KildeDatasamling> Under(KildeDelkilde delkilde) =>
            delkilde.Datasamlinger.Concat(delkilde.Children.SelectMany(Under));

        // The code as written first, so where both K_X.Y and X.Y are stored, a link to K_X.Y opens K_X.Y.
        var all = detail.Datasamlinger.Concat(detail.Delkilder.SelectMany(Under)).Where(d => !string.IsNullOrWhiteSpace(d.Code)).ToList();
        var exact = KildeCodes.Canonical(code);
        var wanted = KildeCodes.DatasamlingKey(code);
        return all.FirstOrDefault(d => KildeCodes.Canonical(d.Code!) == exact)
            ?? all.FirstOrDefault(d => KildeCodes.DatasamlingKey(d.Code!) == wanted);
    }

    /// <summary>The kilde key when it is a code rather than an id, else null.</summary>
    private static string? LinkCode(UrlMirror mirror) =>
        mirror.Value(QueryKey) is { } value && !Guid.TryParse(value, out _) && KildeCodes.IsLinkCode(value)
            ? value.Trim()
            : null;

    /// <summary>Open the kilde <paramref name="code"/> names, or the not-found view when it names none.</summary>
    private async Task<bool> ResolveCodeAsync(string code)
    {
        var generation = ++_arrivalGeneration;
        Guid? id = null;
        Exception? failure = null;
        _lookingUp = true;
        try
        {
            id = await Client.FindKildeIdByCodeAsync(code);
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused the kilde code in the address");
            failure = ex;
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not resolve the kilde code in the address");
            failure = ex;
        }

        if (generation != _arrivalGeneration || _pendingCode != code)
        {
            return false;
        }

        if (failure is not null)
        {
            return LookupFailed(failure);
        }

        _lookingUp = false;
        _lookupFailure = null;
        _pendingCode = null;
        _missingCode = id is null ? code : null;
        _selectedKildeId = id ?? Guid.Empty;

        if (id is { } found)
        {
            // The code the reader followed works, so the address keeps it until the short form is confirmed too.
            _codes.Verify(found, code);
        }

        return true;
    }

    // Writes the short form only once the API has said it opens this kilde: a host on the default resolver, or a Munin
    // without the code route, keeps ids. The fragment the reader arrived with stays across the rewrite.
    private async Task VerifyAsync(Guid id, string shortForm)
    {
        Guid? found;
        try
        {
            found = await Client.FindKildeIdByCodeAsync(shortForm);
        }
        catch (Exception ex)
        {
            Log?.LogWarning(ex, "could not confirm the kilde code for the address");
            return;
        }

        if (found != id || _selectedKildeId != id)
        {
            return;
        }

        var before = OpenQuery;
        _codes.Verify(id, shortForm);
        _mirror.Reown(before, OpenQuery);
        StateHasChanged();
    }

    // The open kilde's code arrived after the address was written with its id: write it again with the code.
    private void CodeLearned(Guid id)
    {
        if (id == _selectedKildeId)
        {
            _ = InvokeAsync(StateHasChanged);
        }
    }

    /// <summary>What the kilde and order keys say, or their defaults where the URL says nothing usable.</summary>
    /// <remarks>
    /// An id in a URL is whatever a stranger typed. One that does not parse opens the list, and one
    /// that parses but names nothing the API publishes opens a view that says so — the component's
    /// own documented behaviour, so nothing is validated here. <c>Enum.TryParse</c> alone is not
    /// enough for the order, for <c>ExplorerUrlState.Named</c>'s reason: it accepts any number, so
    /// <c>?sort=999</c> would succeed and hand the list an order no arm covers.
    /// </remarks>
    private (Guid? Kilde, Guid? Datasamling, Guid? Delkilde, KildeSortOrder Order, SortDirection Direction) Read(
        UrlMirror mirror)
    {
        var kilde = Guid.TryParse(mirror.Value(QueryKey), out var parsed) ? parsed : (Guid?)null;

        var datasamling = (kilde is not null || LinkCode(mirror) is not null)
                          && Guid.TryParse(mirror.Value(DatasamlingQueryKey), out var open)
            ? open
            : (Guid?)null;

        var delkilde = DelkildePages && datasamling is null && DatasamlingLinkCode(mirror) is null
                       && (kilde is not null || LinkCode(mirror) is not null)
                       && Guid.TryParse(mirror.Value(DelkildeQueryKey), out var under)
            ? under
            : (Guid?)null;

        var order = Enum.TryParse<KildeSortOrder>(mirror.Value(OrderQueryKey), ignoreCase: true, out var sorted)
                    && Enum.IsDefined(sorted)
            ? sorted
            : KildeSortOrder.Standard;

        // Only with an order to run: a direction beside the catalogue's own sequence names the way
        // a column runs that nothing is sorted on, and it would be written straight back out. The
        // fallback is the column's own, so ?sort=Variables alone still means most-variables-first.
        var direction =
            order != KildeSortOrder.Standard
            && Enum.TryParse<SortDirection>(mirror.Value(DirectionQueryKey), ignoreCase: true, out var way)
            && Enum.IsDefined(way)
                ? way
                : KildeSearch.InitialDirection(order);

        return (kilde, datasamling, delkilde, order, direction);
    }

    /// <summary>What the list's own keys say, dropping what does not parse.</summary>
    private static ListState ReadList(UrlMirror mirror)
    {
        var search = mirror.Value(SearchQueryKey)?.Trim() is { Length: > 0 and <= MaxSearchLength } term
            ? term
            : null;

        var facets = KildeSearch.FacetKeys
            .Select(key => (Key: key, Values: mirror.Values(key).Where(value => value.Length is > 0 and <= MaxSearchLength).Distinct(StringComparer.Ordinal).ToList()))
            .Where(facet => facet.Values.Count > 0)
            .ToDictionary(facet => facet.Key, facet => (IReadOnlyList<string>)facet.Values, StringComparer.Ordinal);

        var ticked = Ids(mirror, TickedQueryKey);
        var expanded = Ids(mirror, ExpandedQueryKey);

        IReadOnlyList<string> marked =
            [.. mirror.Values(MarkedQueryKey)
                      .Select(KildeSearch.ParseMark)
                      .OfType<(Guid Kilde, Guid Datasamling)>()
                      .Distinct()
                      .Select(mark => KildeSearch.MarkValue(mark.Kilde, mark.Datasamling))];

        var named = mirror.Values(ColumnsQueryKey);
        IReadOnlyList<string>? columns = named.Count == 0
            ? null
            : [.. KildeSearch.ColumnKeys.Where(key => named.Contains(key, StringComparer.OrdinalIgnoreCase))];

        return new(search, facets, ticked, marked, expanded, Defaulted(columns));
    }

    private static IReadOnlyList<Guid> Ids(UrlMirror mirror, string key) =>
        [.. mirror.Values(key).Select(value => Guid.TryParse(value, out var id) ? id : (Guid?)null).OfType<Guid>().Distinct()];

    /// <summary>Null for the default column set, however it was spelled, so it is never written.</summary>
    private static IReadOnlyList<string>? Defaulted(IReadOnlyList<string>? columns) =>
        columns is null || columns.SequenceEqual(KildeSearch.DefaultColumnKeys, StringComparer.Ordinal)
            ? null
            : columns;

    /// <summary>The list's state as the address carries it: search, facets, columns, ticks and open rows.</summary>
    private readonly record struct ListState(
        string? Search,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? Facets,
        IReadOnlyList<Guid>? Ticked,
        IReadOnlyList<string>? Marked,
        IReadOnlyList<Guid>? Expanded,
        IReadOnlyList<string>? Columns)
    {
        /// <summary>These keys as a query string, omitting what is at its default.</summary>
        public string Query()
        {
            List<string> pairs = [];

            if (!string.IsNullOrWhiteSpace(Search))
            {
                pairs.Add(Pair(SearchQueryKey, Search.Trim()));
            }

            foreach (var key in KildeSearch.FacetKeys)
            {
                if (Facets is not null && Facets.TryGetValue(key, out var values))
                {
                    pairs.AddRange(values.Where(value => value.Length > 0).Select(value => Pair(key, value)));
                }
            }

            if (Defaulted(Columns) is { } columns)
            {
                pairs.AddRange(columns.Count == 0 ? [ColumnsQueryKey + "="] : columns.Select(column => Pair(ColumnsQueryKey, column)));
            }

            pairs.AddRange((Ticked ?? []).Select(id => Pair(TickedQueryKey, id.ToString())));
            pairs.AddRange((Marked ?? []).Select(mark => Pair(MarkedQueryKey, mark)));
            pairs.AddRange((Expanded ?? []).Select(id => Pair(ExpandedQueryKey, id.ToString())));

            return string.Join("&", pairs);
        }

        private static string Pair(string key, string value) => key + "=" + Uri.EscapeDataString(value);
    }

    private ListState List => new(_search, _facets, _ticked, _marked, _expanded, _columns);

    /// <summary>
    /// Read the address again when something moved the page under a standing circuit, and draw
    /// what it now names.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Opening a datasamling is an <c>&lt;a href&gt;</c>, so that middle-click, Ctrl+click and the
    /// browser's own Back and Forward buttons all mean what they mean everywhere else. In a host
    /// with no router — helsedata's Optimizely CMS, and <c>samples/LegacyHost</c> — the browser
    /// simply follows it and this component initialises again from the new address. A host with a
    /// <c>Router</c> intercepts the press instead, leaves the circuit standing and re-renders: the
    /// address changes and nothing reads it, because the query is read at initialisation. This is
    /// what makes one component behave the same in both.
    /// </para>
    /// <para>
    /// <b>Nothing is navigated from here</b>, and that is the point rather than an economy. A
    /// forced reload would answer the same question, but every navigation clears the browser's
    /// forward list — so arriving on a Back and reloading would take the reader's Forward button
    /// away, which is the one thing a real link was chosen to keep. Re-reading and remounting is
    /// a press-for-press equal of the load the router-less host performs, minus the load.
    /// </para>
    /// <para>
    /// What it does not carry across is the tree: <see cref="KildeSearch"/> is remounted, so an
    /// open kilde is fetched again and every disclosure in its hierarchy comes back collapsed.
    /// The router-less host loses the same thing to the page load, so the two agree.
    /// </para>
    /// </remarks>
    private void Moved(object? sender, LocationChangedEventArgs e)
    {
        var address = new Uri(e.Location);

        if (!_mirror.IsSamePage(address))
        {
            return;
        }

        var mirror = new UrlMirror(address, JS, Owns);
        var arrived = Read(mirror);
        var list = ReadList(mirror);
        var code = LinkCode(mirror);
        var datasamlingCode = DatasamlingLinkCode(mirror);

        // A datasamling code already resolved under the open kilde is that datasamling, as for a kilde code below.
        if (datasamlingCode is not null && _datasamlingCode is { } known
            && KildeCodes.DatasamlingKey(known.Code) == KildeCodes.DatasamlingKey(datasamlingCode)
            && _selectedKildeId is { } openKilde && known.Kilde == openKilde
            && (arrived.Kilde == openKilde || (code is not null && _codes.IsAliasOf(openKilde, code))))
        {
            arrived = (arrived.Kilde, known.Id, null, arrived.Order, arrived.Direction);
            datasamlingCode = null;
        }

        // A code already resolved to the open kilde is that kilde: a section jump or a host parameter keeps the view.
        if (code is not null && _pendingCode is null && _selectedKildeId is { } current
            && _codes.IsAliasOf(current, code))
        {
            arrived = (current, arrived.Datasamling, arrived.Delkilde, arrived.Order, arrived.Direction);
            code = null;
        }

        // Above the guard, because a navigation changing only the host's own keys leaves the owned
        // ones equal: refreshed below it, the mirror would keep carrying parameters the navigation
        // dropped and put them back into every later link and rewrite.
        _mirror = mirror;

        // On every arrival, not only a changed one: an entry pushed from the list, reached by Back or
        // Forward, has the list under it; one a link or a host parameter made has something else.
        var pushedFromList = e.HistoryEntryState == UrlMirror.OpenedFromList && (arrived.Item1 is not null || code is not null);

        if (code is null && _pendingCode is null && datasamlingCode is null && _pendingDatasamlingCode is null
            && arrived == (_selectedKildeId, _selectedDatasamlingId, _selectedDelkildeId, _order, _direction)
            && list.Query() == List.Query())
        {
            _detailPushed = pushedFromList;
            _pushedListQuery = _detailPushed ? Query(null, null) : null;

            // Redrawn anyway, and not left to the host: every link is built from the mirror just
            // replaced, and a host with no Router — helsedata's CMS — raises this without
            // re-rendering us, leaving the hrefs naming host parameters the navigation dropped.
            StateHasChanged();

            return;
        }

        // A remount: the browser already shows this address, and a late write could overwrite a Forward entry.
        mirror.Arrived();
        _arrivalGeneration++;
        (_selectedKildeId, _selectedDatasamlingId, _selectedDelkildeId, _order, _direction) = arrived;
        (_search, _facets, _ticked, _marked, _expanded, _columns) = list;
        _arrival++;

        _mirroredSelection = (_selectedKildeId, _selectedDatasamlingId);
        _detailPushed = pushedFromList;
        _pushedListQuery = _detailPushed ? Query(null, null) : null;
        _pendingCode = code;
        _missingCode = null;
        _pendingDatasamlingCode = datasamlingCode;
        _missingDatasamlingCode = null;
        _lookupFailure = null;
        _focusOpened = false;
        _lookingUp = code is not null || datasamlingCode is not null;

        StateHasChanged();

        if (_lookingUp)
        {
            _ = InvokeAsync(async () =>
            {
                if (await ResolvePendingAsync())
                {
                    _mirroredSelection = (_selectedKildeId, _selectedDatasamlingId);
                }

                StateHasChanged();
            });
        }
    }

    public void Dispose()
    {
        Navigation.LocationChanged -= Moved;
        _codes.Learned -= CodeLearned;
    }

    private bool Owns(string key) =>
        string.Equals(key, QueryKey, StringComparison.OrdinalIgnoreCase)
        || (DelkildePages && string.Equals(key, DelkildeQueryKey, StringComparison.OrdinalIgnoreCase))
        || string.Equals(key, DatasamlingQueryKey, StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, OrderQueryKey, StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, DirectionQueryKey, StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, SearchQueryKey, StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, ColumnsQueryKey, StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, TickedQueryKey, StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, MarkedQueryKey, StringComparison.OrdinalIgnoreCase)
        || string.Equals(key, ExpandedQueryKey, StringComparison.OrdinalIgnoreCase)
        || KildeSearch.FacetKeys.Contains(key, StringComparer.OrdinalIgnoreCase);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // Until the code names a kilde, the address keeps what the reader followed.
        if (_pendingCode is not null || _pendingDatasamlingCode is not null)
        {
            return;
        }

        if (_focusOpened && _opened is { } view)
        {
            _focusOpened = false;
            view.TakeFocus();
        }

        var selection = (_selectedKildeId, _selectedDatasamlingId);

        if (_closeByBack)
        {
            _closeByBack = false;
            _detailPushed = false;
            _mirroredSelection = selection;
            await _mirror.BackAsync(OpenQuery);

            return;
        }

        // Only a kilde opened from the list, so the entry under a pushed one is always the list; a
        // datasamling arrives by a link, and one kilde to another replaces.
        var push = _mirroredSelection is { Kilde: null } && _selectedKildeId is not null;

        // Before the await: renders overlap here, and one reading the old values would push twice.
        // A list changed under an open kilde ends Back's claim, and the entry's mark with it.
        _detailPushed = push || (_detailPushed && _selectedKildeId is not null && _pushedListQuery == Query(null, null));
        _pushedListQuery = push ? Query(null, null) : _pushedListQuery;
        _mirroredSelection = selection;

        await _mirror.MirrorAsync(OpenQuery, push, _detailPushed);

        if (_selectedKildeId is { } open && open != Guid.Empty && _codes.NextToVerify(open) is { } shortForm)
        {
            _ = InvokeAsync(() => VerifyAsync(open, shortForm));
        }
    }

    /// <summary>The keys this component owns, as a query string, omitting what is at its default.</summary>
    /// <remarks>
    /// The catalogue's own order writes nothing, so an untouched explorer leaves the address bar as
    /// it found it — <see cref="ExplorerUrlState.ToQueryString"/>'s rule, for its reason: a link
    /// carries what someone chose rather than a transcript of every setting.
    /// </remarks>
    /// <param name="kilde">
    /// The kilde the query should name — the open one for the address bar, and none at all for the
    /// link back to the list, which is the same page with the drill-in closed.
    /// </param>
    /// <param name="datasamling">
    /// The datasamling the query should name, which is the open one for the address bar and any of
    /// the kilde's for a link that would open it.
    /// </param>
    /// <param name="delkilde">The delkilde, on the same terms, and never beside a datasamling.</param>
    private string Query(Guid? kilde, Guid? datasamling, Guid? delkilde = null)
    {
        string[] owned =
        [
            kilde is { } id
                ? QueryKey + "=" + Uri.EscapeDataString(KildeValue(id))
                : "",
            kilde is not null && datasamling is { } open
                ? DatasamlingQueryKey + "=" + Uri.EscapeDataString(DatasamlingValue(open))
                : "",
            kilde is not null && datasamling is null && delkilde is { } child
                ? DelkildeQueryKey + "=" + child
                : "",
            _order == KildeSortOrder.Standard
                ? ""
                : OrderQueryKey + "=" + Uri.EscapeDataString(_order.ToString()),
            _order == KildeSortOrder.Standard || _direction == KildeSearch.InitialDirection(_order)
                ? ""
                : DirectionQueryKey + "=" + Uri.EscapeDataString(_direction.ToString()),
            List.Query(),
        ];

        return string.Join("&", owned.Where(pair => pair.Length != 0));
    }

    private string OpenQuery => Query(_selectedKildeId, _selectedDatasamlingId, _selectedDelkildeId);

    // The datasamling as the reader named it: the code they followed for the one it opened, a code that named none as
    // typed, else the id.
    private string DatasamlingValue(Guid id) =>
        id == Guid.Empty && _missingDatasamlingCode is { } missing ? missing
        : _datasamlingCode is { } known && known.Id == id ? known.Code
        : id.ToString();

    /// <summary>
    /// How the address names a kilde: its short code where the code is known (<c>dar</c> for K_DAR), else its id. A code
    /// that named nothing is written back as the reader typed it.
    /// </summary>
    private string KildeValue(Guid id) =>
        id == Guid.Empty && _missingCode is { } missing
            ? missing
            : _codes.ShortFormFor(id)?.ToLowerInvariant() ?? id.ToString();

    /// <summary>
    /// This page's address showing the open kilde, and the datasamling named — or the kilde alone
    /// when none is.
    /// </summary>
    /// <remarks>
    /// The one thing <see cref="KildeSearch"/> cannot work out for itself: only this component knows
    /// which query keys the address carries and which of the host's own it has to carry through. A
    /// delegate rather than a callback, so the drill-in stays a link the browser opens — and one
    /// delegate for the component's life rather than a lambda in the markup, which would be a
    /// changed parameter on every render.
    /// </remarks>
    private Func<Guid?, string> DatasamlingHref =>
        _address ??= datasamling => _mirror.Address(Query(_selectedKildeId, datasamling));

    private Func<Guid, string>? _delkildeAddress;

    private Func<Guid, string>? DelkildeHref =>
        DelkildePages ? _delkildeAddress ??= delkilde => _mirror.Address(Query(_selectedKildeId, null, delkilde)) : null;

    /// <summary>This page as the reader's address bar now reads it, for the contents nav.</summary>
    /// <remarks>
    /// Built fresh on every render rather than held: the fields it reads move without a navigation,
    /// and a contents link naming the kilde before last would take the reader off this page.
    /// </remarks>
    private string PageAddress => _mirror.Address(OpenQuery);

    /// <summary>This same page with no kilde open — the trail's step back to the list.</summary>
    /// <remarks>
    /// The order and the list state the reader chose are kept: holding the closure for the
    /// component's life — the reason <see cref="DatasamlingHref"/> is held — does not freeze them,
    /// because the body reads the fields at call time. A crumb that reset the list would undo work.
    /// </remarks>
    private Func<string> KilderHref =>
        _listAddress ??= () => _mirror.Address(Query(null, null));

    /// <summary>
    /// Where one kilde's variables are, for the link an expanded row ends in — null where the host
    /// named no variable explorer, which is the same answer the selection handover gives.
    /// </summary>
    /// <remarks>
    /// Held for <see cref="DatasamlingHref"/>'s reason, and re-made whenever the path moves, closed
    /// over the path it was made against: a delegate the child is still holding would otherwise
    /// answer off a path the host has since changed or withdrawn.
    /// </remarks>
    private Func<Guid, string>? KildeVariablesHref
    {
        get
        {
            if (string.IsNullOrWhiteSpace(VariableExplorerPath))
            {
                return null;
            }

            var path = VariableExplorerPath;

            if (_variablesPath != path)
            {
                (_variablesPath, _variablesAddress) =
                    (path, kilde => VariableExplorerAddress(path, new VariableFilter { KildeIds = [kilde] }));
                _delkildeVariablesAddress = delkilde =>
                    VariableExplorerAddress(path, new VariableFilter { DelkildeIds = [delkilde] });
                _collectionVariablesAddress = collection =>
                    VariableExplorerAddress(path, new VariableFilter { DatasamlingIds = [collection] });
            }

            return _variablesAddress;
        }
    }

    private Func<Guid, string>? DatasamlingVariablesHref =>
        KildeVariablesHref is null ? null : _collectionVariablesAddress;

    private Func<Guid, string>? DelkildeVariablesHref =>
        KildeVariablesHref is null ? null : _delkildeVariablesAddress;

    /// <summary>Follow the open kilde, and drop the datasamling or delkilde that was a step inside it.</summary>
    /// <remarks>
    /// Without the second half the id would outlive the kilde it belongs to in a field nothing
    /// draws, and <see cref="Moved"/> would compare an arriving address against it.
    /// </remarks>
    private void KildeChanged(Guid? kilde)
    {
        // Closing a kilde this circuit opened is the browser's own Back, so Forward opens it again.
        _closeByBack = kilde is null && _selectedKildeId is not null && _detailPushed
                       && _pushedListQuery == Query(null, null);
        _selectedKildeId = kilde;
        _selectedDatasamlingId = null;
        _selectedDelkildeId = null;
    }

    // Which kilde the address bar last showed, and whether its entry was pushed here, so an opened
    // kilde gets a history entry of its own and its close steps back over it (Fhi.Metadata-l9l2n.124).
    private (Guid? Kilde, Guid? Datasamling)? _mirroredSelection;
    private bool _detailPushed;
    private bool _closeByBack;

    // The list as it was when the kilde was pushed: Back returns to exactly that, so it is taken only
    // while the list is still the same.
    private string? _pushedListQuery;

    /// <summary>Turn the chosen kilder into the query the variable explorer reads, and go there.</summary>
    /// <remarks>
    /// An empty list is not a selection of none: it is what the component sends when the reader
    /// narrowed nothing, so it lands on the unfiltered variable list. The format is not restated
    /// here — <see cref="VariableFilter.ToQueryString"/> writes what its own <c>Parse</c> reads.
    /// </remarks>
    private void ExploreVariables(IReadOnlyList<Guid> kildeIds) =>
        Navigation.NavigateTo(VariableExplorerAddress(VariableExplorerPath ?? "",
                              new VariableFilter { KildeIds = kildeIds }), forceLoad: true);

    /// <summary>The same journey for a selection holding marks, as the filter the list built.</summary>
    private void ExploreSelection(VariableFilter filter) =>
        Navigation.NavigateTo(VariableExplorerAddress(VariableExplorerPath ?? "", filter), forceLoad: true);

    /// <summary>The variable explorer's address, narrowed to <paramref name="filter"/>.</summary>
    /// <remarks>
    /// Against the application base rather than the origin. <c>ToAbsoluteUri("variabler")</c> from
    /// an app mounted under <c>/optimizely</c> keeps the prefix a literal path would drop —
    /// identical locally, and out of the application behind a reverse proxy.
    /// </remarks>
    /// <param name="path">
    /// Where the host said its variable explorer is — passed rather than read for
    /// <see cref="KildeVariablesHref"/>'s reason.
    /// </param>
    /// <param name="filter">The source or collection selection to hand over.</param>
    private string VariableExplorerAddress(string path, VariableFilter filter)
    {
        var query = filter.ToQueryString();
        var relative = path.TrimStart('/');

        return Navigation.ToAbsoluteUri(query.Length == 0 ? relative : relative + "?" + query).ToString();
    }
}
