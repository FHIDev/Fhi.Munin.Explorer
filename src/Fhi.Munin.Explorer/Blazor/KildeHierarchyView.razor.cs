using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Logging;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

/// <remarks>
/// Loads the hierarchy separately from source metadata. Register IMuninExplorerClient through
/// AddMuninExplorer before mounting. Branches use native disclosures: Tab visits summaries,
/// Enter or Space opens them, and nested lists convey ancestry without ARIA tree keyboard rules.
/// Changing KildeId cancels the previous request and resets all disclosures.
/// </remarks>
public sealed partial class KildeHierarchyView : ComponentBase, IDisposable
{
    [Inject] private IMuninExplorerClient Client { get; set; } = default!;

    [Inject] private IServiceProvider Services { get; set; } = default!;

    private ILogger? _log;

    /// <summary>The host's logger, or none — see <see cref="ExplorerLog"/>.</summary>
    private ILogger? Log => _log ??= ExplorerLog.For<KildeHierarchyView>(Services);

    [Parameter, EditorRequired] public Guid KildeId { get; set; }

    /// <inheritdoc cref="VariableSearch.Language"/>
    [Parameter] public string? Language { get; set; }

    /// <summary>
    /// Whether the tree draws a node icon for each name — a folder on a delkilde and one
    /// glyph per datakategori on a datasamling. On by default; a variabelgruppe has no icon either
    /// way. <b>The variable counts are not affected</b>: turning this off removes the glyphs and
    /// the words that stand in for them, and nothing else.
    /// </summary>
    /// <remarks>
    /// The package draws the shapes but decides nothing about their size or colour. Each glyph is
    /// an inline <c>&lt;svg&gt;</c> at <c>1em</c> in <c>currentColor</c>, wearing
    /// <c>munin-explorer-hierarchy__icon</c> and a <c>data-node-icon</c> naming its datakategori.
    /// The slot is written before the name; where it <i>draws</i> is the stylesheet's, and
    /// helsedata's puts the hierarchy's after the name and count and the facet panel's before.
    /// helsedata's stylesheet colours no datakategori, deliberately: shape and the spoken words tell
    /// them apart, and only the delkilde folder is muted.
    /// <para>
    /// A way of drawing the tree rather than something the reader is looking at, so like
    /// <see cref="VariableSearch.LevelLines"/> it is read once at mount and the package remembers
    /// no choice of its own: this one is not among what it keeps in the reader's browser (the README's «What the
    /// package keeps in the reader's browser»), and what is remembered about a reader is the host's policy to set.
    /// </para>
    /// </remarks>
    [Parameter] public bool ShowNodeIcons { get; set; } = true;

    /// <summary>
    /// Where a datasamling's own page lives, given its id — or null, which is the default and draws
    /// no link at all. The link is a plain <c>&lt;a href&gt;</c>, so whatever this returns has to be
    /// an address the browser can open on its own: middle-click and Ctrl+click are part of what a
    /// link is, and nothing here intercepts the press.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A delegate, so it can only be set by a parent component: a host mounting this type as an
    /// interactive root passes parameters as JSON and cannot serialise one. <see cref="KildeSearch"/>
    /// is what sets it, from the address <see cref="KildeExplorer"/> owns, for the same reason
    /// <c>VariableExplorerPath</c> is a path rather than a callback — only the host knows where its
    /// explorer is mounted.
    /// </para>
    /// <para>
    /// <b>It does not touch the disclosure.</b> The link is drawn in the node's own list item,
    /// after the <c>&lt;details&gt;</c> rather than inside its <c>&lt;summary&gt;</c>, so the
    /// summary keeps its one job: Enter and Space on a branch still expand and collapse it, and
    /// the link is a separate tab stop that navigates. Inside the summary it would be nested
    /// interactive content — part of the summary's accessible name, and a press that toggles the
    /// node as well as following the link, since Blink's disclosure exempts only form controls.
    /// </para>
    /// <para>
    /// That placement is a host stylesheet's to finish. Undrawn, the link sits on its own line
    /// under the node it belongs to, and under that node's children while the branch is open;
    /// putting it back on the summary's own line is a rule on the <c>&lt;li&gt;</c>, which both
    /// sample stylesheets show.
    /// </para>
    /// </remarks>
    [Parameter] public Func<Guid, string>? DatasamlingHref { get; set; }

    /// <summary>Where a delkilde's own page lives, given its id, on <see cref="DatasamlingHref"/>'s terms.</summary>
    /// <remarks>No link without <c>MuninExplorer:Features:DelkildePage</c>, or when Munin answers no delkilde page here.</remarks>
    [Parameter] public Func<Guid, string>? DelkildeHref { get; set; }

