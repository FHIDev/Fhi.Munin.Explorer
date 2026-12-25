using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

// Sharing a list as a code, and opening a list somebody shared (Fhi.Metadata-ntpbd.1).
public sealed partial class VariableListView
{
    /// <summary>
    /// The code of a shared list to show in place of the reader's own, or null. Upper-cased codes
    /// and lower-cased ones open the same list; a malformed one says it found nothing.
    /// </summary>
    /// <remarks>
    /// Bind it (<c>@bind-ShareCode</c>) to put the code in the host's address: the view raises
    /// <see cref="ShareCodeChanged"/> when the reader opens a code, from the field or by trying a
    /// failed one again, closes the shared list, or saves it as their own, and with null when a
    /// signed-in reader's code could not be opened. Unbound, the field still works within the page.
    /// A shared list is shown signed out too, read-only; nothing under <c>my/lists</c> is asked
    /// for then. <see cref="VariableExplorer"/> binds it to <c>?delekode=</c>.
    /// </remarks>
    [Parameter] public string? ShareCode { get; set; }

    /// <summary>Raised with the code the view now shows, or null when it shows none.</summary>
    [Parameter] public EventCallback<string?> ShareCodeChanged { get; set; }

    /// <summary>
    /// An address that opens the shared list with a given code, offered beside the code when the
    /// reader shares a list. Null offers the code alone. <see cref="VariableExplorer"/> passes one
    /// carrying <c>?delekode=</c>, unless the host declined that key.
    /// </summary>
    [Parameter] public Func<string, string>? SharedListHref { get; set; }

    /// <summary>The last <see cref="ShareCode"/> the host passed, so only a change is followed.</summary>
    private string? _hostShareCode;

    /// <summary>The code the view is showing or trying to show, normalised.</summary>
    private string? _openCode;

    private SharedList? _sharedList;

    // The column only when some item has codes: a share from before codes, or without any, looks as it did.
    private bool SharedHasCodes => _sharedList?.Items.Any(item => item.DesiredDataCodes.Count > 0) == true;
    private int _sharedPageNumber = 1;
    private SharedListFailure _sharedListFailure;
    private string _failedCode = "";

    // The retry that is out, or null. An object and not a flag, so one a newer code has overtaken ends only itself.
    private object? _sharedRetry;
    private readonly ThrottlePause _sharedPause = new();
    private bool _focusAfterSharedRetry;

    // Told apart by number and not by code: the same code can be asked for twice at once.
    private int _sharedOpenings;

    private bool _openingShared;
    private string _sharedCodeInput = "";

    private bool _sharingList;
    private bool _shareInFlight;
    private ShareMade? _shareMade;
    private ListActionFailure _shareFailure;

    private bool _savingShared;
    private string _saveSharedName = "";
    private SaveNameProblem _saveNameProblem;

    // A second press while the create is out would make the list twice, as the copy's guard prevents.
    private bool _saveSharedInFlight;
    private ListActionFailure _saveSharedFailure;

    // The name of the list a save made and did not fill, and whether the reader has left the shared list it came from.
    private string? _halfSavedSaid;
    private bool _halfSavedElsewhere;

    // Munin refused the rows themselves (a 400), so the same press would be refused again.
    private bool _sharedRowsRefused;

    // Its own field: the shared view's alert region is not the list view's, which draws _quotaRefusal.
    private MuninExplorerListQuotaException? _saveSharedQuota;

    /// <summary>A code made for one list, and the link that opens it when there is one.</summary>
    private sealed record ShareMade(Guid ListId, string Code, string? Link);

    private enum SharedListFailure
    {
        None = 0,
        NotFound,
        Failed,
        Throttled
    }

    private string ShareToggleId => $"munin-explorer-share-toggle-{_instance}";

    /// <summary>"Listen er tom", which every control an empty list refuses is described by.</summary>
    private string ListEmptyReasonId => $"munin-explorer-list-empty-{_instance}";

    private string ShareCodeFieldId => $"munin-explorer-share-code-{_instance}";

    private string ShareLinkFieldId => $"munin-explorer-share-link-{_instance}";

