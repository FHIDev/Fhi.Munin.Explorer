using System.Text;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Logging;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// «Ønskede data» from a variable's code lists: one tab per list, each a tree whose parent boxes mean «with everything
/// under it», searched first when the list is long, with a read-only summary of what is chosen under it.
/// </summary>
/// <remarks>The choices are a draft until <see cref="Save"/> answers: a refusal leaves them on screen to fix.</remarks>
public sealed partial class DesiredCodePicker : ComponentBase, IDisposable
{
    /// <summary>The most choices one save accepts for an item; an import may store more.</summary>
    internal const int MaxChoices = 200;
    internal const int FoldAfter = 10;

    // Lists up to this many codes open as a tree alone; longer ones open with the search field first.
    internal const int SmallList = 200;

    // The API's largest page; a level is read page by page until it is whole or reaches LevelCap.
    internal const int PageSize = 100;

    // A flat list's one level is shown up to this many codes; search finds the rest.
    internal const int LevelCap = 200;

    internal const int SearchCap = 100;

    internal static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(300);

    private const string Top = "";
    private const string TreeSection = "tree";
    private const string HitsSection = "hits";

    private readonly string _instance = Guid.NewGuid().ToString("N")[..8];
    private readonly List<Choice> _choices = [];

    // Choices the tree may not show, each with a «Fjern» in the summary. Munin sends no count also while a list cannot be
    // read, so _noCount holds only until a loaded level of the tree holds the code; not found on the way into the tree,
    // gone from a level read whole, or named by a refused save, holds until the line goes.
    private readonly HashSet<DesiredCodeChoice> _noCount = [];
    private readonly HashSet<DesiredCodeChoice> _notInTree = [];
    private readonly Dictionary<KodeverkKey, ListState> _lists = [];
    private readonly Dictionary<int, ElementReference> _tabButtons = [];
    private readonly Dictionary<string, ElementReference> _rows = [];
    private int _tab;
    private ElementReference _counter;
    private bool _focusTab;
    private bool _focusCounter;
    private string? _focusRow;
    private bool _saving;

    // The «Lagre» that is not over: from the press, through the wait for an untick, until its answer or «Avbryt».
    private object? _save;
    private int? _union;
    private int _unionRun;
    private int _revealRun;
    private bool _disposed;

    // The presses that change the draft, one after another: an untick may read, and the next one acts on what it left.
    // «Fjern» in the summary alone acts at once.
    private Task _changes = Task.CompletedTask;

    // What went wrong and is still so, oldest first; the alert says the newest one shown.
    private readonly List<Notice> _notices = [];

    // Holds: whether its reason is still there; without one it stands until the next press. A refusal keeps a waiting
    // «Lagre» from sending, also when a press has taken it off the page.
    private sealed class Notice(Func<string?> text, Func<bool>? holds, bool refusal)
    {
        // Null while it only keeps «Lagre» from sending.
        public string? Text => text();

        // What a refusal for lack of room left out.
        public LeftOutCodes? LeftOut { get; init; }

        public bool Refusal { get; } = refusal;

        public bool Shown { get; set; } = true;

        public bool Holds => holds?.Invoke() ?? true;
    }

    private sealed class LeftOutCodes(KodeverkLink link, ListState state, IEnumerable<KodeverkCodeHit> hits)
    {
        public KodeverkLink Link => link;

        public ListState State => state;

        // Those still not chosen.
        public List<KodeverkCodeHit> Hits { get; } = [.. hits];

        // There has been room since, so «full» is no longer why they are left out.
        public bool RoomMade { get; set; }

        // «Lagre» stopped at it.
        public bool Stopped { get; set; }
    }

    [Inject] private IMuninExplorerClient Client { get; set; } = null!;

    [Inject] private IServiceProvider ServiceProvider { get; set; } = null!;

    [CascadingParameter] private CodePickerSession? Session { get; set; }

    /// <summary>The variable whose code lists are offered.</summary>
    [Parameter, EditorRequired] public Guid VariableId { get; set; }

    /// <summary>The variable's code lists; only those whose values can be fetched get a tab.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<KodeverkLink> Links { get; set; } = [];

    /// <summary>What is stored now, the starting draft.</summary>
    [Parameter] public IReadOnlyList<DesiredCodeView> Chosen { get; set; } = [];

    /// <summary>
    /// Stores the draft (with the row's free text, which the caller holds), each choice with what the picker knows of
    /// it, so the caller can show what was saved without reading the list again. Saved closes the picker.
    /// </summary>
    [Parameter, EditorRequired] public Func<IReadOnlyList<DesiredCodeView>, Task<DesiredDataResult>> Save { get; set; } = null!;

    /// <summary>Raised on «Avbryt», and after a save the API took.</summary>
    [Parameter] public EventCallback Closed { get; set; }

    [Parameter] public string Language { get; set; } = "no";

    private Texts T => Texts.For(Language);

    private ILogger? _log;

    // The package's guarded logger: a host's failing provider must not turn a handled failure into a dead circuit.
    private ILogger? Log => _log ??= ExplorerLog.For<DesiredCodePicker>(ServiceProvider);

    private TimeProvider Clock => ServiceProvider.GetService<TimeProvider>() ?? TimeProvider.System;

    // One tab per code list: a payload can name one twice, and a tab keyed twice would end the circuit.
    internal IReadOnlyList<KodeverkLink> Tabs =>
        [.. Links.Where(link => link.HasCodeValues).DistinctBy(KodeverkKey.Of)];

    // The catalogue's names are Norwegian; marked so an English page reads them in Norwegian (WCAG 3.1.2).
    private string? CatalogueLang => ReaderLanguage.IsEnglish(Language) ? "no" : null;

    private KodeverkLink? Current => Tabs.Count == 0 ? null : Tabs[Math.Clamp(_tab, 0, Tabs.Count - 1)];

    private bool IsShown(KodeverkLink link) => Current is { } now && KodeverkKey.Of(now) == KodeverkKey.Of(link);

    private bool Full => _choices.Count >= MaxChoices;

    private string Id(string part) => $"munin-explorer-picker-{_instance}-{part}";

    protected override void OnInitialized()
    {
        // Every stored choice, also past the cap: an imported item may hold more, and a cut would drop them on save (Fhi.Metadata-9huq2.43).
        foreach (var view in Chosen)
        {
            var choice = new Choice(view.ToChoice(), view.Name, view.ToName, view.Expired, view.Count, view.KodeverkName, view.Ancestors);
            if (Insert(_choices.Count, choice) && view.Count is null)
            {
                _noCount.Add(choice.Value);
            }
        }
    }

