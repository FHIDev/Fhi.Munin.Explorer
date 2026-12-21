using System.Text.Json;
using Fhi.Munin.Explorer.State;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// The package's one JavaScript module, at most one per component and disposed with it.
/// </summary>
/// <remarks>
/// Nothing rendered depends on it, and a refused import answers "not there" rather than throwing:
/// an unhandled rejection on a legacy Blazor Server circuit takes the circuit down, which costs the
/// reader the page (Fhi.Metadata-35w0p.14). The module is optional on those terms, and so is every
/// export where the module is absent. A <see cref="JSException"/> from an export that IS there
/// means something else — a defect inside the module — and each export below says whether it
/// answers for one or leaves it to its caller.
/// </remarks>
internal sealed class ExplorerInterop : IAsyncDisposable
{
    /// <summary>The module's file name, as it sits in the RCL's <c>wwwroot</c>.</summary>
    internal const string ModuleFile = "explorer-interop.js";

    // Off the assembly rather than written down: the segment the SDK publishes these assets under
    // is the assembly's own name, so a literal here would survive a project rename as a 404.
    // The version query gives each release its own URL, so a CDN cannot keep serving the last one (Fhi.Metadata-nbxzs).
    internal static string ModulePath { get; } =
        $"./_content/{typeof(ExplorerInterop).Assembly.GetName().Name}/{ModuleFile}?v={Uri.EscapeDataString(ExplorerVersion.Current)}";


    private readonly IJSRuntime _js;

    // The import's continuation resumes off the renderer's synchronization context and a disposal
    // runs on the dispatcher, so the two reach these at once: exactly one may keep the module.
    private readonly Lock _gate = new();

    private IJSObjectReference? _module;
    private bool _disposed;

    // A failed import (a 404, a Content-Security-Policy, a failed fetch: the browser reports them alike). Imports in
    // flight together count one refusal between them, so overlapping renders do not use the allowance up at once.
    private int _refusals;
    private int _importsInFlight;
    private bool _flightRefused;

    /// <summary>How often the module may be refused before it is not asked for again: one failed fetch is no answer for good.</summary>
    internal const int RefusalsBeforeGivingUp = 3;

    internal ExplorerInterop(IJSRuntime js)
    {
        ArgumentNullException.ThrowIfNull(js);

        _js = js;
    }

    /// <summary>
    /// Whether the module is there — and so, once it has one, whether an export can be called.
    /// </summary>
    internal bool IsLoaded => _module is not null;

    /// <summary>Whether the import was refused <see cref="RefusalsBeforeGivingUp"/> times with no module kept, after which this interop does not ask again.</summary>
    internal bool IsRefused
    {
        get
        {
            lock (_gate)
            {
                return _module is null && _refusals >= RefusalsBeforeGivingUp;
            }
        }
    }

    /// <summary>Whether any import was refused (not a reconnect): for an interop that asks once and is thrown away.</summary>
    internal bool WasRefused
    {
        get
        {
            lock (_gate)
            {
                return _refusals > 0;
            }
        }
    }

    /// <summary>Keeps at most one module however often it is asked; call it from <c>OnAfterRenderAsync</c> only.</summary>
    /// <remarks>
    /// Prerender has no JS runtime. A false is "not yet" after a reconnect or a refusal short of
    /// <see cref="RefusalsBeforeGivingUp"/>, so ask again on a later render; after that, asking is free.
    /// </remarks>
    internal async Task<bool> TryLoadAsync(CancellationToken cancellationToken = default)
    {
        if (_module is null && !_disposed && !IsRefused)
        {
            var module = await Fetched(cancellationToken).ConfigureAwait(false);

            // Disposal can land while the import is in flight, and `??=` would assign anyway: the
            // answer would be a live reference on a dead instance that nothing releases again.
            if (!Kept(module))
            {
                await Released(module).ConfigureAwait(false);
            }
        }

        return _module is not null;
    }

