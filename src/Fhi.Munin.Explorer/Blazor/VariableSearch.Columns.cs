using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>Which columns the result rows carry, and the control that turns them on and off.</summary>
public partial class VariableSearch
{
    /// <summary>
    /// A column the reader can turn off.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Runa's seven data columns in Runa's order. Navn is deliberately not among them, in Runa either: it is
    /// the row's own disclosure button as well as its first column, so hiding it would take the
    /// control that opens the panel off the screen along with the value.
    /// </para>
    /// <para>
    /// English identifiers, with the three Norwegian catalogue terms kept as they are — a
    /// <c>kilde</c> is not a source, a <c>datasamling</c> is not a collection, and renaming them
    /// here would break the link to the field names the API answers with. See AGENTS.md.
    /// </para>
    /// </remarks>
    private enum ResultColumn
    {
        // A signed-in reader's pointer shortcut, not a fact about the variable, so the picker never offers it.
        SaveToList,
        Code,
        Kilde,
        Datasamling,
        Variabelgruppe,
        DataType,
        Status,
        DataPeriod,
    }

    /// <summary>Every optional column, in the order the picker lists the ones it offers.</summary>
    /// <remarks>
    /// The enum itself rather than a list restating it: two copies of one list drift apart
    /// independently, and a column added to <see cref="ResultColumn"/> without a line here would
    /// be one the reader could see but not turn off.
    /// </remarks>
    private static readonly ResultColumn[] OptionalColumns =
        [.. Enum.GetValues<ResultColumn>().Where(c => c != ResultColumn.SaveToList)];

    /// <summary>The columns that say something about the variable, which is all the last-column rule counts.</summary>
    private static readonly ResultColumn[] DataColumns = OptionalColumns;

    /// <summary>What the picker lists.</summary>
    private IEnumerable<ResultColumn> OfferedColumns => OptionalColumns;

    /// <summary>
    /// The columns the reader has turned off, seeded with the one that starts off.
    /// </summary>
    /// <remarks>
    /// Kode is in here from the start, the one entry the reader has not chosen: a code does not
    /// help anybody CHOOSE a variable, and it is the widest column in the row, so the hit list
    /// spends that width on the name and the datasamling. It is in the open panel regardless.
    /// <para>
    /// Not persisted and not in the host's URL, which is what Runa does today: the choice lasts as
    /// long as the page does and comes back complete on a refresh. Whether it should be remembered
    /// is a decision of its own — it needs somewhere to live, and this component deliberately owns
    /// no storage and no URL. Nothing here makes that harder: one field and one method is what a
    /// host-facing parameter would hook into.
    /// </para>
    /// </remarks>
    private readonly HashSet<ResultColumn> _hiddenColumns = [ResultColumn.Code];

    /// <summary>Whether the reader has made a choice about the Status column themselves.</summary>
    /// <remarks>
    /// Until they have, Status follows <see cref="ShowStatusColumn"/> — drawn only when historical
    /// variables can be in the list at all, because otherwise every row says the same word and a
    /// column that says the same word on every row is furniture rather than information. The one
    /// exception is <see cref="StatusIsAllThatIsLeft"/>, where furniture beats an empty row. Once
    /// the reader has pressed it, their choice wins and the filter stops moving it: a column that
    /// reappeared on its own after being turned off would be the picker undoing itself.
    /// </remarks>
    private bool _statusColumnChosen;

    /// <summary>The columns the reader turned off through the picker, which a host's Sort does not undo.</summary>
    private readonly HashSet<ResultColumn> _hiddenByReader = [];

    // Status shown because a host's Sort named it; kept apart from _statusColumnChosen so the
    // filter can still take the column back once «Vis historiske» is in force.
    private bool _statusShownForSort;

    private bool AutofitColumns => ServiceProvider.GetService<AutofitColumnsSwitch>()?.On == true;

    private string ResultClass =>
        "munin-explorer-data-list__result" + (AutofitColumns ? " munin-explorer-data-list__result--autofit" : "");

    // A grid has to be told its column count, and CSS cannot count: Navn and each optional column drawn.
    private string? ResultStyle => AutofitColumns
        ? $"--explorer-list-columns: {1 + Enum.GetValues<ResultColumn>().Count(ColumnVisible)}"
        : null;