    // Only an import stores more than the cap (Fhi.Metadata-9huq2.33). Until it fits, removal is the one edit allowed: every line gets «Fjern»,
    // and a tick, a search's «Velg treffene» and a parent's split are refused even where they would end at or under it.
    private bool OverFromImport => _choices.Count > MaxChoices;

    private string FullMessage => OverFromImport ? T.PickerOverFromImport(MaxChoices, _choices.Count) : T.PickerFull(MaxChoices);

    // The import's sentence names a count, so it goes when that count is no longer the draft's.
    private void RefuseFull(Func<bool> holds)
    {
        var count = _choices.Count;
        Refuse(FullMessage, OverFromImport ? () => _choices.Count == count && holds() : holds);
    }

    // Room made by a later press takes the message away, but «Lagre» would still be sent without the codes left out.
    private void RefuseNoRoom(KodeverkLink link, ListState state, IReadOnlyList<KodeverkCodeHit> hits)
    {
        var left = new LeftOutCodes(link, state, hits);
        Refuse(new Notice(
            () => !left.RoomMade ? FullMessage : left.Stopped ? T.PickerLeftOut : null, () => left.Hits.Count > 0, refusal: true)
        {
            LeftOut = left,
        });
    }

    private string? Alert => _notices.LastOrDefault(n => n is { Shown: true, Text: not null })?.Text;

    // At the press and never when its work ends, which would wipe what another press was told meanwhile. A refusal that
    // came while «Lagre» waits is only taken off the page, and codes left out stay for «Lagre» until the page has said so.
    private void ClearNotices()
    {
        var said = Alert;
        _notices.RemoveAll(n => !n.Refusal || (_save is null && (n.LeftOut is null || (said is not null && n.Text == said))));
        foreach (var notice in _notices)
        {
            notice.Shown = false;
        }
    }

    private void DropSettledNotices()
    {
        foreach (var notice in _notices)
        {
            // Chosen now, by this press or before it; unticked later it is not left out.
            if (notice.LeftOut is { } left)
            {
                left.Hits.RemoveAll(hit => TickOf(left.Link, left.State, hit) == Tick.Checked);
                left.RoomMade |= left.Hits.All(hit => HasRoomFor(left.Link, hit));
            }
        }

        _notices.RemoveAll(n => !n.Holds);
    }

    // The summary keys its lines on the value, so two equal choices would end the circuit; saved data may repeat one.
    private bool Insert(int at, Choice choice)
    {
        if (_choices.Any(c => c.Value == choice.Value))
        {
            return false;
        }

        _choices.Insert(Math.Clamp(at, 0, _choices.Count), choice);
        return true;
    }

    // A saved range from an ICD-10 block's first category to its last (E10..E14 under «E10-E14») stops at E14, so it
    // leaves out E14's subcodes. It lies inside the block, so it is the block only when both count the same codes.
    private static string? BlockOf(Choice choice) =>
        choice.Value.Kind == DesiredCodeKinds.Range && choice.Count is not null
        && choice.Ancestors.Contains($"{choice.Value.Code}-{choice.Value.To}")
            ? $"{choice.Value.Code}-{choice.Value.To}"
            : null;

    // An unknown count, a failed call, or another number keeps the range as it was saved.
    private async Task AsBlocksAsync()
    {
        var dropped = false;
        foreach (var range in _choices.Where(c => BlockOf(c) is not null).ToList())
        {
            var block = BlockOf(range)!;
            var value = range.Value with { Kind = DesiredCodeKinds.Node, Code = block, To = null };
            int? count;
            try
            {
                count = await Client.CountKodeverkCodesAsync(VariableId, value);
            }
            catch (Exception ex)
            {
                Log?.LogWarning(ex, "the block {Block} of variable {VariableId} could not be counted", block, VariableId);
                continue;
            }

            // Every read comes before the draft is looked at: the reader may change it while one is out.
            var name = count == range.Count ? await BlockNameAsync(range, block) : null;
            var at = _choices.IndexOf(range);
            if (count is null || count != range.Count || at < 0 || _save is not null || _disposed)
            {
                continue;
            }

            // Only a Node pick of the block is the block. A legacy Code pick of it, which the API refuses, goes with the range.
            if (_choices.RemoveAll(c => SameList(c, range) && c.Value.Kind == DesiredCodeKinds.Code && c.Value.Code == block) > 0)
            {
                dropped = true;
            }

            at = _choices.IndexOf(range);
            if (_choices.Any(c => SameList(c, range) && c.Value.Kind == DesiredCodeKinds.Node && c.Value.Code == block))
            {
                _choices.RemoveAt(at);
            }
            else
            {
                _choices[at] = new Choice(value, name, null, false, count, range.ListName, [.. range.Ancestors.Take(IndexOf(range.Ancestors, block))]);
            }

            DropSettledNotices();
        }

        // The opening count could not count a Code pick of a group; without it the draft can be counted.
        if (dropped)
        {
            await RecountAsync();
        }
    }

    // The API answers a group whose code is the query first, so one hit names the block; without it the line shows the code.
    private async Task<string?> BlockNameAsync(Choice range, string block)
    {
        try
        {
            var page = await Client.SearchKodeverkCodesAsync(VariableId, range.Value.KodeverkType, range.Value.KodeverkReference, block, 0, 1);
            return page?.Codes.FirstOrDefault(hit => hit.Value == block)?.Name;
        }
        catch (Exception ex)
        {
            Log?.LogWarning(ex, "the block {Block} of variable {VariableId} could not be named", block, VariableId);
            return null;
        }
    }

