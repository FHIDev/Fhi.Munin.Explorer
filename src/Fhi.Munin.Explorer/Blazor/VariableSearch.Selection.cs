using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// Which row is open, which owner is drilled into, and fetching what they show.
///
/// Separate from the panels themselves: those decide how a payload is drawn, this decides which
/// payload there is to draw and what happens to it when the rows underneath change.
/// </summary>
public partial class VariableSearch
{
    /// <summary>Whether the whole variable is showing, rather than the panel's summary of it.</summary>
    /// <remarks>
    /// A view, not a route. The package has no router, so "the full detail page" opens in place —
    /// the same move the kilde drill-in makes, and the answer to the open question on
    /// Fhi.Metadata-xbynn about how a host reaches a detail without one.
    /// </remarks>
    private bool _wholeVariable;

    private string WholeVariableId => $"munin-variable-{_instance}";

    private string WholeVariableHeadingId => $"munin-variable-heading-{_instance}";

    // The way in and the way out are one handler, and the browser keeps it alive after the view
    // swaps, so a gesture RowPress calls a selection undoes its own first click either way round.
    // (Fhi.Metadata-j1j3i)
    private Task ToggleWholeVariableFromControlAsync(MouseEventArgs released) =>
        RowPress.WasSelectionStandingStill(released) ? Task.CompletedTask : ToggleWholeVariableAsync();

    /// <summary>Open the whole variable, or close it and put the reader back in the list.</summary>
    /// <remarks>
    /// Nothing is fetched on the way in from the panel: it already holds the detail this view draws,
    /// because opening the row fetched it. Going deeper should not cost a round trip for something
    /// already in hand.
    /// </remarks>
    private Task ToggleWholeVariableAsync()
    {
        if (_wholeVariable)
        {
            return CloseWholeVariableAsync();
        }

        _beforeWhole = new(_selected, _tab);
        DropHeldTurn();
        _wholeVariable = true;
        _focusAfter = FocusAfter.WholeVariable;

        return Task.CompletedTask;
    }

    // Which row was open, and on which tab, when the whole variable was asked for: Back puts the
    // list back as it was. (Fhi.Metadata-35w0p.34)
    private readonly record struct Disclosed(VariableDatasamlingKey? Row, PanelTab Tab);

    private Disclosed? _beforeWhole;

    /// <summary>Leave the whole variable and put back the row disclosure it was opened over.</summary>
    private async Task CloseWholeVariableAsync()
    {
        _wholeVariable = false;
        _focusAfter = FocusAfter.WholeVariableOpener;

        var before = _beforeWhole;
        _beforeWhole = null;

        if (before is not { } was || was.Row == _selected)
        {
            return;
        }

        // The row that was open may have left the page while the view covered it; the rule
        // DropSelectionIfGoneAsync follows then applies, and nothing is left open.
        if (was.Row is not { } row || !IsOnScreen(row))
        {
            ClearSelection();
            await RaiseSelectionAsync();

            return;
        }

        _selected = row;
        _tab = was.Tab;

        await LoadDetailAsync(row);
        await RaiseSelectionAsync();
    }

    // The same question the row asks: the name is the row's most copyable text, and a double-click
    // or a drag inside it lands its click here. RowPress says which gestures those are.
    private Task ToggleDetailFromNameAsync(VariableSummary v, MouseEventArgs released) =>
        _rowPress.WasSelection(RowKeyOf(v), released) ? Task.CompletedTask : ToggleDetailAsync(v);

    // One gesture at a time, because a pointer has one: the row it went down on is part of what
    // RowPress records. Kelda keeps its own, over the same rule.
    private readonly RowPress _rowPress = new();

    // No preventDefault, so the row's text still selects — this only records where the pointer was.
    private void RowPressed(VariableSummary v, MouseEventArgs pressed) =>
        _rowPress.Pressed(RowKeyOf(v), pressed);

    // On the row rather than on the controls inside it: a press that goes down on the variable's
    // name and travels across the row is a selection, and the release is where that can be told.
    private void RowReleased(VariableSummary v, MouseEventArgs released) =>
        _rowPress.Released(RowKeyOf(v), released);

