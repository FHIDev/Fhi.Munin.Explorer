using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Display;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.State;

/// <summary>
/// Which (variable, datasamling) items are in the active list, held for the circuit rather than by
/// the row that draws the button.
/// </summary>
/// <remarks>
/// The result rows are redrawn whenever the facet counts change, so a row that remembered "saved"
/// itself would forget it on the next refiltering and show the wrong state for a variable that is
/// in the list. Membership therefore lives here, beside the lists themselves, and a row only asks.
/// </remarks>
public sealed partial class VariableListState
{
    private readonly HashSet<VariableDatasamlingKey> _saved = [];
    private Guid? _activeListId;
    private bool _membershipLoaded;

    /// <summary>The membership read walking pages right now, or <see langword="null"/> when none is.</summary>
    /// <remarks>
    /// The counterpart to <c>_readingFor</c> in <see cref="EnsureLoadedAsync"/>, and here for the same
    /// reason: several surfaces mount together and each one asks before any of them has finished. A
    /// task rather than a flag because the asker has to wait for the answer and not merely decline
    /// to ask again — a press that skipped a read still in flight would decide its direction from a
    /// set that is half filled.
    /// </remarks>
    private Task? _membershipRead;

    /// <summary>Which list <see cref="_membershipRead"/> is reading, so a switch is never joined.</summary>
    private Guid _membershipReadList;

    /// <summary>The list a save goes to. The reader's first list until something else picks one.</summary>
    public Guid? ActiveListId => _activeListId;

    /// <summary>
    /// Whether the variable is in the active list from any datasamling. A plain read with no request behind it.
    /// </summary>
    /// <remarks>Signed out with <c>MuninExplorer:Features:CodePicker</c> on, the list is the one in the reader's browser.</remarks>
    public bool IsSaved(Guid variableId) =>
        UsesBrowserList ? _browserKeys.Any(k => k.VariableId == variableId) : _saved.Any(key => key.VariableId == variableId);

    /// <summary>
    /// Whether this variable from this datasamling is in the active list. A plain read with no request
    /// behind it, because every row on screen calls it on every render.
    /// </summary>
    /// <remarks>Signed out with <c>MuninExplorer:Features:CodePicker</c> on, the list is the one in the reader's browser.</remarks>
    public bool IsSaved(VariableDatasamlingKey item) =>
        UsesBrowserList ? _browserKeys.Contains(item) : _saved.Contains(item);

    /// <summary>
    /// The active list's distinct variables and its rows, or null until its membership is read. A
    /// variable in two datasamlinger is one variable in two rows. (Fhi.Metadata-t7kx8)
    /// </summary>
    internal (int Variables, int Rows)? ActiveListCounts =>
        _membershipLoaded ? (_saved.Select(key => key.VariableId).Distinct().Count(), _saved.Count) : null;

    /// <summary>
    /// Picks the reader's first list as the active one and reads what is in it, so the rows know
    /// which variables are already saved before anybody presses anything.
    /// </summary>
    /// <remarks>
    /// Without this the set is empty until the first save, and a variable the reader saved
    /// yesterday renders as "not saved" — so the button offers to save it and the press takes it
    /// out instead. The label, the action and the state have to agree on the very first render.
    /// A reader with no list yet gets none made here: that happens on the first save, where it is
    /// something they asked for.
    /// <para>
    /// This overload is the ask a render makes, and it never retries a read that has already been
    /// refused. <see cref="Blazor.VariableSearch"/> calls it from <c>OnParametersSetAsync</c>,
    /// which runs on every parameter change and not only on the mount — so a retry here would send
    /// a fresh multi-page membership read alongside every search and every page turn, at the one
    /// moment the address is known to be over the per-address limit. The package deliberately does
    /// not retry on a shared <c>Retry-After</c>, and a repair path that did would rebuild the burst
    /// that caused the 429. The retry belongs to <see cref="ToggleSavedAsync(Guid, string, CancellationToken)"/>, which is a reader
    /// asking for something rather than a render happening.
    /// </para>
    /// </remarks>
    public Task EnsureActiveListAsync(CancellationToken cancellationToken = default) =>
        EnsureActiveListAsync(readerAsked: false, cancellationToken);

