using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Display;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// The open panel's save action: puts the row — the variable as delivered from its datasamling — in
/// the reader's list, and takes it out again, leaving the same variable's other rows as they were.
/// </summary>
/// <remarks>
/// <para>
/// Drawn only for a signed-in reader, or signed out with <c>MuninExplorer:Features:CodePicker</c> on and a
/// <see cref="VariableSearch.VariableList"/> fragment passed, when the row goes to the list kept in the reader's
/// browser and that fragment's tab shows it. Otherwise there is no button at all rather than a disabled one — a
/// control that can never do anything is worse than no control.
/// </para>
/// <para>
/// Whether a variable is saved is read from <see cref="VariableListState"/> on every render and
/// never remembered here. The rows are rebuilt whenever the facet counts change, so a button that
/// kept its own answer would forget it at the next refiltering and then show the wrong word for a
/// variable that is in the list.
/// </para>
/// </remarks>
public partial class VariableSearch
{
    // Signed out, only where a list tab can show what the press saved.
    private bool ShowSaveButton => ListState is { IsAuthenticated: true } || (ListState is { UsesBrowserList: true } && VariableList is not null);

    /// <summary>How a row's last save attempt ended, when it ended badly.</summary>
    /// <remarks>
    /// Three failures, not two: throttled and unauthenticated both need words other than "prøv
    /// igjen om litt", but not the same words as each other — one reader should wait, the other
    /// cannot succeed by waiting at all.
    /// </remarks>
    private enum SaveFailure
    {
        /// <summary>Nothing has gone wrong for this row — the value a missing entry reads as.</summary>
        None = 0,

        /// <summary>The save threw for a reason the reader can only try again on.</summary>
        Failed,

        /// <summary>The API refused the save because too many requests arrived — HTTP 429.</summary>
        Throttled,

        /// <summary>The API refused the save as unauthenticated (HTTP 401/403), despite the host's own claim that the reader is signed in.</summary>
        SignInRequired,

        /// <summary>The list was deleted elsewhere, so nothing was written; the next press goes to another list.</summary>
        ListGone,

        /// <summary>Munin refused it at a list quota, named by <see cref="_rowQuota"/> or SaveAllOutcome.Quota (Fhi.Metadata-oiips.61).</summary>
        ListQuota,

        /// <summary>The browser list is full, so the row was not added.</summary>
        BrowserListFull,

        /// <summary>The row is in the browser list, but the browser holds it only while this page is open.</summary>
        BrowserListNotKept,

        /// <summary>As <see cref="BrowserListNotKept"/>, because the key holds something this version cannot read.</summary>
        BrowserListForeign,

        /// <summary>The browser could not be asked, so there is no browser list to put the row in.</summary>
        BrowserListUnavailable
    }

    private readonly Dictionary<VariableDatasamlingKey, MuninExplorerListQuotaException> _rowQuota = [];

    /// <summary>
    /// Rows whose last save attempt threw, against how it threw. Cleared when that row is tried
    /// again.
    /// </summary>
    /// <remarks>
    /// The condition and not the sentence, so the text is still resolved at render time and a host
    /// that switches language mid-session does not leave one row speaking the old one.
    /// </remarks>
    private readonly Dictionary<VariableDatasamlingKey, SaveFailure> _saveError = [];

    // Rows with a write out, and which way it goes: the button says so and a second press does nothing.
    private readonly Dictionary<VariableDatasamlingKey, bool> _savingRows = [];

    private string SaveButtonText(VariableSummary v, bool saved) =>
        _savingRows.TryGetValue(VariableDatasamlingKey.Of(v), out var removing)
            ? (removing ? T.RemovingFromList : T.SavingToList)
            : (saved ? T.RemoveFromList : T.SaveToList);

    private string? SaveBusy(VariableSummary v) =>
        _savingRows.ContainsKey(VariableDatasamlingKey.Of(v)) ? "true" : null;

