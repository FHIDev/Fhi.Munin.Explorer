using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Logging;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// «Velg liste» for a reader with many saved lists: a button naming the shown list opens a panel with a search field, a
/// sort and the lists the reader chose last. <see cref="VariableListView"/> draws it in place of a plain select, behind
/// <see cref="Client.MuninExplorerFeatures.ListPicker"/>, from 8 lists up; a host has no need to mount it itself.
/// </summary>
/// <remarks>The sort and the last choices are kept in this browser only, never sent to Munin.</remarks>
public sealed partial class ListPicker : ComponentBase, IAsyncDisposable
{
    /// <summary>From this many lists up the picker replaces the plain select.</summary>
    internal const int Threshold = 8;

    /// <summary>How many of the reader's last choices are kept and shown on top.</summary>
    internal const int RecentCount = 3;

    internal const string SortKey = "munin-explorer.list-sort";
    internal const string RecentKey = "munin-explorer.recent-lists";

    /// <summary>How long focus may be outside the picker, moving between its controls, before the module is asked whether it left.</summary>
    internal static readonly TimeSpan FocusLeaveGrace = TimeSpan.FromMilliseconds(100);

    internal enum ListSort
    {
        Name,
        Created,
    }

    private readonly string _instance = Guid.NewGuid().ToString("N")[..8];
    private ExplorerInterop? _interop;
    private ILogger? _log;
    private ElementReference _button;
    private ElementReference _search;
    private bool _open;
    private bool _focusSearch;
    private bool _focusButton;
    private bool _revealActive;
    private bool _preferencesAsked;

    private bool _preferencesAnswered;
    private int _sortChoices;
    private int _focusTurn;
    private string _query = "";
    private ListSort _sort = ListSort.Name;
    private List<Guid> _recent = [];
    private int _active = -1;

    [Inject] private IJSRuntime Js { get; set; } = null!;

    [Inject] private IServiceProvider ServiceProvider { get; set; } = null!;

    private ILogger? Log => _log ??= ExplorerLog.For<ListPicker>(ServiceProvider);

    /// <summary>The reader's lists, in any order.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<VariableList> Lists { get; set; } = [];

    /// <summary>The list shown now; null before one is.</summary>
    [Parameter] public Guid? Selected { get; set; }

    /// <summary>A list's size as the row and the button say it, such as «128 variabler».</summary>
    [Parameter, EditorRequired] public Func<VariableList, string> CountText { get; set; } = null!;

    /// <summary>Whether a list carries the ended-variables mark the select gives it; null marks none.</summary>
    [Parameter] public Func<VariableList, bool>? Ended { get; set; }

    /// <summary>Called with the list the reader chose; not called when they choose the one already shown.</summary>
    [Parameter] public EventCallback<Guid> Chosen { get; set; }

    /// <summary>The reader's language, «no» or «en».</summary>
    [Parameter] public string Language { get; set; } = "no";

    /// <summary>The button naming the shown list, for the view to put focus on after it creates or copies a list.</summary>
    internal ElementReference Button => _button;

    internal ElementReference SearchField => _search;

    private Texts T => Texts.For(Language);

    private string Id(string part) => $"munin-explorer-list-picker-{_instance}-{part}";

    private VariableList? SelectedList => Lists.FirstOrDefault(l => l.Id == Selected);

    private string Query => _query.Trim();

    private string AllHeading =>
        Query.Length > 0 ? T.ListPickerFound
        : _sort == ListSort.Name ? T.ListPickerAllByName
        : T.ListPickerAllByCreated;

    private sealed record Option(VariableList List, bool Recent, int Index, string Id);

    /// <summary>The options in the order they are drawn and walked: the last choices that match first, then the rest that
    /// match, each list once.</summary>
    private List<Option> VisibleOptions
    {
        get
        {
            var recent = RecentLists.Where(Matches).ToList();
            var matching = Sorted(Lists.Where(l => Matches(l) && !recent.Contains(l)));
            var options = new List<Option>(recent.Count + matching.Count);
            foreach (var list in recent)
            {
                options.Add(new Option(list, true, options.Count, Id($"recent-{list.Id:N}")));
            }

            foreach (var list in matching)
            {
                options.Add(new Option(list, false, options.Count, Id($"list-{list.Id:N}")));
            }

            return options;
        }
    }

