using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Blazor;

// The code picker under an opened row's «Ønskede data» (Fhi.Metadata-emsc0.3.7).
public sealed partial class VariableListView
{
    // What a save stored, until the next list read brings the API's own description of it.
    private readonly Dictionary<VariableDatasamlingKey, IReadOnlyList<DesiredCodeView>> _savedCodes = [];
    private CodePickerSession? _picker;

    // From «Lagre» to its answer, by list, since the reader may leave the picker, the row or the list meanwhile. No picker
    // opens on such a row: it would start from the old codes, and its own «Lagre» would store them over the new.
    private readonly Dictionary<(Guid List, VariableDatasamlingKey Row), CodePickerSession> _codeSaves = [];

    // The three things the row's status line can say; one takes the others away.
    private VariableDatasamlingKey? _codesSaved;
    private VariableDatasamlingKey? _codesSavingSaid;
    private (VariableDatasamlingKey Row, string Text)? _codesFailed;

    // The same failure for a reader who has closed the row, said in the list's alert.
    private string? _codesFailedMessage;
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
    private string? CodesStatus(VariableListItem item)
    {
        var row = VariableDatasamlingKey.Of(item);
        return _codesSaved == row ? $"{T.PickerSaved}: {T.PickerChoiceCount(CodesOf(item).Count, DesiredCodePicker.MaxChoices)}"
            : _codesSavingSaid == row ? T.SavingToList
            : CodesFailedText(item);
    }

    private string? CodesFailedText(VariableListItem item) =>
        _codesFailed is { } failed && failed.Row == VariableDatasamlingKey.Of(item) ? failed.Text : null;

    private string CodesStatusClass(VariableListItem item) =>
        CodesFailedText(item) is null ? "caption" : "infobox infobox--bg-yellow";

    private void ForgetCodesStatus()
    {
        _codesSaved = null;
        _codesSavingSaid = null;
        _codesFailed = null;
        _codesFailedMessage = null;
    }

    private bool CodesOnTheWay(VariableListItem item) =>
        _shownList is { } list && _codeSaves.ContainsKey((list, VariableDatasamlingKey.Of(item)));

    private IReadOnlyList<DesiredCodeView> CodesOf(VariableListItem item) =>
        _savedCodes.TryGetValue(VariableDatasamlingKey.Of(item), out var saved) ? saved : item.DesiredDataCodes;

    private string RowPickerId(VariableListItem item) => $"{RowDesiredDataId(item)}-picker";

    private void TogglePicker(MouseEventArgs press, VariableListItem item)
    {
        if (RowPress.WasSelectionStandingStill(press))
        {
            return;
        }

        ForgetCodesStatus();
        if (IsPicking(item))
        {
            _picker = null;
        }
        else if (CodesOnTheWay(item))
        {
            _codesSavingSaid = VariableDatasamlingKey.Of(item);
        }
        else if (_shownList is { } list)
        {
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
        ForgetCodesStatus();
        session.FreeText = DesiredDataOf(session.Item);
        _codeSaves[(session.List, session.Row)] = session;
        StateHasChanged();
    }

    private async Task<DesiredDataResult> SaveCodesAsync(CodePickerSession session, IReadOnlyList<DesiredCodeView> views)
    {
        if (session.Item.ItemId is not { } itemId)
        {
            return new DesiredDataResult(DesiredDataOutcome.NotFound);
        }

        var result = await Client.SetMyListItemDesiredCodesAsync(
            session.List, itemId, session.FreeText, [.. views.Select(view => view.ToChoice())]);
        // As the text write: the answer stands for the list it named, but the row's cache and message are this list's.
        if (result.Outcome == DesiredDataOutcome.Saved && _shownList == session.List)
        {
            _savedCodes[session.Row] = views;
            ForgetCodesStatus();
            _codesSaved = session.Row;
            Log?.LogDebug("code choices saved for item {ItemId} in list {ListId}", itemId, session.List);
        }

        return result;
    }

    // An open picker says its own failure. After that the row does, or the list's alert when the row's line is not shown.
    private void CodesSaveOver(CodePickerSession session, string? failure)
    {
        _codeSaves.Remove((session.List, session.Row));
        if (_codesSavingSaid == session.Row)
        {
            _codesSavingSaid = null;
        }

        if (failure is not null && _picker != session && _shownList == session.List)
        {
            ForgetCodesStatus();
            if (_openId == session.Row && _openListId == session.List && _openTab == PanelTab.Data)
            {
                _codesFailed = (session.Row, failure);
            }
            else
            {
                _codesFailedMessage = failure;
            }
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