    /// <summary>
    /// Shows the sticky fact bar <paramref name="barId"/> while the hero fact row
    /// <paramref name="factsId"/> is off the top of the viewport, and hides it again otherwise.
    /// </summary>
    /// <remarks>
    /// <b>Call it after <see cref="TryLoadAsync"/>, from the same render.</b> Where the module is
    /// not there it does nothing, which is the required behaviour: the bar repeats what is on the
    /// page already. Nothing about the scroll comes back to the server. Calling it again for the
    /// same <paramref name="barId"/> replaces that bar's observer rather than adding a second.
    /// <para>
    /// A <see cref="JSException"/> travels on, unlike <see cref="DisconnectHeroFactsAsync"/>'s: this
    /// one can only be raised by the export itself, which is a defect in the module and not a
    /// browser out of reach, and one nothing reports is a bar that never works with nothing in any
    /// host's log to say so. <b>The caller catches it</b> — see <see cref="DetailPage"/>, which
    /// calls this from a render continuation where an escape would take the circuit down.
    /// </para>
    /// </remarks>
    internal async Task ObserveHeroFactsAsync(string barId, string factsId)
    {
        if (_module is not { } module)
        {
            return;
        }

        await Tolerated(() => module.InvokeVoidAsync("observeHeroFacts", barId, factsId))
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Stops watching for <paramref name="barId"/>, so the observer goes with the component rather
    /// than with the page.
    /// </summary>
    /// <remarks>
    /// Tolerates a <see cref="JSException"/> as well as the three <see cref="Tolerated{T}"/> covers,
    /// unlike <see cref="ObserveHeroFactsAsync"/>: this one is called from disposal, where a throw
    /// is unhandled in the renderer and takes the circuit down.
    /// </remarks>
    internal async Task DisconnectHeroFactsAsync(string barId)
    {
        if (_module is not { } module)
        {
            return;
        }

        try
        {
            await Tolerated(() => module.InvokeVoidAsync("disconnectHeroFacts", barId))
                .ConfigureAwait(false);
        }
        // The browser has moved on — a reconnect, or the page already gone. So has the observer.
        catch (JSException)
        {
        }
    }

    /// <summary>Starts the scroll-spy on the contents column <paramref name="columnId"/>.</summary>
    /// <remarks>On <see cref="ObserveHeroFactsAsync"/>'s terms, a <see cref="JSException"/> included.</remarks>
    internal async Task ObserveContentsAsync(string columnId)
    {
        if (_module is not { } module)
        {
            return;
        }

        await Tolerated(() => module.InvokeVoidAsync("observeContents", columnId)).ConfigureAwait(false);
    }

    /// <summary>Stops the scroll-spy for <paramref name="columnId"/>.</summary>
    /// <remarks>On <see cref="DisconnectHeroFactsAsync"/>'s terms: it runs from disposal too.</remarks>
    internal async Task DisconnectContentsAsync(string columnId)
    {
        if (_module is not { } module)
        {
            return;
        }

        try
        {
            await Tolerated(() => module.InvokeVoidAsync("disconnectContents", columnId))
                .ConfigureAwait(false);
        }
        // The browser has moved on, and so has the spy.
        catch (JSException)
        {
        }
    }

    /// <summary>Half-ticks the checkboxes under <paramref name="rootId"/> that carry <c>data-mixed</c>.</summary>
    /// <remarks>
    /// Tolerates a <see cref="JSException"/>: it runs from a render continuation, where a throw takes the
    /// circuit down, and the count is said in words beside the box anyway. (Fhi.Metadata-cjezd)
    /// </remarks>
    internal async Task MarkMixedAsync(string rootId)
    {
        if (_module is not { } module)
        {
            return;
        }

        try
        {
            await Tolerated(() => module.InvokeVoidAsync("markMixed", rootId)).ConfigureAwait(false);
        }
        catch (JSException)
        {
        }
    }

    /// <summary>Keeps the page's scroll position for the kilde list whose title is <paramref name="anchorId"/>.</summary>
    /// <remarks>On <see cref="ObserveHeroFactsAsync"/>'s terms, a <see cref="JSException"/> included.</remarks>
    internal async Task RememberScrollAsync(string anchorId)
    {
        if (_module is not { } module)
        {
            return;
        }

        await Tolerated(() => module.InvokeVoidAsync("rememberScroll", anchorId)).ConfigureAwait(false);
    }

    /// <summary>Lets go of what <see cref="RememberScrollAsync"/> holds for the list going away.</summary>
    /// <remarks>On <see cref="ObserveHeroFactsAsync"/>'s terms, a <see cref="JSException"/> included.</remarks>
    internal async Task ForgetScrollAsync(string anchorId)
    {
        if (_module is not { } module)
        {
            return;
        }

        await Tolerated(() => module.InvokeVoidAsync("forgetScroll", anchorId)).ConfigureAwait(false);
    }

    /// <summary>Puts the kept position back, or brings the row open on <paramref name="panelId"/> into view.</summary>
    /// <remarks>On <see cref="ObserveHeroFactsAsync"/>'s terms, a <see cref="JSException"/> included.</remarks>
    internal async Task RestoreScrollAsync(string? panelId)
    {
        if (_module is not { } module)
        {
            return;
        }

        await Tolerated(() => module.InvokeVoidAsync("restoreScroll", panelId)).ConfigureAwait(false);
    }

    /// <summary>Page-wide and once: closes an open menu on a press outside it; keeps the code tree's keys from scrolling.</summary>
    /// <remarks>
    /// False when it did not get through (no module yet, or an interrupted call), so a later render asks again; the
    /// script installs one listener however often it is asked. Escape still closes a menu without it.
    /// </remarks>
    internal async Task<bool> WatchFoldsAsync()
    {
        if (_module is not { } module)
        {
            return false;
        }

        try
        {
            return await Tolerated<object>(async () =>
            {
                await module.InvokeVoidAsync("watchFolds").ConfigureAwait(false);

                return true;
            }).ConfigureAwait(false) is not null;
        }
        catch (JSException)
        {
            return false;
        }
    }

    /// <summary>The same, for a component that holds no module of its own; false while the module is not reachable yet, null when the import was refused.</summary>
    internal static async Task<bool?> WatchFoldsAsync(IJSRuntime js)
    {
        await using var interop = new ExplorerInterop(js);

        return await interop.TryLoadAsync().ConfigureAwait(false)
            ? await interop.WatchFoldsAsync().ConfigureAwait(false)
            : interop.WasRefused ? null : false;
    }

    /// <summary>
    /// Has the page remember what the reader last pressed, for <see cref="FocusIfStillOnAsync"/> and
    /// <see cref="FocusIfLostAsync"/>; once per page.
    /// </summary>
    /// <returns>True once the watch is on; false while the module is not reachable yet; null when the import was refused.</returns>
    internal static async Task<bool?> WatchPressesAsync(IJSRuntime js)
    {
        await using var interop = new ExplorerInterop(js);

        if (!await interop.TryLoadAsync().ConfigureAwait(false) || interop._module is not { } module)
        {
            return interop.WasRefused ? null : false;
        }

        return await Tolerated<object>(async () => await module.InvokeAsync<bool>("watchPresses").ConfigureAwait(false))
            .ConfigureAwait(false) is true;
    }

    /// <summary>Moves focus to <paramref name="toId"/> while it is on <paramref name="fromId"/>, or on nothing with it pressed last.</summary>
    /// <returns>False when the reader moved on, the element is gone or the browser is out of reach.</returns>
    /// <exception cref="JSException">A fault in the export itself, for the caller to log as one.</exception>
    internal static async Task<bool> FocusIfStillOnAsync(IJSRuntime js, string fromId, string toId)
    {
        await using var interop = new ExplorerInterop(js);

        if (!await interop.TryLoadAsync().ConfigureAwait(false) || interop._module is not { } module)
        {
            return false;
        }

        return await Tolerated<object>(async () => await module.InvokeAsync<bool>("focusIfStillOn", fromId, toId).ConfigureAwait(false))
            .ConfigureAwait(false) is true;
    }

    /// <summary>Moves focus to <paramref name="toId"/> while focus is on nothing and the last press left the page with it.</summary>
    /// <returns>False when the reader moved on, the element is gone or the browser is out of reach; null when there is no
    /// module to ask, so the caller can move focus without it.</returns>
    /// <exception cref="JSException">A fault in the export itself, for the caller to log as one.</exception>
    internal static async Task<bool?> FocusIfLostAsync(IJSRuntime js, string toId)
    {
        await using var interop = new ExplorerInterop(js);

        if (!await interop.TryLoadAsync().ConfigureAwait(false) || interop._module is not { } module)
        {
            return null;
        }

        return await Tolerated<object>(async () => await module.InvokeAsync<bool>("focusIfLost", toId).ConfigureAwait(false))
            .ConfigureAwait(false) is true;
    }

    // Null means unknown, so callers must not mistake an unreachable control for a cleared date.
    internal async Task<DateInputState?> ReadDateInputAsync(string id)
    {
        if (_module is not { } module)
        {
            return null;
        }

        try
        {
            return await Tolerated(() => module.InvokeAsync<DateInputState>("readDateInput", id))
                .ConfigureAwait(false);
        }
        catch (JSException)
        {
            return null;
        }
    }

    // Null means unknown: the module is not loaded or the call failed.
    internal async Task<bool?> IsTypingInFieldAsync()
    {
        if (_module is not { } module)
        {
            return null;
        }

        try
        {
            return await Tolerated<object>(async () => await module.InvokeAsync<bool>("isTypingInField").ConfigureAwait(false))
                .ConfigureAwait(false) is bool typing ? typing : null;
        }
        catch (JSException)
        {
            return null;
        }
    }

    // Null means unknown: the module is not loaded or the call failed.
    internal async Task<bool?> FocusStaysAsync(string rootId, string buttonId)
    {
        if (_module is not { } module)
        {
            return null;
        }

        try
        {
            return await Tolerated<object>(async () => await module.InvokeAsync<bool>("focusStays", rootId, buttonId).ConfigureAwait(false))
                .ConfigureAwait(false) is bool stays ? stays : null;
        }
        catch (JSException)
        {
            return null;
        }
    }

    /// <summary>A setting the reader made in this browser, or null where there is none or storage is off.</summary>
    internal async Task<string?> ReadPreferenceAsync(string key)
    {
        if (_module is not { } module)
        {
            return null;
        }

        try
        {
            return (await Tolerated(async () => new StoredPreference(await module.InvokeAsync<string?>("readPreference", key).ConfigureAwait(false)))
                .ConfigureAwait(false))?.Value;
        }
        catch (JSException)
        {
            return null;
        }
    }

    /// <summary>Scrolls the element with <paramref name="id"/> into view within its scrolling box, where it is not.</summary>
    internal async Task RevealOptionAsync(string id)
    {
        if (_module is not { } module)
        {
            return;
        }

        try
        {
            await Tolerated(() => module.InvokeVoidAsync("revealOption", id)).ConfigureAwait(false);
        }
        catch (JSException)
        {
            // The option is still active and announced; only the scroll is lost.
        }
    }

    /// <summary>The page's title for an item view; null gives the host page its own title back.</summary>
    internal async Task SetTitleAsync(string? text)
    {
        if (_module is not { } module)
        {
            return;
        }

        try
        {
            await Tolerated(() => module.InvokeVoidAsync("setTitle", text)).ConfigureAwait(false);
        }
        catch (JSException)
        {
            // The title stays as it was; nothing else depends on it.
        }
    }

    /// <summary>Keeps <paramref name="value"/> under <paramref name="key"/> in this browser; null forgets it.</summary>
    internal async Task WritePreferenceAsync(string key, string? value)
    {
        if (_module is not { } module)
        {
            return;
        }

        try
        {
            await Tolerated(() => module.InvokeVoidAsync("writePreference", key, value)).ConfigureAwait(false);
        }
        catch (JSException)
        {
            // Not kept; the reader's choice still holds for this page.
        }
    }

    // The browser list's calls (Fhi.Metadata-emsc0.3.12), each one a read-modify-write inside the module. Reached only
    // from a press or OnAfterRenderAsync, so each loads the module itself. Null where it is not there; a fault travels.
    internal Task<BrowserListStatus?> AnonymousListCountAsync() => AnonymousCallAsync<BrowserListStatus>("anonymousListCount");

    internal Task<BrowserListStatus?> AnonymousListAddAsync(object row, int max) =>
        AnonymousCallAsync<BrowserListStatus>("anonymousListAdd", row, max);

    internal Task<BrowserListStatus?> AnonymousListRemoveAsync(Guid variableId, Guid? datasamlingId) =>
        AnonymousCallAsync<BrowserListStatus>("anonymousListRemove", variableId, datasamlingId);

    internal Task<BrowserListStatus?> AnonymousListRemoveKeysAsync(IReadOnlyCollection<string> keys) =>
        AnonymousCallAsync<BrowserListStatus>("anonymousListRemoveKeys", keys);

    internal Task<BrowserListStatus?> AnonymousListClearAsync() => AnonymousCallAsync<BrowserListStatus>("anonymousListClear");

    internal Task<string[]?> AnonymousListKeysAsync(int offset, int count) =>
        AnonymousCallAsync<string[]>("anonymousListKeys", offset, count);

    internal Task<JsonDocument?> AnonymousListPageAsync(int offset, int count) =>
        AnonymousCallAsync<JsonDocument>("anonymousListPage", offset, count);

    internal Task<BrowserCarryClaim?> AnonymousCarryClaimAsync(int ttlMilliseconds, int settleMilliseconds) =>
        AnonymousCallAsync<BrowserCarryClaim>("anonymousCarryClaim", ttlMilliseconds, settleMilliseconds);

    internal async Task AnonymousCarryReleaseAsync(string token)
    {
        if (await TryLoadAsync().ConfigureAwait(false) && _module is { } module)
        {
            await Tolerated(() => module.InvokeVoidAsync("anonymousCarryRelease", token)).ConfigureAwait(false);
        }
    }

    /// <summary>Tells <paramref name="listener"/> when another tab changes the list; false where the module is not there.</summary>
    internal async Task<bool> WatchAnonymousListAsync(object listener)
    {
        if (!await TryLoadAsync().ConfigureAwait(false) || _module is not { } module)
        {
            return false;
        }

        await Tolerated(() => module.InvokeVoidAsync("watchAnonymousList", listener)).ConfigureAwait(false);
        return true;
    }

    private async Task<T?> AnonymousCallAsync<T>(string export, params object?[] args) where T : class
    {
        if (!await TryLoadAsync().ConfigureAwait(false) || _module is not { } module)
        {
            return null;
        }

        return await Tolerated(() => module.InvokeAsync<T>(export, args)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        IJSObjectReference? module;

        lock (_gate)
        {
            module = _module;
            _module = null;
            _disposed = true;
        }

        await Released(module).ConfigureAwait(false);
    }

    /// <summary>
    /// Takes <paramref name="module"/> as this instance's, unless there is already one or disposal
    /// got here first. False means the caller still owns what it was handed.
    /// </summary>
    /// <remarks>
    /// The check and the assignment are one step because they are not on the same thread as
    /// <see cref="DisposeAsync"/>: read and assign apart and a disposal in between leaves the
    /// arriving reference on a dead instance, which is the leak this answers.
    /// <para>
    /// A module already here is refused too, since two imports can overlap: assigning anyway drops
    /// a live reference nothing releases, or — where the later one failed tolerably and so arrives
    /// as null — nulls a live one, leaving the observers it registered connected for good.
    /// </para>
    /// </remarks>
    private bool Kept(IJSObjectReference? module)
    {
        lock (_gate)
        {
            if (_disposed || _module is not null || module is null)
            {
                return false;
            }

            _module = module;

            return true;
        }
    }

    /// <summary>
    /// The import, answering null where the host does not serve the file as well as where the
    /// browser is out of reach.
    /// </summary>
    private async Task<IJSObjectReference?> Fetched(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _importsInFlight++;
        }

        try
        {
            return await Tolerated(
                // On Blazor Server only the token-less overload applies the circuit's JSInteropDefaultCallTimeout: without it a
                // reply that never comes keeps this import in flight for good, and no later refusal of its group is counted.
                () => cancellationToken.CanBeCanceled
                    ? _js.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath)
                    : _js.InvokeAsync<IJSObjectReference>("import", ModulePath))
                .ConfigureAwait(false);
        }
        // No such file, a Content-Security-Policy or a failed fetch. Not a reconnect:
        // JSDisconnectedException is not a JSException, and Tolerated answers it inside the try
        // above, so a dropped circuit is null without a refusal and the caller may ask again.
        catch (JSException)
        {
            // Counted as it lands, so a sibling import that never answers cannot keep this refusal from counting.
            lock (_gate)
            {
                if (!_flightRefused)
                {
                    _flightRefused = true;
                    _refusals++;
                }
            }

            return null;
        }
        finally
        {
            lock (_gate)
            {
                if (--_importsInFlight == 0)
                {
                    _flightRefused = false;
                }
            }
        }
    }