    /// <summary>Chooses which list saves go to, and reads what is already in it.</summary>
    public async Task SetActiveListAsync(Guid listId, CancellationToken cancellationToken = default)
    {
        if (_activeListId == listId && _membershipLoaded)
        {
            return;
        }

        _activeListId = listId;
        _membershipLoaded = false;

        // Cleared here, where the switch is: leaving the previous list's members answering
        // IsSaved while the new list is being walked would draw rows against a list nobody chose.
        // The read itself does not clear — see the remarks on ReadMembershipAsync.
        _saved.Clear();
        ForgetKilder();
        await LoadMembershipAsync(cancellationToken);
    }

    /// <summary>
    /// Puts the variable in the active list, or takes it out if it is already there. Returns what
    /// the variable's state is afterwards, so a caller need not ask again.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Creates a list first when the reader has none — helsedata's 118497 is this same action for a
    /// reader with nothing saved yet, and refusing until they have made a list somewhere else would
    /// make the button lie about what it does.
    /// </para>
    /// <para>
    /// This is the reader-initiated ask, so it is where a membership read that was refused gets
    /// read again. Two things follow from the repair happening inside the press, and both are
    /// deliberate. The direction is decided from the set as the reader saw it, captured before
    /// anything is awaited: a repair arriving mid-press must not turn the save the button offered
    /// into a delete of a variable the reader was trying to keep. And a repair that is refused
    /// again does not take the write down with it — the write is what was asked for, the read was
    /// not.
    /// </para>
    /// <para>
    /// This overload names no datasamling: it saves the variable's one open datasamling, which the API
    /// refuses for a variable in several, and it takes the variable out from every datasamling.
    /// Prefer the overload taking a <see cref="VariableDatasamlingKey"/>.
    /// </para>
    /// <para>
    /// When the active list was deleted elsewhere, nothing is written and the answer is false: the list leaves
    /// <see cref="Lists"/>, <see cref="Changed"/> is raised, and the next press goes to another list.
    /// </para>
    /// </remarks>
    public Task<bool> ToggleSavedAsync(
        Guid variableId,
        string nameForFirstList,
        CancellationToken cancellationToken = default) =>
        ToggleAsync(new VariableDatasamlingKey(variableId, null), byVariable: true, nameForFirstList, kilde: null, cancellationToken);

    /// <summary>
    /// Puts this variable from this datasamling in the active list, or takes it out if it is already
    /// there, leaving the same variable from any other datasamling as it was. Returns the item's
    /// state afterwards. Creates a first list as <see cref="ToggleSavedAsync(Guid, string, CancellationToken)"/> does.
    /// </summary>
    public Task<bool> ToggleSavedAsync(
        VariableDatasamlingKey item,
        string nameForFirstList,
        CancellationToken cancellationToken = default) =>
        ToggleAsync(item, byVariable: false, nameForFirstList, kilde: null, cancellationToken);

    /// <summary>
    /// The by-variable press, from a surface that knows the variable's kilde, so the tally can follow, and that says
    /// when the list was deleted elsewhere: <paramref name="listGone"/> is called then, and nothing was written.
    /// </summary>
    internal Task<bool> ToggleSavedAsync(
        Guid variableId,
        string nameForFirstList,
        KildeOfVariable? kilde,
        CancellationToken cancellationToken = default,
        Action? listGone = null) =>
        ToggleAsync(new VariableDatasamlingKey(variableId, null), byVariable: true, nameForFirstList, kilde, cancellationToken, listGone);

    /// <summary>The same press by item.</summary>
    internal Task<bool> ToggleSavedAsync(
        VariableDatasamlingKey item,
        string nameForFirstList,
        KildeOfVariable? kilde,
        CancellationToken cancellationToken = default,
        Action? listGone = null) =>
        ToggleAsync(item, byVariable: false, nameForFirstList, kilde, cancellationToken, listGone);

