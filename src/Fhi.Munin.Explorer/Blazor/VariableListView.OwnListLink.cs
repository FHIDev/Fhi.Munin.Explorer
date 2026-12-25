using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>A link that opens one of the reader's own lists (Fhi.Metadata-9huq2.61).</summary>
public sealed partial class VariableListView
{
    /// <summary>
    /// One of the reader's own lists to open, by the id <c>GET api/explorer/my/lists</c> gives it, or null.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Signed in, the list is shown when it is one of the reader's,
    /// and the view says it was not found when it is not; while a <see cref="ShareCode"/> is open, the shared list stays.
    /// In each case <see cref="OwnListIdChanged"/> then reports null, so a host writing the id into its address can drop it.
    /// While the reader's lists cannot be read, or the switch to the list fails, the id waits, and is followed once a read,
    /// or the retry, succeeds. An id set again after null is followed again. An id not among the lists read so far has the
    /// lists read once more before it is said to be not found, so a list made since, elsewhere, opens. A list among them
    /// whose page read finds it deleted elsewhere is said to be not found as well, and leaves the list picker.
    /// </para>
    /// <para>
    /// Signed out nothing is reported, so the id stays where the host keeps it until the reader signs in. With the
    /// browser list on, the view says above it that signing in opens the list.
    /// </para>
    /// </remarks>
    [Parameter] public Guid? OwnListId { get; set; }

    /// <summary>Raised with null once <see cref="OwnListId"/> has been opened, found missing, or set aside for an open shared list.</summary>
    [Parameter] public EventCallback<Guid?> OwnListIdChanged { get; set; }

    private Guid? _followedOwnListId;

    // Read again once per id, so a link to an unknown id does not ask for the lists on every render; the retry reads for itself.
    private Guid? _refreshedForOwnListId;

    // Kept apart from _failed, which every page read clears: the list on screen stays, and the failure with its retry beside it.
    private bool _ownListReadFailed;

    private bool OwnListReadFailed => _ownListReadFailed && State is { ListsReadFailed: true };

    // A view the explorer remounted meanwhile must not report for the id its successor now holds.
    private bool _disposed;

    // Said in the alert region until the reader's next action clears it, as every failure there is.
    private bool _ownListMissing;

    // Signed out, the link waits for sign-in; this sentence says so above the browser list.
    private bool OwnListAwaitsSignIn => OwnListId is not null && State?.IsAuthenticated != true;

    private async Task FollowOwnListIdAsync()
    {
        if (OwnListId is not { } id)
        {
            _followedOwnListId = null;
            _refreshedForOwnListId = null;
            _ownListReadFailed = false;
            return;
        }

        if (id == _followedOwnListId || State is not { IsAuthenticated: true })
        {
            return;
        }

        // A shared list wins, and the id still goes, so the address beside the code carries no private list.
        if (ShowsSharedList)
        {
            _followedOwnListId = id;
            await OwnListIdChanged.InvokeAsync(null);
            return;
        }

        // Not answered while the lists could not be read; that failure is said with its retry, which follows the id.
        if (_failed || State.ListsReadFailed || !State.HasLoaded)
        {
            _ownListReadFailed |= !_failed && State.ListsReadFailed;
            return;
        }

        _followedOwnListId = id;

        // The lists are read once per circuit, so a list made since, in another tab or on the host's form, is not in them.
        if (!Lists.Any(l => l.Id == id) && _refreshedForOwnListId != id && !await RefreshForOwnListAsync(id))
        {
            return;
        }

        if (Lists.Any(l => l.Id == id))
        {
            // Ended by the call that opens the list: a render meanwhile follows the same id, and returns above.
            var opening = ++_linkOpenings;

            try
            {
                if (!await OpenLinkedListAsync(id))
                {
                    // A switch that failed has not opened the list: the id waits for the retry, which follows it again.
                    _followedOwnListId = null;
                    return;
                }
            }
            finally
            {
                if (opening == _linkOpenings)
                {
                    _linkOpens = null;
                }
            }
        }
        else
        {
            ForgetFailures();
            _ownListMissing = true;
        }

        if (!_disposed && OwnListId == id)
        {
            await OwnListIdChanged.InvokeAsync(null);
        }
    }

    // False when the list's page could not be read.
    private async Task<bool> OpenLinkedListAsync(Guid id)
    {
        var before = _shownList;
        _linkOpens = id;

        if (_shownList != id)
        {
            await ShowListAsync(id);
        }

        // A switch the reader made meanwhile leaves the marker from an earlier read; they stay on the list they chose.
        if (_pageReadFoundNoList == id && _shownList == id)
        {
            await LeaveLinkedListDeletedElsewhereAsync(id, before);
            return true;
        }

        return !_failed;
    }

    // Still among the lists read, so only the page read finds it gone: back to the list shown before, else the first one.
    private async Task LeaveLinkedListDeletedElsewhereAsync(Guid id, Guid? before)
    {
        State!.ForgetGoneList(id);

        // A successor shares the state: switching it from here would point its save buttons at a list it does not show.
        if (_disposed)
        {
            return;
        }

        var back = before is { } shown && Lists.Any(l => l.Id == shown) ? shown : Lists.FirstOrDefault()?.Id;

        // The list gone back to may be deleted elsewhere too; each pass forgets one, so it ends.
        while (back is { } target)
        {
            _linkOpens = target;
            await ShowListAsync(target);

            if (_disposed || _shownList != target || _pageReadFoundNoList != target)
            {
                break;
            }

            State.ForgetGoneList(target);
            back = Lists.FirstOrDefault()?.Id;
        }

        // None left here, but maybe one made in the other tab: the lists are read again before the page says that there is none.
        if (back is null)
        {
            await LeaveAListDeletedElsewhereAsync();
        }

        _ownListMissing = true;
    }

    // False leaves the id waiting: a failed read is said with its retry, which follows the id again.
    private async Task<bool> RefreshForOwnListAsync(Guid id)
    {
        _refreshedForOwnListId = id;

        // Held: only the lists changed, so the read's notices need no page read of the list on screen, inside the mount's burst.
        _holdingReloads = true;

        try
        {
            await State!.ReloadListsAsync();
        }
        catch (Exception ex)
        {
            if (ex is MuninExplorerRateLimitedException or MuninExplorerUnauthorizedException)
            {
                Log?.LogWarning(ex, "the API refused the reader's lists for an own-list link");
            }
            else
            {
                Log?.LogError(ex, "could not read the reader's lists for an own-list link");
            }

            if (!_disposed && OwnListId == id)
            {
                ForgetFailures();
                _followedOwnListId = null;
                _ownListReadFailed = true;
            }

            return false;
        }
        finally
        {
            _holdingReloads = false;
        }

        // Signed out or dropped meanwhile: a sign-in reads the lists afresh, and the next parameter set follows the id.
        if (_disposed || OwnListId != id || State is not { HasLoaded: true })
        {
            if (_followedOwnListId == id)
            {
                _followedOwnListId = null;
            }

            return false;
        }

        return true;
    }
}