    private List<VariableList> RecentLists =>
        [.. _recent.Select(id => Lists.FirstOrDefault(l => l.Id == id)).OfType<VariableList>().Take(RecentCount)];

    private bool Matches(VariableList list) => Query.Length == 0 || FirstMatch(list.Name).Length > 0;

    // Found the way Matches finds it, so the marked letters are the ones that matched, however many the culture counts.
    private (int Start, int Length) FirstMatch(string name)
    {
        // The invariant culture: Norwegian's own compare reads «aa» as «å», so «Ha» would not find «Haaland» until «Haa».
        var start = System.Globalization.CultureInfo.InvariantCulture.CompareInfo
            .IndexOf(name, Query, System.Globalization.CompareOptions.IgnoreCase, out var length);

        return start >= 0 ? (start, length) : (0, 0);
    }

    internal (string Before, string Match, string After) NameParts(string name)
    {
        if (Query.Length == 0)
        {
            return (name, "", "");
        }

        var (start, length) = FirstMatch(name);

        return length == 0 ? (name, "", "") : (name[..start], name.Substring(start, length), name[(start + length)..]);
    }

    // The catalogue's Norwegian order in both languages: the names are the reader's own, and mostly Norwegian.
    private static List<VariableList> SortedBy(IEnumerable<VariableList> lists, ListSort sort) => sort == ListSort.Name
        ? [.. lists.OrderBy(l => l.Name, CatalogueProperties.CatalogueOrder).ThenBy(l => l.Id)]
        : [.. lists.OrderByDescending(l => CatalogueDate.Written(l.CreatedAt) ?? DateTimeOffset.MinValue).ThenBy(l => l.Id)];

    private List<VariableList> Sorted(IEnumerable<VariableList> lists) => SortedBy(lists, _sort);

    private string MetaText(VariableList list) =>
        CatalogueDate.DayOrNothing(list.CreatedAt, Language) is { } day
            ? $"{CountText(list)} · {T.ListPickerCreated(day)}"
            : CountText(list);

    private string StatusText(List<Option> options)
    {
        if (Query.Length == 0)
        {
            return T.ListPickerCount(Lists.Count, _sort == ListSort.Name);
        }

        var matches = options.Count;

        return matches == 0 ? T.ListPickerNoMatch : T.ListPickerMatches(matches, Lists.Count);
    }

    private string? ActiveOptionId(List<Option> options) =>
        _active >= 0 && _active < options.Count ? options[_active].Id : null;

    // A double-click or a shift-click is a reader selecting the list's name, not pressing the button (Fhi.Metadata-zel47).
    private void Toggle(MouseEventArgs released)
    {
        if (RowPress.WasSelectionStandingStill(released))
        {
            return;
        }

        // Focus back on the button: in Safari the press left it on nothing.
        if (_open)
        {
            Close(returnFocus: true);
            return;
        }

        _open = true;
        _query = "";
        _active = -1;
        _focusSearch = true;
        _focusTurn++;
    }

    // A new turn, so an answer to a focus-out from before is not taken for this panel.
    private void Close(bool returnFocus)
    {
        _focusTurn++;
        _open = false;
        _active = -1;
        _focusButton = returnFocus;
    }

    private void FocusIn() => _focusTurn++;

    // Focus moving between the picker's own controls leaves it and comes back at once; only a focusout that no focusin
    // follows within the grace period, and that the module does not see as a window switch or a press, has left it.
    private async Task FocusOutAsync()
    {
        if (!_open)
        {
            return;
        }

        var turn = ++_focusTurn;
        await Task.Delay(FocusLeaveGrace);
        if (turn != _focusTurn || !_open)
        {
            return;
        }

        // Asked once the grace is over; a focusin or a close while the answer was out wins over it.
        if (await FocusStaysAsync() || turn != _focusTurn || !_open)
        {
            return;
        }

        Close(returnFocus: false);
        StateHasChanged();
    }

    // Without the module the answer is no, and the picker closes as it did before it could ask.
    private async Task<bool> FocusStaysAsync() =>
        _interop is { } interop && await interop.FocusStaysAsync(Id("root"), Id("button")) == true;

    private void Search(ChangeEventArgs e)
    {
        _query = e.Value?.ToString() ?? "";
        _active = -1;
    }

    private async Task SortAsync(ListSort sort)
    {
        _sort = sort;
        _active = -1;
        _sortChoices++;
        await WriteAsync(SortKey, sort == ListSort.Created ? "created" : null);
    }