    private async Task<bool> ToggleAsync(
        VariableDatasamlingKey item,
        bool byVariable,
        string nameForFirstList,
        KildeOfVariable? kilde,
        CancellationToken cancellationToken,
        Action? listGone = null)
    {
        var variableId = item.VariableId;

        if (!IsAuthenticated)
        {
            return false;
        }

        // Same guard the list methods use: every await below is a point at which the reader can
        // sign out, and a continuation that wrote to _saved afterwards would put the previous
        // reader's variable back into the set the sign-out just cleared.
        var startedAt = _generation;

        // What the button said, read before the first await. Everything below acts on this and not
        // on _saved, because the membership read a line further down can fill the set in the middle
        // of the call: a variable already in the list, drawn as "save" because the mount's read was
        // refused, would otherwise be found saved here and removed — the press doing the exact
        // opposite of its label, which is the disagreement this whole path exists to prevent.
        var drawnAsSaved = byVariable ? IsSaved(variableId) : _saved.Contains(item);

        try
        {
            await EnsureActiveListAsync(readerAsked: true, cancellationToken);
        }
        catch (Exception e) when (_activeListId is not null && !cancellationToken.IsCancellationRequested)
        {
            _logger?.LogWarning(
                e, "could not refresh the membership of list {ListId}", _activeListId);

            // The list is known, so the write can go out; only the membership read failed. Letting
            // that throw would cost the reader the save as well as the labels, and the limiter is
            // the likeliest reason it failed — the case where losing the press is least excusable,
            // since the reader is being told to wait and try again. The labels stay wrong until an
            // ask gets an answer.
            //
            // This caller's own cancellation is not swallowed: nobody is left who asked for the write.
            // Another caller's is, when this press only waited for the read that one started.
        }

        if (!StillCurrent(startedAt))
        {
            return false;
        }

        // No list to pick, so this save makes one — the reader asked for somewhere to put it.
        if (!await EnsureFirstListAsync(nameForFirstList, startedAt, cancellationToken))
        {
            return false;
        }

        var listId = _activeListId!.Value;

        // The set is not maintained here: the calls record the write themselves, so a removal from any
        // other surface maintains it as well as this press does.
        var kilder = kilde is { } k ? new Dictionary<Guid, KildeOfVariable> { [variableId] = k } : null;
        var found = (drawnAsSaved, byVariable) switch
        {
            (true, true) => await RemoveVariablesAsync(listId, [variableId], cancellationToken),
            (false, true) => await AddVariablesAsync(listId, [variableId], kilder, cancellationToken),
            (true, false) => await RemoveItemsAsync(listId, [item], cancellationToken),
            (false, false) => await AddItemsAsync(listId, [item], kilder, cancellationToken),
        };

        // The call may well have succeeded on the server — it went out under the old token. It is
        // this circuit's copy that must not keep the answer, because the reader it belongs to is no
        // longer the one at the screen.
        if (!StillCurrent(startedAt))
        {
            return false;
        }

        // False is "no such list of yours": deleted elsewhere, so the next press goes to another list.
        if (!found)
        {
            listGone?.Invoke();
            ForgetGoneList(listId);
            return false;
        }

        RaiseChanged(listId, affectsRows: true);
        return byVariable ? IsSaved(variableId) : _saved.Contains(item);
    }

    // The first list while it is made, so a save pressed meanwhile waits for it rather than making a second one.
    private (int Reader, Task Task, CancellationToken Token)? _makingFirstList;

    /// <summary>Makes the reader's first list when none is active, or waits for the one being made. False when there is none.</summary>
    private async Task<bool> EnsureFirstListAsync(string name, int startedAt, CancellationToken cancellationToken)
    {
        while (StillCurrent(startedAt) && _activeListId is null
            && !await JoinAsync(_makingFirstList, startedAt, cancellationToken))
        {
            // Asked again after the wait: another waiter may have made the list, or be making it now.
            if (!StillCurrent(startedAt) || _activeListId is not null || InFlight(_makingFirstList, startedAt))
            {
                continue;
            }

            var making = MakeFirstListAsync(name, cancellationToken);
            _makingFirstList = (startedAt, making, cancellationToken);
            await making;
            break;
        }

        return StillCurrent(startedAt) && _activeListId is not null;
    }