    private string ShareMailHintId => $"munin-explorer-share-mail-hint-{_instance}";

    private string OpenSharedToggleId => $"munin-explorer-open-shared-toggle-{_instance}";

    private string SharedCodeFieldId => $"munin-explorer-shared-code-{_instance}";

    private string SaveSharedToggleId => $"munin-explorer-save-shared-toggle-{_instance}";

    private string SaveSharedNameId => $"munin-explorer-save-shared-name-{_instance}";

    private string SaveSharedNameProblemId => $"munin-explorer-save-shared-problem-{_instance}";

    /// <summary>
    /// Whether the shared list takes the view: once it has arrived, and signed out from the moment
    /// a code is present, since a signed-out reader has no lists of their own to fall back on.
    /// </summary>
    private bool ShowsSharedList => _openCode is not null && (_sharedList is not null || !IsAuthenticated);

    private bool ShownListIsEmpty => ShownList is { VariableCount: 0 };

    private string SharedListName =>
        ShowsBrowserCopy ? T.FirstListName
        : _sharedList?.Name is { Length: > 0 } name ? name : T.SharedListEyebrow;

    // Said in place of the failure while a retry is out, so a second failure is a change and is read out.
    private string? SharedListMessage => _sharedRetry is not null ? T.Retrying : _sharedListFailure switch
    {
        SharedListFailure.NotFound => T.SharedListNotFound(_failedCode),
        SharedListFailure.Throttled => T.RateLimitError,
        SharedListFailure.Failed => T.SharedListError,
        _ => null
    };

    /// <summary>A code that may open yet: the lookup failed or was throttled, or is being made again.</summary>
    private bool SharedRetryOffered =>
        _sharedRetry is not null || _sharedListFailure is SharedListFailure.Failed or SharedListFailure.Throttled;

    private bool CanRetryShared => SharedRetryOffered && _sharedRetry is null && !_sharedPause.On;

    private string? ShareMessage => _shareFailure switch
    {
        ListActionFailure.Throttled => T.RateLimitError,
        ListActionFailure.Failed => T.ShareError,
        _ => null
    };

    private string? SaveSharedMessage =>
        _halfSavedSaid is not { } half ? SaveSharedRefusal