    // In the open panel, as on helsedata's own list: a collapsed row keeps one Tab stop (35w0p.78).
    // Drawn from the row's summary, so it is there while the detail loads and after it fails (35w0p.83).
    private RenderFragment PanelSaveButton(VariableSummary v) => builder =>
    {
        if (!ShowSaveButton)
        {
            return;
        }

        var saved = IsRowSaved(v);

        // The panel's own button shape, so it reads as one of the actions beside it.
        builder.OpenElement(0, "button");
        builder.AddAttribute(1, "class", "hd-button-square button-square--ghost margin-right margin-bottom");
        builder.AddAttribute(2, "type", "button");
        builder.AddAttribute(3, "id", SaveButtonId(v));

        // The pressed state is what a screen reader announces, and it is the same fact the word
        // shows sighted readers — one control in two states, not two controls.
        builder.AddAttribute(4, "aria-pressed", saved ? "true" : "false");

        // Our words, then Munin's name span (lang="no" where Norwegian) and the code under a shared name, so each is
        // voiced in its own language (WCAG 3.1.2). Visible text first for speech input (2.5.3); a blank term adds nothing.
        builder.AddAttribute(5, "aria-labelledby", $"{SaveButtonId(v)} {RowNameIds(v)}");

        builder.AddAttribute(6, "onclick", EventCallback.Factory.Create(this, () => ToggleSavedAsync(v)));

        // aria-disabled, never disabled: the pressed button holds focus while its write is out.
        builder.AddAttribute(7, "aria-busy", SaveBusy(v));
        builder.AddAttribute(8, "aria-disabled", SaveBusy(v));
        builder.AddContent(9, SaveButtonText(v, saved));
        builder.CloseElement();
    };

    private string RowSaveButtonId(VariableSummary v) => $"{SaveButtonId(v)}-row";

    // The collapsed row's copy of the panel's button, for a pointer. tabindex -1 keeps the row at one
    // Tab stop (Fhi.Metadata-35w0p.78); the keyboard saves from the panel, one Enter further in.
    private RenderFragment RowSaveCell(VariableSummary v) => builder =>
    {
        if (!ColumnVisible(ResultColumn.SaveToList))
        {
            return;
        }

        var saved = IsRowSaved(v);

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "role", "cell");
        builder.AddAttribute(2, "class", "munin-explorer-dataitem-main__save");

        builder.OpenElement(3, "button");
        builder.AddAttribute(4, "class", "hd-button-square button-square--ghost-blue");
        builder.AddAttribute(5, "type", "button");
        builder.AddAttribute(6, "id", RowSaveButtonId(v));
        builder.AddAttribute(7, "tabindex", "-1");
        builder.AddAttribute(8, "aria-pressed", saved ? "true" : "false");
        builder.AddAttribute(9, "aria-labelledby", $"{RowSaveButtonId(v)} {RowNameIds(v)}");
        builder.AddAttribute(10, "onclick", EventCallback.Factory.Create(this, () => ToggleSavedAsync(v)));

        // Saving is not a request to read the variable, so the row around it must not open the panel.
        builder.AddEventStopPropagationAttribute(11, "onclick", true);
        builder.AddAttribute(12, "aria-busy", SaveBusy(v));
        builder.AddAttribute(13, "aria-disabled", SaveBusy(v));
        builder.AddContent(14, SaveButtonText(v, saved));
        builder.CloseElement();

        // In the same cell, so the row has as many cells as the header has columns. An open row says
        // it in the panel instead; two alerts for one failure would be announced twice.
        if (!IsSelected(v))
        {
            builder.AddContent(15, PanelSaveStatus(v));
        }

