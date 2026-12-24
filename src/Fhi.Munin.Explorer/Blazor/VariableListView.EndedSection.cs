using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

// ADO 118720, behind MuninExplorer:Features:EndedVariablesSection: an own list's ended variables in a section of their
// own above the table, five a page, removable but not opened; the table reads the rest (Fhi.Metadata-qfvb4.2).
public sealed partial class VariableListView
{
    private const int EndedPageSize = 5;

    private Page<VariableListItem>? _endedPage;
    private Guid? _endedPageOf;
    private int _endedPageNumber = 1;

    // The list whose section could not be read: said in a line, never drawn as a list without ended variables.
    private Guid? _endedFailedFor;

    private string EndedHeadingId => $"munin-explorer-list-ended-{_instance}";
    private string EndedRegionId => $"munin-explorer-list-ended-region-{_instance}";

    // What the reader typed in a multi-line field, one entry a line, blank lines kept inside and dropped at either end.
    private static IReadOnlyList<string> LinesOf(string? value) =>
        Present(value) is { } text ? text.Trim().ReplaceLineEndings("\n").Split('\n') : [];

    private string EndedRemoveButtonId(VariableListItem item) => $"ended-{RemoveButtonId(item)}";

    // Its own word, then the row's name, as RemoveLabelledBy names the table's «Fjern».
    private string EndedRemoveLabelledBy(VariableListItem item) => $"{EndedRemoveButtonId(item)} {RowNameId(item)}";

    private int EndedTotalPages => _endedPage is { } page ? Math.Max(1, page.TotalPages) : 1;

    // Named rather than written in the markup: a «<» inside a templated fragment reads to Razor as a tag.
    private IReadOnlyList<VariableListItem> EndedRows => _endedPage?.Items ?? [];
    private bool EndedPaged => EndedTotalPages > 1;
    private bool EndedHasPrevious => _endedPageNumber > 1;
    private bool EndedHasNext => _endedPageNumber < EndedTotalPages;

    /// <summary>The section is drawn only over the shown list's own answer, never another list's while a switch reads.</summary>
    private bool EndedSectionShown =>
        EndedVariablesApart && _endedPage is { TotalCount: > 0 } && _endedPageOf == _shownList
        && !ListsPending && !RowsPending && !SourceShown;

    // Not over a list Munin says has none: the line would answer a question nobody asked.
    private bool EndedFailureShown =>
        EndedVariablesApart && _endedFailedFor is { } failed && failed == _shownList && ShownList?.HasEndedVariables != false
        && !ListsPending && !RowsPending && !SourceShown;

    // Read whenever the table is: the list's my/lists mark may predate an add, so it never decides whether to ask.
    private async Task LoadEndedAsync()
    {
        if (!EndedVariablesApart || State?.IsAuthenticated != true || _shownList is not { } list)
        {
            _endedPage = null;
            _endedPageOf = null;
            _endedFailedFor = null;
            return;
        }

        if (_endedPageOf != list)
        {
            _endedPageNumber = 1;
        }

        var readPage = _endedPageNumber;
        var readFilter = State.KildeFilterVersion;
        Page<VariableListItem>? read = null;
        var failed = false;

        try
        {
            read = await Client.GetMyListVariablesAsync(list, ended: true, readPage, EndedPageSize, State.KildeFilter);
        }
        catch (Exception ex)
        {
            failed = true;

            if (ex is MuninExplorerRateLimitedException or MuninExplorerUnauthorizedException)
            {
                Log?.LogWarning(ex, "the API refused the ended variables of list {ListId}", list);
            }
            else
            {
                Log?.LogError(ex, "could not read the ended variables of list {ListId}", list);
            }
        }

        if (_shownList != list || _endedPageNumber != readPage || State.KildeFilterVersion != readFilter)
        {
            return;
        }

        // A removal that emptied the last page steps back, as the table does.
        if (read is { Items.Count: 0, TotalCount: > 0 } && readPage > 1)
        {
            _endedPageNumber = Math.Clamp(read.TotalPages, 1, readPage - 1);
            await LoadEndedAsync();
            return;
        }

        _endedPage = read;
        _endedPageOf = read is null ? null : list;
        _endedFailedFor = failed ? list : null;
    }

    private async Task GoToEndedPageAsync(int page)
    {
        if (page < 1 || page > EndedTotalPages || page == _endedPageNumber)
        {
            return;
        }

        _readerMoves++;
        _endedPageNumber = page;
        await LoadEndedAsync();
    }

    private async Task RemoveEndedAsync(VariableListItem item)
    {
        if (State is null || _shownList is not { } list)
        {
            return;
        }

        ForgetFailures();
        var name = RowName(item);
        var key = VariableDatasamlingKey.Of(item);
        var at = (Forms: OpenForms(), Moves: _readerMoves, Page: _pageNumber);

        try
        {
            // The holder raises Changed, and OnStateChanged reads the table and this section again.
            var removed = item.ItemId is null
                ? await State.RemoveVariablesAsync(list, [item.VariableId])
                : await State.RemoveItemsAsync(list, [key]);

            if (removed)
            {
                ForgetNotesFor(list, key);
                _removedSaid = T.RemovedFromList(name);
                _removedCount++;
                _endedFocus = (list, key, at.Forms, at.Moves, at.Page);
            }
            else
            {
                // As the table's removal: the page read tells a list that is gone, and leaves it.
                await LoadPageAsync();

                if (_shownList == list)
                {
                    _actionFailure = ListActionFailure.Failed;
                }
            }
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the API refused removing an ended variable from list {ListId}", list);
            _actionFailure = ListActionFailure.Throttled;
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            Log?.LogWarning(ex, "the API refused removing an ended variable from list {ListId} as unauthorised", list);
            _actionFailure = ListActionFailure.Failed;
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not remove an ended variable from list {ListId}", list);
            _actionFailure = ListActionFailure.Failed;
        }
    }

    // The pressed button goes with its row. As the table's removal does: only while the reader has not moved on (list,
    // table page, forms, moves), once the section's own read no longer shows the row, and only if focus was lost.
    private (Guid List, VariableDatasamlingKey Removed, int Forms, int Moves, int Page)? _endedFocus;
    private ElementReference _endedRegion;

    private (string Id, ElementReference Element)? TakeEndedFocusTarget()
    {
        if (_endedFocus is not { } focus
            || EndedRows.Any(row => VariableDatasamlingKey.Of(row) == focus.Removed))
        {
            return null;
        }

        _endedFocus = null;

        if (focus.List != _shownList || focus.Page != _pageNumber || focus.Forms != OpenForms() || focus.Moves != _readerMoves)
        {
            return null;
        }

        return EndedSectionShown ? (EndedRegionId, _endedRegion) : (MenuToggleId, _menuToggle);
    }
}