        // No «Lagre listen» for it here, so the reader is not asked to press it again.
        : _halfSavedElsewhere ? $"{T.SharedListHalfSaved(half)} {(_saveSharedQuota is null ? null : SaveSharedRefusal)}".TrimEnd()
        : $"{T.SharedListHalfSaved(half)} {(_saveSharedQuota is not null ? SaveSharedRefusal
            : _sharedRowsRefused ? T.SharedListRowsRefused : T.SharedListAddTheRest)}";

    // In the alert of the reader's own list too, where they may be when the save ends.
    private string? HalfSavedElsewhereMessage => _halfSavedElsewhere ? SaveSharedMessage : null;

    private string? SaveSharedRefusal => _saveSharedQuota is { } quota ? T.ListQuota(quota) : _saveSharedFailure switch
    {
        ListActionFailure.Throttled => T.RateLimitError,
        ListActionFailure.Failed => T.SaveError,
        _ => null
    };

    private string? SaveNameMessage => NameProblemMessage(_saveNameProblem);

    // The browser list's page is read from the browser a page at a time; a snapshot arrives whole and is paged here.
    private IReadOnlyList<VariableListItem> SharedPageItems =>
        _sharedList is { } shared
            ? [.. shared.Items.Skip((_sharedPageNumber - 1) * PageSize).Take(PageSize)]
            : ShowsBrowserCopy ? _browserPage : [];

    private int SharedTotalPages => Math.Max(1, ((ShownCount ?? 0) + PageSize - 1) / Math.Max(1, PageSize));

    private string ShareMailTo(ShareMade made, string listName)
    {
        var subject = T.ShareMailSubject(listName);
        var body = T.ShareMailBody(made.Code, made.Link);

        return $"mailto:?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}";
    }

    private void ForgetSharingFailures()
    {
        _sharedListFailure = SharedListFailure.None;
        _sharedRetry = null;
        _shareFailure = ListActionFailure.None;
        _saveSharedFailure = ListActionFailure.None;
        _saveSharedQuota = null;
        _halfSavedSaid = null;
        _halfSavedElsewhere = false;
        _sharedRowsRefused = false;
    }

    /// <summary>Follows a code the host passed, leaving one the view already shows alone.</summary>
    private async Task FollowShareCodeAsync()
    {
        if (string.Equals(ShareCode, _hostShareCode, StringComparison.Ordinal))
        {
            return;
        }

        _hostShareCode = ShareCode;

        var normalized = SharedList.NormalizeCode(ShareCode);

        if (string.IsNullOrWhiteSpace(ShareCode))
        {
            ForgetSharedList();
            return;
        }

        if (normalized is not null && normalized == _openCode)
        {
            return;
        }

        // Before the page has said anything: the host passes the code again when the view is mounted anew.
        await OpenSharedListAsync(ShareCode, codeFailuresSaid: false);
    }

    /// <summary>Reads the snapshot behind a code. Says so in the alert when there is none.</summary>
    private async Task<bool> OpenSharedListAsync(string code, bool codeFailuresSaid = true)
    {
        ForgetFailures(codeFailuresSaid);
        ForgetSharedList();
        _sharedPause.End();

        if (SharedList.NormalizeCode(code) is not { } normalized)
        {
            _failedCode = code.Trim();
            _sharedListFailure = SharedListFailure.NotFound;
            return false;
        }

        _openCode = normalized;
        var opening = ++_sharedOpenings;
        SharedListFailure failure;

        try
        {
            var shared = await Client.GetSharedListAsync(normalized);

            if (Overtaken())
            {
                return false;
            }

            if (shared is not null)
            {
                _sharedList = shared;
                _saveSharedName = shared.Name;
                return true;
            }

            failure = SharedListFailure.NotFound;
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused the shared list {Code}", normalized);
            failure = SharedListFailure.Throttled;

            if (!Overtaken())
            {
                _sharedPause.Start(ex, ServiceProvider.GetService<TimeProvider>() ?? TimeProvider.System, InvokeAsync, StateHasChanged);
            }
        }
        catch (Exception ex)
        {
            // Uncaught, this takes the circuit and the host's page with it.
            Log?.LogError(ex, "could not read the shared list {Code}", normalized);
            failure = SharedListFailure.Failed;
        }

        // A code opened since this one owns the view; this answer must not clear or mark it.
        if (Overtaken())
        {
            return false;
        }

        _failedCode = normalized;
        _sharedListFailure = failure;

        // Signed in, the reader's own lists come back under the sentence; signed out the code stays
        // so the tab it opened stays, with the sentence and a way to close it. Not from a view the reader has left:
        // the code stays for the next one, which may already have opened it.
        if (IsAuthenticated && !_disposed)
        {
            _openCode = null;
            await AnnounceShareCodeAsync(null);
        }

        return false;

        bool Overtaken() => _openCode != normalized || opening != _sharedOpenings;
    }

    private void ForgetSharedList()
    {
        _openCode = null;
        _sharedList = null;
        _sharedPageNumber = 1;
        _savingShared = false;
        _saveSharedName = "";
        _saveNameProblem = SaveNameProblem.None;
    }

    private async Task AnnounceShareCodeAsync(string? code)
    {
        // A code from a view the reader has left would bring them back to it, and rewrite the address they are on.
        if (string.Equals(code, _hostShareCode, StringComparison.Ordinal) || (_disposed && code is not null))
        {
            return;
        }

        await ShareCodeChanged.InvokeAsync(code);
    }

    private void ToggleOpeningSharedFromControl(MouseEventArgs released) => Toggle(released, ref _openingShared);

    private async Task OpenSharedFromFieldAsync()
    {
        var typed = _sharedCodeInput.Trim();

        if (typed.Length == 0)
        {
            return;
        }

        if (await OpenSharedListAsync(typed))
        {
            _sharedCodeInput = "";
            await AnnounceShareCodeAsync(_openCode);
        }
    }

    /// <summary>Looks the same code up again for a reader who asked. Inert while one is out or a refusal's wait runs.</summary>
    private async Task RetrySharedListAsync()
    {
        if (!CanRetryShared)
        {
            return;
        }

        var code = _failedCode;
        var opening = OpenSharedListAsync(code);

        // After the call, which forgets the retry before it along with the failure.
        var retry = _sharedRetry = new object();
        var opened = false;

        try
        {
            opened = await opening;
        }
        finally
        {
            if (ReferenceEquals(_sharedRetry, retry))
            {
                _sharedRetry = null;

                // The button leaves with its offer; the focus it held must go somewhere, not to <body>.
                _focusAfterSharedRetry = !SharedRetryOffered;
            }
        }

        // After the retry has ended: the host draws the page again when it is told the code.
        if (opened)
        {
            if (SharedList.NormalizeCode(_sharedCodeInput) == code)
            {
                _sharedCodeInput = "";
            }

            await AnnounceShareCodeAsync(_openCode);
        }
    }

    private async Task FocusAfterSharedRetryAsync()
    {
        if (!_focusAfterSharedRetry)
        {
            return;
        }

        _focusAfterSharedRetry = false;

        await MoveLostFocusAsync(
            _openingShared && !ShowsSharedList ? (SharedCodeFieldId, _sharedCodeField) : (ListHeadingId, _listHeading),
            "opening a shared list again");
    }

    private async Task CloseSharedListAsync()
    {
        ForgetFailures();
        ForgetSharedList();
        await AnnounceShareCodeAsync(null);
    }

    // Paged here rather than by the API: the snapshot arrives whole.
    private Task GoToSharedPageAsync(int page)
    {
        if (page >= 1 && page <= SharedTotalPages)
        {
            _sharedPageNumber = page;
            _readerMoves++;
        }

        return Task.CompletedTask;
    }

    // Refused on an empty list before any request: the API answers an empty snapshot with a 400,
    // and aria-disabled leaves the press reaching here.
    private async Task ToggleSharingFromControl(MouseEventArgs released)
    {
        if (ShownListIsEmpty || _shownList is null)
        {
            return;
        }

        Toggle(released, ref _sharingList);

        if (_sharingList && _shareMade?.ListId != _shownList)
        {
            await ShareShownListAsync();
        }
    }

    private async Task ShareShownListAsync()
    {
        if (_shownList is not { } list || ShownList is not { VariableCount: > 0 } || _shareInFlight)
        {
            return;
        }

        ForgetFailures();
        _shareInFlight = true;

        try
        {
            // By id, so the API builds the snapshot and the code dies with the list (Fhi.Metadata-9huq2.10).
            var code = await Client.ShareMyListAsync(list);

            if (_shownList != list)
            {
                return;
            }

            if (code is null)
            {
                // Another tab deleted the list, it was never this reader's, or the API predates the route.
                Log?.LogWarning("the API found no list {ListId} to share", list);
                _shareFailure = ListActionFailure.Failed;
                return;
            }

            _shareMade = new ShareMade(list, code, SharedListHref?.Invoke(code));
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused sharing list {ListId}", list);
            FailShareOf(list, ListActionFailure.Throttled);
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            // The share is a my/lists call, so the host's token is what to fix.
            Log?.LogWarning(ex, "the API refused sharing list {ListId} as unauthorised", list);
            FailShareOf(list, ListActionFailure.Failed);
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not share list {ListId}", list);
            FailShareOf(list, ListActionFailure.Failed);
        }
        finally
        {
            _shareInFlight = false;
        }
    }

    // A failure for a list the reader has left is not said over the one they are on now.
    private void FailShareOf(Guid list, ListActionFailure failure)
    {
        if (_shownList == list)
        {
            _shareFailure = failure;
        }
    }

    private void ToggleSavingSharedFromControl(MouseEventArgs released) => Toggle(released, ref _savingShared);

    /// <summary>
    /// Makes the shared list the reader's own under the name in the field, refusing one they
    /// already use — compared trimmed and case-insensitively, with no suffix chosen for them.
    /// </summary>
    private async Task SaveSharedListAsync()
    {
        if (_saveSharedInFlight)
        {
            return;
        }

        _saveSharedInFlight = true;

        try
        {
            await SaveSharedListOnceAsync();
        }
        finally
        {
            _saveSharedInFlight = false;
        }
    }

    /// <summary>Whether the list the refused save made is gone again.</summary>
    private async Task<bool> DiscardRefusedSaveAsync(Guid list)
    {
        try
        {
            await State!.DeleteAsync(list);
            return true;
        }
        catch (Exception ex)
        {
            Log?.LogWarning(ex, "could not delete list {ListId} after the quota refused its rows", list);
            return false;
        }
    }

    private void KeepHalfSaved(VariableList? list, string code, int reader)
    {
        if (list is null || State?.Reader != reader)
        {
            return;
        }

        State.HalfSavedShared[code] = list;
        _halfSavedSaid = list.Name;
        _halfSavedElsewhere = _openCode != code;
    }

    // Renamed or deleted since, it is no longer the list this name would fill.
    private VariableList? HalfSavedAs(string name, string code) =>
        State!.HalfSavedShared.TryGetValue(code, out var half)
        && State.Lists.FirstOrDefault(l => l.Id == half.Id) is { } list
        && string.Equals(list.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)
            ? list
            : null;

    private async Task SaveSharedListOnceAsync()
    {
        if (State is null || !IsAuthenticated || _sharedList is not { } shared || _openCode is not { } code)
        {
            return;
        }

        var name = _saveSharedName.Trim();

        ForgetFailures();
        _saveNameProblem = SaveNameProblem.None;

        var reader = State.Reader;
        var begun = HalfSavedAs(name, code);
        var created = begun;

        try
        {
            if (created is null)
            {
                _saveNameProblem = await NameProblemAsync(name);

                if (_saveNameProblem != SaveNameProblem.None)
                {
                    return;
                }

                created = await State.CreateAsync(name);
            }

            if (created is null)
            {
                return;
            }

            if (!await AddEveryItemAsync(created.Id, shared.Items))
            {
                // Deleted elsewhere while it was filled: forgotten, so the next press makes it anew.
                if (State.Reader == reader)
                {
                    State.ForgetGoneList(created.Id);
                    _saveSharedFailure = ListActionFailure.Failed;
                }

                return;
            }
        }
        catch (MuninExplorerListQuotaException ex)
        {
            Log?.LogWarning(ex, "Munin's list quota refused saving a shared list");
            _saveSharedQuota = ex;

            // As the carry-over does: the list the save made, rows or none, would take the name the reader retries.
            // Not one from an earlier press: the reader has been told of it, and may have used it.
            if (created is not null && (begun is not null || !await DiscardRefusedSaveAsync(created.Id)))
            {
                KeepHalfSaved(created, code, reader);
            }

            return;
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused saving a shared list");
            _saveSharedFailure = ListActionFailure.Throttled;
            KeepHalfSaved(created, code, reader);
            return;
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            Log?.LogWarning(ex, "the API refused saving a shared list as unauthorised");
            _saveSharedFailure = ListActionFailure.Failed;
            KeepHalfSaved(created, code, reader);
            return;
        }
        catch (Exception ex)
        {
            // The name the reader typed stays out of the log.
            Log?.LogError(ex, "could not save a shared list");
            _saveSharedFailure = ListActionFailure.Failed;
            _sharedRowsRefused = ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.BadRequest };
            KeepHalfSaved(created, code, reader);
            return;
        }

        State.HalfSavedShared.Remove(code);

        try
        {
            await State.SetActiveListAsync(created.Id);
        }
        catch (Exception ex)
        {
            // Filled, and active whether or not its rows could be read; the page read below says what it finds.
            Log?.LogWarning(ex, "could not read list {ListId} after saving a shared list into it", created.Id);
        }

        // Its refresh would reload the reader's own list behind the shared one; the saved list is read once, below.
        _holdingReloads = true;
        await CountTheAddsAsync(created.Id);
        _holdingReloads = false;

        ForgetSharedList();
        await AnnounceShareCodeAsync(null);

        _shownList = created.Id;
        _shownListMoves++;
        _pageNumber = 1;
        ForgetListControls();
        await LoadPageAsync();
    }
}
