using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>«Lagre disse variablene»: the whole search result, every page, into the active list, row by row.</summary>
public partial class VariableSearch
{
    /// <summary>A result this large asks before it is saved, as ADO 118713 specifies.</summary>
    internal const int ConfirmSaveAllFrom = 200;

    /// <summary>How long each saved row shows its notice.</summary>
    internal static readonly TimeSpan SavedNoticeDuration = TimeSpan.FromSeconds(3);

    private readonly record struct SaveAllQuery(string? Search, VariableFilter Filter);

    // What the last press produced, and for whom: a sign-in or sign-out moves the reader, and an
    // outcome recorded for another reader is not drawn.
    private sealed record SaveAllOutcome(int Reader, SaveAllQuery Query, SaveFailure Failure, int? TooManyFrom, int? Saved, string? List, bool Empty = false)
    {
        public MuninExplorerListQuotaException? Quota { get; init; }

        /// <summary>Where the rows went: the result is saved only while that list is active and still has them.</summary>
        public (Guid List, IReadOnlyCollection<VariableDatasamlingKey> Rows, bool ByVariable)? Into { get; init; }
    }

    private SaveAllOutcome? _saveAll;
    private (int Reader, SaveAllQuery Query)? _confirmingFor;
    private bool _savingAll;
    private bool _focusSaveAll;
    private bool _disposed;
    private ElementReference _saveAllButton;

    private readonly HashSet<VariableDatasamlingKey> _noticeRows = [];
    private string _noticeList = "";
    private int _noticeReader;
    private CancellationTokenSource? _noticeTimer;

    private string SaveAllButtonId => $"munin-explorer-save-all-{_instance}";
    private string ConfirmSaveAllId => $"munin-explorer-save-all-confirm-{_instance}";

    private TimeProvider Clock => ServiceProvider.GetService<TimeProvider>() ?? TimeProvider.System;

    private SaveAllQuery CurrentQuery => new(_executedSearch, _filter);

    // While a fetch is out, _filter is already the next one and the count on screen is the last one's.
    private bool SaveAllReady => !_loading && !_savingAll;

    /// <summary>The outcome of the last press, when it was this reader's and this search's, and still holds.</summary>
    private SaveAllOutcome? SaveAllShown =>
        _saveAll is { } outcome && ListState is { } state && outcome.Reader == state.Reader && outcome.Query == CurrentQuery
            && (outcome.Into is not { } into
                || (state.ActiveListId == into.List && state.RowsHeld(into.List, into.Rows, into.ByVariable).Count == into.Rows.Count))
            ? outcome
            : null;

    private bool SavedAllForThisSearch => SaveAllShown is { List: not null };

    private bool ConfirmingSaveAll =>
        _confirmingFor is { } asked && asked.Reader == ListState?.Reader && asked.Query == CurrentQuery && !SavedAllForThisSearch;

    private bool SaveAllWouldAsk => TotalCount >= ConfirmSaveAllFrom && TotalCount <= IMuninExplorerClient.MaxVariablesPerBatch;

    // Not while a link shows one row: «Lagre alle» saves every match, not the row on screen.
    private bool ShowSaveAll =>
        ListState?.IsAuthenticated == true && _result is { Items.Count: > 0 } && _resultsTab == ExplorerTab.Search && _pinnedRow is null;

    private RenderFragment SaveAllControl() => builder =>
    {
        if (!ShowSaveAll)
        {
            return;
        }

        var done = SavedAllForThisSearch;
        var confirming = ConfirmingSaveAll;
        var shown = SaveAllShown;

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "munin-explorer-save-all");

        // A line of its own above the buttons, so a narrow page never breaks the question between them.
        if (confirming)
        {
            builder.OpenElement(2, "div");
            builder.AddAttribute(3, "id", ConfirmSaveAllId);
            builder.AddContent(4, T.ConfirmSaveAll(TotalCount));
            builder.CloseElement();
        }

        // aria-disabled rather than disabled: disabling the pressed button drops focus to <body>.
        builder.OpenElement(5, "button");
        builder.AddAttribute(6, "class", "hd-button-square button-square--ghost-blue margin-right");
        builder.AddAttribute(7, "type", "button");
        builder.AddAttribute(8, "id", SaveAllButtonId);
        builder.AddAttribute(9, "aria-disabled", done || !SaveAllReady ? "true" : null);
        builder.AddAttribute(10, "aria-expanded", SaveAllWouldAsk && !done ? (confirming ? "true" : "false") : null);
        builder.AddAttribute(11, "aria-describedby", confirming ? ConfirmSaveAllId : null);
        builder.AddAttribute(12, "aria-busy", _savingAll ? "true" : null);
        builder.AddAttribute(13, "onclick", EventCallback.Factory.Create(this, PressSaveAllAsync));
        builder.AddElementReferenceCapture(14, element => _saveAllButton = element);