    private Texts T => Texts.For(Language);
    private Guid? _requestedId;
    private CancellationTokenSource? _request;
    private IReadOnlyList<KildeHierarchyNode> _nodes = [];
    private bool _delkildePages;
    private bool _loading;
    private bool _failed;
    private bool _rateLimited;
    private bool _retryShown;
    private readonly ThrottlePause _pause = new();
    private bool CanRetry => (_failed || _rateLimited) && !_loading && !_pause.On;
    private bool _disposed;
    private readonly CancellationTokenSource _lifetime = new();

    private string Status => _loading ? T.HierarchyLoading
        : _rateLimited ? T.RateLimitError
        : _failed ? T.HierarchyError
        : _nodes.Count == 0 ? T.HierarchyEmpty : _retryShown ? T.HierarchyLoaded : "";

    protected override Task OnParametersSetAsync()
    {
        if (_requestedId == KildeId)
        {
            return _askDue && DelkildeHref is not null ? AskForDelkildePagesAsync() : Task.CompletedTask;
        }

        _requestedId = KildeId;
        _failed = false;
        _rateLimited = false;
        _retryShown = false;
        return LoadAsync();
    }

    private Task RetryAsync() => CanRetry ? LoadAsync() : Task.CompletedTask;

    private async Task LoadAsync()
    {
        _request?.Cancel();
        using var request = new CancellationTokenSource();
        _request = request;
        _nodes = [];
        _delkildePages = false;
        _askDue = false;
        _asked++;
        _pause.End();
        _loading = true;

        try
        {
            // With the force-published ones, so the page shows every datasamling the kilde list counts. (Fhi.Metadata-l9l2n.277)
            var hierarchy = await Client.GetKildeHierarchyAsync(KildeId, includeForcePublished: true, request.Token);
            if (_disposed || request.IsCancellationRequested)
            {
                return;
            }

            _rateLimited = false;
            _failed = hierarchy is null || hierarchy.KildeId != KildeId;
            _nodes = _failed ? [] : KildeHierarchyNode.From(hierarchy!);
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            // Inside the guard, not above it. This is the one place in the package that cancels its
            // own calls — on every new KildeId and again on dispose — and a superseded call comes
            // back here as a TaskCanceledException that nothing failed and nobody should read about.
            if (!_disposed && !request.IsCancellationRequested)
            {
                Log?.LogWarning(
                    ex, "the rate limiter refused the hierarchy of kilde {KildeId}", KildeId);

                _rateLimited = true;
                _failed = false;
                _pause.Start(ex, Services.GetService<TimeProvider>() ?? TimeProvider.System, InvokeAsync, StateHasChanged);
            }
        }
        catch (Exception ex)
        {
            // The same guard, and for the same reason: the client's 30-second timeout is a
            // TaskCanceledException worth logging, and this component's own Cancel is not, so the
            // question asked is who cancelled rather than which type arrived.
            if (!_disposed && !request.IsCancellationRequested)
            {
                Log?.LogError(ex, "could not load the hierarchy of kilde {KildeId}", KildeId);

                _rateLimited = false;
                _failed = true;
            }
        }
        finally
        {
            if (ReferenceEquals(_request, request))
            {
                _request = null;
                _loading = false;
                _retryShown |= _failed || _rateLimited;
            }
        }

        if (!_disposed && !request.IsCancellationRequested)
        {
            await AskForDelkildePagesAsync();
        }
    }

    // Moves when a tree starts loading and with each ask, so an answer for a tree no longer shown is dropped.
    private int _asked;

    // The tree was drawn before the host gave it somewhere to link to.
    private bool _askDue;

    // After the tree is drawn, not before: the links are an extra, and a failed ask must not cost the reader the tree.
    private async Task AskForDelkildePagesAsync()
    {
        var ask = ++_asked;
        _askDue = DelkildeHref is null;
        if (_askDue || Services.GetService<DelkildePageSwitch>()?.On != true
            || FirstDelkilde(_nodes) is not { } first)
        {
            return;
        }

        StateHasChanged();
        var kilde = KildeId;

        try
        {
            var served = await (Services.GetService<DelkildePageProbe>() ?? new DelkildePageProbe())
                .ServedAsync(Client, kilde, first, _lifetime.Token);

            if (!_disposed && ask == _asked)
            {
                _delkildePages = served;
            }
        }
        catch (Exception ex)
        {
            if (!_disposed)
            {
                Log?.LogWarning(ex, "could not tell whether kilde {KildeId} has delkilde pages, so none is linked", kilde);
            }
        }
    }

    private static Guid? FirstDelkilde(IReadOnlyList<KildeHierarchyNode> nodes) =>
        nodes.Select(node => node.DelkildeId ?? FirstDelkilde(node.Children)).FirstOrDefault(id => id is not null);