    /// <summary>Open or close this row's panel from a press anywhere on the row's column strip.</summary>
    /// <remarks>
    /// <para>
    /// The row is a pointer shortcut onto the name button in it, and nothing more. It adds no tab
    /// stop, because everything it reaches is on that button already (WCAG 2.1.1). The name stops
    /// its click, so a press on it does not also toggle the row.
    /// </para>
    /// <para>
    /// Highlighting a code to copy it is not a request to open the panel. Which gestures those are
    /// is <see cref="RowPress"/>'s to say, and the controls in the row ask it the same way, so
    /// the rule is one sentence in one place rather than a clause per handler.
    /// </para>
    /// </remarks>
    private Task ToggleDetailFromRowAsync(VariableSummary v, MouseEventArgs released) =>
        _rowPress.WasSelection(RowKeyOf(v), released) ? Task.CompletedTask : ToggleDetailAsync(v);

    /// <summary>
    /// Open this row's detail panel, or close it when it is the one already open.
    /// </summary>
    /// <remarks>
    /// <para>
    /// One panel at a time. Opening a second row closes the first, which is what keeps the
    /// component to one fetched detail and one selection to report to the host — and what stops a
    /// long list from turning into a page of expanded cards nobody can find their way back through.
    /// </para>
    /// <para>
    /// Not dropped while a list fetch is in flight, unlike a sort or a page turn. Those all ask the
    /// same question of the same endpoint and would race each other; this one asks a different
    /// endpoint about a row that is already on screen, and making the reader wait for a slow search
    /// before a card will open would be a delay with nothing behind it. If the search does replace
    /// the rows underneath, the selection goes with them — see
    /// <see cref="DropSelectionIfGoneAsync"/>.
    /// </para>
    /// </remarks>
    private async Task ToggleDetailAsync(VariableSummary v)
    {
        // The later press wins: a kept page turn would take the row away again (Fhi.Metadata-l9l2n.258).
        DropHeldTurn();

        if (IsSelected(v))
        {
            ClearSelection();
            await RaiseSelectionAsync();

            return;
        }

        _selected = VariableDatasamlingKey.Of(v);
        _selectionNeedsRow = false;

        // Back to the first tab for the newly opened row. A reader who was on Detaljer for one
        // variable has not asked to be there for the next, and arriving on a tab you did not choose —
        // with different content under it — reads as the panel having lost your place.
        _tab = PanelTab.Data;

        await LoadDetailAsync(VariableDatasamlingKey.Of(v));

        // _selected rather than v: the fetch above yields, so another row may have been opened
        // while it ran, and what the host is told has to be what is open — the same rule
        // FilterChanged follows after a rollback.
        await RaiseSelectionAsync();
    }