    /// <summary>The panel the autofit list scrolls sideways in; with the flag off, the list alone.</summary>
    private RenderFragment ResultScroll(RenderFragment list) => builder =>
    {
        if (!AutofitColumns)
        {
            builder.AddContent(0, list);
            return;
        }

        // A Tab stop whether or not the list overflows, since detecting that needs script; but only with a name, and
        // without a result there is none. -1 rather than nothing, so a reader whose focus is on the panel keeps it.
        var named = Summary.Length > 0;
        builder.OpenElement(1, "div");
        builder.AddAttribute(2, "class", "munin-explorer-data-list__scroll");
        builder.AddAttribute(3, "role", named ? "region" : null);
        builder.AddAttribute(4, "tabindex", named ? "0" : "-1");
        builder.AddAttribute(5, "aria-label", named ? Summary : null);
        builder.AddContent(6, list);
        builder.CloseElement();
    };

    private string? PanelCellClass => AutofitColumns ? "munin-explorer-data-list__panel" : null;

    /// <summary>Whether a column is on screen.</summary>
    private bool ColumnVisible(ResultColumn column) => column switch
    {
        ResultColumn.SaveToList => ShowSaveButton,
        ResultColumn.Datasamling => true,
        ResultColumn.Status when !_statusColumnChosen =>
            ShowStatusColumn || StatusIsAllThatIsLeft || _statusShownForSort,
        _ => !_hiddenColumns.Contains(column),
    };

    // A Sort the host hands in — a restored link, or a later change — shows its column as if ticked,
    // so the order has a header carrying aria-sort; one the reader hid through the picker stays
    // hidden, and Status is held only until «Vis historiske» takes it over. (Fhi.Metadata-jqarq)
    private void ShowRestoredSortColumn()
    {
        if (ColumnSortedBy(_sort) is not { } column
            || ColumnVisible(column)
            || _hiddenByReader.Contains(column))
        {
            return;
        }

        if (column == ResultColumn.Status)
        {
            _statusShownForSort = true;
        }

        _hiddenColumns.Remove(column);
    }

    // The column whose header orders by this sort. An unknown member throws, as Texts.FieldLabel
    // does, so a new sort field cannot open a link on an order no header announces.
    private static ResultColumn? ColumnSortedBy(SortField sort) => sort switch
    {
        SortField.Code => ResultColumn.Code,
        SortField.Kilde => ResultColumn.Kilde,
        SortField.Datasamling => ResultColumn.Datasamling,
        SortField.Variabelgruppe => ResultColumn.Variabelgruppe,
        SortField.DataType => ResultColumn.DataType,
        SortField.Status => ResultColumn.Status,
        SortField.DataPeriod => ResultColumn.DataPeriod,
        // Navn is always on screen; the default order has no column of its own.
        SortField.Default or SortField.Name => null,
        _ => throw new ArgumentOutOfRangeException(nameof(sort), sort, "No column for this sort field."),
    };

    /// <summary>
    /// Whether Status is the only optional column the reader has not turned off.
    /// </summary>
    /// <remarks>
    /// The one case where an untouched Status column stays on screen against the filter, and it is
    /// there to keep the filter from doing what <see cref="ColumnLocked"/> forbids the picker to
    /// do. A reader browsing historical variables can hide the other six, at which point Status is
    /// locked as the last one left; turning "Vis historiske" off again would otherwise take it too
    /// and leave rows of nothing but names — the exact state the lock exists to prevent, reached
    /// through a control that says nothing about columns. Holding Status instead means the filter
    /// changes what is in the list without changing what a row says about it.
    /// <para>
    /// Reads <see cref="_hiddenColumns"/> directly rather than asking
    /// <see cref="ColumnVisible(ResultColumn)"/>, which would call back into this. For every column
    /// but Status the two say the same thing.
    /// </para>
    /// </remarks>
    private bool StatusIsAllThatIsLeft =>
        DataColumns.All(c => c == ResultColumn.Status || _hiddenColumns.Contains(c));

    /// <summary>How many of the data columns are on screen.</summary>
    private int VisibleColumnCount => DataColumns.Count(ColumnVisible);