    /// <summary>One level of the tree, shared with <see cref="DelkildeView"/>.</summary>
    internal static RenderFragment Nodes(
        IReadOnlyList<KildeHierarchyNode> nodes, Texts texts, string reader, bool showIcons,
        Func<Guid, string>? datasamlingHref, Func<Guid, string>? delkildeHref) => builder =>
    {
        builder.OpenElement(0, "ul");
        builder.AddAttribute(1, "class", "munin-explorer-hierarchy__nodes");
        // Explicit semantics survive hosts removing list markers in Safari/VoiceOver.
        builder.AddAttribute(2, "role", "list");
        foreach (var node in nodes)
        {
            builder.OpenElement(3, "li");
            builder.SetKey(node.Key);
            if (node.Children.Count > 0)
            {
                // Native details owns expansion and focus locally, including on legacy Server hosts.
                builder.OpenElement(4, "details");
                builder.AddAttribute(5, "class", "munin-explorer-hierarchy__branch");
                builder.OpenElement(6, "summary");
                builder.AddContent(7, Label(node, texts, reader, showIcons));
                builder.CloseElement();
                builder.AddContent(8, Nodes(node.Children, texts, reader, showIcons, datasamlingHref, delkildeHref));
                builder.CloseElement();
            }
            else
            {
                builder.OpenElement(9, "span");
                builder.AddAttribute(10, "class", "munin-explorer-hierarchy__leaf");
                builder.AddContent(11, Label(node, texts, reader, showIcons));
                builder.CloseElement();
            }

            // Beside the disclosure and never inside its <summary>: a link there is nested
            // interactive content, it joins the summary's accessible name, and Blink exempts only
            // form controls — so a Ctrl+click would open a tab AND toggle the node underneath it.
            var open = node.DatasamlingId is { } datasamling ? (datasamlingHref?.Invoke(datasamling), texts.OpenDatasamlingNamed)
                : node.DelkildeId is { } delkilde ? (delkildeHref?.Invoke(delkilde), texts.OpenDelkildeNamed)
                : ((string?)null, texts.OpenDatasamlingNamed);
            if (open is ({ } href, var openNamed))
            {
                builder.OpenElement(12, "a");
                builder.AddAttribute(13, "class", "munin-explorer-hierarchy__open");
                builder.AddAttribute(14, "href", href);
                // A link list full of "Åpne" names nothing; the name opens with the visible word,
                // which is what WCAG 2.5.3 asks, and goes on to say which one.
                builder.AddAttribute(15, "aria-label", openNamed(Named(node, texts, reader).Text));
                builder.AddContent(16, texts.OpenDatasamling);
                builder.CloseElement();
            }

            builder.CloseElement();
        }
        builder.CloseElement();
    };

    private static CatalogueName Named(KildeHierarchyNode node, Texts texts, string reader) =>
        texts.NamedFor(node.Name, node.NameEn, null, reader);

    private static RenderFragment Label(KildeHierarchyNode node, Texts texts, string reader, bool showIcons) => builder =>
    {
        // NodeIcons.Write opens this fragment with sequence numbers of its own, so everything below
        // starts past them: the renderer diffs a fragment against one increasing sequence.
        var icons = showIcons ? NodeIcons.For(node) : NodeIcons.None;
        NodeIcons.Write(builder, icons, NodeIconClasses.Hierarchy);

        var named = Named(node, texts, reader);
        // One element round the name and the words, so they wrap as one text and take no width of their own on a phone.
        var noVariables = node is { Kind: KildeNodeKind.Datasamling, Count: 0 };
        if (noVariables)
        {
            builder.OpenElement(20, "span");
        }

        builder.OpenElement(21, "span");
        builder.AddAttribute(22, "lang", named.Lang(reader));
        builder.AddContent(23, named.Text);
        builder.CloseElement();

        if (noVariables)
        {
            builder.AddContent(24, $" ({texts.NoVariablesToShow})");
            builder.CloseElement();
        }

        // The glyphs are aria-hidden, so these words are the only place the tree says which
        // datakategori a datasamling carries. After the name rather than before it: a row is found
        // by its name, and a category read first delays the word the reader is listening for.
        builder.AddContent(25, (RenderFragment)(nested => NodeIcons.WriteSpoken(nested, icons, texts)));

        if (node.Count > 0)
        {
            builder.AddContent(26, " ");
            builder.OpenElement(27, "span");
            builder.AddAttribute(28, "class", "munin-explorer-hierarchy__count");
            builder.AddContent(29, node.Count);
            builder.OpenElement(30, "span");
            builder.AddAttribute(31, "class", "screenreader-only");
            builder.AddContent(32, $" {texts.VariableCountSuffix}");
            builder.CloseElement();
            builder.CloseElement();
        }
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _pause.Dispose();
        _lifetime.Cancel();
        _lifetime.Dispose();
        _request?.Cancel();
        _request?.Dispose();
        _request = null;
    }
}
