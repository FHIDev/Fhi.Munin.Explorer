using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

// Copying the list on screen under a new name, and emptying it (Fhi.Metadata-ntpbd.2). Munin has
// neither endpoint, so both are composed from the paged read and the batch writes.
public sealed partial class VariableListView
{
    private bool _copying;
    private bool _copyInFlight;
    private bool _focusAfterCopy;
    private int _formsOpenAtCopy;
    private int _movesAtCopy;
    private string _copyName = "";
    private SaveNameProblem _copyNameProblem;
    private CopyFailure _copyFailure;
    private string _incompleteCopyName = "";

    // A row-limit refusal after the copy was made: said after the sentence that the copy is incomplete.
    private MuninExplorerListQuotaException? _copyQuota;

    private bool _confirmingEmpty;
    private bool _emptyInFlight;
    private ListActionFailure _emptyFailure;

    /// <summary>Why a copy did not finish. Incomplete is its own state: the new list exists.</summary>
    private enum CopyFailure
    {
        None = 0,
        Failed,
        Throttled,
        Incomplete,
        IncompleteElsewhere,
        SwitchFailed
    }

    private string CopyToggleId => $"munin-explorer-copy-toggle-{_instance}";

    private string CopyListNameId => $"munin-explorer-copy-name-{_instance}";

    private string CopyNameProblemId => $"munin-explorer-copy-problem-{_instance}";

    private string CopyNoteId => $"munin-explorer-copy-note-{_instance}";

    private string EmptyButtonId => $"munin-explorer-empty-list-{_instance}";

    private string ConfirmEmptyId => $"munin-explorer-confirm-empty-{_instance}";

    private string? CopyNameMessage => NameProblemMessage(_copyNameProblem);

    /// <summary>The copy's field is described by the note, and by the refusal when there is one.</summary>
    private string CopyNameDescribedBy =>
        CopyNameMessage is null ? CopyNoteId : $"{CopyNoteId} {CopyNameProblemId}";

    private string? CopyMessage => _copyFailure switch
    {
        CopyFailure.Throttled => T.RateLimitError,
        CopyFailure.Failed => T.SaveError,
        CopyFailure.Incomplete => WithCopyQuota(T.CopyIncomplete),
        CopyFailure.IncompleteElsewhere => WithCopyQuota(T.CopyIncompleteElsewhere(_incompleteCopyName)),
        CopyFailure.SwitchFailed => T.ListLoadError,
        _ => null
    };

    private string WithCopyQuota(string sentence) => _copyQuota is { } quota ? $"{sentence} {T.ListQuota(quota)}" : sentence;

    private string? EmptyingMessage => _emptyFailure switch
    {
        ListActionFailure.Throttled => T.RateLimitError,
        ListActionFailure.Failed => T.ListActionError,
        _ => null
    };

    private void ForgetCopyAndEmptyFailures()
    {
        _copyFailure = CopyFailure.None;
        _copyQuota = null;
        _emptyFailure = ListActionFailure.None;
    }

    private void ForgetCopyAndEmptyControls()
    {
        _copying = false;
        _copyName = "";
        _copyNameProblem = SaveNameProblem.None;
        _confirmingEmpty = false;
    }

    // Refused on an empty list, as sharing is: aria-disabled leaves the press reaching here.
    private void ToggleCopyingFromControl(MouseEventArgs released)
    {
        if (ShownListIsEmpty || ShownList is not { } shown)
        {
            return;
        }

        Toggle(released, ref _copying);

        if (_copying)
        {
            _copyName = T.DefaultCopyName(shown.Name);
            _copyNameProblem = SaveNameProblem.None;
        }
    }

    // Refused while the copy is out, as the rename form's is; back to «Flere valg» that opened it.
    private void CancelCopying()
    {
        if (!_copying || _copyInFlight)
        {
            return;
        }

        _copying = false;
        _copyName = "";
        _copyNameProblem = SaveNameProblem.None;
        _readerMoves++;
        _menuFocus = MenuFocus.Toggle;
    }

    private void CloseCopyingOnEscape(KeyboardEventArgs pressed)
    {
        if (pressed.Key == "Escape")
        {
            CancelCopying();
        }
    }

