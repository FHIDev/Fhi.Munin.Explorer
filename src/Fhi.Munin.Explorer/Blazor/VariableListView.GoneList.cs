namespace Fhi.Munin.Explorer.Blazor;

// A list the reader deleted in another tab, found gone by the answer to a read or a press (Fhi.Metadata-l9l2n.257).
public sealed partial class VariableListView
{
    private string? _goneListName;

    // Whoever forgets the list picks the next one itself, so the notice of it does nothing more here.
    private bool _handlesGoneList;

    // The list a link to one is opening: the link has its own answer when it is gone.
    private Guid? _linkOpens;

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
        var outer = _handlesGoneList;

        ForgetFailures();
        _handlesGoneList = true;

        try
        {
            state.ForgetDeletedList(list);
            await LeaveAListDeletedElsewhereAsync();
        }
        finally
        {
            _handlesGoneList = outer;
        }

        // Last: the next list may be gone too, and the one the reader asked for is the one to name.
        if (state.Reader == reader)
        {
            _goneListName = name ?? _goneListName;
        }
    }

    // A save button found the shown list gone, and said so there: this view only has to stop showing it.
    private bool ShownListForgottenElsewhere(State.VariableListState.ListChange? change) =>
        change?.ListId is { } id && id == _shownList && id != _linkOpens && !_handlesGoneList && !_retryingLists && !_holdingReloads
        && State is { IsAuthenticated: true, HasLoaded: true } && !Lists.Any(l => l.Id == id);
}
