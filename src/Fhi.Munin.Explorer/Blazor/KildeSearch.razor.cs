using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Logging;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// Search and browse the catalogue's kilder — Kelda, the kildeutforsker, beside
/// <see cref="VariableSearch"/> in the same package.
/// </summary>
/// <remarks>
/// <para>
/// <b>The compose-your-own route rather than the mount most hosts want.</b> It does nothing with
/// the address bar: it never reads <c>?kilde=</c> when it opens and never writes it when the reader
/// opens or closes one, so a link to this mount always lands on the list. Mounting it means owning
/// that yourself — read the query, pass <see cref="SelectedKildeId"/>, handle
/// <see cref="SelectedKildeIdChanged"/>, write back with <c>replaceState</c> (<c>pushState</c> for an opened kilde).
/// <see cref="KildeExplorer"/> is that work already done, and is what a host mounts unless it wants
/// its own query string.
/// </para>
/// <para>
/// The drill-in from a kilde to one of its datasamlinger is the same bargain one step further in.
/// <see cref="SelectedDatasamlingId"/> says which one is open and <see cref="DatasamlingHref"/> is
/// how the tree links to it; leave the second unset and no datasamling can be reached from here at
/// all, which is what a mount that owns no address bar gets. It is a link rather than a press
/// deliberately, so the reader keeps middle-click, Ctrl+click and the browser's own Back button.
/// </para>
/// <para>
/// The same host contract the variable explorer follows, for the same reasons: no <c>@page</c>, no
/// <c>@rendermode</c>, no router, no <c>HeadOutlet</c> and no CSS. One parameterised root
/// component that the host mounts wherever it likes, at whatever render mode it likes.
/// </para>
/// <para>
/// What it deliberately does <em>not</em> have is the machinery the variable explorer needs, and
/// that is a decision recorded under the Kelda epic rather than a gap. There is no paging:
/// <see cref="IMuninExplorerClient.GetKilderAsync"/> answers with the whole list in one array — 72
/// active kilder measured on 2026-08-25, against tens of thousands of variables — and the API
/// returns it ordered by name. So the list is fetched <em>once</em>, on initialisation, with no
/// search and no kildetype, and everything the reader does afterwards happens over the list
/// already in hand. That is also why the facets are counted client-side, cross-filtered over that list
/// rather than by the server as Runa's are — see <c>KildeSearch.Filters.cs</c>.
/// </para>
/// <para>
/// Sorting is the same bargain and for the same reason. <see cref="Order"/> is applied here, over
/// the rows the search and the facets left, and nothing about it is sent to the API: an unpaged
/// endpoint has already handed over every row, so a <c>sort</c> parameter would be a contract with
/// no caller. <see cref="KildeSortOrder"/> says what each order reads and where a kilde with no
/// value to order by lands; <c>KildeSearch.Sorting.cs</c> is where it is done.
/// </para>
/// <para>
/// Searching is therefore a filter over that list rather than a request: name, code and short
/// name, case-insensitively, which is the same three fields Munin's own Kelda matches. The field
/// still binds on <c>onchange</c> rather than <c>oninput</c>, and that is not about the API at
/// all — this renders inside helsedata's Blazor Server circuit, where <c>oninput</c> is one
/// round-trip per keystroke whatever the handler does with it, and each round-trip rewrites the
/// input while more input is still arriving. <c>Fhi.Metadata-l9l2n.26</c> is where that was paid
/// for once already; the same shape is used here from the start.
/// </para>
/// <para>
/// Selecting a kilde swaps the list for <see cref="KildeView"/> — the same component the variable
/// explorer drills into, so the two cannot render the same source differently. Kelda's own
/// sections reach it through <see cref="KildeView.NamedSections"/>; nothing Kelda-specific is added to
/// that component itself, which is the whole reason it is a core with slots rather than one view
/// with flags. The datasamling section's heading is not passed at all — it follows the source,
/// which is a fact about the source rather than about who is rendering it.
/// </para>
/// <para>
/// The sections are the measured difference between the two explorers rather than an invention
/// here. On 2026-08-20 the same kilde in both drew the same name block, the same eight metadata
/// groups in the same order and the same two fact boxes; the datasamling section was the same
/// rows under a different word, and Kelda had three sections Runa has not — Variabler, Kriterier
/// for tilgang til data and Priser. Those three are markup in this component's own file, passed
/// into the shared core. What a host passes as <see cref="Sections"/> follows them. The last two
/// of the three are drawn only under <see cref="ShowAccessAndPrices"/>, which an embedded host
/// leaves off — that is a decision about who owns the content, not a retraction of the measurement.
/// </para>
/// <para>
/// Class names: the ordinary page furniture wears <c>Fhi.Helsedata.Stiler</c>'s own names —
/// <c>headline</c>, <c>caption</c>, <c>form-element__label</c>, <c>searchbox__freetext*</c>,
/// <c>hd-button-square</c> with its modifiers, <c>infobox</c> — and the structure wears the
/// <c>munin-explorer</c> prefix this package owns. <c>munin-explorer</c>,
/// <c>munin-explorer-container</c>, <c>munin-explorer-results</c>, <c>munin-explorer-filters</c>
/// and <c>munin-explorer-drilldown</c> are the explorer's existing ones, reused rather than
/// reinvented — two of which, <c>munin-explorer</c> and <c>munin-explorer-filters</c>, are handles
/// nothing defines a rule for, in this package or in Stiler, so a host that wants the panel placed
/// beside the results writes that rule itself. Others are new and belong to this view:
/// <c>munin-explorer-kilder</c> for the result table,
/// <c>munin-explorer-kilder__name</c> for the control that opens a kilde,
/// <c>munin-explorer-kilder__count</c> for the three columns that hold a number, joined by
/// <c>munin-explorer-kilder__count--zero</c> on a cell whose count is nought or that draws «–» for none
/// in Munin, so a host's rule for it dims rather than hides,
/// <c>munin-explorer-kilder__select</c> for the checkbox column a host that wired
/// <see cref="ExploreVariablesRequested"/> gets in front of them, with
/// <c>munin-explorer-kilde__datasamlinger--selectable</c> and
/// <c>munin-explorer-kilde__datasamling-select</c> for the matching column an expanded row's
/// datasamling table gets once <see cref="ExploreSelectionRequested"/> is wired too (a
/// modifier and not a cell class alone, because Stiler sizes that table's columns by position),
/// <c>munin-explorer-kilder__sort</c> for the button inside each of the four sortable column
/// headings, and <c>munin-explorer-filters__toggle</c> and <c>munin-explorer-filters__facets</c>
/// for the facet panel's disclosure, and <c>munin-explorer-filters__count</c> for the number
/// beside a facet value — see <c>KildeSearch.Filters.cs</c> for what those three are for. Last is
/// <c>munin-explorer-results__toolbar</c>, the row the result count shares with the column picker:
/// a host that defines nothing for it gets the two back as two blocks in ordinary flow, which is
/// what they were before the name existed. A host that styles none of them still gets a usable
/// list, which is why the results are a <c>&lt;table&gt;</c> and the name is a
/// <c>&lt;button&gt;</c>: an element degrades to its own browser default — aligned columns, a
/// control that visibly is one — where a class name no stylesheet has heard of degrades to
/// nothing at all.
/// </para>
/// </remarks>
public sealed partial class KildeSearch : ComponentBase
{
    /// <summary>
    /// Initial search text. Set by the host; the component owns it afterwards.
    /// </summary>
    /// <remarks>
    /// Read once, on initialisation, exactly as <see cref="Order"/> is: a starting point rather than
    /// a live parameter. To follow the reader, take <see cref="SearchChanged"/> — or write the pair
    /// as <c>@bind-Search</c>. <see cref="FacetChoices"/>, <see cref="TickedKildeIds"/> and
    /// <see cref="VisibleColumns"/> are the same bargain, so a host can put the whole list in its
    /// address and hand a reader back the list they left (Fhi.Metadata-nvf2w).
    /// </remarks>
    [Parameter] public string? Search { get; set; }

    /// <summary>
    /// Raised when the reader commits a search or clears it, with the trimmed term — null for none.
    /// </summary>
    /// <remarks>
    /// On commit, never per keystroke: the field binds on <c>onchange</c>, so this carries a finished
    /// word. The <see cref="SelectedKildeIdChanged"/> warning applies: created in a statically
    /// rendered parent it arrives empty and never fires.
    /// </remarks>
    [Parameter] public EventCallback<string?> SearchChanged { get; set; }

