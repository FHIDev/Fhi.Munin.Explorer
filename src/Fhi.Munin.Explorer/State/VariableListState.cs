using System.Net;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Logging;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.State;

/// <summary>
/// The one place the signed-in user's variable lists live for the lifetime of a circuit, and, with
/// <c>MuninExplorer:Features:CodePicker</c> on, the signed-out reader's list kept in their browser. Every
/// surface that reads or writes them — the save action in the result list, the list view, the
/// download — resolves this same instance and is told when the others change it.
/// </summary>
/// <remarks>
/// <para>
/// Scoped, which in Blazor Server means one per circuit: two components on the same page share an
/// instance, two browser tabs do not. That is the boundary the data already has, since every
/// <c>my/lists</c> endpoint answers for the user the token names.
/// </para>
/// <para>
/// Whether the user is signed in is told to this service by the host, through the root component's
/// <c>IsAuthenticated</c> parameter. It is deliberately not discovered by calling the API and
/// reading 401 as "signed out": that spends a failed request on every render for every signed-out
/// reader, and it folds three different situations — no session, expired token, Munin down — into
/// one answer. <see cref="IsAuthenticated"/> defaults to <see langword="false"/>, so a host that
/// forgets the parameter gets no lists rather than unauthorised calls.
/// </para>
/// </remarks>
public sealed partial class VariableListState(
    IMuninExplorerClient client,
    ILogger<VariableListState>? logger = null)
{
    private readonly IMuninExplorerClient _client = client;

    // Defaulted for the tests, which new this up directly; AddMuninExplorer's AddLogging is what
    // makes it resolvable through the container. Guarded so a host's failing sink costs a log line
    // rather than the circuit — see ExplorerLog.
    private readonly ILogger? _logger = ExplorerLog.Guard(logger);

    private IReadOnlyList<VariableList> _lists = [];
    private bool _loaded;

    // Signs that Munin's lists may be others than these: a create without an answer, or a list gone. Beside them, how
    // many of them the last read came after.
    private int _outdatedSigns;
    private int _outdatedSignsRead;

    // The form's creates without an answer: the name, and the lists known then. One with that name and not among them is
    // the one it made.
    private readonly List<(string Name, IReadOnlyList<Guid> Known)> _unansweredCreates = [];

    // Which reader's read is in flight, not merely whether one is: a read the previous reader
    // started must neither turn the next reader's away nor end theirs when it lands.
    private int? _readingFor;
    private int _generation;

    // No await in this class, in any of its files, leaves the captured context: every write and Changed must land
    // on the circuit's dispatcher, where every render reads them (Fhi.Metadata-emsc0.3.28).

    /// <summary>Raised after any change, so every surface can re-render without refetching. What
    /// changed is the argument rather than a property beside it: a handler that reads it after an await could
    /// otherwise read the next raise's. Raised on the context the call that changed the state started on.</summary>
    public event Action<ListChange?>? Changed;

    /// <summary>Which list a <see cref="Changed"/> named, and whether it could have altered its rows.</summary>
    /// <param name="ListId">The list, or <see langword="null"/> when the change names none in particular.</param>
    /// <param name="AffectsRows">False for a rename or a brand-new list — neither touches a row.</param>
    public readonly record struct ListChange(Guid? ListId, bool AffectsRows);

    /// <summary>Raises <see cref="Changed"/> with what it was raised for.</summary>
    private void RaiseChanged(Guid? listId, bool affectsRows) =>
        Changed?.Invoke(new ListChange(listId, affectsRows));

    /// <summary>
    /// Whether the host says the reader is signed in. False until the host says otherwise — see the
    /// remarks on the class for why this is told rather than discovered.
    /// </summary>
    public bool IsAuthenticated { get; private set; }

    internal CodeSaves CodeSaves { get; } = new();

    internal RowWrites RowWrites { get; } = new();

    /// <summary>The lists as last read. Empty for a signed-out reader, always.</summary>
    public IReadOnlyList<VariableList> Lists => _lists;

    /// <summary>Whether <see cref="Lists"/> is an answer, so an empty one means the reader has none.</summary>
    internal bool HasLoaded => _loaded;

    /// <summary>Whether a read of <see cref="Lists"/> is in flight, whichever surface started it.</summary>
    internal bool IsReadingLists => _readingFor == _generation;

    /// <summary>Whether the last read of <see cref="Lists"/> failed, so an empty one is not an answer.</summary>
    internal bool ListsReadFailed { get; private set; }

    /// <summary>Whether Munin's lists may be others than <see cref="Lists"/>: a create got no answer, or a list was gone.</summary>
    internal bool ListsOutdated => _outdatedSigns != _outdatedSignsRead;

    /// <summary>
    /// The last list a save of each shared list made and did not fill, by the code it came from: the next press with the
    /// same name fills it. This reader's only, and kept here, since the view is taken down when the reader changes tab.
    /// </summary>
    internal Dictionary<string, VariableList> HalfSavedShared { get; } = [];

    /// <summary>Set by the root component from its parameter. Signing out drops what was loaded.</summary>
    public void SetAuthenticated(bool isAuthenticated)
    {
        if (IsAuthenticated == isAuthenticated)
        {
            return;
        }

        IsAuthenticated = isAuthenticated;
        ForgetCarryOverStuck();
        CodeSaves.Clear();
        RowWrites.Clear();
        HalfSavedShared.Clear();
        _unansweredCreates.Clear();

        // Anything already in flight belongs to the reader who was here a moment ago. Bumping the
        // generation is what lets those calls recognise, when they come back, that their answer is
        // no longer anybody's to see.
        _generation++;

        // Leaving the previous user's list names on screen after a sign-out would be a disclosure,
        // not just a stale view.
        if (!isAuthenticated)
        {
            _lists = [];
            _saved.Clear();
            _activeListId = null;
            _membershipLoaded = false;
            ForgetKilder();

            // Dropped rather than awaited: a read still walking pages belongs to the reader who
            // has just left, and the generation guard already stops it writing anything. Keeping
            // the task would let the next reader join it and take its silence for an answer.
            _membershipRead = null;
        }

        _loaded = false;
        _rereadDue = false;
        ListsReadFailed = false;
        RaiseChanged(listId: null, affectsRows: true);
    }

    /// <summary>Moves on every sign-in and sign-out, so a view can tell its own reader's outcome from the last one's.</summary>
    internal int Reader => _generation;

    /// <summary>
    /// True when the answer to a call started at <paramref name="startedAt"/> may still be used.
    /// </summary>
    /// <remarks>
    /// Every await here is a point at which the reader can sign out. Without this check the
    /// continuation would write the previous reader's lists back over the empty ones the sign-out
    /// just installed — the disclosure the sign-out exists to prevent, arriving a few milliseconds
    /// late.
    /// </remarks>
    private bool StillCurrent(int startedAt) => IsAuthenticated && _generation == startedAt;

    /// <summary>
    /// Reads the lists once per circuit, and again after a create that ended without an answer, since Munin may have made
    /// that list, or after a list was found deleted elsewhere, where another may have been made. Signed out, this returns
    /// without calling anything — the guard is here rather than at each call site so a new surface cannot forget it.
    /// </summary>
    public Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        // The in-flight check as well as _loaded: three surfaces mounting together all reach this before
        // any of them has finished, and without it each would send its own request for the same lists.
        if (!IsAuthenticated || (_loaded && !ListsOutdated) || IsReadingLists)
        {
            return Task.CompletedTask;
        }

        var read = ReadListsAsync(cancellationToken);
        _listsRead = (_generation, read, cancellationToken);

        return read;
    }

    // The lists read in flight: a save waits for it, or it would make a list for a reader who has one.
    private (int Reader, Task Task, CancellationToken Token)? _listsRead;

    private async Task ReadListsAsync(CancellationToken cancellationToken)
    {
        var startedAt = _generation;
        var activeAtStart = _activeListId;
        var madeAtStart = _madeHere;
        var deletedAtStart = _deletedHere;
        var renamedAtStart = _renamedHere;
        var signsAtStart = _outdatedSigns;
        _readingFor = startedAt;
        ListsReadFailed = false;

        // Every surface draws this read's progress, not only the one that started it.
        RaiseChanged(listId: null, affectsRows: false);

        IReadOnlyList<VariableList> lists;

        try
        {
            lists = await _client.GetMyListsAsync(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            EndRead(startedAt);

            // Dropped like a stale answer: thrown, it would reach the surface that started it and
            // replace the next reader's lists with an error that was never theirs.
            if (!StillCurrent(startedAt))
            {
                if (ex is MuninExplorerRateLimitedException or MuninExplorerUnauthorizedException)
                {
                    _logger?.LogWarning(ex, "the API refused a lists read that belonged to the previous reader");
                }
                else
                {
                    _logger?.LogError(ex, "a lists read that belonged to the previous reader failed");
                }

                return;
            }

            // Raised as well as thrown: a surface that joined this read in flight never sees the throw.
            ListsReadFailed = true;
            RaiseChanged(listId: null, affectsRows: true);

            throw;
        }
        catch (OperationCanceledException)
        {
            EndRead(startedAt);

            if (StillCurrent(startedAt))
            {
                RaiseChanged(listId: null, affectsRows: false);
            }

            throw;
        }
        finally
        {
            EndRead(startedAt);
        }

        if (!StillCurrent(startedAt))
        {
            return;
        }

        // A list made, left, renamed or deleted here after this read began is in its answer, or not, or under its old
        // name, only because the read was early. A made one is taken as it stands now, renamed or recounted since.
        var madeSince = _madeHere
            .Where(l => !madeAtStart.Contains(l) && !lists.Any(a => a.Id == l.Id))
            .Select(l => _lists.FirstOrDefault(c => c.Id == l.Id) ?? l);
        var renamedSince = _renamedHere.Where(r => !renamedAtStart.Contains(r)).ToList();
        _lists =
        [
            .. lists
                .Where(l => !_carryingInto.Contains(l.Id) && !_deletedHere.Contains(l.Id))
                .Select(l => renamedSince.LastOrDefault(r => r.Id == l.Id) is { } r ? l with { Name = r.Name, UpdatedAt = r.UpdatedAt } : l),
            .. madeSince,
        ];
        _madeHere = [.. _madeHere.Where(l => !madeAtStart.Contains(l))];
        _deletedHere = _deletedHere.Except(deletedAtStart).ToHashSet();
        _renamedHere = renamedSince;
        _loaded = true;
        _outdatedSignsRead = signsAtStart;
        ListsReadFailed = false;

        // Deleted elsewhere, say in another tab: forgotten as DeleteAsync forgets it, so the next ask picks another.
        // Only if it was already active when the read began: a list made during the read is not in its answer.
        if (_activeListId is { } active && active == activeAtStart && !lists.Any(l => l.Id == active))
        {
            _activeListId = null;
            _membershipLoaded = false;
            _saved.Clear();
            ForgetKilder();
        }

        RaiseChanged(listId: null, affectsRows: true);

        if (_rereadDue)
        {
            await ReadListsAgainAsync();
        }
    }

    private void EndRead(int startedAt)
    {
        if (_readingFor == startedAt)
        {
            _readingFor = null;
        }
    }

    /// <summary>Reads the lists again, leaving the active list's membership as it stands.</summary>
    internal Task ReloadListsAsync(CancellationToken cancellationToken = default)
    {
        _loaded = false;
        return EnsureLoadedAsync(cancellationToken);
    }

    /// <summary>Forces the next <see cref="EnsureLoadedAsync"/> to read again, and the active list's membership with it.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        _loaded = false;
        await EnsureLoadedAsync(cancellationToken);

        // The counts come from the membership walk, not my/lists. Until a new walk publishes, ActiveListCounts is null
        // and the header falls back to the refreshed total; IsSaved keeps the previous set, as the walk swaps in whole.
        if (_activeListId is not null && _membershipLoaded)
        {
            _membershipLoaded = false;
            await LoadMembershipAsync(cancellationToken);
        }
    }

    // Cut off, timed out or failed on the server or on the way: Munin can have stored the list before that.
    private static bool MayHaveBeenMade(Exception ex) =>
        ex is HttpRequestException { StatusCode: null or >= HttpStatusCode.InternalServerError } or OperationCanceledException;

    /// <summary>Creates a list and returns it, or <see langword="null"/> when signed out.</summary>
    public async Task<VariableList?> CreateAsync(string name, CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated)
        {
            return null;
        }

        var startedAt = _generation;
        VariableList created;

        try
        {
            created = await _client.CreateMyListAsync(name, cancellationToken);
        }
        catch (Exception ex) when (MayHaveBeenMade(ex))
        {
            // The next save reads the lists before it makes one, or it would make a second with this name.
            if (StillCurrent(startedAt))
            {
                _outdatedSigns++;
            }

            throw;
        }

        // The list was made — it is the reader's, on the server. It is only this circuit's copy that
        // must not keep it, because the reader who owns it is no longer the one at the screen.
        if (!StillCurrent(startedAt))
        {
            return null;
        }

        _lists = [.. _lists, created];
        _madeHere = [.. _madeHere, created];

        // Made and answered since: a later press with this name asks for another list, not for the unanswered one.
        _unansweredCreates.RemoveAll(c => c.Name == name);

        // A list this fresh has never held a row for anybody to have shown - the identity below is
        // what lets a subscriber skip the read on it, not this flag, but it is honestly false too.
        RaiseChanged(created.Id, affectsRows: false);
        return created;
    }

    /// <summary>
    /// <see cref="CreateAsync"/> for a form that is pressed again: a list Munin made by an earlier press of the form with
    /// this name, and never answered for, is returned instead of a second one.
    /// </summary>
    internal async Task<VariableList?> CreateUnlessMadeAsync(string name)
    {
        var startedAt = _generation;

        if (_unansweredCreates.Where(c => c.Name == name).ToList() is { Count: > 0 } earlier)
        {
            await LoadForPressAsync(startedAt, CancellationToken.None);

            if (!StillCurrent(startedAt))
            {
                return null;
            }

            _unansweredCreates.RemoveAll(earlier.Contains);

            if (_lists.FirstOrDefault(l => l.Name == name && earlier.Any(c => !c.Known.Contains(l.Id))) is { } made)
            {
                return made;
            }
        }

        // Null when the lists were never read: a list with this name from before could then not be told from the one made.
        var known = _loaded ? _lists.Select(l => l.Id).ToList() : null;

        try
        {
            return await CreateAsync(name);
        }
        catch (Exception ex) when (MayHaveBeenMade(ex) && known is not null && StillCurrent(startedAt))
        {
            _unansweredCreates.Add((name, known));
            throw;
        }
    }

    /// <summary>Renames a list. Returns whether the API accepted it.</summary>
    public async Task<bool> RenameAsync(Guid id, string name, CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated)
        {
            return false;
        }

        var startedAt = _generation;

        if (!await _client.RenameMyListAsync(id, name, cancellationToken))
        {
            return false;
        }

        if (!StillCurrent(startedAt))
        {
            return false;
        }

        // Patched in place rather than refetched: the other surfaces are told below, and a round
        // trip here would make a rename look slower than it is. The timestamp goes with the name,
        // for the reason TouchedNow gives.
        _lists = [.. _lists.Select(l => l.Id == id ? l with { Name = name, UpdatedAt = TouchedNow() } : l)];

        if (_lists.FirstOrDefault(l => l.Id == id) is { } renamed)
        {
            _renamedHere = [.. _renamedHere, renamed];
        }

        // A rename touches the list's own name and stamp, never a row in it.
        RaiseChanged(id, affectsRows: false);
        return true;
    }

    /// <summary>Deletes a list. Returns whether the API accepted it.</summary>
    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated)
        {
            return false;
        }

        var startedAt = _generation;

        if (!await _client.DeleteMyListAsync(id, cancellationToken))
        {
            return false;
        }

        if (!StillCurrent(startedAt))
        {
            return false;
        }

        ForgetDeletedList(id);
        return true;
    }

    /// <summary>
    /// Drops a list the API answered «no such list» for, as a delete made here does. It was deleted somewhere else, where
    /// the reader may have made another too, so the lists are read again before the next save picks or makes one.
    /// </summary>
    internal void ForgetGoneList(Guid id)
    {
        _outdatedSigns++;
        ForgetDeletedList(id);
    }

    private void ForgetDeletedList(Guid id)
    {
        _lists = [.. _lists.Where(l => l.Id != id)];
        _madeHere = [.. _madeHere.Where(l => l.Id != id)];
        _deletedHere = new HashSet<Guid>(_deletedHere) { id };
        CodeSaves.ForgetRows(id, _ => true);
        RowWrites.ForgetRows(id, _ => true);

        // Left pointing at the list just deleted, the next ask would read the membership of a list
        // the API no longer has, and the save button would offer to remove variables from it.
        // Cleared rather than repointed: which list becomes active is the surface's call.
        if (_activeListId == id)
        {
            _activeListId = null;
            _membershipLoaded = false;
            _saved.Clear();
            ForgetKilder();
        }

        // A subscriber still showing this id has to notice it is gone, not merely that it changed.
        RaiseChanged(id, affectsRows: true);
    }

    /// <summary>Puts variables in a list, naming no datasamling. Returns whether the API accepted it.</summary>
    /// <remarks>
    /// The API saves each variable's one open datasamling and refuses one in several with a <c>400</c>,
    /// which throws. Which datasamling it chose is read back with the list. Prefer
    /// <see cref="AddItemsAsync(Guid, IReadOnlyCollection{VariableDatasamlingKey}, CancellationToken)"/>.
    /// </remarks>
    public Task<bool> AddVariablesAsync(
        Guid id,
        IReadOnlyCollection<Guid> variableIds,
        CancellationToken cancellationToken = default) =>
        AddVariablesAsync(id, variableIds, kilder: null, cancellationToken);

    /// <summary>Puts variables in a list, saying which kilde each belongs to so the tally can follow.</summary>
    internal async Task<bool> AddVariablesAsync(
        Guid id,
        IReadOnlyCollection<Guid> variableIds,
        IReadOnlyDictionary<Guid, KildeOfVariable>? kilder,
        CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated)
        {
            return false;
        }

        var startedAt = _generation;

        // An empty collection is passed through, not short-circuited: the client documents it as a
        // legitimate call whose answer says whether the list exists.
        var accepted = await _client
            .AddVariablesToMyListAsync(id, variableIds, cancellationToken);

        if (accepted)
        {
            // The API chose the datasamling, which the answer does not name: a variable not yet in the set stands
            // in as (variable, none) until the list is read again, so IsSaved(Guid) and the count still hold.
            var delta = RecordMembership(
                id, [.. variableIds.Distinct().Where(v => !IsSaved(v)).Select(v => new VariableDatasamlingKey(v, null))],
                saved: true, startedAt, kilder);

            RecordCountChange(id, delta, startedAt);
            RaiseChanged(id, affectsRows: true);
        }

        return accepted;
    }

    /// <summary>Puts (variable, datasamling) items in a list. Returns whether the API accepted it.</summary>
    public Task<bool> AddItemsAsync(
        Guid id,
        IReadOnlyCollection<VariableDatasamlingKey> items,
        CancellationToken cancellationToken = default) =>
        AddItemsAsync(id, items, kilder: null, cancellationToken);

    /// <summary>Puts items in a list, saying which kilde each variable belongs to so the tally can follow.</summary>
    internal async Task<bool> AddItemsAsync(
        Guid id,
        IReadOnlyCollection<VariableDatasamlingKey> items,
        IReadOnlyDictionary<Guid, KildeOfVariable>? kilder,
        CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated)
        {
            return false;
        }

        var startedAt = _generation;
        var accepted = await _client.AddItemsToMyListAsync(id, items, cancellationToken);

        if (accepted)
        {
            RecordAdded(id, items, startedAt, kilder);
        }

        return accepted;
    }

    /// <summary>
    /// Puts items in a list without the ones the API names as refused, which are added to <paramref name="refused"/>.
    /// Any other refusal throws, as an add does.
    /// </summary>
    internal async Task<bool> AddItemsExceptRefusedAsync(
        Guid id,
        IReadOnlyCollection<VariableDatasamlingKey> items,
        List<VariableDatasamlingKey> refused,
        CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated)
        {
            return false;
        }

        var startedAt = _generation;
        var accepted = await SendExceptRefusedAsync(id, items, refused, startedAt, cancellationToken);

        if (accepted)
        {
            RecordAdded(id, [.. items.Except(refused)], startedAt, kilder: null);
        }

        return accepted;
    }

    private void RecordAdded(
        Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, int startedAt, IReadOnlyDictionary<Guid, KildeOfVariable>? kilder)
    {
        var delta = RecordMembership(id, items, saved: true, startedAt, kilder);

        RecordCountChange(id, delta, startedAt);
        RaiseChanged(id, affectsRows: true);
    }

    // The API saves a batch whole or not at all, so the rows it names are left out and the rest go in one more request.
    private async Task<bool> SendExceptRefusedAsync(
        Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, List<VariableDatasamlingKey> refused, int reader,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _client.AddItemsToMyListAsync(id, items, cancellationToken);
        }
        catch (ListItemsRefusedException ex) when (Reader == reader && RefusedAmong(ex, items) is { Count: > 0 } named)
        {
            _logger?.LogWarning(ex, "the API refused {Count} of {Total} rows for list {ListId}", named.Count, items.Count, id);

            // Before the second request, so a caller can tell a refusal of the rest from the first one.
            refused.AddRange(named);
            var rest = items.Except(named).ToList();

            return rest.Count == 0 || await _client.AddItemsToMyListAsync(id, rest, cancellationToken);
        }
    }

    // The sent rows the API's answer names by pair; none when it names only variables, as an older Munin does.
    private static List<VariableDatasamlingKey> RefusedAmong(
        ListItemsRefusedException refusal, IReadOnlyCollection<VariableDatasamlingKey> items) =>
        refusal.Items is { } named ? [.. items.Where(named.ToHashSet().Contains)] : [];

    /// <summary>
    /// Takes (variable, datasamling) items out of a list, leaving the same variable from any other
    /// datasamling in it. Returns whether the API accepted it.
    /// </summary>
    public async Task<bool> RemoveItemsAsync(
        Guid id,
        IReadOnlyCollection<VariableDatasamlingKey> items,
        CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated)
        {
            return false;
        }

        var startedAt = _generation;
        var accepted = await _client.RemoveItemsFromMyListAsync(id, items, cancellationToken);

        if (accepted)
        {
            var delta = RecordMembership(id, items, saved: false, startedAt);
            CodeSaves.ForgetRows(id, items.Contains);
            RowWrites.ForgetRows(id, items.Contains);

            RecordCountChange(id, delta, startedAt);
            RaiseChanged(id, affectsRows: true);
            RereadEndedAfterRemoval(id, startedAt);
        }

        return accepted;
    }

    /// <summary>Takes variables out of a list, from every datasamling. Returns whether the API accepted it.</summary>
    public async Task<bool> RemoveVariablesAsync(
        Guid id,
        IReadOnlyCollection<Guid> variableIds,
        CancellationToken cancellationToken = default)
    {
        if (!IsAuthenticated)
        {
            return false;
        }

        var startedAt = _generation;

        var accepted = await _client
            .RemoveVariablesFromMyListAsync(id, variableIds, cancellationToken);

        if (accepted)
        {
            var ids = variableIds.ToHashSet();
            var delta = RecordMembership(id, [.. _saved.Where(key => ids.Contains(key.VariableId))], saved: false, startedAt);
            CodeSaves.ForgetRows(id, row => ids.Contains(row.VariableId));
            RowWrites.ForgetRows(id, row => ids.Contains(row.VariableId));

            RecordCountChange(id, delta, startedAt);
            RaiseChanged(id, affectsRows: true);
            RereadEndedAfterRemoval(id, startedAt);
        }

        return accepted;
    }

    /// <summary>
    /// Moves one list's count — never its stamp, which Munin moves on a rename only
    /// (Fhi.Metadata-l9l2n.45). <c>countDelta</c> is what <see cref="RecordMembership"/> measured,
    /// never the size of the batch.
    /// </summary>
    private void RecordCountChange(Guid id, int countDelta, int startedAt)
    {
        if (!StillCurrent(startedAt))
        {
            return;
        }

        // A floor, because the count and the membership walk are two reads with a write's worth of
        // time between them, and "-1 variabler" is a sentence no reader should be shown.
        _lists =
        [
            .. _lists.Select(l => l.Id == id
                ? l with { VariableCount = Math.Max(0, l.VariableCount + countDelta) }
                : l)
        ];
    }

    /// <summary>
    /// Set by a view that counts a list's ended variables apart (<c>MuninExplorer:Features:EndedVariablesSection</c>): a
    /// removal from a list with ended variables then reads the lists again, as only Munin knows which items had ended.
    /// </summary>
    internal bool CountsEndedApart { get; set; }

    // Set when a removal's re-read finds a lists read in flight, whose answer may predate the removal.
    private bool _rereadDue;

    // Not awaited: the removal is done, and the view's focus and «Fjernet» should not wait on my/lists.
    private void RereadEndedAfterRemoval(Guid id, int startedAt)
    {
        if (!CountsEndedApart || !StillCurrent(startedAt) || _lists.FirstOrDefault(l => l.Id == id)?.HasEndedVariables != true)
        {
            return;
        }

        if (IsReadingLists)
        {
            _rereadDue = true;
            return;
        }

        _ = ReadListsAgainAsync();
    }

    // A failure here is not the reader's: the lists stay as last read, the count as the removal moved it, until the
    // next read, and no "lists could not be read" is drawn over lists that were read.
    private async Task ReadListsAgainAsync()
    {
        var startedAt = _generation;
        _rereadDue = false;

        try
        {
            await ReloadListsAsync();
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "the lists read after a removal from a list with ended variables failed");

            if (StillCurrent(startedAt))
            {
                _loaded = true;
                ListsReadFailed = false;
                RaiseChanged(listId: null, affectsRows: false);
            }
        }
    }

    /// <summary>Records a hidden import report, so the list's summary does not ask for it again this circuit.</summary>
    internal void RecordImportReportDismissed(Guid id) =>
        _lists = [.. _lists.Select(l => l.Id == id ? l with { ImportReportDismissed = true } : l)];

    /// <summary>
    /// Records one row taken out of an import report, so one with none left and a skipped count known to be 0 is not
    /// read again.
    /// </summary>
    internal void RecordImportEntryRemoved(Guid id) =>
        _lists =
        [
            .. _lists.Select(l => l.Id == id ? l with { ImportNotFoundCount = Math.Max(0, l.ImportNotFoundCount - 1) } : l)
        ];

    /// <summary>
    /// What an accepted rename sets <c>updatedAt</c> to. This clock because the endpoint does not
    /// answer with the new value, and the alternative is not a truer one but a stale one.
    /// </summary>
    private static DateTimeOffset TouchedNow() => DateTimeOffset.UtcNow;
}
