using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

// The reader's own «Ønskede data», in the column and in the opened row (Fhi.Metadata-l9l2n.256).
public sealed partial class VariableListView
{
    // What a save stored, until a list read asked for after it brings the text back: one asked for before has the old text.
    private readonly Dictionary<VariableDatasamlingKey, (int Number, string Text)> _savedWords = [];

    // A text stands here from the moment it is typed until it is saved, changed, or its row is removed here. No page read
    // touches it: nothing else holds the reader's words. The list is in the key, since a variable can sit in two.
    private readonly Dictionary<(Guid List, VariableDatasamlingKey Row), UnsavedWords> _unsavedWords = [];

    // One write out per row at a time, so the last text typed is the one Munin keeps.
    private readonly HashSet<(Guid List, VariableDatasamlingKey Row)> _wordsInFlight = [];

    // Key the sentences, so one that comes again with the same words is read out again, and no other is.
    private int _refusalsSaid;
    private readonly Dictionary<DesiredDataFailure, int> _failuresSaid = [];

    // A class: a write's answer is about the very text it sent, also where the same words have been typed again since.
    private sealed class UnsavedWords(VariableListItem item, string text)
    {
        // Kept with the text, so it can be sent again while the row is on another page.
        public VariableListItem Item { get; } = item;

        public string Text { get; } = text;

        public DesiredDataFailure Failure { get; set; }

        public int? RefusedMax { get; set; }

        public bool NotFound { get; set; }
    }

    private string DesiredDataFailureId(DesiredDataFailure reason) => $"munin-explorer-list-desired-data-failure-{reason}-{_instance}";

    private UnsavedWords? UnsavedWordsOf(VariableListItem item) =>
        _shownList is { } list ? _unsavedWords.GetValueOrDefault((list, VariableDatasamlingKey.Of(item))) : null;

    private IEnumerable<UnsavedWords> UnsavedOnPage => (_page?.Items ?? []).Select(UnsavedWordsOf).OfType<UnsavedWords>();

    // Why a text was not saved, its length apart. Each has a region of its own, so a field points at its own reason.
    private static readonly DesiredDataFailure[] DesiredDataReasons =
        [DesiredDataFailure.Failed, DesiredDataFailure.Throttled, DesiredDataFailure.SignInRequired];

    private string? DesiredDataMessage(DesiredDataFailure reason) =>
        !UnsavedOnPage.Any(words => words.Failure == reason) ? null
        : reason == DesiredDataFailure.SignInRequired ? T.SignInRequiredError
        : reason == DesiredDataFailure.Throttled ? T.RateLimitError
        : T.DesiredDataError;

    /// <summary>
    /// The sentence naming the ceiling, while a row on the page stands refused. Both sentences have regions of their own,
    /// which no other failure takes over, and the fields point at them (WCAG 3.3.1).
    /// </summary>
    private string? DesiredDataRefusalMessage =>
        UnsavedOnPage.FirstOrDefault(words => words.RefusedMax is not null)?.RefusedMax is { } max
            ? PickerOffered ? T.DesiredDataTooLong(max) : T.DesiredDataFieldTooLong(max)
            : null;

    /// <summary>What the field for one row shows.</summary>
    private string DesiredDataOf(VariableListItem item) =>
        UnsavedWordsOf(item)?.Text
        ?? (_savedWords.TryGetValue(VariableDatasamlingKey.Of(item), out var saved) ? saved.Text : item.DesiredDataFreeText ?? "");

    // Null leaves the attribute off: «false» on every other field is announced by some screen readers. A failed save marks
    // nothing invalid, since nobody looked at its text.
    private string? DesiredDataInvalid(VariableListItem item) =>
        UnsavedWordsOf(item)?.RefusedMax is null ? null : "true";

    private string? DesiredDataDescribedBy(VariableListItem item) => UnsavedWordsOf(item) switch
    {
        { RefusedMax: not null } => DesiredDataRefusalId,
        { Failure: not DesiredDataFailure.None } words => DesiredDataFailureId(words.Failure),
        _ => null,
    };