    private async Task KeyAsync(KeyboardEventArgs e)
    {
        var options = VisibleOptions;
        if (_active >= options.Count)
        {
            _active = -1;
        }

        switch (e.Key)
        {
            case "ArrowDown" when options.Count > 0:
                _active = _active < 0 || _active >= options.Count - 1 ? 0 : _active + 1;
                _revealActive = true;
                break;
            case "ArrowUp" when options.Count > 0:
                _active = _active <= 0 ? options.Count - 1 : _active - 1;
                _revealActive = true;
                break;
            case "Enter" when _active >= 0:
                await ChooseAsync(options[_active].List.Id);
                break;
        }
    }

    private void PickerKey(KeyboardEventArgs e)
    {
        if (e.Key == "Escape" && _open)
        {
            Close(returnFocus: true);
        }
    }

    private async Task ChooseAsync(Guid id)
    {
        Close(returnFocus: true);
        // From the stored ids, not the drawn ones: another reader's in this browser are kept for them (the README's row),
        // and a deleted list's id keeps its place until three later choices push it out.
        _recent = [id, .. _recent.Where(r => r != id).Take(RecentCount - 1)];

        if (id != Selected)
        {
            await Chosen.InvokeAsync(id);
        }

        // Before the stored choices are in, writing would replace them; ReadPreferencesAsync writes the merge instead.
        if (_preferencesAnswered)
        {
            await WriteAsync(RecentKey, StoredRecent);
        }
    }

    // Once the panel is first open. A sort the reader chose while the two reads were out wins over the stored one, and
    // lists chosen meanwhile go before the stored ones; anything else the reader did keeps their place in the list.
    private async Task ReadPreferencesAsync(ExplorerInterop interop)
    {
        _preferencesAsked = true;
        var sortChoices = _sortChoices;
        var sortRead = interop.ReadPreferenceAsync(SortKey);
        var recentRead = interop.ReadPreferenceAsync(RecentKey);
        var sort = await sortRead;
        var recent = await recentRead;
        _preferencesAnswered = true;

        // By the list, not the option: the read can move the active list into «Nylig brukt», where its option has another id.
        var options = VisibleOptions;
        Guid? active = _active >= 0 && _active < options.Count ? options[_active].List.Id : null;
        if (sortChoices == _sortChoices)
        {
            _sort = sort == "created" ? ListSort.Created : ListSort.Name;
        }

        var chosenMeanwhile = _recent.Count > 0;
        _recent = [.. _recent.Concat(ParseRecent(recent)).Distinct().Take(RecentCount)];
        _active = active is null ? -1 : VisibleOptions.FindIndex(o => o.List.Id == active);
        _revealActive = _active >= 0;
        StateHasChanged();
        if (chosenMeanwhile)
        {
            await WriteAsync(RecentKey, StoredRecent);
        }
    }

    private string StoredRecent => string.Join(',', _recent.Select(r => r.ToString("N")));

    internal static IEnumerable<Guid> ParseRecent(string? stored) =>
        (stored ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => Guid.TryParseExact(part, "N", out var id) ? id : (Guid?)null)
            .OfType<Guid>()
            .Distinct()
            .Take(RecentCount);

    // Kept only once the module is up; a choice made before the stored ones are read is merged with them on the read.
    private Task WriteAsync(string key, string? value) =>
        _interop is { } interop ? interop.WritePreferenceAsync(key, value) : Task.CompletedTask;

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        var interop = _interop ??= new ExplorerInterop(Js);

        // Focus first, so a first open does not wait for the module and the two reads before the field takes it.
        await MoveFocusAsync();

        if (await interop.TryLoadAsync() && !_preferencesAsked && (_open || _recent.Count > 0))
        {
            await ReadPreferencesAsync(interop);
        }

        if (_revealActive && _open && ActiveOptionId(VisibleOptions) is { } active)
        {
            _revealActive = false;
            await interop.RevealOptionAsync(active);
        }
    }

    private async Task MoveFocusAsync()
    {
        try
        {
            if (_focusSearch && _open)
            {
                _focusSearch = false;
                await _search.FocusAsync();
            }
            else if (_focusButton)
            {
                _focusButton = false;
                await _button.FocusAsync();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException or TaskCanceledException)
        {
            Log?.LogDebug(ex, "focus could not move in the list picker");
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_interop is { } interop)
        {
            await interop.DisposeAsync();
        }
    }
}