    private void ToggleConfirmingEmptyFromControl(MouseEventArgs released)
    {
        if (ShownListIsEmpty || _shownList is null)
        {
            return;
        }

        Toggle(released, ref _confirmingEmpty);
    }

    /// <summary>
    /// Copies every variable on screen into a new list, then shows it. No annotations: no bulk write.
    /// </summary>
    private async Task CopyListAsync()
    {
        if (State is null || _shownList is not { } source || ShownListIsEmpty || _copyInFlight)
        {
            return;
        }

        var name = _copyName.Trim();
        var sourceName = ShownList?.Name ?? "";
        var movesAtStart = _shownListMoves;
        var reader = State.Reader;

        ForgetFailures();
        _copyNameProblem = SaveNameProblem.None;
        _copyInFlight = true;
        _formsOpenAtCopy = OpenForms();
        _movesAtCopy = _readerMoves;

        VariableList? created = null;
        IReadOnlyList<VariableListItem> leftOut = [];

        try
        {
            _copyNameProblem = await NameProblemAsync(name);

            if (_copyNameProblem != SaveNameProblem.None)
            {
                return;
            }

            // Gone in another tab: no copy at all beats one that silently holds nothing.
            if (await ReadWholeListAsync(source) is not { } items)
            {
                await LeaveGoneListAsync(source, reader);
                return;
            }

            created = await State.CreateAsync(name);

            if (created is null)
            {
                return;
            }

            // The source stays active through the writes, so the save buttons never write to a copy
            // that is not on screen; the sibling save of a shared list does the same.
            if (await AddEveryItemAsync(created.Id, items) is not { } refused)
            {
                _copyFailure = CopyFailure.Incomplete;
            }
            else if (refused.Count > 0 && refused.Count == items.Count && await DiscardUnfilledAsync(created.Id))
            {
                SayRowsLeftOut(sourceName, made: false, refused, reader);
                return;
            }
            else
            {
                leftOut = refused;
            }
        }
        catch (MuninExplorerListQuotaException ex)
        {
            Log?.LogWarning(ex, "Munin's list quota refused copying list {ListId}", source);

            if (created is null)
            {
                _quotaRefusal = ex;
            }
            else
            {
                _copyQuota = ex;
                _copyFailure = CopyFailure.Incomplete;
            }
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused copying list {ListId}", source);
            _copyFailure = created is null ? CopyFailure.Throttled : CopyFailure.Incomplete;
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            Log?.LogWarning(ex, "the API refused copying list {ListId} as unauthorised", source);
            _copyFailure = created is null ? CopyFailure.Failed : CopyFailure.Incomplete;
        }
        catch (Exception ex)
        {
            // Uncaught, this takes the circuit with it. The name the reader typed stays out of the log.
            Log?.LogError(ex, "could not copy list {ListId}", source);
            _copyFailure = created is null ? CopyFailure.Failed : CopyFailure.Incomplete;
        }
        finally
        {
            _copyInFlight = false;
        }

        if (created is null)
        {
            return;
        }

        SayRowsLeftOut(created.Name, made: true, leftOut, reader);

        // A reader who chose another list meanwhile stays on it, even one who came back to the source.
        if (_shownListMoves != movesAtStart)
        {
            if (_copyFailure == CopyFailure.Incomplete)
            {
                _copyFailure = CopyFailure.IncompleteElsewhere;
                _incompleteCopyName = created.Name;
            }

            await CountTheAddsAsync(created.Id);
            await LeaveAListDeletedElsewhereAsync();
            return;
        }

        // Nothing is rolled back: the copy is shown with whatever landed, and the alert says so.
        _shownList = created.Id;
        _shownListMoves++;
        _pageNumber = 1;
        ForgetListControls();

        // The switch and the refresh each raise a reload of the copy's page; it is read once, below.
        _holdingReloads = true;

        // Before the switch, as in ChooseListAsync: the holder names the copy active even when it throws.
        try
        {
            await State.SetActiveListAsync(created.Id);
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused the switch to the copy {ListId}", created.Id);
            SayTheSwitchFailed(CopyFailure.Throttled);
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            Log?.LogWarning(ex, "the API refused the switch to the copy {ListId} as unauthorised", created.Id);
            SayTheSwitchFailed(CopyFailure.SwitchFailed);
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not switch to the copy {ListId}", created.Id);
            SayTheSwitchFailed(CopyFailure.SwitchFailed);
        }

        // Only a whole copy that is now on screen is said; an incomplete one or a failed switch has its alert.
        if (_copyFailure == CopyFailure.None && leftOut.Count == 0)
        {
            SayListAction(T.ListCopied(created.Name));
        }

        await CountTheAddsAsync(created.Id);
        _holdingReloads = false;
        await LoadPageAsync();

        // The form folded with the list switch; focus goes to the picker that names the copy, as after a create.
        _focusAfterCopy = true;
    }

