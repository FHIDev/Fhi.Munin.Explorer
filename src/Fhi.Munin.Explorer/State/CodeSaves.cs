using Fhi.Munin.Explorer.Contracts;

namespace Fhi.Munin.Explorer.State;

/// <summary>One press on the code picker's «Lagre», from the press to its answer.</summary>
internal sealed class CodeSave(Guid list, VariableDatasamlingKey row, string freeText)
{
    public Guid List { get; } = list;

    public VariableDatasamlingKey Row { get; } = row;

    // The row's free text, which goes with the codes. Held here because the view's own drafts are another list's after a switch.
    public string FreeText { get; set; } = freeText;

    /// <summary>The text the request carried, null until it is sent: FreeText can change while the answer is out.</summary>
    public string? SentText { get; set; }
}

// The code picker's saves that are out, and those that failed, by list and row. Kept for the circuit and not in the list
// view, which goes when the reader opens another tab and comes back as a new one (Fhi.Metadata-l9l2n.246).
internal sealed class CodeSaves
{
    private readonly Dictionary<(Guid List, VariableDatasamlingKey Row), CodeSave> _out = [];
    private readonly Dictionary<(Guid List, VariableDatasamlingKey Row), string> _failed = [];
    private readonly Dictionary<(Guid List, Guid Variable), int> _begun = [];
    private readonly Dictionary<(Guid List, VariableDatasamlingKey Row), int> _requests = [];
    private TaskCompletionSource _answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private (Guid List, VariableDatasamlingKey Row, VariableDatasamlingKey Into)? _leaving;

    /// <summary>A save is over: with the codes when they were stored, with null when they were not.</summary>
    public event Action<CodeSave, IReadOnlyList<DesiredCodeView>?>? Over;

    /// <summary>A save has begun.</summary>
    public event Action? Started;

    /// <summary>One of the variable's rows in the list is about to be removed.</summary>
    public event Action<Guid, Guid>? Leaving;

    public CodeSave? Out(Guid list, VariableDatasamlingKey row) => _out.GetValueOrDefault((list, row));

    /// <summary>Whether a save is out on any of the variable's rows in the list.</summary>
    public bool AnyOut(Guid list, Guid variable) => _out.Keys.Any(key => key.List == list && key.Row.VariableId == variable);

    /// <summary>How many saves the variable's rows in the list have begun: one read before a long write and once more after tells of a save between.</summary>
    public int Begun(Guid list, Guid variable) => _begun.GetValueOrDefault((list, variable));

    /// <summary>The row is being removed, with its codes copied to <paramref name="into"/>: from now on no save on the variable's rows is taken.</summary>
    public void BeginLeaving(Guid list, VariableDatasamlingKey row, VariableDatasamlingKey into)
    {
        _leaving = (list, row, into);
        Leaving?.Invoke(list, row.VariableId);
    }

    public void EndLeaving() => _leaving = null;

    /// <summary>
    /// Whether a save on the row comes too late, since one of the variable's rows is being removed. The failure is then
    /// told of the row itself, or of the one that takes its place, which outlives the removal.
    /// </summary>
    public bool RefuseLate(Guid list, VariableDatasamlingKey row, string failure)
    {
        if (_leaving is not { } leaving || leaving.List != list || leaving.Row.VariableId != row.VariableId)
        {
            return false;
        }

        _failed[(list, row == leaving.Row ? leaving.Into : row)] = failure;
        return true;
    }

    /// <summary>
    /// The request itself has been sent. Apart from <see cref="Out"/>: a save can wait before its request, and a removed row
    /// or a sign-out ends the save and not the request.
    /// </summary>
    public void BeginRequest(CodeSave save) =>
        _requests[(save.List, save.Row)] = _requests.GetValueOrDefault((save.List, save.Row)) + 1;

    public void EndRequest(CodeSave save)
    {
        _requests[(save.List, save.Row)]--;
        var answered = _answered;
        _answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        answered.SetResult();
    }

    /// <summary>Whether a request with the row's codes, and so its text, is out.</summary>
    public bool RequestOut(Guid list, VariableDatasamlingKey row) => _requests.GetValueOrDefault((list, row)) > 0;

    /// <summary>Waits until none is.</summary>
    public async Task AnsweredAsync(Guid list, VariableDatasamlingKey row)
    {
        while (RequestOut(list, row))
        {
            await _answered.Task;
        }
    }

    public bool IsOut(CodeSave save) => Out(save.List, save.Row) == save;

    public void Begin(CodeSave save)
    {
        _out[(save.List, save.Row)] = save;
        _begun[(save.List, save.Row.VariableId)] = Begun(save.List, save.Row.VariableId) + 1;
        Started?.Invoke();
    }

    public void Stored(CodeSave save, IReadOnlyList<DesiredCodeView> codes)
    {
        if (IsOut(save))
        {
            _out.Remove((save.List, save.Row));
            Over?.Invoke(save, codes);
        }
    }

    /// <summary>Ends a save that stored nothing. <paramref name="failure"/> is what the list must say; null when nothing is to be said there.</summary>
    public void End(CodeSave save, string? failure)
    {
        if (!IsOut(save))
        {
            return;
        }

        _out.Remove((save.List, save.Row));
        if (failure is not null)
        {
            _failed[(save.List, save.Row)] = failure;
        }

        Over?.Invoke(save, null);
    }

    public string? Failure(Guid list, VariableDatasamlingKey row) => _failed.GetValueOrDefault((list, row));

    public IEnumerable<(VariableDatasamlingKey Row, string Text)> Failures(Guid list) =>
        _failed.Where(f => f.Key.List == list).Select(f => (f.Key.Row, f.Value));

    public void ForgetFailure(Guid list, VariableDatasamlingKey row) => _failed.Remove((list, row));

    public void ForgetFailures(Guid list) => Remove(_failed, key => key.List == list);

    // A variable leaving the list takes its save with it: the answer is about a row that is gone, or added anew.
    public void ForgetRows(Guid list, Func<VariableDatasamlingKey, bool> left)
    {
        Remove(_out, key => key.List == list && left(key.Row));
        Remove(_failed, key => key.List == list && left(key.Row));
    }

    public void Clear()
    {
        _out.Clear();
        _failed.Clear();
    }

    private static void Remove<T>(
        Dictionary<(Guid List, VariableDatasamlingKey Row), T> from, Func<(Guid List, VariableDatasamlingKey Row), bool> which)
    {
        foreach (var key in from.Keys.Where(which).ToList())
        {
            from.Remove(key);
        }
    }
}