        if (done)
        {
            builder.OpenElement(15, "span");
            builder.AddAttribute(16, "aria-hidden", "true");
            builder.AddContent(17, "✓ ");
            builder.CloseElement();
            builder.AddContent(18, T.SavedAllResults);
        }
        else
        {
            builder.AddContent(19, _savingAll ? T.SavingAllResults : confirming ? T.ConfirmSaveAllNo : T.SaveAllResults);
        }

        builder.CloseElement();

        // After «Nei», which is the pressed button, so «Ja» is the next Tab stop.
        if (confirming)
        {
            builder.OpenElement(24, "button");
            builder.AddAttribute(25, "class", "hd-button-square button-square--ghost-blue");
            builder.AddAttribute(26, "type", "button");
            builder.AddAttribute(27, "aria-describedby", ConfirmSaveAllId);
            builder.AddAttribute(28, "aria-disabled", SaveAllReady ? null : "true");
            builder.AddAttribute(29, "onclick", EventCallback.Factory.Create(this, ConfirmSaveAllAsync));
            builder.AddContent(30, T.ConfirmSaveAllYes);
            builder.CloseElement();
        }

        // Both regions are always present and empty until needed: one inserted and filled at once is announced unreliably.
        // A <div>, not a <p>: an empty paragraph keeps its margins. Stiler's caption, as the result count above wears.
        builder.OpenElement(40, "div");
        builder.AddAttribute(41, "class", "caption");
        builder.AddAttribute(42, "role", "status");
        builder.AddAttribute(43, "aria-live", "polite");
        builder.AddAttribute(44, "aria-atomic", "true");
        builder.AddContent(45, shown switch
        {
            { List: { } list } => T.SavedAllStatus(shown.Saved, list),
            { Empty: true } => T.NothingToSave,
            _ => null
        });
        builder.CloseElement();

        builder.OpenElement(46, "div");
        builder.AddAttribute(47, "class", "caption");
        builder.AddAttribute(48, "role", "alert");
        builder.AddAttribute(49, "aria-live", "assertive");
        builder.AddAttribute(50, "aria-atomic", "true");
        builder.AddContent(51, shown switch
        {
            { TooManyFrom: { } max } => T.SaveAllTooMany(max),
            { Failure: SaveFailure.Throttled } => T.RateLimitError,
            { Failure: SaveFailure.SignInRequired } => T.SignInRequiredError,
            { Failure: SaveFailure.Failed } => T.SaveError,
            { Failure: SaveFailure.ListGone } => T.SaveListGone,
            { Failure: SaveFailure.ListQuota, Quota: { } quota } => T.ListQuota(quota),
            _ => null
        });
        builder.CloseElement();