    /// <summary>
    /// Fetch the detail for <paramref name="row"/> into the open panel, as delivered from the row's
    /// datasamling: its period and its statistics.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every write back into the component is guarded by the generation this call claimed still
    /// being the current one — not by the id, which names the variable and not the call, so it
    /// cannot tell two fetches for the same row apart. Two rows opened in quick succession are two
    /// requests in flight, and
    /// nothing says the first one answers first — without the guard the slower answer would paint
    /// itself under the other row's heading, which is a panel describing a variable the reader is
    /// not looking at rather than a visibly broken one.
    /// </para>
    /// <para>
    /// The historical variables the filter is showing are asked for here too. The endpoint hides
    /// them by default, so a reader who turned "Vis historiske" on would otherwise be told that a
    /// row they can see does not exist.
    /// </para>
    /// <para>
    /// Null is not a failure — <see cref="IMuninExplorerClient"/> answers it for something that is
    /// not published — so it is reported as "not found" rather than as "try again in a moment",
    /// which is advice that would never come good.
    /// </para>
    /// </remarks>
    private async Task LoadDetailAsync(VariableDatasamlingKey row)
    {
        var id = row.VariableId;

        // Claimed before anything is written, and never reused: ownership of the panel is per call,
        // which is what the guards below compare against.
        var generation = ++_detailGeneration;

        _detail = null;
        _detailError = null;
        _detailLoading = true;

        // The owner panel is drawn from the detail being replaced, so it cannot survive the
        // replacement — opening a second row with a kilde disclosed would otherwise show that
        // kilde under the new variable's name until its own fetch landed.
        ClearSource();

        // Neither can the code lists: they are fetched per variable, so a cache kept across the
        // replacement would answer the new variable's kodeverk with the old one's codes.
        _codeLists = new KodeverkCodeLists(id, Client, Log);

        StateHasChanged();

        try
        {
            var detail = row.DatasamlingId is { } datasamlingId
                ? await Client.GetVariableAsync(id, _filter.IncludeHistorical, datasamlingId)
                : await Client.GetVariableAsync(id, includeHistorical: _filter.IncludeHistorical);

            if (_detailGeneration != generation)
            {
                return;
            }

            _detail = detail;
            _detailError = detail is null ? T.DetailMissing : null;
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused variable {VariableId}", id);

            if (_detailGeneration == generation)
            {
                // Opening one row after another is what meets the limiter, so this branch is on the
                // reader's likeliest path into it. Said in the panel, same as below.
                _detailError = T.RateLimitError;
            }
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not load variable {VariableId}", id);

            if (_detailGeneration == generation)
            {
                // Said in the panel, not in the component's alert region: the rows are unaffected.
                _detailError = T.DetailError;
            }
        }
        finally
        {
            // Only when this call still owns the panel. A later selection has already set the flag
            // for its own fetch, and clearing it here would report that one as finished.
            if (_detailGeneration == generation)
            {
                _detailLoading = false;
            }
        }

        // Outside the fetch, so a nameless link's codes do not hold back the lines that are ready.
        // Its own check, because only an abandoned fetch that SUCCEEDED returns out of the try —
        // one abandoned and then thrown reaches this line (Fhi.Metadata-l9l2n.38).
        if (_detailGeneration == generation && _detail is { } loaded && _codeLists is { } lists)
        {
            // Drawn first, so the panel does not wait for these fetches to appear.
            StateHasChanged();
            var delkilde = OfferDelkildeAsync(loaded);
            await lists.LoadUnnamedAsync(loaded, () => ReferenceEquals(_codeLists, lists));
            await delkilde;
        }
    }

    // Beside the code lists rather than before them, so neither waits on the other.
    private async Task OfferDelkildeAsync(VariableDetail detail)
    {
        if (await _delkildeOffer.AskAsync(ServiceProvider, Client, detail, Log))
        {
            StateHasChanged();
        }
    }

    /// <summary>Close the panel and forget what was fetched for it.</summary>
    private void ClearSelection()
    {
        // The whole-variable view belongs to the row that opened it. Left set, it would reappear
        // over whichever variable was opened next.
        _wholeVariable = false;
        _beforeWhole = null;

        _tab = PanelTab.Data;

        _selected = null;
        _selectionNeedsRow = false;
        _detail = null;
        _detailError = null;

        // Closing is what disowns a fetch still in flight for the row that was open — the id it was
        // made for can come back, but the generation it claimed cannot.
        _detailGeneration++;

        // Cleared as well, because that abandoned fetch will not clear it: its own guard keeps it
        // from writing anything back at all.
        _detailLoading = false;

        // The owner panel hangs inside the panel being closed, so it goes with it. Left behind it
        // would be a kilde nothing draws, and the next variable opened would inherit it.
        ClearSource();

        // Two variables can share a reference, so a cache left behind would look right and be wrong.
        _codeLists = null;
    }

    /// <summary>Close the owner panel and forget what was fetched for it.</summary>
    private void ClearSource()
    {
        _sourceTargetId = null;
        _sourceKind = null;
        _kilde = null;
        _datasamling = null;
        _delkilde = null;
        _sourceError = null;

        // Same reason ClearSelection bumps the detail's: closing disowns a fetch still in flight,
        // and the generation it claimed cannot come back even though the id can.
        _sourceGeneration++;
        _sourceLoading = false;
    }