    /// <inheritdoc cref="VariableSearch.Language"/>
    [Parameter] public string Language { get; set; } = "no";

    /// <inheritdoc cref="VariableSearch.HeadingLevel"/>
    [Parameter] public int HeadingLevel { get; set; } = 2;

    /// <inheritdoc cref="VariableSearch.Lede"/>
    [Parameter] public string? Lede { get; set; }

    /// <inheritdoc cref="VariableSearch.TitleTemplate"/>
    [Parameter] public string? TitleTemplate { get; set; }

    private readonly TitleKeeper _title = new();

    // The open datasamling's or delkilde's name, else the open kilde's; none on the list. The component's own selection, which a
    // standalone mount moves without its parameters (they are seeds).
    private string? TitleName =>
        _selectedDatasamlingId is { } d && _datasamling?.Id == d ? T.NamedFor(_datasamling.PreferredTerm, _datasamling.PreferredTermEn, _datasamling.Code, Reader).Text
        : _selectedDelkildeId is { } s && _delkilde?.Id == s ? T.NamedFor(_delkilde.PreferredTerm, _delkilde.PreferredTermEn, _delkilde.Code, Reader).Text
        : _selectedId is { } k && _kilde?.Id == k ? T.NamedFor(_kilde.PreferredTerm, _kilde.PreferredTermEn, _kilde.Code, Reader).Text
        : null;

    /// <summary>
    /// The kilde whose view is open, or null when the list is showing. Set by the host, typically
    /// from its own URL.
    /// </summary>
    /// <remarks>
    /// Read once, on initialisation, and owned by the component afterwards. An id the catalogue
    /// does not publish opens a view that says so rather than throwing — an id in a URL somebody
    /// edited is a normal event on a public page.
    /// </remarks>
    [Parameter] public Guid? SelectedKildeId { get; set; }

    /// <summary>Where the loaded kilder's codes go, when <see cref="KildeExplorer"/> mounts this; null otherwise.</summary>
    [CascadingParameter(Name = KildeCodeBook.CascadeName)] private KildeCodeBook? Codes { get; set; }

    /// <summary>
    /// Raised when the open kilde changes, so the host can reflect it in its own URL. The
    /// SelectedKildeId/SelectedKildeIdChanged naming gives the host
    /// <c>@bind-SelectedKildeId</c> for free.
    /// </summary>
    /// <remarks>
    /// A host mounting this component must make the mount point fully interactive. An
    /// <see cref="EventCallback"/> serialises to an empty delegate across a static-SSR to
    /// interactive-island boundary, and the callback then silently never fires.
    /// <para>
    /// It carries null when the reader goes back to the list. It is raised whether or not the
    /// kilde's detail could be fetched: the view is open either way, and a host whose URL only
    /// followed the successful fetches would hand out a link back to the list.
    /// </para>
    /// </remarks>
    [Parameter] public EventCallback<Guid?> SelectedKildeIdChanged { get; set; }

    /// <summary>
    /// The datasamling the reader has opened out of that kilde, or null for the kilde itself.
    /// </summary>
    /// <remarks>
    /// Read once, on initialisation, like <see cref="SelectedKildeId"/> beside it, and ignored
    /// without one: a datasamling opens in place of the kilde it belongs to, and the way back out
    /// is the kilde. There is no <c>…Changed</c> to pair with it because nothing here ever changes
    /// it — <see cref="DatasamlingHref"/> makes the drill-in a link, so the address changes first
    /// and this parameter follows from it.
    /// </remarks>
    [Parameter] public Guid? SelectedDatasamlingId { get; set; }

    /// <summary>The delkilde the reader has opened out of that kilde, or null for the kilde itself.</summary>
    /// <remarks>Read once, and ignored beside a datasamling, without a kilde or with the DelkildePage feature off.</remarks>
    [Parameter] public Guid? SelectedDelkildeId { get; set; }

    /// <summary>Where a delkilde of the open kilde can be opened, given its id. Null draws no link to one.</summary>
    /// <remarks>Supply from an interactive parent, as for <see cref="DatasamlingHref"/>.</remarks>
    [Parameter] public Func<Guid, string>? DelkildeHref { get; set; }

    /// <summary>The variable explorer filtered to one delkilde. Null omits the detail link.</summary>
    /// <remarks>Supply from an interactive parent, as for <see cref="KildeVariablesHref"/>.</remarks>
    [Parameter] public Func<Guid, string>? DelkildeVariablesHref { get; set; }

    /// <summary>
    /// Where a datasamling of the open kilde can be opened, given its id — or the open kilde alone,
    /// given null. Leave it unset and no datasamling can be reached from the tree.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A link rather than a press, so opening a datasamling means what opening anything means in a
    /// browser: middle-click and Ctrl+click open a tab, the address is one that can be pasted, and
    /// Back returns to the kilde. This component has no <c>NavigationManager</c> and no idea which
    /// query keys the host's address carries, so it asks rather than builds —
    /// <see cref="KildeExplorer"/> is that answer already written, and the two keys it names are
    /// <c>?kilde=</c> and <c>?datasamling=</c>.
    /// </para>
    /// <para>
    /// A plain delegate, so it can only be set by a parent component: a host mounting this type as
    /// an interactive root passes its parameters as JSON and Blazor throws on a delegate it cannot
    /// serialise. That is the same boundary <see cref="ExploreVariablesRequested"/> documents, and
    /// the same answer — create it inside an interactive component.
    /// </para>
    /// </remarks>
    [Parameter] public Func<Guid?, string>? DatasamlingHref { get; set; }

    /// <summary>
    /// Where the kilde list itself is: this same page with no kilde open. Leave it unset and an
    /// open kilde draws no breadcrumb at all, while an open datasamling still draws one — rooted
    /// at the parent kilde alone, which <see cref="DatasamlingHref"/> is enough to reach.
    /// </summary>
    /// <remarks>
    /// A delegate rather than a string for <see cref="DatasamlingHref"/>'s reasons — it is read at
    /// render time, off an address that moves — and a parent-only parameter for the same one.
    /// </remarks>
    [Parameter] public Func<string>? KilderHref { get; set; }

    /// <summary>Host address for a kilde by id, including a collection's actual parent.</summary>
    /// <remarks>Supply inside the interactive boundary. Without it, parent links use the open kilde only.</remarks>
    [Parameter] public Func<Guid, string>? KildeDetailHref { get; set; }

    /// <summary>
    /// Where one kilde's variables can be explored, given its id. Leave it unset and an opened
    /// row's drawer ends at its datasamlinger, as it does for a kilde the list reports with 0
    /// variables: the drawer draws no link and does not call the delegate, since that list would be empty.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The single-kilde shortcut out of an expanded row, and a different gesture from
    /// <see cref="ExploreVariablesRequested"/> beside it: that one acts on the set the reader has
    /// ticked, this one on the one kilde whose drawer is open. Neither stands in for the other, and
    /// a host is free to wire one and not the other.
    /// </para>
    /// <para>
    /// <see cref="DatasamlingHref"/>'s shape over a <c>Guid</c> rather than a <c>Guid?</c>, because
    /// the drawer this link sits in is always open on one kilde — and with that one's reasons and
    /// constraints: a link rather than a press, so middle-click and Ctrl+click work and the address
    /// can be pasted; a delegate read at render time, because this package has no
    /// <c>NavigationManager</c> and owns none of helsedata's addresses; and settable only by a
    /// parent component, because Blazor throws on a delegate it cannot serialise into an
    /// interactive root.
    /// <see cref="KildeExplorer"/> is that answer already written, off its own
    /// <see cref="KildeExplorer.VariableExplorerPath"/>.
    /// </para>
    /// <para>
    /// Whether the address it returns resolves is the host's contract. This component renders what
    /// the delegate says and can neither reach that page nor check it.
    /// </para>
    /// </remarks>
    [Parameter] public Func<Guid, string>? KildeVariablesHref { get; set; }

    /// <summary>The variable explorer filtered to one collection. Null omits the detail link.</summary>
    /// <remarks>Supply from an interactive parent, as for KildeVariablesHref.</remarks>
    [Parameter] public Func<Guid, string>? DatasamlingVariablesHref { get; set; }