        builder.CloseElement();
    };

    private async Task PressSaveAllAsync()
    {
        if (!SaveAllReady || SavedAllForThisSearch || ListState is null)
        {
            return;
        }

        if (ConfirmingSaveAll)
        {
            _confirmingFor = null;
            return;
        }

        // Known from the count already, so the reader is neither asked nor sent a request the API would refuse.
        if (TotalCount > IMuninExplorerClient.MaxVariablesPerBatch)
        {
            _saveAll = new SaveAllOutcome(ListState.Reader, CurrentQuery, SaveFailure.None, IMuninExplorerClient.MaxVariablesPerBatch, null, null);
            return;
        }

        if (SaveAllWouldAsk)
        {
            // Asking clears only this search's old message; another search's outcome stays until the next save.
            if (SaveAllShown is not null)
            {
                _saveAll = null;
            }

            _confirmingFor = (ListState.Reader, CurrentQuery);
            return;
        }

        await SaveAllAsync();
    }

    private Task ConfirmSaveAllAsync()
    {
        if (!SaveAllReady || !ConfirmingSaveAll)
        {
            return Task.CompletedTask;
        }

        // The Ja button leaves the document with the question, so focus goes back to the one it answered.
        _confirmingFor = null;
        _focusSaveAll = true;

        return SaveAllAsync();
    }

    private async Task SaveAllAsync()
    {
        if (ListState is not { } state)
        {
            return;
        }

        var reader = state.Reader;
        var query = CurrentQuery;

        SaveAllOutcome Outcome(SaveFailure failure = SaveFailure.None, int? tooManyFrom = null, int? saved = null, string? list = null) =>
            new(reader, query, failure, tooManyFrom, saved, list);

        _saveAll = null;
        _savingAll = true;
        StateHasChanged();

        try
        {
            var rows = await RowsToSaveAsync(query);

            if (rows.TooMany)
            {
                _saveAll = Outcome(tooManyFrom: rows.MaxRows);
                return;
            }

            // The result emptied between the count on screen and the press: nothing to save, and no list to make.
            if (rows.Rows.Count == 0)
            {
                _saveAll = Outcome() with { Empty = true };
                return;
            }

            // These rows are the last reader's search; a reader who signed in meanwhile did not ask for them.
            if (state.Reader != reader)
            {
                return;
            }

            var gone = false;
            var result = await state.SaveEveryRowAsync(
                rows.ByVariable ? [.. rows.Rows.Select(r => new VariableDatasamlingKey(r.VariableId, null)).Distinct()] : rows.Rows,
                rows.ByVariable, T.FirstListName, listGone: () => gone = true);

            if (result is null)
            {
                if (gone)
                {
                    Log?.LogWarning("the list to save the whole result to is gone");
                }

                _saveAll = Outcome(gone ? SaveFailure.ListGone : SaveFailure.Failed);
                return;
            }

            var added = rows.ByVariable
                ? result.Added?.SelectMany(id => rows.Rows.Where(r => r.VariableId == id)).ToList()
                : result.AddedItems;

            // The rows it has now, not the ones asked for: one Munin left out would offer the button again at once.
            // Another list active by now has no answer to that, so the ones asked for stand.
            var held = state.ActiveListId == result.ListId ? state.RowsHeld(result.ListId, rows.Rows, rows.ByVariable) : rows.Rows;
            _saveAll = Outcome(saved: added?.Count, list: result.ListName) with { Into = (result.ListId, held, rows.ByVariable) };

            // Unknown when the list could not be read: rows it already held must not read as new.
            ShowSavedNotices(added ?? [], result.ListName, reader);
        }
        catch (MuninExplorerListQuotaException ex)
        {
            Log?.LogWarning(ex, "Munin's list quota refused saving the whole result");
            _saveAll = Outcome(SaveFailure.ListQuota) with { Quota = ex };
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused saving the whole result");
            _saveAll = Outcome(SaveFailure.Throttled);
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            Log?.LogWarning(ex, "the API refused saving the whole result as unauthorised");
            _saveAll = Outcome(SaveFailure.SignInRequired);
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not save the whole result");
            _saveAll = Outcome(SaveFailure.Failed);
        }
        finally
        {
            _savingAll = false;
        }
    }

    // Every row the search matches. An API or a host client older than the rows route answers with the
    // variables instead, saved without a datasamling, which is what that API stores anyway.
    private async Task<(IReadOnlyList<VariableDatasamlingKey> Rows, bool TooMany, int MaxRows, bool ByVariable)> RowsToSaveAsync(SaveAllQuery query)
    {
        try
        {
            var rows = await Client.GetVariableRowsAsync(query.Search, query.Filter);

            return (rows.Rows, rows.TooMany, rows.MaxRows, ByVariable: false);
        }
        catch (NotSupportedException ex)
        {
            Log?.LogWarning(ex, "the client has no rows route, so the whole result is saved by variable");
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            Log?.LogWarning(ex, "the API has no rows route, so the whole result is saved by variable");
        }

        var ids = await Client.GetVariableIdsAsync(query.Search, query.Filter);

        return ([.. ids.Ids.Select(id => _result?.Items.FirstOrDefault(v => v.Id == id) is { } row
                ? VariableDatasamlingKey.Of(row)
                : new VariableDatasamlingKey(id, null))],
            ids.TooMany, ids.MaxIds, ByVariable: true);
    }

    private void ShowSavedNotices(IReadOnlyCollection<VariableDatasamlingKey> rows, string list, int reader)
    {
        StopSavedNotices();

        if (_disposed || rows.Count == 0)
        {
            return;
        }

        _noticeRows.UnionWith(rows);
        _noticeList = list;
        _noticeReader = reader;

        var timer = _noticeTimer = new CancellationTokenSource();
        _ = HideSavedNoticesAsync(timer.Token);
    }

    private async Task HideSavedNoticesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(SavedNoticeDuration, Clock, cancellationToken);
            await InvokeAsync(() =>
            {
                // A later save may have put its own rows in after this delay ended.
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                _noticeRows.Clear();
                StateHasChanged();
            });
        }
        catch (OperationCanceledException)
        {
            // Superseded by a later save, or the component was disposed.
        }
        catch (ObjectDisposedException)
        {
            // The renderer went away while the timer ran.
        }
    }

    private bool ShowsSavedNotice(VariableSummary v) =>
        _noticeRows.Contains(VariableDatasamlingKey.Of(v)) && ListState is { } state && state.Reader == _noticeReader
        && IsRowSaved(v);

    private void StopSavedNotices()
    {
        _noticeTimer?.Cancel();
        _noticeTimer?.Dispose();
        _noticeTimer = null;
        _noticeRows.Clear();
    }
}