    // The «Vis datakilde», «Vis delkilde» and «Vis datasamling» buttons ask it. (Fhi.Metadata-j1j3i)
    private Task ToggleSourceFromControlAsync(SourceKind kind, MouseEventArgs released) =>
        RowPress.WasSelectionStandingStill(released) ? Task.CompletedTask : ToggleSourceAsync(kind);

    /// <summary>
    /// Open the kilde, delkilde or datasamling the variable belongs to, or close the one already open.
    /// </summary>
    /// <remarks>
    /// <para>
    /// One owner at a time, the same rule the variable panels follow: pressing Datasamling with
    /// Datakilde open swaps the panel rather than stacking a second one inside a result card.
    /// </para>
    /// <para>
    /// The id comes from the variable's own detail, which is the payload the buttons are rendered
    /// from — so a press can only ever ask for an owner the open panel names. It is re-read here
    /// rather than captured in the callback because <see cref="_detail"/> is what the panel is
    /// drawn from: an owner fetched for a variable that is no longer the open one would paint
    /// itself under the wrong heading.
    /// </para>
    /// </remarks>
    private async Task ToggleSourceAsync(SourceKind kind)
    {
        if (SourceOpen(kind))
        {
            ReturnFocusToSourceOpener();
            ClearSource();

            return;
        }

        if (_detail is not { } detail || VariableOwners.IdOf(detail, kind) is not { } id)
        {
            return;
        }

        DropHeldTurn();
        _sourceKind = kind;
        FocusSourceOpenedFrom(kind);
        await LoadSourceAsync(kind, id);
    }

    private async Task ShowDatasamlingKildeAsync(Guid id)
    {
        if (_datasamling?.ParentKildeId != id || id == Guid.Empty)
        {
            return;
        }

        await _sourceRegion.FocusAsync();
        if (_datasamling?.ParentKildeId != id)
        {
            return;
        }

        _sourceKind = SourceKind.Kilde;
        await LoadSourceAsync(SourceKind.Kilde, id);
    }

    /// <summary>
    /// Leave the open owner and narrow the list to that owner's variables.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The other half of "← Tilbake til variabler", which returns to the whole list. Runa's kilde
    /// and datasamling views both link back to the variable list pre-filtered on what the reader
    /// was looking at; this is that path, and it is the same filter the facet panel sets — no new
    /// state and no new contract, which is why it goes through <see cref="ApplyFilterAsync"/>
    /// rather than filtering the rows on the way past. A list narrowed without the filter being
    /// set would look right and leave the facet panel showing nothing to remove.
    /// </para>
    /// <para>
    /// The id is the current source request's: following a collection's parent can open a kilde
    /// other than the original variable's. Filtering must follow the page now on screen.
    /// </para>
    /// <para>
    /// Replaces that facet rather than adding to it — the button says "bare variabler fra denne
    /// datakilden", and appending to a kilde already chosen would widen the list instead. The
    /// reader's other facets are left alone: they narrowed the search this variable was found in,
    /// and clearing them silently would undo work the button never mentions.
    /// </para>
    /// <para>
    /// Closed before the filter is applied, not after: the drill-in renders <em>instead of</em>
    /// the list, so applying first would fetch rows behind a view that is still covering them.
    /// <see cref="ClearSelection"/> rather than <see cref="CloseSourceAsync"/>, so that pressing this
    /// while the owner is still loading disowns that fetch instead of leaving it to land into a
    /// panel that has gone.
    /// </para>
    /// </remarks>
    private async Task ShowSourceVariablesAsync()
    {
        // Dropped while busy, as the trail is: built on the filter in force, it would replace a held press.
        if (FilterPressInFlight || _sourceKind is not { } kind || _sourceTargetId is not { } id)
        {
            return;
        }

        // «This kilde's variabler in that datasamling»: ANDed with the reader's other ticks, not OR'ed.
        var narrowed = kind switch
        {
            SourceKind.Kilde => _filter with { KildeIds = [id], OrTreeTicks = false },
            SourceKind.Delkilde => _filter with { DelkildeIds = [id], OrTreeTicks = false },
            SourceKind.Datasamling => _filter with { DatasamlingIds = [id], OrTreeTicks = false },
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };

        _focusSearchAfterSource = true;
        ClearSelection();
        await RaiseSelectionAsync();

        if (narrowed == _filter)
        {
            await GoToPageAsync(1);
        }
        else
        {
            await ApplyFilterAsync(narrowed);
        }
    }

