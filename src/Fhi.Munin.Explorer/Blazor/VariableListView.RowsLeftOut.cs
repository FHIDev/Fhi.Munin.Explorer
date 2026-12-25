using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

// The rows Munin would not save when a list was copied or a shared list was saved (Fhi.Metadata-l9l2n.267).
public sealed partial class VariableListView
{
    // More than this and the names are longer to read than the list is to look through.
    private const int MaxNamedRows = 5;

    private RowsLeftOutSaid? _rowsLeftOut;

    // Name is the list that was made, or the one the rows came from when none was.
    private sealed record RowsLeftOutSaid(string Name, bool Made, IReadOnlyList<VariableListItem> Rows);

    private string? RowsLeftOutMessage => _rowsLeftOut switch
    {
        null => null,
        { Made: false } none => T.NoRowSaved(none.Name),
        var some => T.RowsNotSaved(some.Name, some.Rows.Count, NamesOf(some.Rows))
    };

    // Nobody who comes after the reader is told what the reader's rows are.
    private void SayRowsLeftOut(string name, bool made, IReadOnlyList<VariableListItem> rows, int reader)
    {
        if (rows.Count > 0 && State?.Reader == reader)
        {
            _rowsLeftOut = new RowsLeftOutSaid(name, made, rows);
        }
    }

    /// <summary>Whether the list made for rows that were all refused is gone again; it stays when it isn't known to be empty.</summary>
    private async Task<bool> DiscardUnfilledAsync(Guid list)
    {
        try
        {
            // It is in the picker and in the reader's other tabs from the moment it is made, so a row may have been saved to it.
            if (await Client.GetMyListVariablesAsync(list, page: 1, pageSize: 1) is { TotalCount: > 0 })
            {
                return false;
            }
        }
        catch (Exception ex)
        {
            Log?.LogWarning(ex, "could not read whether list {ListId} is empty, so it is kept", list);
            return false;
        }

        return await DiscardRefusedSaveAsync(list);
    }

    // All of them or none: a list of names one short of the count reads as a mistake.
    private static IReadOnlyList<(string Variable, string? Datasamling)> NamesOf(IReadOnlyList<VariableListItem> rows)
    {
        if (rows.Count > MaxNamedRows)
        {
            return [];
        }

        var names = rows.Select(r => (Present(r.VariableName) ?? Present(r.VariableCode), Present(r.DatasamlingName))).ToList();
        return names.Any(n => n.Item1 is null) ? [] : [.. names.Select(n => (n.Item1!, n.Item2))];
    }
}