    /// <summary>Releases <paramref name="module"/> if there is one, tolerating a dead circuit.</summary>
    /// <remarks>
    /// A release is a round trip on Blazor Server, so a browser whose reference table has moved on
    /// answers it with a <see cref="JSException"/>. Unlike an export's, that one is not a defect to
    /// surface: a throw out of disposal is unhandled in the renderer and takes the circuit down.
    /// </remarks>
    private static async Task Released(IJSObjectReference? module)
    {
        if (module is null)
        {
            return;
        }

        try
        {
            await Tolerated(module.DisposeAsync).ConfigureAwait(false);
        }
        // The reference is already gone from the browser's table. So is the thing it was holding.
        catch (JSException)
        {
        }
    }

    /// <summary>
    /// Runs <paramref name="call"/>, answering null wherever the browser is out of reach.
    /// </summary>
    /// <remarks>
    /// The three clauses are the whole list of what "out of reach" means, in one place. A
    /// <see cref="JSException"/> travels on: that is how a fault inside an export surfaces, and the
    /// two calls where it means something milder answer for it themselves.
    /// </remarks>
    private static async Task<T?> Tolerated<T>(Func<ValueTask<T>> call) where T : class
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        // The reader closed the tab. On disposal this is the normal case rather than an edge one.
        catch (JSDisconnectedException)
        {
            return null;
        }
        // The reader navigated away while the call was in flight, or the circuit's call timeout ended it: "not yet".
        catch (OperationCanceledException)
        {
            return null;
        }
        // No JS runtime to call: a prerender, or a circuit already torn down — ObjectDisposedException
        // is one of these too.
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The same, for a call with nothing to answer.</summary>
    private static Task Tolerated(Func<ValueTask> call) =>
        Tolerated<object>(async () =>
        {
            await call().ConfigureAwait(false);

            return null!;
        });
}

internal sealed record DateInputState(string Value, bool BadInput);

/// <summary>A nullable string through <see cref="ExplorerInterop"/>'s class-only tolerance wrapper.</summary>
internal sealed record StoredPreference(string? Value);