    // Not _failed: the rows are read again once the lists are, which clears it. Incomplete says more.
    private void SayTheSwitchFailed(CopyFailure failure)
    {
        if (_copyFailure != CopyFailure.Incomplete)
        {
            _copyFailure = failure;
        }
    }

    // The adds were made while the new list was not active, so the holder counted none of them.
    // Shared with saving a shared list, which writes the same way (Fhi.Metadata-60skm).
    private async Task CountTheAddsAsync(Guid list)
    {
        try
        {
            await State!.RefreshAsync();
        }
        catch (Exception ex)
        {
            Log?.LogWarning(ex, "could not read the lists again after adding to {ListId}", list);
        }
    }

    // The holder forgets a list the refresh no longer has; the view has to stop showing it too. Asked as a press is, which it
    // comes from: another surface may have begun the lists read, and the next list is picked from its answer. With none shown
    // as well: a render between the answer and this has stopped showing the list already.
    private async Task LeaveAListDeletedElsewhereAsync()
    {
        var shown = _shownList;

        if (State is { } state && !state.Lists.Any(l => l.Id == shown))
        {
            await PickAnotherListAsync(state, shown);
            await ShowActiveListAsync();
        }
    }

    // A failure is only logged: the list is deleted whatever this answers, and the page offers to read the lists again.
    private async Task PickAnotherListAsync(VariableListState state, Guid? deleted)
    {
        try
        {
            await state.EnsureActiveListAsync(readerAsked: true);
        }
        catch (Exception ex)
        {
            if (ex is MuninExplorerRateLimitedException or MuninExplorerUnauthorizedException)
            {
                Log?.LogWarning(ex, "the API refused picking another list after {ListId} was deleted", deleted);
            }
            else
            {
                Log?.LogError(ex, "could not pick another list after {ListId} was deleted", deleted);
            }
        }
    }

    /// <summary>
    /// Empties the list on screen once confirmed, unnarrowed by the ticked kilder. Its name stays.
    /// </summary>
    private async Task EmptyListAsync()
    {
        if (State is null || _shownList is not { } list || ShownListIsEmpty || _emptyInFlight)
        {
            return;
        }

        _confirmingEmpty = false;
        ForgetFailures();
        _emptyInFlight = true;
        var reader = State.Reader;

        try
        {
            if (await ReadWholeListAsync(list) is not { } items)
            {
                await LeaveGoneListAsync(list, reader);
                return;
            }

            // Through the holder, which drops the removed ids from its membership, so the search
            // rows' save buttons redraw as unsaved.
            foreach (var chunk in items.Chunk(IMuninExplorerClient.MaxVariablesPerBatch))
            {
                // By item from an API that names items, by variable from one that does not.
                var removed = chunk.All(i => i.ItemId is not null)
                    ? await State.RemoveItemsAsync(list, [.. chunk.Select(VariableDatasamlingKey.Of)])
                    : await State.RemoveVariablesAsync(list, [.. chunk.Select(i => i.VariableId).Distinct()]);

                if (!removed)
                {
                    _emptyFailure = ListActionFailure.Failed;
                    break;
                }

                foreach (var item in chunk)
                {
                    ForgetNotesFor(list, VariableDatasamlingKey.Of(item));
                }
            }
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused emptying list {ListId}", list);
            _emptyFailure = ListActionFailure.Throttled;
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            Log?.LogWarning(ex, "the API refused emptying list {ListId} as unauthorised", list);
            _emptyFailure = ListActionFailure.Failed;
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not empty list {ListId}", list);
            _emptyFailure = ListActionFailure.Failed;
        }
        finally
        {
            _emptyInFlight = false;
        }

        if (_shownList != list)
        {
            return;
        }

        _pageNumber = 1;
        await LoadPageAsync();
    }
}