    private static int IndexOf(IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == value)
            {
                return i;
            }
        }

        return -1;
    }

    protected override async Task OnInitializedAsync()
    {
        var recount = RecountAsync();
        var blocks = AsBlocksAsync();
        if (Current is { } link)
        {
            await OpenAsync(link);
        }

        await recount;
        await blocks;
    }

    public void Dispose()
    {
        _disposed = true;
        Session?.PickerGone(Session);
        foreach (var state in _lists.Values)
        {
            state.Debounce?.Cancel();
            state.Debounce?.Dispose();
        }
    }

    // ------------------------------------------------------------------------------------------------ the lists

    private sealed class Branch
    {
        public List<KodeverkCodeHit> Codes { get; } = [];
        public int Total { get; set; }
        public bool Loaded { get; set; }
        public bool Failed { get; set; }
        public Task<Branch?>? Pending { get; set; }
    }

    private sealed class ListState
    {
        public int? CodeCount { get; set; }
        public Dictionary<string, Branch> Branches { get; } = [];
        public Dictionary<string, KodeverkCodeHit> Known { get; } = [];
        public Dictionary<string, string> Parents { get; } = [];
        public HashSet<string> TreeOpen { get; } = [];
        public HashSet<string> HitsOpen { get; } = [];
        public Dictionary<string, string> Active { get; } = [];
        public string Query { get; set; } = "";
        public string? Searched { get; set; }
        public List<KodeverkCodeHit> Hits { get; } = [];
        public int HitTotal { get; set; }
        public int SearchRun { get; set; }
        public CancellationTokenSource? Debounce { get; set; }

        public Branch? TopBranch => Branches.GetValueOrDefault(Top);

        // The list's own size when the API says it, else the first level's: an older API sends no antallKoder.
        public bool IsLarge => (CodeCount ?? TopBranch?.Total ?? 0) > SmallList;

        public HashSet<string> OpenIn(string section) => section == HitsSection ? HitsOpen : TreeOpen;
    }

    private ListState StateOf(KodeverkLink link) =>
        _lists.TryGetValue(KodeverkKey.Of(link), out var state) ? state : _lists[KodeverkKey.Of(link)] = new ListState();

    private Task OpenAsync(KodeverkLink link) => BranchAsync(link, StateOf(link), Top);

    // A level is read whole, page after page, up to LevelCap; one read at a time per level, which later askers share.
    private Task<Branch?> BranchAsync(KodeverkLink link, ListState state, string node)
    {
        if (state.Branches.TryGetValue(node, out var known) && (known.Loaded || known.Pending is not null))
        {
            return known.Loaded ? Task.FromResult<Branch?>(known) : known.Pending!;
        }

        var branch = state.Branches[node] = new Branch();
        var load = LoadBranchAsync(link, state, node, branch);

        // A read that answered at once has already run its finally, so it is not pending.
        branch.Pending = load.IsCompleted ? null : load;
        return load;
    }

    private async Task<Branch?> LoadBranchAsync(KodeverkLink link, ListState state, string node, Branch branch)
    {
        try
        {
            // A page that adds nothing new ends the level, and the pages are capped, so a wrong total cannot loop.
            for (var pages = 0; pages < LevelCap / PageSize + 1; pages++)
            {
                var page = await Client.GetKodeverkCodeChildrenAsync(
                    VariableId, link.KodeverkType, link.KodeverkReference, node == Top ? null : node, branch.Codes.Count, PageSize)
                    ?? throw new InvalidOperationException("the code list or the code is unknown");
                var before = branch.Codes.Count;
                branch.Codes.AddRange(page.Codes.Where(hit => branch.Codes.All(seen => seen.Value != hit.Value)));
                branch.Total = page.Total;
                if (node == Top && page.CodeCount > 0)
                {
                    state.CodeCount = page.CodeCount;
                }

                if (branch.Codes.Count == before || branch.Codes.Count >= Math.Min(branch.Total, LevelCap))
                {
                    break;
                }
            }

            foreach (var hit in branch.Codes)
            {
                state.Known[hit.Value] = hit;
                if (node != Top)
                {
                    state.Parents[hit.Value] = node;
                }
            }

            branch.Loaded = true;
            return branch;
        }
        catch (Exception ex)
        {
            Log?.LogWarning(ex, "the codes under {Node} in {Type}/{Reference} of variable {VariableId} could not be read",
                node, link.KodeverkType, link.KodeverkReference, VariableId);
            branch.Failed = true;
            return null;
        }
        finally
        {
            branch.Pending = null;
        }
    }

    // A failed level is asked again from scratch: the press is the reader's retry.
    private Task RetryAsync(KodeverkLink link, string node)
    {
        var state = StateOf(link);
        if (state.Branches.TryGetValue(node, out var branch) && branch.Failed)
        {
            state.Branches.Remove(node);
        }

        return BranchAsync(link, state, node);
    }

    private async Task SelectTabAsync(int index, bool revealing = false)
    {
        if (!revealing)
        {
            _revealRun++;
        }

        _tab = index;
        ClearNotices();
        if (Current is { } link)
        {
            await OpenAsync(link);
        }
    }

    // APG tabs: the arrow keys move between tabs, Home and End to the ends.
    private async Task TabKeyAsync(KeyboardEventArgs e)
    {
        var count = Tabs.Count;
        var next = e.Key switch
        {
            "ArrowRight" => (_tab + 1) % count,
            "ArrowLeft" => (_tab - 1 + count) % count,
            "Home" => 0,
            "End" => count - 1,
            _ => -1,
        };
        if (next >= 0 && count > 0)
        {
            _focusTab = true;
            await SelectTabAsync(next);
        }
    }

    // --------------------------------------------------------------------------------------------- the search

    // The API refuses a query without a letter or a digit, so one is not sent.
    private static bool Searchable(string query) => query.Length is > 0 and <= 100 && query.Any(char.IsLetterOrDigit);

    // The wait runs beside the input's handler, not in it, so a keystroke that cancels it costs no second render.
    private void QueryChanged(KodeverkLink link)
    {
        var state = StateOf(link);

        // An answer still out is an older key's, whatever the field says now.
        state.SearchRun++;
        if (state.Query.Trim() != state.Searched)
        {
            // Hits of the last query must not be chosen as if they were this one's.
            ClearHits(state);
        }

        ClearNotices();
        state.Debounce?.Cancel();
        state.Debounce?.Dispose();
        state.Debounce = new CancellationTokenSource();
        _ = SearchLaterAsync(link, state.Debounce.Token);
    }

    private async Task SearchLaterAsync(KodeverkLink link, CancellationToken token)
    {
        try
        {
            // Off the renderer: a cancelled wait then posts nothing to it, and the search comes back through InvokeAsync.
            await Task.Delay(SearchDelay, Clock, token).ConfigureAwait(false);
            await InvokeAsync(async () =>
            {
                if (!token.IsCancellationRequested && !_disposed)
                {
                    await SearchAsync(link);
                    StateHasChanged();
                }
            });
        }
        catch (OperationCanceledException)
        {
            // A newer keystroke, Enter, or the picker closing took over.
        }
    }

    private async Task SearchKeyAsync(KeyboardEventArgs e, KodeverkLink link)
    {
        if (e.Key == "Enter")
        {
            ClearNotices();
            StateOf(link).Debounce?.Cancel();
            await SearchAsync(link);
        }
    }

    // Only the newest answer lands: a cleared field also retires one still out, so it cannot bring old hits back.
    private async Task SearchAsync(KodeverkLink link)
    {
        var state = StateOf(link);
        var query = state.Query.Trim();
        var run = ++state.SearchRun;
        if (!Searchable(query))
        {
            ClearHits(state);
            return;
        }

        try
        {
            var page = await Client.SearchKodeverkCodesAsync(VariableId, link.KodeverkType, link.KodeverkReference, query, 0, SearchCap);
            if (run != state.SearchRun || _disposed)
            {
                return;
            }

            ClearHits(state);
            state.Hits.AddRange((page?.Codes ?? []).DistinctBy(hit => hit.Value));
            foreach (var hit in state.Hits)
            {
                state.Known.TryAdd(hit.Value, hit);
            }

            state.HitTotal = page?.Total ?? state.Hits.Count;
            state.Searched = query;
        }
        catch (Exception ex)
        {
            Log?.LogWarning(ex, "a code search in {Type}/{Reference} failed", link.KodeverkType, link.KodeverkReference);
            if (run == state.SearchRun && !_disposed)
            {
                ClearHits(state);
                Say(T.PickerLoadError);
            }
        }
    }

    private static void ClearHits(ListState state)
    {
        state.Searched = null;
        state.Hits.Clear();
        state.HitsOpen.Clear();
        state.Active.Remove(HitsSection);
    }

    // What the search shows, and never more: a hit already chosen, or under a chosen parent, is left as it is.
    private Task ChooseHitsAsync(KodeverkLink link)
    {
        // The hits at the press: a key while it waits for its turn clears them.
        var state = StateOf(link);
        var hits = state.Hits.ToList();
        return ChangeAsync(() =>
        {
            foreach (var hit in hits.Where(hit => TickOf(link, state, hit) != Tick.Checked))
            {
                if (!Choose(link, state, hit))
                {
                    RefuseNoRoom(link, state, hits);
                    break;
                }
            }

            return Task.CompletedTask;
        });
    }

    // Each hit as if its box were unticked, a hit under a whole parent included; stops at the first that cannot be.
    private Task ClearHitsAsync(KodeverkLink link)
    {
        var state = StateOf(link);
        var hits = state.Hits.ToList();

        // An older range half-ticks a hit too, and is not this press's to take away.
        bool SomethingLeft() => hits.Any(h => TickOf(link, state, h) == Tick.Checked
            || ChoicesIn(link).Any(c => IsUnder(c, h.Value) || IsOwnCodeOnly(c, h)));

        return ChangeAsync(async () =>
        {
            // The reader no longer wants those there was no room for.
            foreach (var notice in _notices)
            {
                if (notice.LeftOut is { } left && KodeverkKey.Of(left.Link) == KodeverkKey.Of(link))
                {
                    left.Hits.RemoveAll(missing => hits.Any(hit => hit.Value == missing.Value));
                }
            }

            foreach (var hit in hits)
            {
                var tick = TickOf(link, state, hit);
                if (tick == Tick.Mixed)
                {
                    _choices.RemoveAll(c => SameList(c, link) && (IsUnder(c, hit.Value) || IsOwnCodeOnly(c, hit)));
                }
                else if (tick == Tick.Checked && !await UntickAsync(link, state, hit, SomethingLeft))
                {
                    break;
                }

                // A hit's untick may read, and closing the picker meanwhile ends the run there, unless a «Lagre» waits for it.
                if (Abandoned)
                {
                    return;
                }
            }
        });
    }

    // ----------------------------------------------------------------------------------------------- the tree

    internal enum Tick
    {
        Empty,
        Mixed,
        Checked,
    }

    // A row is known by its path, not its code: an opened hit can list a code that is also a hit of its own.
    private readonly record struct Row(string Path, string Code, int Level, string? Parent, KodeverkCodeHit Hit, bool Open);

    internal static string PathOf(string? parent, string code) => parent is null ? code : $"{parent}\u001f{code}";

    // The rows a reader can see in one section, in order: what the arrow keys walk.
    private static List<Row> VisibleRows(ListState state, string section)
    {
        var rows = new List<Row>();
        var roots = section == HitsSection ? state.Hits : state.TopBranch?.Codes ?? [];
        Walk(roots, 1, null);
        return rows;

        void Walk(IReadOnlyList<KodeverkCodeHit> codes, int level, string? parent)
        {
            foreach (var hit in codes)
            {
                var path = PathOf(parent, hit.Value);
                var open = hit.HasChildren && state.OpenIn(section).Contains(hit.Value);
                rows.Add(new Row(path, hit.Value, level, parent, hit, open));
                if (open && state.Branches.GetValueOrDefault(hit.Value) is { Loaded: true } branch)
                {
                    Walk(branch.Codes, level + 1, path);
                }
            }
        }
    }

    // The row in the tab order: the last one moved to, or the first while that one is out of sight.
    private static string? ActivePath(ListState state, string section)
    {
        var rows = VisibleRows(state, section);
        return state.Active.TryGetValue(section, out var path) && rows.Any(r => r.Path == path) ? path : rows.FirstOrDefault().Path;
    }

    private static string RowKey(string section, string path) => $"{section}:{path}";

    // Codes carry dots and spaces; hex keeps the id valid and distinct per row.
    private string RowId(string section, string path) => Id($"{section}-{Convert.ToHexString(Encoding.UTF8.GetBytes(path))}");

    private static IReadOnlyList<string> AncestorsOf(ListState state, KodeverkCodeHit hit) =>
        hit.Ancestors.Count > 0 ? hit.Ancestors : AncestorsOf(state, hit.Value);

    private static IReadOnlyList<string> AncestorsOf(ListState state, string code)
    {
        if (state.Known.TryGetValue(code, out var hit) && hit.Ancestors.Count > 0)
        {
            return hit.Ancestors;
        }

        var path = new List<string>();
        for (var at = code; state.Parents.TryGetValue(at, out var parent) && !path.Contains(parent); at = parent)
        {
            path.Insert(0, parent);
        }

        return path;
    }

    private static bool SameList(Choice choice, KodeverkLink link) =>
        choice.Value.KodeverkType == link.KodeverkType && choice.Value.KodeverkReference == link.KodeverkReference;

    private static bool SameList(Choice choice, Choice other) =>
        choice.Value.KodeverkType == other.Value.KodeverkType && choice.Value.KodeverkReference == other.Value.KodeverkReference;

    private static bool IsDirect(Choice choice, string code) =>
        choice.Value.Code == code && choice.Value.Kind is DesiredCodeKinds.Code or DesiredCodeKinds.Node;

    // A range's parents are its first code's only, and it may run past the code, so it is never under one.
    private static bool IsUnder(Choice choice, string code) =>
        choice.Value.Kind != DesiredCodeKinds.Range && choice.Ancestors.Contains(code);

    private IEnumerable<Choice> ChoicesIn(KodeverkLink link) => _choices.Where(c => SameList(c, link));

    // A choice stands to a code as itself (IsDirect), over it (a whole parent: WholeOver) or under it (IsUnder). A Code pick
    // of a code with subcodes (or of a group) half-ticks it, as an older range does the codes above its first code. Ticking
    // removes what is under and adds itself; Untick removes itself and what is under it, and splits a whole parent over it.
    private Tick TickOf(KodeverkLink link, ListState state, KodeverkCodeHit hit)
    {
        var ancestors = AncestorsOf(state, hit);
        var chosen = ChoicesIn(link).ToList();
        if (chosen.Any(c => (IsDirect(c, hit.Value) && !IsOwnCodeOnly(c, hit)) || (c.Value.Kind == DesiredCodeKinds.Node && ancestors.Contains(c.Value.Code))))
        {
            return Tick.Checked;
        }

        return chosen.Any(c => IsOwnCodeOnly(c, hit) || IsUnder(c, hit.Value) || (IsOlderRange(c) && c.Ancestors.Contains(hit.Value)))
            ? Tick.Mixed
            : Tick.Empty;
    }

    // A code with subcodes, or a group, chosen as just itself is some of what its box stands for, so the box is half-ticked.
    private static bool IsOwnCodeOnly(Choice choice, KodeverkCodeHit hit) =>
        (hit.HasChildren || hit.IsGroup) && choice.Value.Kind == DesiredCodeKinds.Code && choice.Value.Code == hit.Value;

    // «k av n» beside a parent: n from the API, k the sum of the choices under it and of its own code chosen alone, held
    // at n since saved picks can overlap. A range is left out of k, as its codes may reach outside; a leaf has no n.
    private string? OfCount(KodeverkLink link, ListState state, KodeverkCodeHit hit, Tick tick)
    {
        if (hit.Count is not { } all || tick == Tick.Empty)
        {
            return null;
        }

        if (tick == Tick.Checked)
        {
            return WholeOver(link, AncestorsOf(state, hit)) is not null
                || ChoicesIn(link).Any(c => c.Value.Kind == DesiredCodeKinds.Node && c.Value.Code == hit.Value)
                ? T.PickerOf(all, all)
                : null;
        }

        var some = ChoicesIn(link).Where(c => IsUnder(c, hit.Value) || IsOwnCodeOnly(c, hit)).ToList();
        return some.Count > 0 && some.All(c => c.Count is not null) ? T.PickerOf(Math.Min(some.Sum(c => c.Count!.Value), all), all) : null;
    }

    // The outermost parent chosen whole: saved picks can nest one whole parent inside another.
    private Choice? WholeOver(KodeverkLink link, IReadOnlyList<string> ancestors)
    {
        foreach (var ancestor in ancestors)
        {
            if (ChoicesIn(link).FirstOrDefault(c => c.Value.Kind == DesiredCodeKinds.Node && c.Value.Code == ancestor) is { } whole)
            {
                return whole;
            }
        }

        return null;
    }

    // A code with subcodes kept on its own, as the split of a whole parent keeps the codes on the way down.
    private static Choice CodeOnly(KodeverkLink link, KodeverkCodeHit hit, IReadOnlyList<string> ancestors) =>
        new(new DesiredCodeChoice(link.KodeverkType, link.KodeverkReference, DesiredCodeKinds.Code, hit.Value),
            hit.Name, null, hit.Expired, 1, ListNameOf(link), ancestors);

    // A group (an ICD-10 chapter or block) is only ever chosen with everything under it; the API refuses it as a code.
    private Choice ChoiceOf(KodeverkLink link, ListState state, KodeverkCodeHit hit, IReadOnlyList<string>? ancestors = null)
    {
        var node = hit.HasChildren || hit.IsGroup;
        var value = new DesiredCodeChoice(link.KodeverkType, link.KodeverkReference, node ? DesiredCodeKinds.Node : DesiredCodeKinds.Code, hit.Value);
        return new Choice(value, hit.Name, null, hit.Expired, node ? hit.Count : 1, ListNameOf(link), ancestors ?? AncestorsOf(state, hit));
    }

    private List<Choice> TakenInBy(KodeverkLink link, KodeverkCodeHit hit) =>
        [.. ChoicesIn(link).Where(c => IsUnder(c, hit.Value) || IsOwnCodeOnly(c, hit))];

    private bool HasRoomFor(KodeverkLink link, KodeverkCodeHit hit) =>
        !OverFromImport && _choices.Count - TakenInBy(link, hit).Count + 1 <= MaxChoices;

    // Chooses a code whole, taking in what was chosen under it; false when that would pass the ceiling.
    private bool Choose(KodeverkLink link, ListState state, KodeverkCodeHit hit)
    {
        if (!HasRoomFor(link, hit))
        {
            return false;
        }

        var under = TakenInBy(link, hit);
        var at = under.Count > 0 ? _choices.IndexOf(under[0]) : _choices.Count;
        _choices.RemoveAll(under.Contains);
        var chosen = ChoiceOf(link, state, hit);
        _noCount.Remove(chosen.Value);
        _notInTree.Remove(chosen.Value);
        Insert(at, chosen);
        return true;
    }

    // Nobody is left to see the change, and no «Lagre» waits to send it.
    private bool Abandoned => _disposed && _save is null;

    // One press that changes the draft, after those before it. From «Lagre» until its answer no new one does: what is
    // sent is what the presses before it leave.
    private async Task ChangeAsync(Func<Task> change)
    {
        if (_save is not null)
        {
            return;
        }

        ClearNotices();
        var mine = InTurnAsync(_changes, change);
        _changes = mine;
        await mine;
        if (!_disposed)
        {
            // The count is a call of its own, and after its first wait this handler is drawn again only when it ends.
            StateHasChanged();
            await RecountAsync();
        }
    }

    private async Task InTurnAsync(Task before, Func<Task> change)
    {
        // The one before it reports its own failure.
        await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (!Abandoned)
        {
            await change();
            DropSettledNotices();
        }
    }

    private Task ToggleTickAsync(KodeverkLink link, KodeverkCodeHit hit) => ChangeAsync(async () =>
    {
        var state = StateOf(link);
        if (TickOf(link, state, hit) == Tick.Checked)
        {
            await UntickAsync(link, state, hit, () => TickOf(link, state, hit) == Tick.Checked);
        }
        else if (!Choose(link, state, hit))
        {
            RefuseNoRoom(link, state, [hit]);
        }
    });

    // Unticks a ticked code: without a whole parent over it, the code and every pick under it go; with one, that parent
    // is split. False when the code is still ticked, which is said for as long as «holds».
    private async Task<bool> UntickAsync(KodeverkLink link, ListState state, KodeverkCodeHit hit, Func<bool> holds)
    {
        if (WholeOver(link, AncestorsOf(state, hit)) is not null)
        {
            await UntickUnderAsync(link, state, hit, holds);
            return TickOf(link, state, hit) != Tick.Checked;
        }

        _choices.RemoveAll(c => SameList(c, link) && (IsDirect(c, hit.Value) || IsUnder(c, hit.Value)));
        return true;
    }

    // Unticking a code under a parent chosen whole: that parent and every pick under it become its other children, level
    // by level down to the code, never one already chosen, and each code on the way (not a group) is kept on its own.
    // Every level is read first; a failed read changes nothing.
    private async Task UntickUnderAsync(KodeverkLink link, ListState state, KodeverkCodeHit hit, Func<bool> holds)
    {
        // Refused before any read, so a failed read cannot announce first.
        if (OverFromImport)
        {
            RefuseFull(holds);
            return;
        }

        var ancestors = AncestorsOf(state, hit);
        if (WholeOver(link, ancestors) is not { } whole)
        {
            return;
        }

        var from = IndexOf(ancestors, whole.Value.Code);
        var added = new List<Choice>();

        // The whole parent's own row tells whether it is a code or a group; its level is read when it was never shown.
        if (!state.Known.ContainsKey(whole.Value.Code))
        {
            var level = from == 0 ? Top : ancestors[from - 1];
            if (await BranchAsync(link, state, level) is { } read && !state.Known.ContainsKey(whole.Value.Code))
            {
                // A level read whole without it: the saved pick has left the list, so it gets its own «Fjern».
                if (read.Codes.Count >= read.Total)
                {
                    _notInTree.Add(whole.Value);
                    Refuse(T.PickerLeftList(Describe(T, whole.Value, whole.Name, whole.ToName)), holds);
                    return;
                }

                Refuse(T.PickerLevelCut(level == Top ? ListNameOf(link) ?? link.KodeverkReference : level, whole.Value.Code), holds);
                return;
            }
        }

        for (var i = from; i < ancestors.Count; i++)
        {
            if (!state.Known.TryGetValue(ancestors[i], out var onTheWay))
            {
                Refuse(T.PickerLoadError, holds);
                return;
            }

            if (!onTheWay.IsGroup)
            {
                added.Add(CodeOnly(link, onTheWay, [.. ancestors.Take(i)]));
            }

            var next = i + 1 < ancestors.Count ? ancestors[i + 1] : hit.Value;
            var branch = await BranchAsync(link, state, ancestors[i]);
            if (branch is null)
            {
                Refuse(T.PickerLoadError, holds);
                return;
            }

            if (branch.Codes.Count < branch.Total)
            {
                Refuse(T.PickerLevelCut(ancestors[i], whole.Value.Code), holds);
                return;
            }

            IReadOnlyList<string> path = [.. ancestors.Take(i + 1)];
            added.AddRange(branch.Codes.Where(c => c.Value != next).Select(c => ChoiceOf(link, state, c, c.Ancestors.Count > 0 ? c.Ancestors : path)));
        }

        // «Fjern» in the summary does not wait for its turn, and a parent inside the one it took can still hold the code.
        var at = _choices.IndexOf(whole);
        if (at < 0)
        {
            await UntickAsync(link, state, hit, holds);
            return;
        }

        var gone = ChoicesIn(link)
            .Where(c => c == whole || IsUnder(c, whole.Value.Code) || IsDirect(c, hit.Value))
            .ToHashSet();
        var kept = _choices.Where(c => !gone.Contains(c)).Select(c => c.Value).ToHashSet();
        added = [.. added.DistinctBy(c => c.Value).Where(c => !kept.Contains(c.Value))];
        if (_choices.Count - gone.Count + added.Count > MaxChoices)
        {
            RefuseFull(holds);
            return;
        }

        at -= _choices.Take(at).Count(gone.Contains);
        _choices.RemoveAll(gone.Contains);
        foreach (var choice in added)
        {
            if (Insert(at, choice))
            {
                at++;
            }
        }
    }

    private async Task ToggleOpenAsync(KodeverkLink link, string section, KodeverkCodeHit hit)
    {
        var state = StateOf(link);
        var open = state.OpenIn(section);
        if (!hit.HasChildren)
        {
            return;
        }

        if (!open.Add(hit.Value))
        {
            open.Remove(hit.Value);
            return;
        }

        await BranchAsync(link, state, hit.Value);
    }

    private async Task RowPressAsync(MouseEventArgs press, KodeverkLink link, string section, string path, KodeverkCodeHit hit)
    {
        // The package's standing-gesture clause: a double-click's second click and a shift-click are not presses.
        if (RowPress.WasSelectionStandingStill(press))
        {
            return;
        }

        StateOf(link).Active[section] = path;
        await ToggleTickAsync(link, hit);
    }

    private async Task TogglePressAsync(MouseEventArgs press, KodeverkLink link, string section, string path, KodeverkCodeHit hit)
    {
        if (RowPress.WasSelectionStandingStill(press))
        {
            return;
        }

        StateOf(link).Active[section] = path;
        await ToggleOpenAsync(link, section, hit);
    }

    // The APG tree: ↑ ↓ move, → opens or goes to the first child, ← closes or goes to the parent, Home and End jump,
    // Space ticks. Focus moves with the tab stop (roving tabindex).
    private async Task TreeKeyAsync(KeyboardEventArgs e, KodeverkLink link, string section)
    {
        var state = StateOf(link);
        var rows = VisibleRows(state, section);
        if (rows.Count == 0 || e.AltKey || e.CtrlKey || e.MetaKey)
        {
            return;
        }

        var active = ActivePath(state, section);
        var at = Math.Max(0, rows.FindIndex(r => r.Path == active));
        var row = rows[at];
        int? next = null;
        switch (e.Key)
        {
            case "ArrowDown":
                next = Math.Min(at + 1, rows.Count - 1);
                break;
            case "ArrowUp":
                next = Math.Max(at - 1, 0);
                break;
            case "Home":
                next = 0;
                break;
            case "End":
                next = rows.Count - 1;
                break;
            case "ArrowRight" when row.Hit.HasChildren && !row.Open:
                await ToggleOpenAsync(link, section, row.Hit);
                break;
            case "ArrowRight" when row.Open && at + 1 < rows.Count && rows[at + 1].Parent == row.Path:
                next = at + 1;
                break;
            case "ArrowLeft" when row.Open:
                await ToggleOpenAsync(link, section, row.Hit);
                break;
            case "ArrowLeft" when row.Parent is { } parent:
                next = rows.FindIndex(r => r.Path == parent);
                break;
            case " " or "Spacebar":
                await ToggleTickAsync(link, row.Hit);
                break;
        }

        if (next is { } to && to >= 0)
        {
            state.Active[section] = rows[to].Path;
            _focusRow = RowKey(section, rows[to].Path);
        }
    }

    // The summary's way into the tree: its tab, every level above the code opened, focus on its row. A later reveal,
    // another tab or the picker closing while it reads takes over, and this one then does nothing more.
    private async Task RevealAsync(Choice choice)
    {
        ClearNotices();
        var run = ++_revealRun;
        var index = Tabs.ToList().FindIndex(link => SameList(choice, link));
        if (index < 0)
        {
            return;
        }

        var link = Tabs[index];
        bool Stale() => run != _revealRun || _disposed || !IsShown(link);
        if (index != Math.Clamp(_tab, 0, Tabs.Count - 1))
        {
            await SelectTabAsync(index, revealing: true);
        }

        var state = StateOf(link);
        await OpenAsync(link);
        if (Stale())
        {
            return;
        }

        // The top level that failed to read is an error, not a sign the code is gone.
        if (state.TopBranch is not { Loaded: true, Failed: false })
        {
            Say(T.PickerLoadError);
            return;
        }

        var ancestors = choice.Ancestors.Count > 0 ? choice.Ancestors : AncestorsOf(state, choice.Value.Code);
        foreach (var ancestor in ancestors)
        {
            var branch = Stale() ? null : await BranchAsync(link, state, ancestor);
            if (Stale())
            {
                return;
            }

            if (branch is null)
            {
                Say(T.PickerLoadError);
                return;
            }

            state.TreeOpen.Add(ancestor);
        }

        if (Stale())
        {
            return;
        }

        if (VisibleRows(state, TreeSection).FirstOrDefault(r => r.Code == choice.Value.Code) is not { Path: { } path })
        {
            _notInTree.Add(choice.Value);
            Say(T.PickerNotInTree(choice.Value.Code));
            return;
        }

        state.Active[TreeSection] = path;
        _focusRow = RowKey(TreeSection, path);
    }

    // ---------------------------------------------------------------------------------------------- the choices

    /// <summary>A draft choice with what is known about it for display: its term(s), whether expired, its count, what is above it.</summary>
    internal sealed record Choice(
        DesiredCodeChoice Value, string? Name, string? ToName, bool Expired, int? Count, string? ListName = null, IReadOnlyList<string>? Above = null)
    {
        public IReadOnlyList<string> Ancestors => Above ?? [];

        public DesiredCodeView ToView() => new()
        {
            KodeverkType = Value.KodeverkType,
            KodeverkReference = Value.KodeverkReference,
            KodeverkName = ListName,
            Kind = Value.Kind,
            Code = Value.Code,
            To = Value.To,
            Name = Name,
            ToName = ToName,
            Expired = Expired,
            Count = Count,
            Ancestors = Ancestors,
        };
    }

    internal IReadOnlyList<Choice> Choices => _choices;

    // A range the tree has no block for: kept, and shown as an older choice.
    private static bool IsOlderRange(Choice choice) => choice.Value.Kind == DesiredCodeKinds.Range;

    private bool _showAllChosen;

    // Cleared whenever «Valgt» is at ten or fewer, so whatever brings it there folds it again past ten.
    private bool ShowAllChosen => _showAllChosen = _showAllChosen && _choices.Count > FoldAfter;

    // The first ten, and every choice only its «Fjern» can remove, so that way out is never folded away.
    private IEnumerable<Choice> ShownChoices => ShowAllChosen
        ? _choices
        : _choices.Where((choice, index) => index < FoldAfter || Removable(choice));

    private bool AnyFolded => !ShowAllChosen && ShownChoices.Count() < _choices.Count;

    // What the summary can remove: whatever no box in the tree stands for, and every choice while over the cap.
    private bool Removable(Choice choice) =>
        OverFromImport || IsOlderRange(choice) || !CanReveal(choice) || _notInTree.Contains(choice.Value)
        || (_noCount.Contains(choice.Value) && !InLoadedTree(choice));

    // A search hit is not enough: only a level read from the tree shows the code where the reader can find it again.
    private bool InLoadedTree(Choice choice) =>
        Tabs.Any(link => SameList(choice, link) && _lists.TryGetValue(KodeverkKey.Of(link), out var state)
            && state.Branches.Values.Any(b => b.Loaded && b.Codes.Any(c => c.Value == choice.Value.Code)));

    // The list's name as the variable page gives it, so a saved choice keeps the label the summary shows.
    private static string? ListNameOf(KodeverkLink link) => string.IsNullOrWhiteSpace(link.DisplayName) ? null : link.DisplayName;

    // The removed line took its button with it, so focus goes to the count, which says what is left.
    private async Task RemoveAsync(Choice choice)
    {
        if (_save is not null)
        {
            return;
        }

        ClearNotices();
        _choices.Remove(choice);
        _noCount.Remove(choice.Value);
        _notInTree.Remove(choice.Value);
        _focusCounter = true;
        await RecountAsync();
    }

    /// <summary>A choice as words: the code and its term, «med alt under», or a range.</summary>
    internal static string Describe(Texts t, DesiredCodeChoice value, string? name, string? toName) => value.Kind switch
    {
        DesiredCodeKinds.Node => t.PickerWithAllUnder(value.Code),
        DesiredCodeKinds.Range => $"{value.Code}–{value.To}",
        _ => string.IsNullOrWhiteSpace(name) ? value.Code : $"{value.Code} {name}",
    };

    // The union of the choices per code list, from the API: E11 inside a chosen E10-E14 counts once. Only the newest
    // answer lands; a list it cannot count leaves the total unknown rather than short.
    private async Task RecountAsync()
    {
        var run = ++_unionRun;
        if (_choices.Count == 0)
        {
            _union = 0;
            return;
        }

        // The old total is no longer the draft's while the new one is asked for.
        _union = null;

        // The client throws on a union past the API's cap, so over it the total stays unknown until removals bring it down.
        if (OverFromImport)
        {
            return;
        }

        int? total = 0;
        try
        {
            foreach (var list in _choices.GroupBy(c => (c.Value.KodeverkType, c.Value.KodeverkReference)))
            {
                if (await Client.CountKodeverkCodesUnionAsync(VariableId, [.. list.Select(c => c.Value)]) is not { } count)
                {
                    total = null;
                    break;
                }

                total += count;
            }
        }
        catch (Exception ex)
        {
            // The count is a help, not a condition: the choices stand without it.
            Log?.LogWarning(ex, "the chosen codes of variable {VariableId} could not be counted", VariableId);
            total = null;
        }

        if (run == _unionRun)
        {
            _union = total;
        }
    }

    // ------------------------------------------------------------------------------------------------- saving

    // Two regions, both present from the first render: a polite one for the count, an alert for what went wrong. A list's
    // own work may end after the reader left its tab: the alert says it all the same, since nothing else would.
    private void Say(string text) => _notices.Add(new Notice(() => text, null, refusal: false));

    // Said only while its reason holds: what the reader pressed meanwhile may have taken it away.
    private void Refuse(string text, Func<bool>? holds) => Refuse(new Notice(() => text, holds, refusal: true));

    private void Refuse(Notice notice)
    {
        if (notice.Holds)
        {
            _notices.Add(notice);
        }
    }

    // The shown tab's own count, never another tab's. A search without hits says so nowhere else.
    private string? Status => Current is { } link && StateOf(link) is { Searched: not null } state ? T.PickerHits(state.HitTotal) : null;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        try
        {
            if (_focusTab && _tabButtons.TryGetValue(Math.Clamp(_tab, 0, Math.Max(0, Tabs.Count - 1)), out var tab))
            {
                _focusTab = false;
                await tab.FocusAsync();
            }

            if (_focusRow is { } key && _rows.TryGetValue(key, out var row))
            {
                _focusRow = null;
                await row.FocusAsync();
            }

            if (_focusCounter)
            {
                _focusCounter = false;
                await _counter.FocusAsync();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.JSInterop.JSException or TaskCanceledException)
        {
            Log?.LogDebug(ex, "focus could not move inside the code picker");
        }
    }

    private async Task SaveAsync()
    {
        // aria-disabled rather than disabled while saving: disabling the focused button drops focus to <body>.
        if (_save is not null)
        {
            return;
        }

        ClearNotices();
        var save = _save = new object();
        string? failure = null;
        try
        {
            Session?.SaveAsked(Session);
            failure = await SendAsync(save);
        }
        finally
        {
            SaveOver(save, failure);
        }
    }

    private void SaveOver(object save, string? failure)
    {
        if (_save == save)
        {
            _save = null;
            Session?.SaveOver(Session, failure);
        }
    }

    // What the reader is to be told when nothing was saved; null when it was, or when «Avbryt» took the save back.
    private async Task<string?> SendAsync(object save)
    {
        // An untick still reading would land after the draft was sent, so the save sends what it leaves. A refusal that
        // came meanwhile and still has its reason stops it, and is what the reader is told, whatever the page says now.
        await _changes;

        if (_save != save)
        {
            return null;
        }

        if (OverFromImport)
        {
            RefuseFull(() => true);
        }

        if (_notices.LastOrDefault(n => n.Refusal) is { } refusal)
        {
            refusal.Shown = true;
            if (refusal.LeftOut is { } left)
            {
                left.Stopped = true;
            }

            _notices.RemoveAll(n => !n.Refusal);
            return refusal.Text;
        }

        _saving = true;
        try
        {
            var submitted = _choices.ToList();
            var result = await Save([.. submitted.Select(c => c.ToView())]);
            switch (result)
            {
                case { Outcome: DesiredDataOutcome.Saved }:
                    // The picker closes, so the caller, which stays, says it was saved.
                    await Closed.InvokeAsync();
                    return null;
                case { Outcome: DesiredDataOutcome.Refused, MaxLength: { } maxLength }:
                    Say(T.DesiredDataTooLong(maxLength));
                    break;
                case { Outcome: DesiredDataOutcome.Refused, InvalidIndex: { } index } when index >= 0 && index < submitted.Count:
                    var bad = submitted[index];
                    _notInTree.Add(bad.Value);
                    Say(T.PickerInvalid(Describe(T, bad.Value, bad.Name, bad.ToName)));
                    break;
                case { Outcome: DesiredDataOutcome.Refused, MaxSelections: { } max }:
                    Say(T.PickerTooMany(max));
                    break;
                case { Outcome: DesiredDataOutcome.ListUnavailable }:
                    Say(T.PickerListUnavailable);
                    break;
                default:
                    Say(T.DesiredDataError);
                    break;
            }
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused the code choices of variable {VariableId}", VariableId);
            Say(T.RateLimitError);
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            // Caught like every other write here: uncaught, it would leave the handler and end the circuit.
            Log?.LogWarning(ex, "the code choices of variable {VariableId} were refused: not signed in", VariableId);
            Say(T.SignInRequiredError);
        }
        catch (Exception ex)
        {
            Log?.LogWarning(ex, "the code choices of variable {VariableId} could not be saved", VariableId);
            Say(T.DesiredDataError);
        }
        finally
        {
            _saving = false;
        }

        return Alert;
    }

    // A save still waiting for an untick is taken back, so the row is told now and not when that untick ends; one already
    // sent is not. Leaving the picker any other way does not take «Lagre» back.
    private Task CancelAsync()
    {
        if (_save is { } save && !_saving)
        {
            SaveOver(save, null);
        }

        return Closed.InvokeAsync();
    }
}