    /// <summary>
    /// Raised when the reader asks to explore variables for the kilder they have chosen, carrying
    /// the ids that go with them. Wire it, or no selection column is drawn.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The handover between the two explorers, and the reason it is a callback rather than a link:
    /// this component has no <c>NavigationManager</c> and no idea where the host mounted a
    /// <see cref="VariableSearch"/>, so it says what the reader asked for and the host decides
    /// where that goes. <c>new VariableFilter { KildeIds = ids }.ToQueryString()</c> is the pairing
    /// that lands the ids in <see cref="VariableSearch.Filter"/> — see
    /// <c>KildeSearch.Selection.cs</c> for the whole of the reasoning, and both sample hosts for
    /// it written out.
    /// </para>
    /// <para>
    /// What it carries is not always what is ticked. Ticked rows win; with nothing ticked but a
    /// search or a facet in force it carries the rows the reader is looking at; with neither it
    /// carries an empty list, which means the whole catalogue rather than a selection of none.
    /// Past 100 kilder the press is refused and the selection line says so: the variable explorer
    /// reads back no more than that.
    /// </para>
    /// <para>
    /// A host that leaves this unwired gets no checkbox column, no count and no button — the ticks
    /// exist to reach a destination this component cannot reach on its own, and a control that
    /// leads nowhere is worse than one that is not there.
    /// </para>
    /// <para>
    /// "Unwired" includes wiring it from the wrong place, and that trap is worth stating exactly,
    /// because it cost this repository a sample that looked right. An
    /// <see cref="EventCallback"/> does not survive being passed from a statically-rendered parent
    /// into an interactive island. It is not rejected either — Blazor throws for a bare delegate
    /// parameter, but <see cref="EventCallback"/> is a struct, so it serialises as
    /// <c>{"HasDelegate":true}</c> and is read back inside the circuit as empty. Putting
    /// <c>@rendermode</c> on this component's own tag does NOT fix it: that makes the mount point
    /// interactive while the parent creating the callback stays static. What fixes it is the
    /// callback being created inside an interactive component — a wrapper the host renders
    /// interactively, which is what both sample hosts do. Where it is wrong the column is simply
    /// absent, which is quieter than a dead button but still a puzzle; the same applies to
    /// <see cref="SelectedKildeIdChanged"/>, where it has no visible symptom at all.
    /// </para>
    /// </remarks>
    [Parameter] public EventCallback<IReadOnlyList<Guid>> ExploreVariablesRequested { get; set; }

    /// <summary>
    /// Draw the two static blocks over an open kilde — "Kriterier for tilgang til data" and
    /// "Priser". Off unless the host asks for them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both blocks send the reader to helsedata.no for how to apply and what data costs — the
    /// route a researcher browsing Munin's own catalogue needs, and content helsedata publishes
    /// itself (<c>/no/priser/</c> and <c>/no/soknadsveiledning-oversikt/</c> were both in their
    /// navigation when this was measured, 2026-09-07). Drawing them inside an embedding on that
    /// site would be a second copy of pages the site owns, in a component it cannot edit.
    /// </para>
    /// <para>
    /// So it defaults to <see langword="false"/> and a host of your own sets it. Defaulting the
    /// other way could not be undone from the host that matters: helsedata's
    /// <c>BlazorComponentPage</c> offers a fixed candidate list that does not hold this name, and
    /// drops every name outside it.
    /// <see cref="KildeExplorer"/> declares and forwards it too, so either mount can
    /// be told. (Fhi.Metadata-ay3zz)
    /// </para>
    /// </remarks>
    [Parameter] public bool ShowAccessAndPrices { get; set; }

    /// <summary>
    /// The host's own sections for an open kilde, placed after Kelda's.
    /// </summary>
    /// <remarks>
    /// Passed to <see cref="KildeView.Sections"/>, after Kelda's own sections — its variables, its
    /// access criteria, its prices — because a host's section is an addition to the page it embedded
    /// rather than a replacement for what the component is. The page's contents nav lists Kelda's
    /// sections and not this: the view cannot see an id or a heading inside a fragment.
    /// </remarks>
    [Parameter] public RenderFragment? Sections { get; set; }

