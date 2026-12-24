using Microsoft.AspNetCore.Components;

namespace Fhi.Munin.Explorer.Blazor;

// A list the reader deleted in another tab, found gone by the answer to a read or a press (Fhi.Metadata-l9l2n.257).
public sealed partial class VariableListView
{
    private string? _goneListName;

    // Whoever forgets the list picks the next one itself, so the notice of it does nothing more here. Counted: they overlap.
    private int _handlingGoneLists;

    private bool _focusAfterGone;

    // The list a link to one is opening: the link has its own answer when it is gone.
    private Guid? _linkOpens;
    private int _linkOpenings;

    /// <summary>Takes a list the API no longer has out of the picker, shows the next one and says so.</summary>
    /// <param name="list">The list the API answered «no such list» for.</param>
    /// <param name="reader">Who asked: an answer to the last reader names a list this one must not see.</param>
    private async Task LeaveGoneListAsync(Guid list, int reader)
    {
        if (_disposed || State is not { IsAuthenticated: true } state || state.Reader != reader)
        {
            return;
        }

        var name = state.Lists.FirstOrDefault(l => l.Id == list)?.Name;

        // Left already: a second answer must not clear the sentence the first one said.
        if (name is null && _shownList != list)
        {
            return;
        }

        ForgetFailures();
        _handlingGoneLists++;

        try
        {
            state.ForgetDeletedList(list);
            await LeaveAListDeletedElsewhereAsync();
        }
        finally
        {
            _handlingGoneLists--;
        }

        // Last: the next list may be gone too, and the one the reader asked for is the one to name.
        if (state.Reader == reader)
        {
            _goneListName = name ?? _goneListName;
            FocusAfterGoneList();
        }
    }

    // «Flere valg» may leave with the list, so a focus still owed to it from the question closing is dropped.
    private void FocusAfterGoneList()
    {
        _focusAfterGone = true;
        _menuFocus = _menuFocus == MenuFocus.Toggle ? MenuFocus.None : _menuFocus;
    }

    // The control the reader pressed may have gone with the list. Moved only when the focus was lost with it.
    private (string Id, ElementReference Element)? TakeGoneFocusTarget()
    {
        var gone = _focusAfterGone;
        _focusAfterGone = false;

        return !gone || ShowsSharedList || State?.IsAuthenticated != true ? null
            : _shownList is not null ? (MenuToggleId, _menuToggle)
            : (CreateToggleId, _createToggle);
    }

    // A save button found the shown list gone, and said so there: this view only has to stop showing it.
    private bool ShownListForgottenElsewhere(State.VariableListState.ListChange? change) =>
        change?.ListId is { } id && id == _shownList && id != _linkOpens && _handlingGoneLists == 0 && !_retryingLists && !_holdingReloads
        && State is { IsAuthenticated: true, HasLoaded: true } && !Lists.Any(l => l.Id == id);
}
