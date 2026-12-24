using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Blazor;

// The code picker under an opened row's «Ønskede data» (Fhi.Metadata-emsc0.3.7).
public sealed partial class VariableListView
{
    // What a save stored, until a list read asked for after it brings the API's own description of it.
    private readonly Dictionary<VariableDatasamlingKey, (int Number, IReadOnlyList<DesiredCodeView> Codes)> _savedCodes = [];

    // Counts what this view has saved, codes and texts alike, so a read can tell what is newer than its rows.
    private int _savesLanded;
    private CodePickerSession? _picker;
    private VariableDatasamlingKey? _codesSaved;
    private ElementReference _pickerButton;
    private bool _focusPickerButton;

    // Only by item: the codes write has no variable route, and a list from an older API has no item ids.
    private bool CanPickCodes(VariableListItem item, VariableDetail detail) =>
        PickerOffered && item.ItemId is not null && detail.KodeverkLinks.Any(link => link.HasCodeValues);

    // A host that never called AddMuninExplorer has no switch, and so no picker.
    private bool PickerOffered => ServiceProvider.GetService<CodePickerSwitch>()?.On == true;

    private bool IsPicking(VariableListItem item) => _picker?.Row == VariableDatasamlingKey.Of(item);

    private IReadOnlySet<KodeverkKey>? PickingLists(VariableListItem item, VariableDetail detail) =>
        IsPicking(item) ? detail.KodeverkLinks.Where(link => link.HasCodeValues).Select(KodeverkKey.Of).ToHashSet() : null;

    // Said by the row, not the picker: the picker closes on a save, so its own region would never be read.
    private string? CodesStatus(VariableListItem item) =>
        CodesOnTheWay(item) && !IsPicking(item) ? T.SavingToList
        : _codesSaved == VariableDatasamlingKey.Of(item) ? $"{T.PickerSaved}: {T.PickerChoiceCount(CodesOf(item).Count, DesiredCodePicker.MaxChoices)}"
        : CodesFailedText(item);

    private string? CodesFailedText(VariableListItem item) =>
        _shownList is { } list ? State?.CodeSaves.Failure(list, VariableDatasamlingKey.Of(item)) : null;

    private string CodesStatusClass(VariableListItem item) =>
        CodesFailedText(item) is null ? "caption" : "infobox infobox--bg-yellow";

    // The failures no row's line says now. As NotesMessage, it steps aside while the row's own line is on the page.
    private string? CodesFailedMessage
    {
        get
        {
            if (!_alertDrawn || State is not { } state || _shownList is not { } list)
            {
                return null;
            }

            var said = state.CodeSaves.Failures(list).Where(f => f.Row != RowSayingCodes).Select(f => f.Text).Distinct().ToList();
            return said.Count == 0 ? null : string.Join(" ", said);
        }
    }

    // A save can have failed before this view was mounted. A region inserted with its text in it is announced unreliably,
    // so it is drawn empty first, and until then nothing has been said. A shared list in the list's place takes the region away.
    private bool _alertDrawn;

    private void SayKeptFailures()
    {
        if (ShowsSharedList || State?.IsAuthenticated != true)
        {
            _alertDrawn = false;
        }
        else if (!_alertDrawn)
        {
            _alertDrawn = true;
            if ((CodesFailedMessage ?? NotesMessage) is not null)
            {
                StateHasChanged();
            }
        }
    }

    private VariableDatasamlingKey? RowSayingCodes =>
        _openListId == _shownList && _openTab == PanelTab.Data && !SourceShown
        && PickerOffered && _openDetail?.KodeverkLinks.Any(link => link.HasCodeValues) == true
            ? _openId
            : null;

    // Only what the page has said: another list's failures wait for the reader to come there, one behind another message in
    // the alert for that one to go, and all of them while a shared list stands in the list's place.
    private void ForgetCodeFailures()
    {
        if (_alertDrawn && _shownList is { } list && !ShowsSharedList && (CodesFailedMessage is null || AlertBeforeCodes is null))
        {
            State?.CodeSaves.ForgetFailures(list);
        }
    }

    // From «Lagre» to its answer. No picker opens on such a row: it would start from the old codes, and its own «Lagre»
    // would store them over the new.
    private bool CodesOnTheWay(VariableListItem item) =>
        _shownList is { } list && State?.CodeSaves.Out(list, VariableDatasamlingKey.Of(item)) is not null;

