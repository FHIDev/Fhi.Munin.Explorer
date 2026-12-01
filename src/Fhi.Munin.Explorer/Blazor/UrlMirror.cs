using System.Text;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Parsing;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// The address bar, for a component that owns some of the query string and none of the rest.
/// </summary>
/// <remarks>
/// <c>history.replaceState</c> and <c>pushState</c> are browser built-ins reached through <see cref="IJSRuntime"/>, as
/// <see cref="BrowserDownload"/> reaches <c>Blob</c> — not an export of the package's own module,
/// so the address bar follows the view whether or not a host serves that file.
/// </remarks>
internal sealed class UrlMirror
{
    private readonly IJSRuntime _js;
    private readonly string _path;
    private readonly string _carried;
    private readonly string? _fragment;
    private readonly string _arrived;
    private readonly string _query;
    private readonly List<(string Name, string Value)> _owned = [];
    private string? _mirrored;
    private string? _fragmentOwner;
    private bool _fragmentSpent;

    // The circuit's own address is where both halves are readable at once, and it is already
    // absolute: PathBase is in it, where NavigationManager.Uri's path alone is relative to the
    // mount point and would send a reader behind a reverse proxy out of the application.
    public UrlMirror(NavigationManager navigation, IJSRuntime js, Func<string, bool> owns)
        : this(new Uri(navigation.Uri), js, owns)
    {
    }

    // owns: whether a decoded parameter name is the component's to read and rewrite. Everything
    // else is carried through untouched, which is the difference between this and a component that
    // rewrites the whole query.
    public UrlMirror(Uri address, IJSRuntime js, Func<string, bool> owns)
    {
        _js = js;
        _path = LocalPath(address);

        // Kept with its '#', and null for "#" alone: an empty fragment names no section, and writing
        // one back would put a bare hash in the address bar for nothing.
        _fragment = address.Fragment is { Length: > 1 } fragment ? fragment : null;
        _query = address.Query;
        _arrived = _path + address.Query + _fragment;

        var carried = new StringBuilder();

        foreach (var (raw, name, value) in QueryPairs.Split(address.Query, MaxPairs))
        {
            if (owns(name))
            {
                _owned.Add((name, value ?? ""));
            }
            else
            {
                // Re-emitted exactly as it arrived, escaping and all: re-encoding somebody else's
                // parameter is a way to change it.
                carried.Append(carried.Length == 0 ? "" : "&").Append(raw);
            }
        }

        _carried = carried.ToString();
    }

    /// <summary>Records the address this mirror was built from as already shown, so MirrorAsync skips writing it back.</summary>
    /// <remarks>
    /// For a remount after Back or Forward, whose late write would overwrite an entry a quick Forward reached
    /// (Fhi.Metadata-l9l2n.124). Matched on the folded spelling; an address the mirror spells otherwise is still written.
    /// </remarks>
    public void Arrived() => _mirrored = _arrived;

    /// <summary>As <see cref="Arrived()"/>, for the address with <paramref name="dropped"/> left out: the state no longer carries it.</summary>
    /// <remarks>Read through the same split as the constructor, so empty pairs and those past MaxPairs are left out too.</remarks>
    public void Arrived(string dropped)
    {
        var kept = string.Join('&', QueryPairs.Split(_query, MaxPairs)
            .Where(pair => !string.Equals(pair.Name, dropped, StringComparison.OrdinalIgnoreCase))
            .Select(pair => pair.Raw));

        _mirrored = _path + (kept.Length == 0 ? "" : "?" + kept) + _fragment;
    }

    /// <summary>Whether <paramref name="address"/> is this page, so a caller can tell it from another one.</summary>
    public bool IsSamePage(Uri address) => string.Equals(LocalPath(address), _path, StringComparison.Ordinal);

    // A path starting // makes every link and address-bar write built from it point at another host.
    // Uri has already turned a /\ into //, so slashes are all there is to fold.
    private static string LocalPath(Uri address) => "/" + address.AbsolutePath.TrimStart('/');

    /// <summary>The address's path and query as a link on this host, for a view a host mounts without a mirror.</summary>
    internal static string LocalPathAndQuery(Uri address) => LocalPath(address) + address.Query;

    /// <summary>The owned part of the incoming query, for the component's own parser to read.</summary>
    public string Owned =>
        string.Join('&', _owned.Select(pair => Uri.EscapeDataString(pair.Name) + "=" + Uri.EscapeDataString(pair.Value)));

    /// <summary>
    /// The first value the incoming query gave <paramref name="name"/>, decoded — and null when it
    /// gave none. An empty value is null too: <c>?kilde=</c> names a kilde no better than nothing.
    /// </summary>
    public string? Value(string name) =>
        _owned.Find(pair => string.Equals(pair.Name, name, StringComparison.OrdinalIgnoreCase)).Value is { Length: > 0 } value
            ? value
            : null;

    /// <summary>
    /// Every value the incoming query gave <paramref name="name"/>, decoded and in order, empty ones
    /// included — so a repeated key reads whole, and <c>?columns=</c> is told apart from no key.
    /// </summary>
    /// <remarks>
    /// At most <see cref="MaxValuesPerKey"/> of them: the query is untrusted input, and what is read
    /// here is held for the circuit's life and written back into every link.
    /// </remarks>
    public IReadOnlyList<string> Values(string name) =>
        [.. _owned.Where(pair => string.Equals(pair.Name, name, StringComparison.OrdinalIgnoreCase))
                  .Select(pair => pair.Value)
                  .Take(MaxValuesPerKey)];