    /// <summary>
    /// Whether this column is the only one left, and so refuses to be turned off.
    /// </summary>
    /// <remarks>
    /// The last visible column cannot be turned off, which is Runa's rule. Navn stays whatever
    /// happens, so the rule is about the seven data columns: a row of nothing but names is a list
    /// the picker could talk the reader into and not out of, since the way back is the same control
    /// that emptied it.
    /// <para>
    /// This constrains what the READER can turn off, and the filter cannot get around it. Turning
    /// "Vis historiske" back off normally takes an untouched Status column away, which is the
    /// filter's own doing and fine — unless Status is the only column left, in which case it stays.
    /// See <see cref="StatusIsAllThatIsLeft"/>: without that, six presses in the picker and one on
    /// a filter nobody associates with columns would together empty every row down to its name.
    /// </para>
    /// </remarks>
    // Datasamling is always locked on: it is what tells a variable's rows apart (Fhi.Metadata-d07al.1),
    // which also means the last-column rule can no longer be reached by another column.
    private bool ColumnLocked(ResultColumn column) =>
        column == ResultColumn.Datasamling || (ColumnVisible(column) && VisibleColumnCount == 1);

    /// <summary>Turns a column on or off, unless it is the last one left.</summary>
    /// <remarks>
    /// The ordering is deliberately left alone, including when the column being turned off is the
    /// one the list is ordered by. Hiding Kilde while the list is sorted by it keeps the rows in
    /// that order and takes the header cell carrying <c>aria-sort</c> and the arrow away with the
    /// column, so the way back to reversing it is to show the column again — which is what Excel
    /// does with a sort on a hidden column, and the alternative is worse: sorting is server-side,
    /// so falling back to the default order here would mean a press on a column control firing a
    /// query and reordering the list underneath the reader, with a failure path of its own.
    /// Nothing is lost silently — <see cref="Summary"/> still names the ordering, and
    /// it is a polite live region, so hiding the column does not stop the list from saying how it
    /// is ordered.
    /// </remarks>
    private void ToggleColumn(ResultColumn column)
    {
        if (ColumnLocked(column))
        {
            return;
        }

        // Read before the write, because Status's visibility is not simply "not hidden" until the
        // reader has chosen: with the filter hiding it, adding it to _hiddenColumns on a press
        // meant to SHOW it would leave it exactly as invisible as before.
        var visible = ColumnVisible(column);

        if (column == ResultColumn.Status)
        {
            _statusColumnChosen = true;
        }

        if (visible)
        {
            _hiddenColumns.Add(column);
            _hiddenByReader.Add(column);
        }
        else
        {
            _hiddenColumns.Remove(column);
            _hiddenByReader.Remove(column);
        }
    }

    /// <summary>A column's name, in the words the header above it uses.</summary>
    /// <remarks>
    /// The same strings the header cells and the rows' own screen-reader labels carry, so the
    /// picker and the column it turns off are never two names for one thing. An unknown member
    /// throws for the reason <see cref="Texts.FieldLabel"/> does: a column added to
    /// <see cref="ResultColumn"/> without a word here would sit in the list unlabelled.
    /// </remarks>
    private string ColumnLabel(ResultColumn column) => column switch
    {
        ResultColumn.Code => T.FieldCode,
        ResultColumn.Kilde => T.FieldSource,
        ResultColumn.Datasamling => T.FieldDataCollection,
        ResultColumn.Variabelgruppe => T.FieldVariableGroup,
        ResultColumn.DataType => T.FieldDataType,
        ResultColumn.Status => T.FieldStatus,
        ResultColumn.DataPeriod => T.FieldDataPeriod,
        _ => throw new ArgumentOutOfRangeException(nameof(column), column, "No label for this column.")
    };

    /// <summary>The hint the locked column points at, minted per instance like the other ids.</summary>
    private string ColumnsHintId => $"munin-explorer-columns-hint-{_instance}";

    // One menu at a time in the row: «Last ned utvalg» shuts as «Kolonner» opens, and the other way round.
    private ColumnsFold? _columns;

    private ColumnsFold Columns => _columns ??= new(_instance, () => _downloadOpen = false);

    /// <summary>The column picker, drawn by the shared <see cref="Fhi.Munin.Explorer.Blazor.ColumnPicker"/>.</summary>
    /// <remarks>
    /// The markup is shared with the kilde table's; what is this list's own is which columns there are, what
    /// each is called, and the rule that the last one cannot be turned off.
    /// </remarks>
    private RenderFragment ColumnPicker() =>
        Blazor.ColumnPicker.For(
            this,
            Columns,
            T.Columns,
            T.CloseMenu,
            [.. OfferedColumns.Select(column => new Blazor.ColumnPicker.Choice(
                ColumnLabel(column),
                ColumnVisible(column),
                ColumnLocked(column),
                () =>
                {
                    ToggleColumn(column);

                    return Task.CompletedTask;
                }))],
            (ColumnsHintId, T.DatasamlingColumnHint),
            DownloadControl());
}