        builder.CloseElement();
    };

    // Over the row's columns, as on helsedata's own page, but hidden from the tree: the status line
    // beside «Lagre disse variablene» says it once rather than once per row.
    private RenderFragment SavedNotice(VariableSummary v) => builder =>
    {
        if (!ShowsSavedNotice(v))
        {
            return;
        }

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "munin-explorer-data-list__saved-notice");
        builder.AddAttribute(2, "aria-hidden", "true");
        builder.AddContent(3, T.SavedInList(_noticeList));
        builder.CloseElement();
    };

    // Beside the button that failed. Always present while the button is, and empty until needed:
    // a role="alert" inserted and filled in one update is announced unreliably.
    private RenderFragment PanelSaveStatus(VariableSummary v) => builder =>
    {
        if (!ShowSaveButton)
        {
            return;
        }

        _saveError.TryGetValue(VariableDatasamlingKey.Of(v), out var failure);
        _rowQuota.TryGetValue(VariableDatasamlingKey.Of(v), out var quota);

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "munin-explorer-data-list__save-status");
        builder.OpenElement(2, "span");
        builder.AddAttribute(3, "role", "alert");
        builder.AddAttribute(4, "aria-live", "assertive");
        builder.AddAttribute(5, "aria-atomic", "true");
        builder.AddContent(6, failure switch
        {
            SaveFailure.Throttled => T.RateLimitError,
            SaveFailure.SignInRequired => T.SignInRequiredError,
            SaveFailure.Failed => T.SaveError,
            SaveFailure.ListGone => T.SaveListGone,
            SaveFailure.ListQuota when quota is not null => T.ListQuota(quota),
            SaveFailure.BrowserListFull => T.BrowserListFull(VariableListState.MaxBrowserListRows),
            SaveFailure.BrowserListNotKept => T.BrowserListNotKept,
            SaveFailure.BrowserListForeign => T.BrowserListForeign,
            SaveFailure.BrowserListUnavailable => T.BrowserListUnavailable,
            _ => null
        });
        builder.CloseElement();
        builder.CloseElement();
    };

    // Named the way the membership walk names it, so a saved variable's kilde reads alike in the list's panel.
    private static KildeOfVariable KildeOf(VariableSummary v) =>
        new(v.KildeId, DisplayText.Trimmed(v.KildeName) ?? DisplayText.Trimmed(v.KildeShortName) ?? "");

    // A row from an API older than rows per datasamling names its variable's primary datasamling, which that
    // API's lists do not store: it saves and reads by variable, as before (Fhi.Metadata-d07al.1).
    // The browser list always saves the row, so it is asked by row.
    private bool IsRowSaved(VariableSummary v) =>
        v.RowKey is null && !ListState!.UsesBrowserList ? ListState!.IsSaved(v.Id) : ListState!.IsSaved(VariableDatasamlingKey.Of(v));

    // What the browser list keeps of a row: the catalogue's fields as the row shows them, nothing of the reader's.
    private static VariableListItem BrowserListRow(VariableSummary v) => new()
    {
        VariableId = v.Id,
        VariableCode = v.Code,
        VariableName = v.PreferredTerm,
        KildeId = v.KildeId,
        KildeName = v.KildeName,
        KildeShortName = v.KildeShortName,
        DatasamlingId = v.DatasamlingId,
        DatasamlingName = v.DatasamlingName,
        VariabelgruppeName = v.VariabelgruppeName,
        DataType = v.DataType,
        DataFrom = v.DataFrom,
        DataTo = v.DataTo,
        VersionStatus = v.VersionStatus,
    };

    private async Task ToggleSavedAsync(VariableSummary v)
    {
        if (ListState is null)
        {
            return;
        }

        // Caught here the way every other await in this component catches: an unhandled exception
        // out of an EventCallback takes the whole circuit down, which is a far worse answer to a
        // failed save than a line of text beside the button.
        var row = VariableDatasamlingKey.Of(v);

        var drawnAsSaved = IsRowSaved(v);

        if (!_savingRows.TryAdd(row, drawnAsSaved))
        {
            return;
        }

        try
        {
            _saveError.Remove(row);
            _rowQuota.Remove(row);

            if (ListState.UsesBrowserList)
            {
                var outcome = await ListState.ToggleInBrowserListAsync(BrowserListRow(v), drawnAsSaved);

                if (outcome == VariableListState.BrowserListOutcome.Full)
                {
                    _saveError[row] = SaveFailure.BrowserListFull;
                }
                else if (outcome == VariableListState.BrowserListOutcome.Unavailable)
                {
                    _saveError[row] = SaveFailure.BrowserListUnavailable;
                }
                else if (!ListState.BrowserListKept)
                {
                    _saveError[row] = ListState.BrowserListForeign ? SaveFailure.BrowserListForeign : SaveFailure.BrowserListNotKept;
                }
            }
            else
            {
                void SayListGone()
                {
                    Log?.LogWarning("the list to save variable {VariableId} to is gone", v.Id);
                    _saveError[row] = SaveFailure.ListGone;
                }

                _ = v.RowKey is null
                    ? await ListState.ToggleSavedAsync(v.Id, T.FirstListName, KildeOf(v), listGone: SayListGone)
                    : await ListState.ToggleSavedAsync(row, T.FirstListName, KildeOf(v), listGone: SayListGone);
            }
        }
        catch (MuninExplorerListQuotaException ex)
        {
            Log?.LogWarning(ex, "Munin's list quota refused the save of variable {VariableId}", v.Id);
            _rowQuota[row] = ex;
            _saveError[row] = SaveFailure.ListQuota;
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(
                ex, "the rate limiter refused the save of variable {VariableId}", v.Id);

            // The writes go through the same client as the reads and meet the same per-address
            // limiter, so this row's save can be refused while the catalogue is perfectly up.
            _saveError[row] = SaveFailure.Throttled;
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            Log?.LogWarning(
                ex, "the API refused the save of variable {VariableId} as unauthorised", v.Id);

            // The API's own answer, not IsAuthenticated read again — that is the host's claim the
            // API just contradicted, and asking it a second time would repeat the same wrong word.
            _saveError[row] = SaveFailure.SignInRequired;
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not save variable {VariableId}", v.Id);

            _saveError[row] = SaveFailure.Failed;
        }
        finally
        {
            _savingRows.Remove(row);
        }

        StateHasChanged();
    }
}
