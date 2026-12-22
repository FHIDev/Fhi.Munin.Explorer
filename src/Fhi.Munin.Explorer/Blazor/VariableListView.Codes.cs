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

    private VariableDatasamlingKey? _codesSaved;

    // Saves that failed with their picker gone, by row, until the reader's next press on that row's picker or change in the list.
    private readonly Dictionary<(Guid List, VariableDatasamlingKey Row), string> _codesFailed = [];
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
        _shownList is { } list ? _codesFailed.GetValueOrDefault((list, VariableDatasamlingKey.Of(item))) : null;

    private string CodesStatusClass(VariableListItem item) =>
        CodesFailedText(item) is null ? "caption" : "infobox infobox--bg-yellow";

    // The failures no row's line says now. As NotesMessage, it steps aside while the row's own line is on the page.
    private string? CodesFailedMessage
    {
        get
        {
            var said = _codesFailed.Where(f => f.Key.List == _shownList && f.Key.Row != RowSayingCodes).Select(f => f.Value).Distinct().ToList();
            return said.Count == 0 ? null : string.Join(" ", said);
        }
    }

    private VariableDatasamlingKey? RowSayingCodes =>
        _openListId == _shownList && _openTab == PanelTab.Data && !SourceShown
        && PickerOffered && _openDetail?.KodeverkLinks.Any(link => link.HasCodeValues) == true
            ? _openId
            : null;

    // A variable leaving the list takes its save with it: the answer is about a row that is gone, or added anew.
    private void ForgetCodesFor(Guid list, VariableDatasamlingKey row)
    {
        _codeSaves.Remove((list, row));
        _codesFailed.Remove((list, row));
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

        if (IsPicking(item))
        {
            _picker = null;
        }
        else if (_shownList is { } list && !CodesOnTheWay(item))
        {
            _codesSaved = null;
            _codesFailed.Remove((list, VariableDatasamlingKey.Of(item)));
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
        if (result.Outcome == DesiredDataOutcome.Saved && _shownList == session.List && IsOut(session))
        {
            _savedCodes[session.Row] = views;
            _codesSaved = session.Row;
            Log?.LogDebug("code choices saved for item {ItemId} in list {ListId}", itemId, session.List);
        }

        return result;
    }

    private bool IsOut(CodePickerSession session) => _codeSaves.GetValueOrDefault((session.List, session.Row)) == session;

    // An open picker says its own failure; after that the row does, or the list's alert.
    private void CodesSaveOver(CodePickerSession session, string? failure)
    {
        if (IsOut(session))
        {
            _codeSaves.Remove((session.List, session.Row));
            if (failure is not null && _picker != session && _shownList == session.List)
            {
                _codesFailed[(session.List, session.Row)] = failure;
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