    // Nor on any row of a variable whose row is being replaced by one per datasamling: that row goes, and the others get its codes.
    private bool NoPickerNow(VariableListItem item) => CodesOnTheWay(item) || WordsLocked(item);

    private IReadOnlyList<DesiredCodeView> CodesOf(VariableListItem item) =>
        _savedCodes.TryGetValue(VariableDatasamlingKey.Of(item), out var saved) ? saved.Codes : item.DesiredDataCodes;

    private string RowPickerId(VariableListItem item) => $"{RowDesiredDataId(item)}-picker";

    private void TogglePicker(MouseEventArgs press, VariableListItem item)
    {
        if (RowPress.WasSelectionStandingStill(press))
        {
            return;
        }

        if (IsPicking(item))
        {
            _picker = null;
        }
        else if (_shownList is { } list && !NoPickerNow(item))
        {
            _codesSaved = null;
            State?.CodeSaves.ForgetFailure(list, VariableDatasamlingKey.Of(item));
            _picker = new CodePickerSession(list, item) { SaveAsked = CodesSaveAsked, SaveOver = CodesSaveOver, PickerGone = PickerGone };
        }
    }

    // Focus goes back to the button that opened it, which the closing render draws again.
    private void ClosePicker(CodePickerSession session)
    {
        if (_picker == session)
        {
            _picker = null;
            _focusPickerButton = true;
        }
    }

    // Unmounted any other way, as by the row closing or a source page opening: coming back must not mount a fresh picker
    // on the old codes. Called while the page renders, so it asks for no render of its own.
    private void PickerGone(CodePickerSession session)
    {
        if (_picker == session)
        {
            _picker = null;
        }
    }

    private void CodesSaveAsked(CodePickerSession session)
    {
        if (State?.CodeSaves.RefuseLate(session.List, session.Row, T.DesiredDataError) == true)
        {
            session.Save = null;
            StateHasChanged();
            return;
        }

        session.Save = new CodeSave(session.List, session.Row, DesiredDataOf(session.Item));
        State?.CodeSaves.Begin(session.Save);

        // It may have named a code to take out here.
        _pickFailure = null;
        StateHasChanged();
    }

    private async Task<DesiredDataResult> SaveCodesAsync(CodePickerSession session, IReadOnlyList<DesiredCodeView> views)
    {
        // No longer out: the row left the list, or the reader signed out, while it waited.
        if (session.Item.ItemId is not { } itemId || session.Save is not { } save || State?.CodeSaves is not { } saves || !saves.IsOut(save))
        {
            return new DesiredDataResult(DesiredDataOutcome.NotFound);
        }

        var sent = save.SentText = save.FreeText;
        saves.BeginRequest(save);
        try
        {
            var result = await Client.SetMyListItemDesiredCodesAsync(
                save.List, itemId, sent, [.. views.Select(view => view.ToChoice())]);
            if (result.Outcome == DesiredDataOutcome.Saved)
            {
                saves.Stored(save, views);
                Log?.LogDebug("code choices saved for item {ItemId} in list {ListId}", itemId, save.List);
            }

            return result;
        }
        finally
        {
            saves.EndRequest(save);
        }
    }

    // An open picker says its own failure; after that the row does, or the list's alert.
    private void CodesSaveOver(CodePickerSession session, string? failure)
    {
        if (session.Save is { } save)
        {
            State?.CodeSaves.End(save, _picker == session ? null : failure);
        }
    }

    // Heard also for a save made before this view was mounted. The answer stands for the list it named, but the codes and
    // the message here are the shown list's.
    private void OnCodeSaveOver(CodeSave save, IReadOnlyList<DesiredCodeView>? stored)
    {
        if (stored is not null)
        {
            ForgetWordsSavedWithCodes(save);
        }

        if (stored is not null && _shownList == save.List)
        {
            _savedCodes[save.Row] = (++_savesLanded, stored);
            _codesSaved = save.Row;
        }

        StateHasChanged();
    }

    private async Task FocusPickerButtonAsync()
    {
        if (!_focusPickerButton)
        {
            return;
        }

        _focusPickerButton = false;
        try
        {
            await _pickerButton.FocusAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or TaskCanceledException)
        {
            // The row may have closed with the picker; there is then nothing to return focus to.
            Log?.LogDebug(ex, "focus could not go back to the code picker's button");
        }
    }
}