    /// <summary>The most values <see cref="Values"/> reads for one key; above any kilde catalogue.</summary>
    public const int MaxValuesPerKey = 500;

    /// <summary>
    /// How many pairs of the incoming query are read at all, owned or carried; the rest are dropped.
    /// The same bound as <see cref="VariableFilter.MaxParameters"/>, so the mirror never truncates
    /// a query the filter would have read whole.
    /// </summary>
    public const int MaxPairs = VariableFilter.MaxParameters;

    /// <summary>
    /// This page's address carrying <paramref name="query"/> as the owned keys, for an
    /// <c>&lt;a href&gt;</c> the browser resolves on its own.
    /// </summary>
    /// <param name="query">The owned keys as a query string with no leading <c>?</c>.</param>
    /// <remarks>
    /// <para>
    /// Absolute-path rather than relative for <see cref="MirrorAsync"/>'s reason, which a link has
    /// too: a bare <c>?x=1</c> resolves against the document's <c>&lt;base href&gt;</c> and lands
    /// wherever that points rather than back on this page.
    /// </para>
    /// <para>
    /// <b>The argument and the incoming address are the whole of it</b> — nothing here reads what
    /// <see cref="MirrorAsync"/> last wrote. So a caller may build a link from the state it is
    /// about to mirror, during the render that introduces it, and get the address the mirror will
    /// write rather than the one before it. <see cref="DetailToc"/>'s cascade depends on that
    /// ordering: it renders before <c>OnAfterRenderAsync</c> runs.
    /// </para>
    /// <para>
    /// <b>Never a fragment</b>, whatever the incoming address carried — <see cref="MirrorAsync"/> is
    /// the only thing that writes one. A drill-in link is a way out of the view on screen, so an id
    /// naming one of its sections would name nothing in the view the link opens.
    /// </para>
    /// </remarks>
    public string Address(string query)
    {
        var whole = Join(_carried, query);

        return whole.Length == 0 ? _path : _path + "?" + whole;
    }

    /// <summary>
    /// Puts <paramref name="query"/> in the address bar beside what the component does not own, and
    /// behind the section the incoming address named while that is still the view on screen.
    /// </summary>
    /// <param name="query">The owned keys as a query string with no leading <c>?</c>.</param>
    /// <param name="push">A new history entry, for a kilde or variable opened from the list (Fhi.Metadata-l9l2n.124).</param>
    /// <param name="openedFromList">The entry is such a detail; a replace keeps its <see cref="OpenedFromList"/> mark.</param>
    public async ValueTask MirrorAsync(string query, bool push = false, bool openedFromList = false)
    {
        var fragment = TakeFragment(query);
        var url = Address(query) + fragment;

        // Without this, every render would call into JS to write the URL it is already showing.
        if (url == _mirrored)
        {
            return;
        }

        // Replaced by default: opening and closing filters would otherwise fill the history with
        // steps the reader has to walk back through one at a time instead of leaving the site.
        var state = push || openedFromList ? new { userState = OpenedFromList } : null;

        await _js.InvokeVoidAsync(push ? "history.pushState" : "history.replaceState", state, "", url).ConfigureAwait(false);

        // After the call, not before: a write the browser refused must not read as one it has.
        _mirrored = url;
    }

    /// <summary>
    /// What a pushed entry carries, read back as <see cref="LocationChangedEventArgs.HistoryEntryState"/>
    /// on Back or Forward: Blazor reports those as intercepted, so this is what tells them from a link.
    /// </summary>
    public const string OpenedFromList = "Fhi.Munin.Explorer:opened-from-list";

    /// <summary>One step back in the browser's history, onto the entry that shows <paramref name="query"/>.</summary>
    /// <remarks>Recorded as written, so a render before the browser arrives does not replace the entry it is leaving.</remarks>
    public async ValueTask BackAsync(string query)
    {
        await _js.InvokeVoidAsync("history.back").ConfigureAwait(false);

        _mirrored = Address(query);
    }

    /// <summary>
    /// The incoming address's fragment while <paramref name="query"/> is still the state it arrived
    /// with, and nothing once it is not — spent for good at the first different one.
    /// </summary>
    /// <remarks>
    /// A reader who jumped to a section has it in the address bar already, and this is what keeps a
    /// rewrite from taking it back. The owner is the first query mirrored rather than the incoming
    /// one because those are the same state, said by the component rather than by the URL.
    /// </remarks>
    private string TakeFragment(string query)
    {
        if (_fragment is null || _fragmentSpent)
        {
            return "";
        }

        _fragmentOwner ??= query;

        if (string.Equals(_fragmentOwner, query, StringComparison.Ordinal))
        {
            return _fragment;
        }

        // The section belongs to the view being left, so its id names nothing in the one arriving.
        _fragmentSpent = true;

        return "";
    }

    /// <summary>
    /// The same view said another way (a kilde's id rewritten to its code): the incoming fragment still belongs to it.
    /// </summary>
    public void Reown(string from, string to)
    {
        if (!_fragmentSpent && string.Equals(_fragmentOwner, from, StringComparison.Ordinal))
        {
            _fragmentOwner = to;
        }
    }

    private static string Join(string left, string right) =>
        left.Length == 0 ? right : right.Length == 0 ? left : left + "&" + right;
}