    /// <summary>Writes one row's text, or clears it. Unsaved, it stays in the field, so the reader never has to write it again.</summary>
    private async Task SaveDesiredDataAsync(VariableListItem item, string? text)
    {
        if (_shownList is not { } list)
        {
            return;
        }

        var row = VariableDatasamlingKey.Of(item);
        var key = (list, row);

        // Trimmed once, then both shown and sent: the API trims before it measures. Lines are joined,
        // from either textarea: the API keeps one line, and the column would run them together.
        var words = new UnsavedWords(item, string.Join(", ", (text ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));

        _unsavedWords[key] = words;
        ForgetFailures();

        if (State?.CodeSaves.Out(list, row) is { } waiting)
        {
            // The codes write carries this text too, and one that still waits must not store the older one over it.
            waiting.FreeText = words.Text;
        }

        BeginWords(list, item.VariableId);
        if (!_wordsInFlight.Add(key))
        {
            // The one that is out sends this text when it is answered.
            State?.RowWrites.End(list, item.VariableId);
            return;
        }

        try
        {
            while (true)
            {
                var sent = words;
                var result = await WriteDesiredDataAsync(list, sent);

                // Gone with its row: the answer is about a row that has left the list.
                if (!_unsavedWords.TryGetValue(key, out words!))
                {
                    break;
                }

                if (ReferenceEquals(words, sent))
                {
                    LandDesiredData(key, sent, result);
                    break;
                }
            }
        }
        finally
        {
            _wordsInFlight.Remove(key);
            State?.RowWrites.End(list, item.VariableId);
        }
    }

    private void LandDesiredData(
        (Guid List, VariableDatasamlingKey Row) key, UnsavedWords sent, (DesiredDataResult? Result, DesiredDataFailure Failure) answer)
    {
        if (answer.Result?.Outcome is DesiredDataOutcome.Saved)
        {
            KeepSavedWords(key, sent.Text);
            return;
        }

        // Only a refusal that names a ceiling is about the text; the rest is nothing the reader can shorten.
        sent.RefusedMax = answer.Result is { Outcome: DesiredDataOutcome.Refused, MaxLength: { } max } ? max : null;
        sent.NotFound = answer.Result?.Outcome is DesiredDataOutcome.NotFound;
        sent.Failure = sent.RefusedMax is null ? answer.Failure : DesiredDataFailure.None;

        if (!UnsavedOnPage.Contains(sent))
        {
            return;
        }

        if (sent.RefusedMax is not null)
        {
            _refusalsSaid++;
        }
        else
        {
            _failuresSaid[sent.Failure] = _failuresSaid.GetValueOrDefault(sent.Failure) + 1;
        }
    }

    private void KeepSavedWords((Guid List, VariableDatasamlingKey Row) key, string text)
    {
        _unsavedWords.Remove(key);
        if (_shownList == key.List)
        {
            _savedWords[key.Row] = (++_savesLanded, text);
        }
    }

    private async Task<(DesiredDataResult? Result, DesiredDataFailure Failure)> WriteDesiredDataAsync(Guid list, UnsavedWords words)
    {
        var variable = words.Item.VariableId;

        try
        {
            // By item where the API names one: the variable's own route refuses once it is in the list twice.
            var result = words.Item.ItemId is { } itemId
                ? await Client.SetMyListItemDesiredDataAsync(list, itemId, words.Text)
                : await Client.SetMyListDesiredDataAsync(list, variable, words.Text);

            return (result, DesiredDataFailure.Failed);
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused the annotation of variable {VariableId} in list {ListId}", variable, list);
            return (null, DesiredDataFailure.Throttled);
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            Log?.LogWarning(ex, "the API refused the annotation of variable {VariableId} in list {ListId} as unauthorised", variable, list);
            return (null, DesiredDataFailure.SignInRequired);
        }
        catch (Exception ex)
        {
            // Uncaught, it takes the circuit with it. The reader's own text stays out of the log.
            Log?.LogError(ex, "could not write the annotation of variable {VariableId} in list {ListId}", variable, list);
            return (null, DesiredDataFailure.Failed);
        }
    }

    // A save of the row's codes stores its text too, so one that was not saved by itself may be by now. One still out has its own answer.
    private void ForgetWordsSavedWithCodes(CodeSave save)
    {
        var key = (save.List, save.Row);
        if (!_wordsInFlight.Contains(key) && _unsavedWords.TryGetValue(key, out var words) && words.Text == save.SentText)
        {
            KeepSavedWords(key, words.Text);
        }
    }
}