    private Guid? _sourceTargetId;
    private ElementReference _sourceRegion;
    private bool _focusSearchAfterSource;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await MoveFocusAsync();
        await FocusResultTabAsync();
        await FocusAdvancedSearchAsync();
        await ApplyQueuedFilterAsync();
        await RunHeldSearchAsync();
        await RunHeldTurnAsync();
        if (_focusSaveAll)
        {
            _focusSaveAll = false;
            await _saveAllButton.FocusAsync();
        }

        if (_focusSearchAfterSource && _sourceKind is null && _selected is null)
        {
            _focusSearchAfterSource = false;
            await _searchField.FocusAsync();
        }

        // A host's Sort that arrived mid-fetch, followed now that the fetch has landed.
        if (!_loading && Sort != _sortParameter)
        {
            await FollowSortParameterAsync();
            StateHasChanged();
        }

        if (!PressInFlight && _pendingVariabelgruppe is not null)
        {
            await ApplyPendingVariabelgruppeAsync();
            StateHasChanged();
        }

        await UseModuleAsync();

        // Once per circuit, and again after a first read the browser could not answer; the read raises Changed, which
        // draws the rows' buttons against it.
        if (!_disposed && ListState is { OffersBrowserList: true } lists)
        {
            await lists.ReadBrowserListAsync();
        }
    }

    private ExplorerInterop? _interop;
    private bool _foldsWatched;

    // After every render: the title, the kept fold, the folds watch, and the half-ticks, which markup alone cannot set. Called
    // only from OnAfterRenderAsync, which prerender never reaches, so there is a browser to ask. (Fhi.Metadata-cjezd)
    private async Task UseModuleAsync()
    {
        // GetService, as for the list state: a host that registers no JS runtime still draws the panel.
        if (_disposed || ServiceProvider.GetService<IJSRuntime>() is not { } js)
        {
            return;
        }

        var interop = _interop ??= new ExplorerInterop(js);

        // One ask a render for all of them, so a fetch failing for a render costs one of the interop's refusals.
        if (await interop.TryLoadAsync())
        {
            if (!_disposed && _title.Wanted(TitleTemplate))
            {
                await _title.ApplyAsync(interop, TitleTemplate, TitleName, _instrumentLoading);
            }

            if (await _filterFold.ReadOnceAsync(interop))
            {
                StateHasChanged();
            }

            await interop.MarkMixedAsync(FacetsId);

            // The list view asks too, for a host that mounts it alone.
            if (!_foldsWatched)
            {
                _foldsWatched = await interop.WatchFoldsAsync();
            }
        }

        // Disposal can land during the awaits above, which the renderer does not wait for.
        if (_disposed)
        {
            await interop.DisposeAsync();
        }
    }

    /// <summary>
    /// Fetch one owner into the open panel.
    /// </summary>
    /// <remarks>
    /// Guarded per call rather than per id, for the reason <see cref="LoadDetailAsync"/> is: the
    /// endpoints are different but the hazard is the same, and swapping between two owners
    /// twice quickly is two calls whose answers can arrive in either order. Null is
    /// "the catalogue does not publish this", not a failure, so it is reported as "not found"
    /// rather than as advice to try again.
    /// </remarks>
    private async Task LoadSourceAsync(SourceKind kind, Guid id)
    {
        _sourceTargetId = id;
        var generation = ++_sourceGeneration;

        _kilde = null;
        _datasamling = null;
        _delkilde = null;
        _sourceError = null;
        _sourceLoading = true;
        StateHasChanged();

        try
        {
            if (kind == SourceKind.Kilde)
            {
                var kilde = await Client.GetKildeAsync(id);

                if (_sourceGeneration != generation)
                {
                    return;
                }

                _kilde = kilde;
                _sourceError = kilde is null ? T.KildeMissing : null;
            }
            else if (kind == SourceKind.Delkilde)
            {
                var delkilde = await Client.GetDelkildeAsync(id);

                if (_sourceGeneration != generation)
                {
                    return;
                }

                _delkilde = delkilde;
                _sourceError = delkilde is null ? T.DelkildeMissing : null;
            }
            else
            {
                var datasamling = await Client.GetDatasamlingAsync(id);

                if (_sourceGeneration != generation)
                {
                    return;
                }

                _datasamling = datasamling;
                _sourceError = datasamling is null ? T.DatasamlingMissing : null;
            }
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(
                ex, "the rate limiter refused {SourceKind} {SourceId}", kind, id);

            if (_sourceGeneration == generation)
            {
                // One sentence for both kinds, unlike the branch below: which endpoint the limiter
                // refused is not what the reader has to know, and it changes nothing about waiting.
                _sourceError = T.RateLimitError;
            }
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not load {SourceKind} {SourceId}", kind, id);

            if (_sourceGeneration == generation)
            {
                // Said in the owner panel, not in the variable's above it and not in the
                // component's alert region: neither the rows nor the variable is stale because the
                // kilde endpoint was unreachable.
                _sourceError = kind switch
                {
                    SourceKind.Kilde => T.KildeError,
                    SourceKind.Delkilde => T.DelkildeError,
                    SourceKind.Datasamling => T.DatasamlingError,
                    _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
                };
            }
        }
        finally
        {
            if (_sourceGeneration == generation)
            {
                _sourceLoading = false;
            }
        }
    }

    /// <summary>
    /// Close the panel when the variable it belongs to is no longer among the rows on screen.
    /// </summary>
    /// <remarks>
    /// The panel is drawn inside its own row, so a selection the current result does not contain is
    /// one nothing renders — state the reader cannot see and cannot get rid of, which would come
    /// back the moment they paged past that row again. Run after every result that arrives, so a
    /// new search, a filter, a reordering and a page turn are all covered by one rule rather than
    /// four. The host is told, because a URL naming a variable the page is not showing hands out a
    /// link that opens something else.
    /// </remarks>
    private async Task DropSelectionIfGoneAsync()
    {
        // An older link names the variable alone: it opens that variable's first row on the page.
        if (_selectionNeedsRow && _selected is { } named
            && _result?.Items.FirstOrDefault(v => v.Id == named.VariableId) is { } first)
        {
            _selected = VariableDatasamlingKey.Of(first);
            _selectionNeedsRow = false;

            if (first.DatasamlingId is not null)
            {
                await RaiseAsync(SelectedDatasamlingIdChanged, first.DatasamlingId, Log);
            }

            return;
        }

        if (_selected is not { } row || IsOnScreen(row))
        {
            return;
        }

        ClearSelection();
        await RaiseSelectionAsync();
    }

    private bool IsOnScreen(VariableDatasamlingKey row) => _result?.Items.Any(v => VariableDatasamlingKey.Of(v) == row) is true;

    /// <summary>
    /// Open the panel the host asked for, once the first result is known.
    /// </summary>
    /// <remarks>
    /// After the search rather than before it, because whether the id is worth fetching depends on
    /// whether the row is there to draw it in. Whether it is there is not asked here, though:
    /// <see cref="FetchAsync"/> runs <see cref="DropSelectionIfGoneAsync"/> after every fetch,
    /// failed or answered, so a selection the first result does not hold has already been closed
    /// and reported as null by the time this runs. A selection still set is a row on screen, and
    /// what is left to do with it is fetch it, unless the reader has opened it meanwhile.
    /// </remarks>
    private async Task OpenInitialSelectionAsync()
    {
        // The counts can take long: a row the reader opened meanwhile has its detail, and fetching it again closes the source.
        if (_selected is not { } row || _detail is not null || _detailLoading || _detailError is not null)
        {
            return;
        }

        await LoadDetailAsync(row);
    }
}
