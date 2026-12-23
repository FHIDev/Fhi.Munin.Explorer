using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.State;

// The saves of «Ønskede data» and notes that are out, by list and variable, and the row being replaced by one per
// datasamling. Kept for the circuit, as CodeSaves: the list view is a new one after a visit to another tab.
internal sealed class RowWrites
{
    private readonly Dictionary<(Guid List, Guid Variable), int> _begun = [];
    private readonly Dictionary<(Guid List, Guid Variable), int> _out = [];
    private readonly Dictionary<(Guid List, VariableDatasamlingKey Row), string> _failed = [];
    private TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A row is about to be replaced.</summary>
    public event Action? Started;

    /// <summary>The replacing of a row is over. Names the list and variable when rows were written past the page.</summary>
    public event Action<Written?>? Replaced;

    /// <summary>The variable whose rows were written. <paramref name="Removed"/>: the old row is gone, and a view has been told to read its page by that.</summary>
    public sealed record Written(Guid List, Guid Variable, bool Removed);

    /// <summary>The variable whose row is being replaced, and the list it is in; null when none is.</summary>
    public (Guid List, Guid Variable)? Replacing { get; private set; }

    /// <summary>How many saves the variable's rows in the list have begun, as <see cref="CodeSaves.Begun"/>.</summary>
    public int Begun(Guid list, Guid variable) => _begun.GetValueOrDefault((list, variable));

    public void Begin(Guid list, Guid variable)
    {
        _begun[(list, variable)] = Begun(list, variable) + 1;
        _out[(list, variable)] = _out.GetValueOrDefault((list, variable)) + 1;
    }

    public void End(Guid list, Guid variable)
    {
        _out[(list, variable)]--;
        var ended = _ended;
        _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ended.SetResult();
    }

    /// <summary>Waits until no save is out on any of the variable's rows in the list.</summary>
    public async Task AnsweredAsync(Guid list, Guid variable)
    {
        while (_out.GetValueOrDefault((list, variable)) > 0)
        {
            await _ended.Task;
        }
    }

    public void BeginReplacing(Guid list, Guid variable)
    {
        Replacing = (list, variable);
        Started?.Invoke();
    }

    public void EndReplacing(bool wrote, bool removed)
    {
        var written = wrote && Replacing is { } rows ? new Written(rows.List, rows.Variable, removed) : null;
        Replacing = null;
        Replaced?.Invoke(written);
    }

    /// <summary>Keeps a failure the row could not say, since it or its page was closed, until the row is opened.</summary>
    public void KeepFailure(Guid list, VariableDatasamlingKey row, string failure) => _failed[(list, row)] = failure;

    /// <summary>Says <paramref name="failure"/> instead of what is kept for the variable's rows, whose words are other ones now, except where that is <paramref name="unless"/>.</summary>
    public void ReplaceFailures(Guid list, Guid variable, string failure, string unless)
    {
        foreach (var key in _failed.Keys.Where(key => key.List == list && key.Row.VariableId == variable && _failed[key] != unless).ToList())
        {
            _failed[key] = failure;
        }
    }

    public string? TakeFailure(Guid list, VariableDatasamlingKey row) => _failed.Remove((list, row), out var failure) ? failure : null;

    public void ForgetRows(Guid list, Func<VariableDatasamlingKey, bool> left)
    {
        foreach (var key in _failed.Keys.Where(key => key.List == list && left(key.Row)).ToList())
        {
            _failed.Remove(key);
        }
    }

    public void Clear() => _failed.Clear();
}