    [Inject] private IMuninExplorerClient Client { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    private readonly KildeTypeVocabulary _kildeTypes = new();

    private ILogger? _log;

    /// <summary>The host's logger, or none — see <see cref="ExplorerLog"/>.</summary>
    private ILogger? Log => _log ??= ExplorerLog.For<KildeSearch>(Services);

    // The whole list, fetched once. Never refetched: nothing the reader can do to this component
    // asks the API a different question, which is the point of an endpoint that is not paged.
    private IReadOnlyList<KildeSummary> _kilder = [];

    // The catalogue's own words for the coded properties the list carries, keyed by property. Two
    // of the facets draw their choices out of it — see KildeSearch.Filters.cs — and it stays
    // empty when the fetch for it fails, which costs those choices their labels and nothing else.
    private IReadOnlyDictionary<string, PropertyMetadataEntry> _vocabulary =
        new Dictionary<string, PropertyMetadataEntry>(StringComparer.OrdinalIgnoreCase);

    // Whether that one fetch has answered, however it answered. The empty state and the count both
    // hang off it, so an empty list before the answer arrives does not read as "no kilder".
    private bool _loaded;
    private bool _loading;
    private string? _error;

    // Drawn from the first failure on, so the button never leaves under the reader who pressed it.
    private bool _listRetryShown;
    private readonly ThrottlePause _listPause = new();

    private bool CanRetryList => _error is not null && !_loading && !_listPause.On;

    // The live contents of the search box. @bind writes it on change rather than on input, so it
    // holds a finished word rather than a prefix. The filtering is done straight off it: with no
    // request behind it there is nothing for a separate "executed search" to be truer about.
    private string? _search;

    // Held so the clear control can hand focus back to the field it emptied. The control is drawn
    // only while there is something to clear, so pressing it is what takes it off the page.
    private ElementReference _searchField;

    // The kilde whose view is open, what has been fetched for it, and the list's row for it, whose
    // name labels the region while the fetch is still running. The row, not its name: the name
    // depends on the reader, who can switch language before the fetch answers.
    private Guid? _selectedId;
    private KildeSummary? _selectedRow;
    private KildeDetail? _kilde;
    private bool _detailLoading;
    private string? _detailError;

    // The datasamling opened out of that kilde, and what was fetched for it. One at a time with
    // _kilde rather than beside it: a datasamling takes the drill-in over, the way Runa's own
    // owner panel holds one or the other and never both.
    private Guid? _selectedDatasamlingId;
    private DatasamlingDetail? _datasamling;
    private Guid? _selectedDelkildeId;
    private DelkildeDetail? _delkilde;

    // Bumped by every open and every close, so a detail fetch can tell whether the view it is
    // about to write into is still its own. The id cannot say that: closing a kilde and opening the
    // same one again is two calls carrying one id.
    private int _detailGeneration;

    // Which rows are open, keyed by the kilde's own id and never by position: the list re-renders
    // on every facet tick, so an index would reopen against whatever kilde has moved into that
    // slot (Fhi.Metadata-mq24y).
    private readonly HashSet<Guid> _expanded = [];

    // Cached per kilde so re-opening one costs nothing, the way Kelda's own panel does it. A null
    // value is a kilde the catalogue does not publish and is cached too — asking again would get
    // the same answer.
    private readonly Dictionary<Guid, KildeDetail?> _datasamlinger = [];

    private readonly HashSet<Guid> _datasamlingerLoading = [];
    private readonly Dictionary<Guid, string> _datasamlingerError = [];

    // Per kilde, not one counter for the table: two rows can be open at once and each fetch has to
    // be able to tell whether the row it is about to write into is still asking for it.
    private readonly Dictionary<Guid, int> _datasamlingerGeneration = [];

    private bool IsExpanded(Guid id) => _expanded.Contains(id);

    // One predicate for the chevron and for the row press, so widening what counts as expandable
    // cannot leave a chevron that opens beside a row that is dead, or the reverse. Kelda's own
    // condition: canExpand = datasamlingCount > 0.
    private static bool CanExpand(KildeSummary kilde) => kilde.DatasamlingCount > 0;

    // The panel names itself, because a table row carries no heading for its groups to hang under.
    private int ExpandedPanelLevel => Math.Clamp(TitleLevel + 1, 1, 6);

    // One below the panel's own heading, and a step per level of nesting after that — the shape
    // KildeView gives the same delkilde names, so the two views agree about depth.
    private int ExpandedGroupLevel(int depth) => Math.Clamp(ExpandedPanelLevel + 1 + depth, 1, 6);

    internal RenderFragment PanelHeading(string name) => builder =>
    {
        builder.OpenElement(0, $"h{ExpandedPanelLevel}");
        builder.AddAttribute(1, "class", "headline headline-xxs margin--none");
        builder.AddContent(2, T.DatasamlingerFor(name));
        builder.CloseElement();
    };

    // A real heading rather than a styled <p>: a screen reader navigates the panel by these, and
    // KildeView draws the same delkilde names as headings too.
    private RenderFragment GroupHeading(string? name, string? nameEn, string? code, int depth) => builder =>
    {
        var named = T.NamedFor(name, nameEn, code, Reader);

        builder.OpenElement(0, $"h{ExpandedGroupLevel(depth)}");
        builder.AddAttribute(1, "class",
                             "headline headline-xxs margin--none munin-explorer-kilde__delkilde-name");
        builder.AddAttribute(2, "lang", named.Lang(Reader));
        builder.AddContent(3, named.Text);
        builder.CloseElement();
    };

    // The row's name, and whether it is still the catalogue's Norwegian. An empty navn falls back
    // to the code, which the row already draws under the name and which is not Norwegian prose, so
    // the lang marker comes off with it (Fhi.Metadata-w13lk), as it does for an English name.
    private (string Text, bool Norwegian) RowName(KildeSummary kilde) =>
        T.NamedFor(kilde.Name, kilde.NameEn, kilde.Code, Reader).Marked;

    private string ExpandLabel(KildeSummary kilde) =>
        IsExpanded(kilde.Id)
            ? T.CollapseDatasamlinger(RowName(kilde).Text)
            : T.ExpandDatasamlinger(RowName(kilde).Text);

    // Stiler's own chevron, and where the toggle's size comes from: the button pads by only 4px/6px,
    // so its content carries the target size — `.icon` is a 1.5rem box, where the "+" this replaced
    // was a 7px glyph and the control measured 20 x 24. (Fhi.Metadata-mpx2p)
    private string ExpandChevronClass(Guid id) =>
        "icon icon--nomargin munin-explorer-kilder__expand-icon "
        + (IsExpanded(id) ? "icon-keyboard-arrow-up" : "icon-keyboard-arrow-down");

    private string PanelId(Guid id) => $"munin-explorer-datasamlinger-{_instance}-{id}";

    // The same shape as DetailStatus beside it: one line that is the loading sentence, then the
    // error, then nothing — so a single live region announces whichever state the panel is in
    // rather than a second element appearing under a reader who has already been told.
    private string? ExpandedStatus(Guid id)
    {
        if (_datasamlingerLoading.Contains(id))
        {
            return T.KildeLoading;
        }

        if (_datasamlingerError.GetValueOrDefault(id) is { } error)
        {
            return error;
        }

        if (!_datasamlinger.ContainsKey(id))
        {
            return null;
        }

        // Success says how much arrived. A region that empties on success is a region that never
        // announces the one outcome the reader pressed for, and "opened on nothing" and "opened on
        // seven" are the two answers they cannot tell apart otherwise.
        var rows = DatasamlingGroups(id).Sum(group => group.Rows.Count);

        return rows == 0 ? T.NoDatasamlinger : T.DatasamlingerLoaded(rows);
    }

    private string ExpandedStatusClass(Guid id) =>
        !_datasamlingerLoading.Contains(id) && _datasamlingerError.ContainsKey(id)
            ? "infobox infobox--bg-yellow"
            : "caption";


    // The columns the header actually renders — the picker's choice as well as the host's. Four are
    // always drawn: the expand control, Navn, Status and Opprettet; with selection and all thirteen
    // optional columns on it is 18. The colspan and the scroll box's modifier both read it.
    private int ColumnCount => (Selectable ? 5 : 4) + OptionalColumns.Count(ColumnVisible);

    // Stiler has to vary the box by how wide the table is and cannot count the columns itself, so
    // the package writes the count down. No rule behind it draws nothing, which leaves the box
    // exactly as it is today. (Fhi.Metadata-l9l2n.103)
    private string ScrollClass =>
        $"munin-explorer-kilder-scroll munin-explorer-kilder-scroll--cols-{ColumnCount}";

    // The same question the row asks, because a gesture that begins and ends inside this button
    // lands its click here: the second click of a double-click toggled the drawer straight back
    // shut, and a drag over the chevron is no more a press. RowPress says which gestures those are.
    private Task ToggleDatasamlingerFromChevronAsync(KildeSummary kilde, MouseEventArgs released) =>
        _rowPress.WasSelection(kilde.Id, released)
            ? Task.CompletedTask
            : ToggleDatasamlingerAsync(kilde);

    private async Task ToggleDatasamlingerAsync(KildeSummary kilde)
    {
        if (!_expanded.Add(kilde.Id))
        {
            _expanded.Remove(kilde.Id);
            await RaiseExpandedAsync();
            return;
        }

        await RaiseExpandedAsync();

        // A fetch already in flight counts as cached. Without the second clause, collapsing and
        // re-expanding before the first answer lands starts a second request for the same kilde -
        // paid for against the rate limit, and discarded by the generation guard when it arrives.
        if (_datasamlinger.ContainsKey(kilde.Id) || _datasamlingerLoading.Contains(kilde.Id))
        {
            return;
        }

        await LoadDatasamlingerAsync(kilde.Id);
    }

    // One gesture at a time, because a pointer has one: the row it went down on is part of what
    // RowPress records. Runa's rows keep their own, over the same rule.
    private readonly RowPress _rowPress = new();

    // No preventDefault, so the row's text still selects — this only records where the pointer was.
    private void RowPressed(KildeSummary kilde, MouseEventArgs pressed) =>
        _rowPress.Pressed(kilde.Id, pressed);

    // On the <tr> rather than on the controls inside it: a press that goes down on the kilde's name
    // and travels across the row is a selection, and the release is where that can be told.
    private void RowReleased(KildeSummary kilde, MouseEventArgs released) =>
        _rowPress.Released(kilde.Id, released);

    // The row opens nothing the toggle does not — Kelda draws no toggle where there is nothing to
    // open — and a selection is not a press: which gestures those are is RowPress's to say, and the
    // chevron and the name in the row ask it the same way. (Fhi.Metadata-l9l2n.55)
    private Task ToggleDatasamlingerFromRowAsync(KildeSummary kilde, MouseEventArgs released) =>
        !CanExpand(kilde) || _rowPress.WasSelection(kilde.Id, released)
            ? Task.CompletedTask
            : ToggleDatasamlingerAsync(kilde);

    private async Task LoadDatasamlingerAsync(Guid id)
    {
        var generation = _datasamlingerGeneration[id] =
            _datasamlingerGeneration.GetValueOrDefault(id) + 1;

        _datasamlingerError.Remove(id);
        _datasamlingerLoading.Add(id);

        try
        {
            var detail = await Client.GetKildeAsync(id);

            if (_datasamlingerGeneration[id] != generation)
            {
                return;
            }

            _datasamlinger[id] = detail;

            // Null is the answer for a kilde the catalogue does not publish, which is not a fault —
            // the same reading the drilldown gives it.
            if (detail is null)
            {
                _datasamlingerError[id] = T.KildeMissing;
            }
        }
        catch (Exception ex)
        {
            // The branch below folds the two failures because everything but the sentence is the
            // same; the level is the one thing that is not. A 429 is the catalogue up and the
            // reader asking too often, and reading that as Error is what wasted the incident.
            if (ex is MuninExplorerRateLimitedException)
            {
                Log?.LogWarning(ex, "the rate limiter refused the datasamlinger of kilde {KildeId}", id);
            }
            else
            {
                Log?.LogError(ex, "could not load the datasamlinger of kilde {KildeId}", id);
            }

            // One branch for both failures so the stale guard is written once: a fetch the reader
            // has already collapsed must not paint its answer, of either kind, into a row that is
            // now closed or holding a different kilde.
            if (_datasamlingerGeneration[id] != generation)
            {
                return;
            }

            _datasamlingerError[id] = ex is MuninExplorerRateLimitedException
                ? T.RateLimitError
                : T.KildeError;
        }
        finally
        {
            if (_datasamlingerGeneration[id] == generation)
            {
                _datasamlingerLoading.Remove(id);
            }
        }
    }

    // One group per run of datasamlinger, in the rank KildeView draws them (Fhi.Metadata-fuzw0), at
    // every depth — flat would lose which belong to a delkilde (Fhi.Metadata-wgpeo). A run resumed
    // after a delkilde's groups is headed again by its parent, so it is not read as the delkilde's.
    private IReadOnlyList<(string? Heading, string? HeadingEn, string? Code, int Depth, IReadOnlyList<KildeDatasamling> Rows)> DatasamlingGroups(Guid id)
    {
        if (!_datasamlinger.TryGetValue(id, out var detail) || detail is null)
        {
            return [];
        }

        var groups = new List<(string? Heading, string? HeadingEn, string? Code, int Depth, IReadOnlyList<KildeDatasamling> Rows)>();

        // The kilde's own run opens the panel under the panel's heading; one resumed later is
        // headed at that same level, one above its delkilder.
        Collect(KildeChildren.Of(detail), detail.PreferredTerm, detail.PreferredTermEn, detail.Code, -1, groups);

        return groups;
    }

    private static void Collect(
        IReadOnlyList<KildeChild> children,
        string? heading,
        string? headingEn,
        string? code,
        int depth,
        List<(string? Heading, string? HeadingEn, string? Code, int Depth, IReadOnlyList<KildeDatasamling> Rows)> groups)
    {
        List<KildeDatasamling>? run = null;

        foreach (var child in children)
        {
            if (child.Datasamling is { } datasamling)
            {
                if (run is null)
                {
                    run = [];
                    var root = depth < 0 && groups.Count == 0;
                    groups.Add((root ? null : heading, root ? null : headingEn, root ? null : code, depth, run));
                }

                run.Add(datasamling);
            }
            else if (child.Delkilde is { } delkilde)
            {
                var before = groups.Count;
                Collect(KildeChildren.Of(delkilde), delkilde.Name, delkilde.NameEn, delkilde.Code, depth + 1, groups);

                if (groups.Count > before)
                {
                    // A child delkilde's group can come before any of this one's, so its heading
                    // goes in bare there or the outline would skip a level.
                    if (groups[before].Depth != depth + 1)
                    {
                        groups.Insert(before, (delkilde.Name, delkilde.NameEn, delkilde.Code, depth + 1, []));
                    }

                    run = null;
                }
            }
        }
    }

    // Unique per instance so two explorers on one page cannot collide on DOM ids, which would be a
    // WCAG 4.1.1 failure as well as breaking label association.
    private readonly string _instance = Guid.NewGuid().ToString("N")[..8];

    private string TitleId => $"munin-explorer-title-{_instance}";
    private string SearchId => $"munin-explorer-search-{_instance}";
    private string DetailId => $"munin-explorer-detail-{_instance}";
    private string DetailHeadingId => $"munin-explorer-heading-{_instance}";

    private Texts T => Texts.For(Language);

    private string Reader => ReaderLanguage.Of(Language);

    /// <summary>The component's own heading level, clamped into the range that is a heading.</summary>
    private int TitleLevel => Math.Clamp(HeadingLevel, 1, 6);

    /// <summary>
    /// The heading level for the open kilde: one step below the component's own title, so the
    /// outline stays unbroken however deep the host mounted us. Flattens at <c>h6</c> rather than
    /// breaking, for the reason <see cref="VariableSearch.HeadingLevel"/> spells out.
    /// </summary>
    private int KildeLevel => Math.Clamp(TitleLevel + 1, 1, 6);

    private string DetailBusy => _detailLoading ? "true" : "false";

    /// <summary>
    /// The kilder both the search and the facets leave, sorted after both so a sort orders every
    /// survivor, with no pager taking a subset first. The search is a substring of name, code or
    /// short name, as Kelda's, and ordinal: a circuit runs in the host's culture, not the reader's.
    /// </summary>
    private IReadOnlyList<KildeSummary> Visible
    {
        get
        {
            var searched = Searched(SearchText);

            return Sorted(
                _chosen.Values.All(values => values.Count == 0)
                    ? searched
                    : [.. searched.Where(kilde => MatchesFacets(kilde))],
                _order,
                _direction);
        }
    }

    /// <summary>The kilder the search leaves, before the facets have had their turn.</summary>
    /// <remarks>
    /// Takes <see cref="SearchText"/> rather than trimming <c>_search</c> itself, so a field of only
    /// spaces is decided to be no search in one place, and two readings cannot disagree.
    /// </remarks>
    private IReadOnlyList<KildeSummary> Searched(string? term) =>
        string.IsNullOrEmpty(term) ? _kilder : [.. _kilder.Where(kilde => Matches(kilde, term))];

    private static bool Matches(KildeSummary kilde, string term) =>
        Contains(kilde.Name, term) || Contains(kilde.Code, term) || Contains(kilde.ShortName, term);

    private static bool Contains(string? value, string term) =>
        value is not null && value.Contains(term, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The live announcement and the table's accessible name, so they cannot drift; it names a chosen
    /// order (the catalogue's own goes unsaid). It counts the list it is handed, not <see cref="Visible"/>,
    /// and shares <see cref="ChosenCount"/> with the empty state, so it cannot disagree with either.
    /// </summary>
    private string Summary(IReadOnlyList<KildeSummary> visible) =>
        T.KildeCount(
            visible.Count,
            _kilder.Count,
            ChosenCount,
            _order == KildeSortOrder.Standard ? null : T.KildeOrderLabel(_order),
            _direction);

    /// <summary>The search text as it is worth reporting back, which is nothing when it is blank.</summary>
    private string? SearchText => string.IsNullOrWhiteSpace(_search) ? null : _search.Trim();

    /// <summary>
    /// Starts the vocabulary first and awaits it last, since it only costs two facets their words.
    /// The renders in between are required: ComponentBase draws only at the first yield and at the
    /// end, so the list and an open kilde would wait up to 100s on it. (Fhi.Metadata-8uwtd)
    /// </summary>
    protected override async Task OnInitializedAsync()
    {
        _search = Search;
        SeedFacetChoices();
        SeedTicks();
        SeedMarks();
        SeedExpanded();
        SeedColumns();
        _selectedId = SelectedKildeId;

        // Only with a kilde. A datasamling opens in place of the kilde it belongs to and the way
        // back out is that kilde, so one named on its own is a view with no way out.
        _selectedDatasamlingId = _selectedId is null ? null : SelectedDatasamlingId;
        _selectedDelkildeId = _selectedId is not null && _selectedDatasamlingId is null
            && Services.GetService<DelkildePageSwitch>()?.On == true ? SelectedDelkildeId : null;
        _order = Order;
        _direction = Direction;

        // Raised here, not in LoadKildeAsync, which waits for the list: the drilldown is drawn at
        // the first yield below, and without this it says aria-busy false, with an empty status
        // line and a heading reporting a finished, empty fetch that has not been made.
        _detailLoading = _selectedId is not null;

        // Started here and awaited at the bottom, so its round trip overlaps the two below. No try
        // around it, unlike the list's call: it catches its own failures, a throw from the client's
        // call rather than its await included.
        var vocabulary = LoadVocabularyAsync();
        var kildeTypes = _kildeTypes.Load(Client, Language, Log) ?? Task.CompletedTask;

        await LoadAsync();

        // After the list, not before: the list is what knows the kilde's name, which is what the
        // open view's region is labelled by while its own fetch is still running. Read before the
        // render below rather than after it, so that render is the one that carries the name.
        var reopened = _selectedId is { } named
            ? _kilder.FirstOrDefault(kilde => kilde.Id == named)
            : null;

        _selectedRow = reopened;

        // The render that puts the list on screen — or, on a deep link, the named drilldown that
        // has replaced it.
        StateHasChanged();

        await FollowAddressAsync();

        // The datasamling instead of the kilde, not beside it: the drill-in draws one view, and the
        // kilde's own payload would be fetched for nothing.
        if (_selectedDatasamlingId is { } datasamling)
        {
            await LoadDatasamlingAsync(datasamling);

            StateHasChanged();
        }
        else if (_selectedDelkildeId is { } delkilde)
        {
            await LoadDelkildeAsync(delkilde);

            StateHasChanged();
        }
        else if (_selectedId is { } id)
        {
            await LoadKildeAsync(id);

            // And the render that puts the kilde on screen. The drilldown draws from the detail
            // record alone, so it owes the vocabulary nothing and must not wait behind it.
            StateHasChanged();
        }

        // Awaited here and not left running: a task nobody awaits would write the vocabulary in
        // after the render that needed it, with nothing to redraw the panel it labels.
        await vocabulary;
        await kildeTypes;

        // The last statement, so ComponentBase's own render draws the same and deleting this
        // breaks no test. Kept because the words depend on the vocabulary arriving, not on this
        // method ending: anything awaited below it would hold them off the panel, unannounced.
        StateHasChanged();
    }

    /// <summary>
    /// The whole list, with no search or kildetype though the endpoint takes both: narrowing is
    /// client-side, and a narrower fetch would count facets over rows the reader cannot get back.
    /// Never await the vocabulary here: a deep-linked kilde would wait on it. (Fhi.Metadata-8uwtd)
    /// </summary>
    private async Task LoadAsync()
    {
        _loading = true;
        _listPause.End();

        try
        {
            _kilder = await Client.GetKilderAsync();
            _error = null;

            foreach (var kilde in _kilder)
            {
                Codes?.Learn(kilde.Id, kilde.Code);
            }
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused the kilde list");

            // Throttled, not down — and the difference is the whole point of saying so: the text
            // below invites the reader to try again, which is what the limiter is counting.
            _error = T.RateLimitError;
            _listPause.Start(ex, Services.GetService<TimeProvider>() ?? TimeProvider.System, InvokeAsync, StateHasChanged);
        }
        catch (Exception ex)
        {
            // The reader is told only that the list is not there and that trying again is worth
            // doing, so the log line is the only place the cause survives. The list is left as it
            // was, which on the first load is empty.
            Log?.LogError(ex, "could not load the kilde list");

            _error = T.KildeListError;
        }
        finally
        {
            _loading = false;
            _loaded = true;
            _listRetryShown |= _error is not null;
        }
    }

    /// <summary>Read the list again after a failure, and then do what the address asked of its rows.</summary>
    private async Task RetryListAsync()
    {
        // aria-disabled stops no click, so the refusal lives here.
        if (!CanRetryList)
        {
            return;
        }

        await LoadAsync();

        if (_selectedRow is null && _selectedId is { } open)
        {
            _selectedRow = _kilder.FirstOrDefault(kilde => kilde.Id == open);
        }

        // The list is here: what the address asked of its rows can take fetches of its own.
        StateHasChanged();
        await FollowAddressAsync();
    }

    private async Task FollowAddressAsync()
    {
        // A list that did not arrive says nothing about its rows, and reading it as empty would take them out of the address.
        if (_error is not null)
        {
            return;
        }

        // A row the address marked or named open opens itself, because a mark the reader cannot see
        // is a selection they cannot undo. Nothing at all without either. (Fhi.Metadata-75yov)
        await OpenSeededRowsAsync();

        // On the obsolete union path, ticks and marks from the address need the union built before
        // the first press, or it would hand over the marks alone. (Fhi.Metadata-75yov)
        await EnsureUnionAsync();
    }

    /// <summary>A later <see cref="Language"/> asks for its own kildetype words; the first is asked above.</summary>
    protected override async Task OnParametersSetAsync()
    {
        if (_kildeTypes.Load(Client, Language, Log) is { } loading)
        {
            await loading;
        }
    }

    /// <summary>The kildetype's word, the same on the facet and in the table's column.</summary>
    private string KildeTypeName(string? value) => _kildeTypes.Name(T, Language, value);

    /// <summary>
    /// The catalogue's words for coded properties, so facets and kilde view agree; a failure costs
    /// labels, not the list. Grouping stops a repeated key emptying it all; blank keys are tidiness.
    /// No token is held, so a timeout is caught as a failure; thread one in and it must escape the catch.
    /// </summary>
    private async Task LoadVocabularyAsync()
    {
        try
        {
            var entries = await Client.GetKildePropertyMetadataAsync();

            _vocabulary = entries
                .Where(entry => !string.IsNullOrWhiteSpace(entry.Key))
                .GroupBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            // Warning rather than Error: the facets fall back to the catalogue's own tokens, so
            // what is lost is labels and not the list. Left as it was, empty on the first load.
            Log?.LogWarning(ex, "could not load the kilde property vocabulary");
        }
    }

    /// <summary>
    /// Deliberately empty: the field's <c>onchange</c> has searched by the time Enter submits. The
    /// form exists for that Enter, and without this handler's <c>preventDefault</c> the browser
    /// would reload the host's whole page.
    /// </summary>
    private static void Submit()
    {
    }

    /// <summary>Empty the search box and put the whole list back.</summary>
    private void ClearSearch()
    {
        // Nothing is fetched — the search was only ever a filter over a list already in hand. The
        // facets are left alone: one control must not undo another. aria-disabled stops no click,
        // so the refusal lives here. (Fhi.Metadata-5ghur)
        if (SearchText is null)
        {
            return;
        }

        _search = null;
    }

    /// <summary>Tell the host the search the list is now narrowed by.</summary>
    private Task SearchCommittedAsync() => RaiseAsync(SearchChanged, SearchText, Log);

    /// <summary>
    /// Move focus off the control about to vanish, then clear: the render removing it must not run
    /// with focus still on it. Nothing is fetched, so the window is smaller than in the variable
    /// explorer, not absent. (Fhi.Metadata-ag4n7)
    /// </summary>
    private async Task ClearSearchAndRefocusAsync()
    {
        if (SearchText is not null)
        {
            await _searchField.FocusAsync();
        }

        var had = SearchText is not null;

        ClearSearch();

        if (had)
        {
            await SearchCommittedAsync();
        }
    }

    // The same question the row asks: the name is the row's most copyable text and this button
    // takes the reader off the list, so a drag that begins and ends inside it must copy the name
    // and stay put. RowPress says which gestures those are.
    private Task SelectFromNameAsync(KildeSummary kilde, MouseEventArgs released) =>
        _rowPress.WasSelection(kilde.Id, released) ? Task.CompletedTask : SelectAsync(kilde);

    /// <summary>Open <paramref name="kilde"/>'s view, in place of the list.</summary>
    private async Task SelectAsync(KildeSummary kilde)
    {
        _selectedId = kilde.Id;
        _selectedRow = kilde;
        _focus = FocusAfterRender.Detail;

        // Before the callback rather than inside LoadKildeAsync after it: an asynchronous host —
        // one writing the URL, say — yields, and ComponentBase draws the open view in that gap.
        // Without this that frame says aria-busy "false" for a fetch that has not been issued.
        _detailLoading = true;

        await RaiseAsync(SelectedKildeIdChanged, _selectedId, Log);

        // _selectedId rather than the captured id — the rule ToggleDetailAsync follows for what the
        // host is told, here for what is fetched: the callback above yields with Back drawn and
        // clickable, and a fetch for a kilde the reader has left would undo the close.
        if (_selectedId == kilde.Id)
        {
            await LoadKildeAsync(kilde.Id);
        }
    }

    /// <summary>Go back to the list.</summary>
    /// <remarks>
    /// The generation is bumped here as well as on opening, so a fetch still in flight for the
    /// kilde being closed cannot write its answer into a component that is showing the list again.
    /// </remarks>
    private async Task CloseAsync()
    {
        _detailGeneration++;
        _focusRowOf = _selectedId;
        _focus = FocusAfterRender.Row;
        _selectedId = null;
        _selectedRow = null;
        _kilde = null;
        _selectedDatasamlingId = null;
        _datasamling = null;
        _selectedDelkildeId = null;
        _delkilde = null;
        _detailError = null;
        _detailLoading = false;

        await RaiseAsync(SelectedKildeIdChanged, null, Log);
    }

    private async Task LoadKildeAsync(Guid id)
    {
        var generation = ++_detailGeneration;

        _kilde = null;
        _detailError = null;
        _detailLoading = true;

        try
        {
            var detail = await Client.GetKildeAsync(id);

            if (generation != _detailGeneration)
            {
                return;
            }

            _kilde = detail;
            Codes?.Learn(id, detail?.Code);

            // Null is the answer for a kilde the catalogue does not publish, which is not a fault —
            // see the remarks on IMuninExplorerClient — so it says so rather than reporting an error
            // the API never had.
            _detailError = detail is null ? T.KildeMissing : null;
        }
        catch (Exception ex)
        {
            // Split the way the sentence below is split, and for the same reason: throttled is not
            // down, and only the log says so to anyone outside the browser.
            if (ex is MuninExplorerRateLimitedException)
            {
                Log?.LogWarning(ex, "the rate limiter refused kilde {KildeId}", id);
            }
            else
            {
                Log?.LogError(ex, "could not load kilde {KildeId}", id);
            }

            // One branch for both failures, so the stale-fetch guard is written once: a fetch the
            // reader has already moved on from must not paint its answer — of either kind — into the
            // panel now showing something else.
            if (generation != _detailGeneration)
            {
                return;
            }

            // Only the sentence differs. A kilde that did not arrive because we asked too often is
            // neither a kilde that is missing nor a catalogue that is down, and the generic text
            // invites the retry the limiter is counting.
            _detailError = ex is MuninExplorerRateLimitedException ? T.RateLimitError : T.KildeError;
        }
        finally
        {
            if (generation == _detailGeneration)
            {
                _detailLoading = false;
            }
        }
    }

    /// <summary>
    /// Fetch the datasamling the drill-in shows in place of its kilde. It shares
    /// <see cref="LoadKildeAsync"/>'s generation counter because both write one view: a fetch the
    /// reader navigated away from must not paint over the one they are waiting for.
    /// </summary>
    private async Task LoadDatasamlingAsync(Guid id)
    {
        var generation = ++_detailGeneration;

        _datasamling = null;
        _detailError = null;
        _detailLoading = true;

        try
        {
            var detail = await Client.GetDatasamlingAsync(id);

            if (generation != _detailGeneration)
            {
                return;
            }

            _datasamling = detail;

            // Null is "the catalogue does not publish this" rather than a fault, exactly as it is
            // for a kilde — see the remarks on IMuninExplorerClient.
            _detailError = detail is null ? T.DatasamlingMissing : null;
        }
        catch (Exception ex)
        {
            if (ex is MuninExplorerRateLimitedException)
            {
                Log?.LogWarning(ex, "the rate limiter refused datasamling {DatasamlingId}", id);
            }
            else
            {
                Log?.LogError(ex, "could not load datasamling {DatasamlingId}", id);
            }

            if (generation != _detailGeneration)
            {
                return;
            }

            _detailError = ex is MuninExplorerRateLimitedException ? T.RateLimitError : T.DatasamlingError;
        }
        finally
        {
            if (generation == _detailGeneration)
            {
                _detailLoading = false;
            }
        }
    }

    /// <summary>The same for a delkilde, whose page takes the drill-in over as a datasamling's does.</summary>
    private async Task LoadDelkildeAsync(Guid id)
    {
        var generation = ++_detailGeneration;

        _delkilde = null;
        _detailError = null;
        _detailLoading = true;

        try
        {
            var detail = await Client.GetDelkildeAsync(id);

            if (generation == _detailGeneration)
            {
                _delkilde = detail;
                _detailError = detail is null ? T.DelkildeMissing : null;

                if (detail is not null)
                {
                    Services.GetService<DelkildePageProbe>()?.Answered();
                }
            }
        }
        catch (Exception ex)
        {
            if (ex is MuninExplorerRateLimitedException)
            {
                Log?.LogWarning(ex, "the rate limiter refused delkilde {DelkildeId}", id);
            }
            else
            {
                Log?.LogError(ex, "could not load delkilde {DelkildeId}", id);
            }

            if (generation == _detailGeneration)
            {
                _detailError = ex is MuninExplorerRateLimitedException ? T.RateLimitError : T.DelkildeError;
            }
        }
        finally
        {
            if (generation == _detailGeneration)
            {
                _detailLoading = false;
            }
        }
    }

    /// <summary>
    /// The one message the open view's status line holds at a time: loading, or why it is empty.
    /// </summary>
    private string? DetailStatus => _detailLoading
        ? (_selectedDatasamlingId is not null ? T.DatasamlingLoading : _selectedDelkildeId is not null ? T.DelkildeLoading : T.KildeLoading)
        : _detailError;

    /// <summary>The address of the open kilde without the datasamling or delkilde, for the way back out of one.</summary>
    /// <remarks>
    /// Null when no href applies, and the drill-in keeps its button back to the list: a control with
    /// nowhere to go is worse than the coarser one.
    /// </remarks>
    private string? KildeHref => (_datasamling?.ParentKildeId ?? _delkilde?.ParentKildeId) is { } id && id != Guid.Empty
        && KildeDetailHref is not null ? KildeDetailHref(id) : DatasamlingHref?.Invoke(null);

    /// <summary>The steps above an open kilde: its list, if <see cref="KilderHref"/> is set.</summary>
    /// <remarks>
    /// Rebuilt per render rather than held: the address moves with the order the reader chose, and a
    /// held one would send them back to the list re-sorted.
    /// </remarks>
    private IReadOnlyList<DetailTrailStep> KildeTrail =>
        KilderHref is { } list ? [new DetailTrailStep(T.KildeTitle, list())] : [];

    /// <summary>The kilde's trail while it loads, named from the list; null once the view draws its own.</summary>
    private IReadOnlyList<DetailTrailStep>? LoadingTrail =>
        !_detailLoading ? null
        : (_selectedDatasamlingId ?? _selectedDelkildeId) is not null ? LoadingChildTrail
        : _kilde is null && _kilder.FirstOrDefault(kilde => kilde.Id == _selectedId) is { } row
            ? DetailTrail.Append(KildeTrail, RowName(row), Reader)
            : null;

    /// <summary>
    /// <see cref="DatasamlingTrail"/>'s steps before the datasamling arrives: its kilde from the list,
    /// and the word «Datasamling» on purpose where its own name will stand; a delkilde's likewise. (Fhi.Metadata-l9l2n.146)
    /// </summary>
    private IReadOnlyList<DetailTrailStep>? LoadingChildTrail =>
        _datasamling is not null || _delkilde is not null ? null
        : DetailTrail.Append(
            LoadingKildeHref is { } kilde && _kilder.FirstOrDefault(row => row.Id == _selectedId) is { } row
                ? [.. KildeTrail, new DetailTrailStep(RowName(row).Text, kilde, CatalogueProperties.Foreign(RowName(row).Norwegian, Reader))]
                : KildeTrail,
            (_selectedDatasamlingId is null ? T.EyebrowDelkilde : T.EyebrowDatasamling, false), Reader);

    /// <summary><see cref="KildeHref"/> with the opened kilde standing in for the payload's parent, so the step keeps its address.</summary>
    private string? LoadingKildeHref => _selectedId is { } id && id != Guid.Empty
        && KildeDetailHref is not null ? KildeDetailHref(id) : DatasamlingHref?.Invoke(null);

    /// <summary>The same, plus the kilde an open datasamling hangs off.</summary>
    /// <remarks>
    /// <c>parentKildeNavn</c> on the payload saves a second request. Picked as DatasamlingView picks
    /// it, which matches the step by its words to tell whether this trail already names the kilde.
    /// </remarks>
    private IReadOnlyList<DetailTrailStep> DatasamlingTrail(DatasamlingDetail datasamling) =>
        TrailToKilde(datasamling.ParentKildeName, datasamling.ParentKildeNameEn);

    private IReadOnlyList<DetailTrailStep> DelkildeTrail(DelkildeDetail delkilde) =>
        [.. TrailToKilde(delkilde.ParentKildeName, delkilde.ParentKildeNameEn),
         .. DelkildeView.PathSteps(delkilde, DelkildeHref, T, Reader)];

    private IReadOnlyList<DetailTrailStep> TrailToKilde(string? kildeName, string? kildeNameEn) =>
        KildeHref is { } kilde
        && ReaderLanguage.Pick(kildeName, kildeNameEn, Reader) is ({ } name, var norwegian)
        && !string.IsNullOrWhiteSpace(name)
            ? [.. KildeTrail, new DetailTrailStep(name, kilde, CatalogueProperties.Foreign(norwegian, Reader))]
            : KildeTrail;

    /// <summary>
    /// Where the open datasamling's own view sends a reader who presses its parent kilde.
    /// </summary>
    /// <remarks>
    /// KildeHref resolves the current payload's parent through the host, falling back to the open
    /// kilde on hosts that only supply DatasamlingHref.
    /// </remarks>
    private Func<Guid, string>? ParentKildeHref =>
        KildeHref is null ? null : _parentKildeHref ??= _ => KildeHref!;

    // Held for the reason below, and reading KildeHref per call rather than closing over it: the
    // address moves with the host's own. The ! covers the handing out, not the holding — a delegate
    // kept past a cleared DatasamlingHref returns null out of a non-nullable return, not a throw.
    private Func<Guid, string>? _parentKildeHref;

    // The held-delegate idiom KildeExplorer.DatasamlingHref explains, one layer down: the tree
    // takes a Guid where the host's route takes a Guid?, and an adapter written in the markup
    // would be a changed parameter on every render.
    private Func<Guid, string>? _nodeHref;

    private Func<Guid, string>? NodeHref =>
        DatasamlingHref is null ? null : _nodeHref ??= id => DatasamlingHref!(id);

    /// <summary>
    /// <c>caption</c> normally, and the warning box when the line is carrying a failure — the same
    /// treatment the variable explorer's panel gives its own status line.
    /// </summary>
    private string DetailStatusClass =>
        !_detailLoading && _detailError is not null ? "infobox infobox--bg-yellow" : "caption";

    /// <summary>The title at the host's level, by hand: Razor cannot compute an element name.</summary>
    /// <remarks>
    /// Sized by Stiler's <c>headline-3</c> rather than by the element, which is the host's choice, so
    /// mounting the explorer a level deeper does not silently shrink its title.
    /// </remarks>
    private RenderFragment Heading => builder =>
    {
        builder.OpenElement(0, $"h{TitleLevel}");
        // Kept for the landmark's name over an open kilde, where the page already reads as the kilde's.
        builder.AddAttribute(1, "class", _selectedId is null ? "headline headline-3" : "headline headline-3 screenreader-only");
        builder.AddAttribute(2, "id", TitleId);
        builder.AddContent(3, T.KildeTitle);
        builder.CloseElement();
    };

    /// <summary>
    /// The name the drill-in can be labelled by before its own view arrives, or null for none.
    /// </summary>
    /// <remarks>
    /// Only a kilde has one, known from the list. A datasamling's or delkilde's name is unknown until its fetch
    /// answers, so that heading follows the status line instead.
    /// </remarks>
    private (string Text, bool Norwegian)? DrilldownName =>
        (_selectedDatasamlingId ?? _selectedDelkildeId) is null && _selectedRow is { } row ? RowName(row) : null;

    /// <summary>
    /// The open view's heading until <see cref="KildeView"/> brings its own: the region is labelled
    /// by this id, so it must exist from the first render. Unnamed, it reuses the status line's
    /// sentence so the two cannot contradict; the last fallback is defensive. (Fhi.Metadata-2fomm.1)
    /// </summary>
    private RenderFragment DrilldownHeading => builder =>
    {
        builder.OpenElement(0, $"h{KildeLevel}");
        builder.AddAttribute(1, "class", "headline headline-s");
        builder.AddAttribute(2, "id", DetailHeadingId);
        builder.AddAttribute(3, "lang",
                             DrilldownName is { } open ? CatalogueProperties.Foreign(open.Norwegian, Reader) : null);
        builder.AddContent(4, DrilldownName?.Text ?? DetailStatus ?? T.KildeLoading);
        builder.CloseElement();
    };

    // Handed to KildeView rather than drawn here, so the headings sit at its blocks' level and the
    // contents nav lists them.
    private IReadOnlyList<DetailNamedSection> OwnSections(KildeDetail kilde)
    {
        List<DetailNamedSection> sections =
        [
            new(DetailSectionIds.Variables, T.HeadingVariables, VariablesBody(kilde)),
        ];

        if (ShowAccessAndPrices)
        {
            sections.Add(new(DetailSectionIds.AccessCriteria, T.HeadingAccessCriteria, Caption(T.BodyAccessCriteria)));
            sections.Add(new(DetailSectionIds.Prices, T.HeadingPrices, Caption(T.BodyPrices)));
        }

        return sections;
    }

    // The count, then the link to the variable explorer for a kilde with variables, in the place the
    // Variabelreferanse sentence takes for one without (Fhi.Metadata-b6eru); the reference after both.
    private RenderFragment VariablesBody(KildeDetail kilde)
    {
        var count = Caption(T.KildeVariableCount(kilde.TotalVariables));
        if (kilde.TotalVariables > 0 && KildeVariablesHref?.Invoke(kilde.Id) is { Length: > 0 } href)
        {
            count = DetailBlocks.Both(count, ExplorerLink(href));
        }

        if (VariableReference.Of(kilde.AdditionalProperties) is not { } address)
        {
            return count;
        }

        return kilde.TotalVariables == 0
            ? VariableReference.Sentence(T.VariablesDescribedHere, address)
            : DetailBlocks.Both(count, VariableReference.Sentence(T.VariablesAlsoDescribedHere, address));
    }

    private RenderFragment ExplorerLink(string href) => builder =>
    {
        builder.OpenElement(0, "p");
        builder.OpenElement(1, "a");
        builder.AddAttribute(2, "href", href);
        builder.AddContent(3, T.VariablesInExplorer);
        builder.OpenElement(4, "span");
        builder.AddAttribute(5, "aria-hidden", "true");
        builder.AddContent(6, " →");
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseElement();
    };

    // A classless <p> picks no size at all, so on a host carrying Stiler and nothing else it would
    // land at the browser's own paragraph size.
    private static RenderFragment Caption(string text) => builder =>
    {
        builder.OpenElement(0, "p");
        builder.AddAttribute(1, "class", "caption");
        builder.AddContent(2, text);
        builder.CloseElement();
    };

    /// <summary>
    /// The catalogue's language for a value that is the catalogue's, and none for one this package
    /// supplied: a <c>lang</c> the text is not in switches a screen reader's voice (WCAG 3.1.2).
    /// </summary>
    private string? CatalogueLang(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : CatalogueProperties.Foreign("no", Reader);

    /// <summary>A cell's value, with the package's own words for one the catalogue left empty.</summary>
    private string Value(string? value) => string.IsNullOrWhiteSpace(value) ? T.NotSpecified : value;

    /// <summary>The classes for a cell holding a count, marked when the count is nought.</summary>
    /// <remarks>
    /// A nought delkilde count is a measurement and keeps its digit, dimmed; Variabler and Datasamlinger
    /// draw «–» for none in Munin and wear the same dimmed class (Fhi.Metadata-bzqtu).
    /// </remarks>
    private static CountCell CountClass(int count) =>
        new(count == 0 ? DimmedCountClass : "munin-explorer-kilder__count");

    // One dimmed look worn on purpose by a nought count and by the unmeasured share cell alike, so
    // editing it restyles both.
    private const string DimmedCountClass = "munin-explorer-kilder__count munin-explorer-kilder__count--zero";

    /// <summary>A count cell's classes.</summary>
    private readonly record struct CountCell(string Class);

    /// <summary>The founding year as the import file states it, verbatim.</summary>
    /// <remarks>
    /// Not <see cref="KildeSummary.Created"/>. Unformatted: a formatter would hide a source fault
    /// such as "2916". A misspelt key reads "Ikke oppgitt" silently; <c>Testdata/kilder.json</c> pins it.
    /// </remarks>
    private static string? Established(KildeSummary kilde) => Property(kilde, "Opprettet");

    /// <summary>Invoke a host callback without letting the host's own exception out.</summary>
    /// <remarks>
    /// Static SSR needs a navigating handler's <see cref="NavigationException"/>; anything else would
    /// tear down the CMS page's circuit. The logger is passed, not read off <c>Log</c>, to stay static.
    /// </remarks>
    private static async Task RaiseAsync<TValue>(EventCallback<TValue> callback, TValue value, ILogger? log)
    {
        if (!callback.HasDelegate)
        {
            return;
        }

        try
        {
            await callback.InvokeAsync(value);
        }
        catch (NavigationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Nothing is said to the reader: what broke is the host's own URL handling, so the log
            // line is the whole of what this failure leaves behind.
            log?.LogError(ex, "a host callback threw");
        }
    }
}