    private async Task MakeFirstListAsync(string name, CancellationToken cancellationToken)
    {
        if (await CreateAsync(name, cancellationToken) is not { } created)
        {
            return;
        }

        try
        {
            await SetActiveListAsync(created.Id, cancellationToken);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            // A new list is empty, so a refused read of it loses nothing; the write must still go.
            _logger?.LogWarning(e, "could not read new list {ListId} before saving into it", created.Id);
        }
    }

    private static bool InFlight((int Reader, Task Task, CancellationToken Token)? started, int reader) =>
        started is { } work && work.Reader == reader && !work.Task.IsCompleted;

    /// <summary>Waits for work this reader already has in flight. False when there is none, or its own caller gave it up.</summary>
    private static async Task<bool> JoinAsync(
        (int Reader, Task Task, CancellationToken Token)? started, int reader, CancellationToken cancellationToken)
    {
        if (started is not { } work || !InFlight(started, reader))
        {
            return false;
        }

        try
        {
            await work.Task.WaitAsync(cancellationToken);
            return true;
        }
        catch (OperationCanceledException) when (work.Token.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>What <see cref="SaveAllAsync"/> wrote, and where. <c>Added</c> is null when the membership could not be read.</summary>
    public sealed record SaveAllResult(Guid ListId, string ListName, IReadOnlyList<Guid>? Added)
    {
        /// <summary>The items <see cref="SaveAllItemsAsync"/> added, or null on the terms <see cref="Added"/> is.</summary>
        public IReadOnlyList<VariableDatasamlingKey>? AddedItems { get; init; }
    }

    /// <summary>Saves all of <paramref name="variableIds"/> to the active list, making a first list if needed.</summary>
    /// <remarks>Names no datasamling, on the terms <see cref="AddVariablesAsync(Guid, IReadOnlyCollection{Guid}, CancellationToken)"/> does.</remarks>
    /// <returns>
    /// Null if nothing was saved, the reader changed, or the list was deleted elsewhere; that list then leaves <see cref="Lists"/>.
    /// </returns>
    public Task<SaveAllResult?> SaveAllAsync(
        IReadOnlyCollection<Guid> variableIds,
        string nameForFirstList,
        CancellationToken cancellationToken = default) =>
        SaveAllCoreAsync(variableIds.Select(id => new VariableDatasamlingKey(id, null)).ToList(), byVariable: true, nameForFirstList, cancellationToken);

    /// <summary>Saves all of <paramref name="items"/> to the active list, making a first list if needed.</summary>
    /// <returns>Null on the terms <see cref="SaveAllAsync"/> is.</returns>
    public Task<SaveAllResult?> SaveAllItemsAsync(
        IReadOnlyCollection<VariableDatasamlingKey> items,
        string nameForFirstList,
        CancellationToken cancellationToken = default) =>
        SaveAllCoreAsync(items, byVariable: false, nameForFirstList, cancellationToken);

    /// <summary>
    /// Either save above, for a surface that says when the list was deleted elsewhere: <paramref name="listGone"/> is
    /// called then.
    /// </summary>
    internal Task<SaveAllResult?> SaveEveryRowAsync(
        IReadOnlyCollection<VariableDatasamlingKey> items, bool byVariable, string nameForFirstList, Action listGone) =>
        SaveAllCoreAsync(items, byVariable, nameForFirstList, CancellationToken.None, listGone);

    private async Task<SaveAllResult?> SaveAllCoreAsync(
        IReadOnlyCollection<VariableDatasamlingKey> items,
        bool byVariable,
        string nameForFirstList,
        CancellationToken cancellationToken,
        Action? listGone = null)
    {
        // Nothing to put anywhere, so no first list is made for it.
        if (!IsAuthenticated || items.Count == 0)
        {
            return null;
        }

        var startedAt = _generation;

        try
        {
            await EnsureActiveListAsync(readerAsked: true, cancellationToken);
        }
        catch (Exception e) when (_activeListId is not null && !cancellationToken.IsCancellationRequested)
        {
            // As in ToggleSavedAsync: the write can go out, the API skips what the list already holds.
            _logger?.LogWarning(
                e, "could not refresh the membership of list {ListId}", _activeListId);
        }

        if (!StillCurrent(startedAt))
        {
            return null;
        }

        if (!await EnsureFirstListAsync(nameForFirstList, startedAt, cancellationToken))
        {
            return null;
        }

        var listId = _activeListId!.Value;
        var listName = _lists.FirstOrDefault(l => l.Id == listId)?.Name ?? nameForFirstList;
        var added = !_membershipLoaded
            ? null
            : byVariable
                ? items.Where(i => !IsSaved(i.VariableId)).Distinct().ToList()
                : items.Where(i => !_saved.Contains(i)).Distinct().ToList();

        foreach (var batch in items.Chunk(IMuninExplorerClient.MaxVariablesPerBatch))
        {
            var accepted = byVariable
                ? await AddVariablesAsync(listId, [.. batch.Select(i => i.VariableId)], cancellationToken)
                : await AddItemsAsync(listId, batch, kilder: null, cancellationToken);

            if (!StillCurrent(startedAt))
            {
                return null;
            }

            // As in ToggleAsync: the list is gone.
            if (!accepted)
            {
                listGone?.Invoke();
                ForgetGoneList(listId);
                return null;
            }
        }

        // The ids carry no kilde, so the tally the add dropped is read back once rather than left
        // blank under the list view's kilde filter (Fhi.Metadata-5s4uj). The save stands either way.
        if (_kilderStale && _activeListId == listId)
        {
            _membershipLoaded = false;

            try
            {
                await LoadMembershipAsync(cancellationToken);
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested)
            {
                _logger?.LogWarning(e, "could not read list {ListId} back after saving a search result", listId);
            }
        }

        // With the membership unknown the add counted every id as new; the API's own count corrects it.
        if (added is null && StillCurrent(startedAt))
        {
            try
            {
                await RefreshAsync(cancellationToken);
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested)
            {
                _logger?.LogWarning(e, "could not read the lists' counts back after saving a search result");
            }
        }

        return new SaveAllResult(listId, listName, added?.Select(i => i.VariableId).Distinct().ToList()) { AddedItems = added };
    }

    /// <summary>Those of the rows the list has: none when another list is active, all while its own rows are unread.</summary>
    internal IReadOnlyCollection<VariableDatasamlingKey> RowsHeld(
        Guid listId, IReadOnlyCollection<VariableDatasamlingKey> rows, bool byVariable)
    {
        if (_activeListId != listId)
        {
            return [];
        }

        if (!_membershipLoaded)
        {
            return rows;
        }

        if (!byVariable)
        {
            return [.. rows.Where(_saved.Contains)];
        }

        var variables = _saved.Select(key => key.VariableId).ToHashSet();
        return [.. rows.Where(row => variables.Contains(row.VariableId))];
    }

    /// <summary>
    /// Notes an accepted write against the membership set, which is the active list's, and answers
    /// with how many memberships it made or broke — what the list's count moves by.
    /// </summary>
    // A write addressed to any other list is dropped: VariableListView writes to the list it is
    // showing, which is the active one only while the two agree. startedAt carries the same
    // sign-out guard the press above carries (Fhi.Metadata-ehghv).
    private int RecordMembership(
        Guid listId,
        IReadOnlyCollection<VariableDatasamlingKey> items,
        bool saved,
        int startedAt,
        IReadOnlyDictionary<Guid, KildeOfVariable>? kilder = null)
    {
        if (!StillCurrent(startedAt) || listId != _activeListId)
        {
            // Zero rather than the batch size: nothing here knows what that other list already
            // held, and a guess stands until something reads the lists again.
            return 0;
        }

        // Both directions are safe against a set a membership read filled underneath: adding an id
        // the list already holds and removing one it does not are no-ops on the API's side, and
        // no-ops here too — so the change in size is what the API did, and what the count moves by.
        var before = _saved.Count;
        List<VariableDatasamlingKey> changed = [.. items.Distinct().Where(key => _saved.Contains(key) != saved)];

        if (saved)
        {
            _saved.UnionWith(items);
        }
        else
        {
            _saved.ExceptWith(items);
        }

        MoveKildeTally(changed, saved, kilder);

        return _saved.Count - before;
    }

    internal async Task EnsureActiveListAsync(bool readerAsked, CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated || (_activeListId is not null && _membershipLoaded))
        {
            return;
        }

        if (_activeListId is not null)
        {
            // A list is already chosen and its membership is not here yet.
            if (InFlightMembershipRead() is { } inFlight)
            {
                // Someone else is already reading this same list. Wait for their answer rather than
                // sending a second walk of it — the mount has several surfaces asking at once, and
                // this is the burst the limiter counts.
                await inFlight;

                return;
            }

            if (!readerAsked)
            {
                // Nothing is in flight, so an earlier read failed. Read it again only for a reader
                // who asked — see the remarks on the public overload for why a render must not.
                return;
            }

            // Read that list again rather than falling back to the first one, which is not
            // necessarily the one the reader — or another surface — chose.
            await LoadMembershipAsync(cancellationToken);

            return;
        }

        // The same rule for a refused lists read: its failure raises Changed, so a render retrying it is a storm.
        if (ListsReadFailed && !readerAsked)
        {
            return;
        }

        var startedAt = _generation;

        if (readerAsked)
        {
            await LoadForPressAsync(startedAt, cancellationToken);
        }
        else
        {
            await EnsureLoadedAsync(cancellationToken);

            // Another surface's read is out: the first of the old lists may be gone too, so its answer is picked from.
            if (ListsOutdated && IsReadingLists)
            {
                return;
            }
        }

        if (!StillCurrent(startedAt))
        {
            return;
        }

        // Chosen or made while the lists were read.
        if (_activeListId is not null)
        {
            await EnsureActiveListAsync(readerAsked, cancellationToken);
            return;
        }

        if (_lists.FirstOrDefault() is { } first)
        {
            await SetActiveListAsync(first.Id, cancellationToken);
        }
    }

    // A press waits for a read another surface started: an empty _lists is no answer while it is out. That read may have
    // begun before what outdated the lists, so they are asked for after it too.
    private async Task LoadForPressAsync(int startedAt, CancellationToken cancellationToken)
    {
        while (InFlight(_listsRead, startedAt))
        {
            await JoinAsync(_listsRead, startedAt, cancellationToken);
        }

        await EnsureLoadedAsync(cancellationToken);
    }

    /// <summary>
    /// The membership read still running, or <see langword="null"/> when there is none to join.
    /// </summary>
    /// <remarks>
    /// A finished read — one that filled the set and one that threw alike — is dropped here rather
    /// than in the read's own <c>finally</c>. An <c>async</c> method that throws before its first
    /// await has already run its <c>finally</c> by the time the faulted task is handed back and
    /// assigned, so clearing there would latch that task: every later ask would join a failure
    /// instead of reading again.
    /// </remarks>
    private Task? InFlightMembershipRead()
    {
        if (_membershipRead is { IsCompleted: false })
        {
            return _membershipRead;
        }

        _membershipRead = null;
        return null;
    }

    /// <summary>
    /// Reads every page of the active list, or joins the read already doing so.
    /// </summary>
    private Task LoadMembershipAsync(CancellationToken cancellationToken)
    {
        if (!IsAuthenticated || _activeListId is null || _membershipLoaded)
        {
            return Task.CompletedTask;
        }

        var listId = _activeListId.Value;

        // Joined only when it is reading the list being asked about: a read left over from a list
        // the reader has since switched away from answers a question nobody is asking.
        if (InFlightMembershipRead() is { } inFlight && _membershipReadList == listId)
        {
            return inFlight;
        }

        _membershipReadList = listId;
        _membershipRead = ReadMembershipAsync(listId, cancellationToken);

        return _membershipRead;
    }

    /// <summary>
    /// Walks every page of one list, because the answer this feeds is "is this one variable in it",
    /// and a half-read list answers that wrongly for everything it did not reach.
    /// </summary>
    /// <remarks>
    /// The pages are collected into a set of this read's own and swapped into <see cref="_saved"/>
    /// only once the walk is complete. Writing into the shared set as the pages arrive would leave
    /// a read that threw partway through having published half a list, and would let two reads
    /// overlapping — ordinary, since every ask can start one — truncate each other: the loop stops
    /// on the count reaching <c>TotalCount</c>, so a set another read had emptied underneath would
    /// make this one walk past its real end and then latch a set with pages missing as loaded.
    /// </remarks>
    private async Task ReadMembershipAsync(Guid listId, CancellationToken cancellationToken)
    {
        const int pageSize = 1000; // The API's own ceiling — fewer round trips for a long list.
        var page = 1;
        var startedAt = _generation;
        var found = new HashSet<VariableDatasamlingKey>();

        // Tallied here rather than by a call of its own: this walk already reads every page of the
        // list, kildeId and kildeName travel on each entry, and a tally taken anywhere cheaper
        // would be one taken over a page. Collected alongside `found` and published with it.
        var kilder = new Dictionary<Guid, KildeTally>();
        var kildeOf = new Dictionary<Guid, Guid?>();

        while (true)
        {
            // Deliberately unfiltered, whatever the reader has ticked: this walk is what the kilde
            // tally is built from, and a narrowed walk would leave the sidebar listing only the
            // kilde already chosen — no way back to the others.
            var result = await _client
                .GetMyListVariablesAsync(listId, page, pageSize, cancellationToken: cancellationToken);

            // A sign-out between pages ends the read: the rest of this list is not this reader's.
            // So does a switch to another list, whose own read owns the set now.
            if (!StillCurrent(startedAt) || _activeListId != listId)
            {
                return;
            }

            // Null is "no such list of yours" — the list went away in another tab. Stop rather than
            // loop, and leave membership empty rather than half-read.
            if (result is null)
            {
                break;
            }

            foreach (var item in result.Items)
            {
                // Only an entry this walk has not seen before is tallied. The list can be written
                // to in another tab while these pages are read, and an entry that drifts across a
                // page boundary arrives twice — deduplicated in the set, doubled in the counts.
                if (!found.Add(VariableDatasamlingKey.Of(item)))
                {
                    continue;
                }

                kildeOf[item.VariableId] = item.KildeId;

                if (item.KildeId is not { } kildeId)
                {
                    continue;
                }

                // Trimmed rather than `??`, as the two Kilde columns are: a name the read model
                // leaves out arrives as null or as "", and `??` only catches the first. Empty
                // when the entry carries neither; the panel is what names that one.
                var kildeName = DisplayText.Trimmed(item.KildeName)
                                ?? DisplayText.Trimmed(item.KildeShortName) ?? "";

                // A later entry's name fills in for an earlier one that had neither, so one
                // nameless entry cannot leave a kilde the list does name unnamed in the sidebar.
                kilder[kildeId] = kilder.TryGetValue(kildeId, out var tally)
                    ? tally with
                    {
                        Count = tally.Count + 1,
                        Name = tally.Name.Length > 0 ? tally.Name : kildeName,
                    }
                    : new KildeTally(kildeName, 1);
            }

            if (result.Items.Count == 0 || found.Count >= result.TotalCount)
            {
                break;
            }

            page++;
        }

        _saved.Clear();
        _saved.UnionWith(found);

        // Published with the set and on the same terms: a walk that returned early published
        // neither, so the sidebar cannot read a half-filled tally as the list's own kilder.
        _kilder.Clear();
        _kilder.AddRange(kilder.Select(k => new KildeInList(k.Key, k.Value.Name, k.Value.Count)));
        _kildeOf.Clear();

        foreach (var (variableId, kildeId) in kildeOf)
        {
            _kildeOf[variableId] = kildeId;
        }

        _kilderStale = false;

        _membershipLoaded = true;
        RaiseChanged(listId, affectsRows: true);
    }

    /// <summary>One kilde's running total while the walk is under way.</summary>
    private readonly record struct KildeTally(string Name, int Count);
}
