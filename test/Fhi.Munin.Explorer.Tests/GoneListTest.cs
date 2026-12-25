using System.Reflection;
using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>A list deleted in another tab, and a shared list saved halfway. (Fhi.Metadata-l9l2n.257)</summary>
public class GoneListTest : ExplorerTestContext
{
    private static readonly Guid FirstId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SecondId = new("22222222-2222-2222-2222-222222222222");

    private const string FirstName = "Mine hjertevariabler";
    private const string SecondName = "Kreft og svulster";

    /// <summary>A Munin that keeps lists and their rows, and answers «no such list» for one that is not there.</summary>
    private sealed class Munin : EmptyMuninExplorerClient
    {
        public readonly List<VariableList> Stored = [];
        public readonly Dictionary<Guid, HashSet<Guid>> Rows = [];

        public VariableSummary Found { get; } = new() { Id = Guid.NewGuid(), Code = "V_BDR.ALDER", PreferredTerm = "Alder ved diagnose" };

        public int Creates { get; private set; }

        /// <summary>Thrown by the add with this number, counted from 1.</summary>
        public (int Add, Exception Refusal)? AddRefusal { get; set; }

        /// <summary>Holds the next rename's answer until it is set.</summary>
        public TaskCompletionSource? HoldRename { get; set; }

        /// <summary>Holds the answers to the adds until it is set.</summary>
        public TaskCompletionSource? HoldAdds { get; set; }

        /// <summary>Holds the answers to the reads of the lists, which are of when they were asked.</summary>
        public TaskCompletionSource? HoldLists { get; set; }

        /// <summary>Thrown by the reads of the lists until it is taken away.</summary>
        public Exception? ListsReadFailure { get; set; }

        /// <summary>Thrown by the next read of a list's rows, once.</summary>
        public Exception? RowsReadFailure { get; set; }

        /// <summary>Thrown by a create that made the list all the same.</summary>
        public Exception? CreateUnanswered { get; set; }

        /// <summary>Runs while a create is out.</summary>
        public Action? OnCreate { get; set; }

        public SharedList? Shared { get; init; }

        private int _adds;

        public void Add(Guid id, string name, int rows)
        {
            Stored.Add(new VariableList { Id = id, Name = name });
            Rows[id] = [.. Enumerable.Range(0, rows).Select(_ => Guid.NewGuid())];
        }

        public void DeletedElsewhere(Guid id)
        {
            Stored.RemoveAll(l => l.Id == id);
            Rows.Remove(id);
        }

        public override async Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default)
        {
            if (ListsReadFailure is { } failure)
            {
                throw failure;
            }

            IReadOnlyList<VariableList> lists = [.. Stored.Select(l => l with { VariableCount = Rows[l.Id].Count })];

            if (HoldLists is { } hold)
            {
                await hold.Task;
            }

            return lists;
        }

        public override Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default)
        {
            Creates++;
            var id = Guid.NewGuid();
            Add(id, name, rows: 0);
            OnCreate?.Invoke();

            if (CreateUnanswered is { } unanswered)
            {
                CreateUnanswered = null;
                throw unanswered;
            }

            return Task.FromResult(Stored[^1]);
        }

        public override async Task<bool> RenameMyListAsync(Guid id, string name, CancellationToken cancellationToken = default)
        {
            if (HoldRename is { } hold)
            {
                await hold.Task;
            }

            return Rows.ContainsKey(id);
        }

        /// <summary>Thrown by the deletes.</summary>
        public Exception? DeleteFailure { get; set; }

        public override Task<bool> DeleteMyListAsync(Guid id, CancellationToken cancellationToken = default)
        {
            if (DeleteFailure is { } failure)
            {
                throw failure;
            }

            var found = Rows.ContainsKey(id);
            DeletedElsewhere(id);
            return Task.FromResult(found);
        }

        public override async Task<bool> AddVariablesToMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default)
        {
            if (HoldAdds is { } hold)
            {
                await hold.Task;
            }

            if (AddRefusal is { } refusal && refusal.Add == ++_adds)
            {
                throw refusal.Refusal;
            }

            if (!Rows.TryGetValue(id, out var rows))
            {
                return false;
            }

            rows.UnionWith(variableIds);
            return true;
        }

        public override Task<bool> RemoveVariablesFromMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default)
        {
            if (!Rows.TryGetValue(id, out var rows))
            {
                return Task.FromResult(false);
            }

            rows.ExceptWith(variableIds);
            return Task.FromResult(true);
        }

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            if (RowsReadFailure is { } failure)
            {
                RowsReadFailure = null;
                throw failure;
            }

            return Task.FromResult(Rows.TryGetValue(id, out var rows)
                ? new Page<VariableListItem>
                {
                    Items = [.. rows.Skip((page - 1) * pageSize).Take(pageSize).Select(Item)],
                    TotalCount = rows.Count,
                    PageNumber = page,
                    Size = pageSize,
                    TotalPages = Math.Max(1, (rows.Count + pageSize - 1) / pageSize),
                }
                : null);
        }

        public override Task<SharedList?> GetSharedListAsync(string? code, CancellationToken cancellationToken = default) =>
            Task.FromResult(Shared);

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new Page<VariableSummary> { Items = [Found with { }], TotalCount = 1, PageNumber = 1, Size = pageSize, TotalPages = 1 });

        public override Task<VariableIdSet> GetVariableIdsAsync(
            string? search, VariableFilter? filter = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new VariableIdSet { Ids = [Found.Id], MaxIds = 2000 });
    }

    private static VariableListItem Item(Guid id) =>
        new() { VariableId = id, AddedAt = DateTimeOffset.UtcNow, VariableName = $"Variabel {id:N}", VariableCode = "V" };

    private static Munin TwoLists()
    {
        var munin = new Munin();
        munin.Add(FirstId, FirstName, rows: 2);
        munin.Add(SecondId, SecondName, rows: 1);
        return munin;
    }

    private void Register(Munin munin)
    {
        Services.AddSingleton<IMuninExplorerClient>(munin);
        Services.AddScoped<VariableListState>();
        this.SetRendererInfo(new RendererInfo("Server", true));
    }

    private VariableListState State => Services.GetRequiredService<VariableListState>();

    private IRenderedComponent<VariableListView> RenderView(Munin munin, string language, string? shareCode = null)
    {
        Register(munin);
        return Render<VariableListView>(p => p
            .Add(c => c.IsAuthenticated, true)
            .Add(c => c.Language, language)
            .Add(c => c.ShareCode, shareCode));
    }

    private IRenderedComponent<VariableSearch> RenderSearch(string language = "no") =>
        Render<VariableSearch>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, language));

    private static IElement Button<T>(IRenderedComponent<T> cut, string text) where T : IComponent =>
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == text);

    private static string Alert(IRenderedComponent<VariableListView> cut) =>
        cut.Find("div[role=alert][aria-live=assertive]").TextContent.Trim();

    private static string Heading(IRenderedComponent<VariableListView> cut) =>
        cut.Find("[id^=munin-explorer-list-heading-]").TextContent.Trim();

    private static IElement SaveButton(IRenderedComponent<VariableSearch> cut) =>
        cut.Find(".munin-explorer-dataitem-main__save button");

    private static IElement SaveAllButton(IRenderedComponent<VariableSearch> cut) => cut.Find("button[id^=munin-explorer-save-all-]");

    private static void AssertLeft(IRenderedComponent<VariableListView> cut, string sentence)
    {
        cut.WaitForAssertion(() => Assert.Equal(SecondName, Heading(cut)));
        Assert.Equal(sentence, Alert(cut));
        Assert.DoesNotContain(FirstName, string.Concat(cut.FindAll("option").Select(o => o.TextContent)), StringComparison.Ordinal);
        Assert.Single(cut.FindAll("table.munin-explorer-data-list tbody tr"));
    }

    private const string GoneInNorwegian = "Listen «Mine hjertevariabler» finnes ikke lenger. Den kan være slettet i en annen fane.";
    private const string GoneInEnglish = "The list “Mine hjertevariabler” no longer exists. It may have been deleted in another tab.";

    [Theory]
    [InlineData("no", GoneInNorwegian)]
    [InlineData("en", GoneInEnglish)]
    public void Choose_WhenTheListIsDeletedElsewhere_ThenItLeavesThePickerAndTheViewSaysSo(string language, string sentence)
    {
        var munin = TwoLists();
        var cut = RenderView(munin, language);
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        cut.Find("select").Change(SecondId.ToString());
        cut.WaitForAssertion(() => Assert.Equal(SecondName, Heading(cut)));

        munin.DeletedElsewhere(FirstId);
        cut.Find("select").Change(FirstId.ToString());

        AssertLeft(cut, sentence);
        Assert.Equal(SecondId, State.ActiveListId);
    }

    [Theory]
    [InlineData("no", GoneInNorwegian)]
    [InlineData("en", GoneInEnglish)]
    public void Rename_WhenTheListIsDeletedElsewhere_ThenTheViewSaysSoAndTheNextListKeepsItsName(string language, string sentence)
    {
        var t = Texts.For(language);
        var munin = TwoLists();
        var cut = RenderView(munin, language);
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));

        munin.DeletedElsewhere(FirstId);
        Button(cut, t.RenameList).Click();
        cut.Find("input[id*=rename]").Change("Nytt navn");
        Button(cut, t.SaveListName).Click();

        AssertLeft(cut, sentence);
        Assert.Empty(cut.FindAll("input[id*=rename]"));
        Assert.Equal(SecondName, Assert.Single(State.Lists).Name);
    }

    [Theory]
    [InlineData("no", GoneInNorwegian)]
    [InlineData("en", GoneInEnglish)]
    public void Delete_WhenTheListIsDeletedElsewhere_ThenTheViewSaysSoAndTheNextListStays(string language, string sentence)
    {
        var t = Texts.For(language);
        var munin = TwoLists();
        var cut = RenderView(munin, language);
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));

        munin.DeletedElsewhere(FirstId);
        Button(cut, t.DeleteList).Click();
        Button(cut, t.ConfirmDeleteYes).Click();

        AssertLeft(cut, sentence);
        Assert.Contains(SecondId, munin.Rows);
    }

    [Theory]
    [InlineData("no", GoneInNorwegian)]
    [InlineData("en", GoneInEnglish)]
    public void Remove_WhenTheListIsDeletedElsewhere_ThenTheViewSaysSoAndNoRowGoes(string language, string sentence)
    {
        var munin = TwoLists();
        var cut = RenderView(munin, language);
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));

        munin.DeletedElsewhere(FirstId);
        cut.FindAll("table.munin-explorer-data-list tbody tr td:last-child button")[0].Click();

        AssertLeft(cut, sentence);
        Assert.Single(munin.Rows[SecondId]);
    }

    [Fact]
    public void Rename_WhenTheReadersOnlyListIsDeletedElsewhere_ThenTheViewSaysSoAndOffersToMakeOne()
    {
        var munin = new Munin();
        munin.Add(FirstId, FirstName, rows: 1);
        var cut = RenderView(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));

        munin.DeletedElsewhere(FirstId);
        Button(cut, "Gi nytt navn").Click();
        cut.Find("input[id*=rename]").Change("Nytt navn");
        Button(cut, "Lagre navnet").Click();

        cut.WaitForAssertion(() => Assert.Equal(GoneInNorwegian, Alert(cut)));
        Assert.Empty(cut.FindAll("table.munin-explorer-data-list tbody tr"));
        Assert.Empty(State.Lists);
    }

    public enum Press
    {
        Choose,
        Rename,
        Delete,
        Copy,
        Empty,
        Remove,
    }

    // Focus goes only when the browser says it was lost, so what is asked for is the test's; focusIfLost has its own.
    [Theory]
    [InlineData(Press.Choose, 2)]
    [InlineData(Press.Rename, 2)]
    [InlineData(Press.Rename, 1)]
    [InlineData(Press.Copy, 2)]
    [InlineData(Press.Copy, 1)]
    [InlineData(Press.Remove, 2)]
    [InlineData(Press.Remove, 1)]
    public void Press_WhenTheListIsDeletedElsewhere_ThenLostFocusGoesToAControlThatIsThere(Press press, int lists)
    {
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        var munin = TwoLists();

        if (lists == 1)
        {
            munin.DeletedElsewhere(SecondId);
        }

        var cut = RenderView(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));

        if (press == Press.Choose)
        {
            cut.Find("select").Change(SecondId.ToString());
            cut.WaitForAssertion(() => Assert.Equal(SecondName, Heading(cut)));
        }

        munin.DeletedElsewhere(FirstId);
        Do(cut, press);

        cut.WaitForAssertion(() => Assert.Equal(GoneInNorwegian, Alert(cut)));
        var asked = Assert.Single(module.Invocations["focusIfLost"]).Arguments[0];
        var wanted = lists == 2 ? "button[id^='munin-explorer-list-menu-toggle-']" : "button[id^='munin-explorer-create-toggle-']";
        Assert.Equal(cut.Find(wanted).Id, asked);
    }

    // The question closes to «Flere valg», which stands there with no list left too, so nothing else asks for the focus.
    [Theory]
    [InlineData(Press.Delete, 2, true)]
    [InlineData(Press.Delete, 1, true)]
    [InlineData(Press.Delete, 1, false)]
    [InlineData(Press.Empty, 2, true)]
    [InlineData(Press.Empty, 1, true)]
    public void Question_WhenItIsAnswered_ThenFocusGoesBackToTheMenuItStoodIn(Press press, int lists, bool deletedElsewhere)
    {
        const string focus = "Blazor._internal.domWrapper.focus";
        var munin = TwoLists();

        if (lists == 1)
        {
            munin.DeletedElsewhere(SecondId);
        }

        var cut = RenderView(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));

        if (deletedElsewhere)
        {
            munin.DeletedElsewhere(FirstId);
        }

        Do(cut, press);

        cut.WaitForAssertion(() => Assert.Equal(deletedElsewhere ? GoneInNorwegian : "", Alert(cut)));
        Assert.NotNull(cut.Find("button[id^='munin-explorer-list-menu-toggle-']"));

        // The view's own reference: bUnit writes one in the markup only in the render that made the element.
        var menu = (ElementReference)typeof(VariableListView)
            .GetField("_menuToggle", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(cut.Instance)!;
        cut.WaitForAssertion(() => Assert.Equal(
            menu.Id, ((ElementReference)JSInterop.Invocations[focus][^1].Arguments[0]!).Id));
    }

    /// <summary>A host that serves no module: the import is refused, and only Blazor's own element focus answers.</summary>
    private sealed class ModuleLessRuntime : IJSRuntime
    {
        private int _focuses;

        public int Focuses => Volatile.Read(ref _focuses);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier == "import")
            {
                throw new JSException("404");
            }

            if (identifier == "Blazor._internal.domWrapper.focus")
            {
                Interlocked.Increment(ref _focuses);
            }

            return ValueTask.FromResult(default(TValue)!);
        }
    }

    [Fact]
    public void Choose_WhenThePageCannotAskWhetherFocusWasLost_ThenItIsLeftWhereItIs()
    {
        var runtime = new ModuleLessRuntime();
        Services.AddSingleton<IJSRuntime>(runtime);
        var munin = TwoLists();
        var cut = RenderView(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        munin.DeletedElsewhere(SecondId);

        cut.Find("select").Change(SecondId.ToString());

        cut.WaitForAssertion(() => Assert.Contains("finnes ikke lenger", Alert(cut), StringComparison.Ordinal));
        cut.Render();
        Assert.Equal(0, runtime.Focuses);
    }

    private static void Do(IRenderedComponent<VariableListView> cut, Press press)
    {
        var t = Texts.For("no");

        switch (press)
        {
            case Press.Choose:
                cut.Find("select").Change(FirstId.ToString());
                break;
            case Press.Rename:
                Button(cut, t.RenameList).Click();
                cut.Find("input[id*=rename]").Change("Nytt navn");
                Button(cut, t.SaveListName).Click();
                break;
            case Press.Delete:
                Button(cut, t.DeleteList).Click();
                Button(cut, t.ConfirmDeleteYes).Click();
                break;
            case Press.Copy:
                Button(cut, t.CopyList).Click();
                Button(cut, t.CopyListSubmit).Click();
                break;
            case Press.Empty:
                Button(cut, t.EmptyListAction).Click();
                Button(cut, t.ConfirmEmptyYes).Click();
                break;
            default:
                cut.FindAll("table.munin-explorer-data-list tbody tr td:last-child button")[0].Click();
                break;
        }
    }

    [Fact]
    public async Task Rename_WhenAnotherReaderSignsInBeforeTheAnswer_ThenTheListOfTheFirstIsNotNamed()
    {
        var munin = TwoLists();
        var cut = RenderView(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        munin.HoldRename = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Button(cut, "Gi nytt navn").Click();
        cut.Find("input[id*=rename]").Change("Nytt navn");
        Button(cut, "Lagre navnet").Click();

        munin.DeletedElsewhere(FirstId);
        cut.Render(p => p.Add(c => c.IsAuthenticated, false));
        cut.Render(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.Equal(SecondName, Heading(cut)));
        await cut.InvokeAsync(() => munin.HoldRename.SetResult());

        // The answer is taken when «Lagre navnet» no longer waits; then nothing may be said of the first reader's list.
        await cut.InvokeAsync(() => Task.Delay(50));
        Assert.Equal("", Alert(cut));
        Assert.Equal(SecondName, Heading(cut));
    }

    [Fact]
    public void Delete_WhenTheReaderSignsOutAfterTheSentence_ThenTheNextReaderDoesNotSeeTheName()
    {
        var munin = TwoLists();
        var cut = RenderView(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        munin.DeletedElsewhere(FirstId);
        Do(cut, Press.Delete);
        cut.WaitForAssertion(() => Assert.Equal(GoneInNorwegian, Alert(cut)));

        cut.Render(p => p.Add(c => c.IsAuthenticated, false));
        cut.Render(p => p.Add(c => c.IsAuthenticated, true));

        cut.WaitForAssertion(() => Assert.Equal(SecondName, Heading(cut)));
        Assert.Equal("", Alert(cut));
    }

    [Fact]
    public void GoneList_WhenTheNextListIsDeletedElsewhereToo_ThenItIsLeftAsWellAndTheOneAskedForIsNamed()
    {
        var munin = TwoLists();
        munin.Add(new Guid("33333333-3333-3333-3333-333333333333"), "Tredje", rows: 0);
        var cut = RenderView(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));

        munin.DeletedElsewhere(FirstId);
        munin.DeletedElsewhere(SecondId);
        Button(cut, "Slett listen").Click();
        Button(cut, "Ja, slett listen").Click();

        cut.WaitForAssertion(() => Assert.Equal("Tredje", Heading(cut)));
        Assert.Equal(GoneInNorwegian, Alert(cut));
        Assert.Single(State.Lists);
    }

    [Fact]
    public void GoneList_WhenTheReaderChoosesAnotherList_ThenTheSentenceGoes()
    {
        var munin = TwoLists();
        munin.Add(new Guid("33333333-3333-3333-3333-333333333333"), "Tredje", rows: 0);
        var cut = RenderView(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        munin.DeletedElsewhere(FirstId);
        Button(cut, "Slett listen").Click();
        Button(cut, "Ja, slett listen").Click();
        cut.WaitForAssertion(() => Assert.Equal(GoneInNorwegian, Alert(cut)));

        cut.Find("select").Change("33333333-3333-3333-3333-333333333333");

        cut.WaitForAssertion(() => Assert.Equal("Tredje", Heading(cut)));
        Assert.Equal("", Alert(cut));
    }

    [Theory]
    [InlineData("no", "Listen finnes ikke lenger. Prøv igjen for å lagre i en annen liste.")]
    [InlineData("en", "The list no longer exists. Try again to save to another list.")]
    public void Row_WhenTheActiveListIsDeletedElsewhere_ThenItSaysSoAndTheNextPressSavesInAnotherList(string language, string sentence)
    {
        var munin = TwoLists();
        Register(munin);
        var cut = RenderSearch(language);

        munin.DeletedElsewhere(FirstId);
        SaveButton(cut).Click();

        cut.WaitForAssertion(() => Assert.Equal(sentence, cut.Find(".munin-explorer-data-list__save-status [role=alert]").TextContent.Trim()));
        Assert.DoesNotContain(munin.Found.Id, munin.Rows[SecondId]);

        SaveButton(cut).Click();

        cut.WaitForAssertion(() => Assert.Contains(munin.Found.Id, munin.Rows[SecondId]));
        Assert.Equal("", cut.Find(".munin-explorer-data-list__save-status [role=alert]").TextContent.Trim());
        Assert.Equal(0, munin.Creates);
    }

    [Theory]
    [InlineData("no", "Listen finnes ikke lenger. Prøv igjen for å lagre i en annen liste.")]
    [InlineData("en", "The list no longer exists. Try again to save to another list.")]
    public void SaveAll_WhenTheActiveListIsDeletedElsewhere_ThenItSaysSoAndTheNextPressSavesInAnotherList(string language, string sentence)
    {
        var munin = TwoLists();
        Register(munin);
        var cut = RenderSearch(language);

        munin.DeletedElsewhere(FirstId);
        SaveAllButton(cut).Click();

        cut.WaitForAssertion(() => Assert.Equal(sentence, SaveAllButton(cut).ParentElement!.QuerySelector("[role=alert]")!.TextContent));
        Assert.DoesNotContain(munin.Found.Id, munin.Rows[SecondId]);

        SaveAllButton(cut).Click();

        cut.WaitForAssertion(() => Assert.Contains(munin.Found.Id, munin.Rows[SecondId]));
    }

    [Fact]
    public async Task SaveAll_WhenAnotherListBecomesActive_ThenTheButtonIsOfferedForThatListToo()
    {
        var munin = TwoLists();
        Register(munin);
        var cut = RenderSearch();
        SaveAllButton(cut).Click();
        cut.WaitForAssertion(() => Assert.Equal("true", SaveAllButton(cut).GetAttribute("aria-disabled")));

        await cut.InvokeAsync(() => State.SetActiveListAsync(SecondId));
        cut.WaitForAssertion(() => Assert.NotEqual("true", SaveAllButton(cut).GetAttribute("aria-disabled")));

        SaveAllButton(cut).Click();
        cut.WaitForAssertion(() => Assert.Contains(munin.Found.Id, munin.Rows[SecondId]));
    }

    [Fact]
    public async Task SaveAll_WhenAnotherListBecomesActiveDuringTheSave_ThenTheRowIsStillKnownToBeInTheFirst()
    {
        var munin = TwoLists();
        Register(munin);
        var cut = RenderSearch();
        munin.HoldAdds = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        SaveAllButton(cut).Click();
        await cut.InvokeAsync(() => State.SetActiveListAsync(SecondId));
        await cut.InvokeAsync(() => munin.HoldAdds.SetResult());
        cut.WaitForAssertion(() => Assert.Contains(munin.Found.Id, munin.Rows[FirstId]));
        cut.WaitForAssertion(() => Assert.NotEqual("true", SaveAllButton(cut).GetAttribute("aria-disabled")));

        // Taken out again in the first list: «Lagret» must not come back with it.
        await cut.InvokeAsync(() => State.SetActiveListAsync(FirstId));
        cut.WaitForAssertion(() => Assert.Equal("true", SaveAllButton(cut).GetAttribute("aria-disabled")));
        await cut.InvokeAsync(() => State.RemoveVariablesAsync(FirstId, [munin.Found.Id]));

        cut.WaitForAssertion(() => Assert.NotEqual("true", SaveAllButton(cut).GetAttribute("aria-disabled")));
    }

    [Fact]
    public async Task SaveAll_WhenASavedRowIsRemovedFromTheList_ThenTheButtonIsOfferedAgain()
    {
        var munin = TwoLists();
        Register(munin);
        var cut = RenderSearch();
        SaveAllButton(cut).Click();
        cut.WaitForAssertion(() => Assert.Equal("true", SaveAllButton(cut).GetAttribute("aria-disabled")));

        await cut.InvokeAsync(() => State.RemoveVariablesAsync(FirstId, [munin.Found.Id]));

        cut.WaitForAssertion(() => Assert.NotEqual("true", SaveAllButton(cut).GetAttribute("aria-disabled")));
    }

    [Fact]
    public void View_WhenASaveBesideItFindsTheListGone_ThenItShowsTheNextListAndLeavesTheSentenceToTheSaveButton()
    {
        var munin = TwoLists();
        var view = RenderView(munin, "no");
        view.WaitForAssertion(() => Assert.Equal(FirstName, Heading(view)));
        var search = RenderSearch();

        munin.DeletedElsewhere(FirstId);
        SaveButton(search).Click();

        AssertLeft(view, "");
    }

    private static Munin OneList()
    {
        var munin = new Munin();
        munin.Add(FirstId, FirstName, rows: 1);
        return munin;
    }

    // The reader deleted their only list in another tab and made a new one there, which this page has not read.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Save_WhenTheListIsGoneAndAnotherWasMadeElsewhere_ThenTheNextSaveGoesThereAndMakesNone(bool all)
    {
        var munin = OneList();
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        await state.EnsureActiveListAsync();
        munin.DeletedElsewhere(FirstId);
        munin.Add(SecondId, SecondName, rows: 0);

        for (var press = 0; press < 2; press++)
        {
            _ = all
                ? await state.SaveAllAsync([munin.Found.Id], "Min variabelliste") is not null
                : await state.ToggleSavedAsync(munin.Found.Id, "Min variabelliste");
        }

        Assert.Equal(0, munin.Creates);
        Assert.Equal([munin.Found.Id], munin.Rows[SecondId]);
    }

    [Fact]
    public void Delete_WhenTheListIsGoneAndAnotherWasMadeElsewhere_ThenTheViewShowsThatOne()
    {
        var munin = OneList();
        var cut = RenderView(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        munin.DeletedElsewhere(FirstId);
        munin.Add(SecondId, SecondName, rows: 1);

        Do(cut, Press.Delete);

        AssertLeft(cut, GoneInNorwegian);
    }

    // Beside the search, another surface may begin the lists read: the view picks from its answer, not from the old lists.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Rename_WhenTheListIsGoneInTheComposedExplorer_ThenTheViewWaitsForTheListsBeforeItPicksOne(int known)
    {
        var thirdId = new Guid("33333333-3333-3333-3333-333333333333");
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        var munin = OneList();

        if (known == 2)
        {
            munin.Add(thirdId, "Slettet den også", rows: 0);
        }

        Register(munin);
        var explorer = Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        explorer.WaitForElement("[role=tablist]");
        explorer.FindAll("[role=tab]").Single(tab => tab.TextContent.Trim().StartsWith("Variabelliste", StringComparison.Ordinal)).Click();
        var cut = explorer.FindComponent<VariableListView>();
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));

        munin.DeletedElsewhere(FirstId);
        munin.DeletedElsewhere(thirdId);
        munin.Add(SecondId, SecondName, rows: 1);
        munin.HoldLists = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Do(cut, Press.Rename);
        await cut.InvokeAsync(() => Task.Delay(50));
        Assert.Empty(module.Invocations["focusIfLost"]);
        Assert.DoesNotContain(Texts.For("no").NoListsYet, cut.Markup, StringComparison.Ordinal);
        await cut.InvokeAsync(() => munin.HoldLists.SetResult());

        cut.WaitForAssertion(() => Assert.Equal(SecondName, Heading(cut)));
        cut.WaitForAssertion(() => Assert.Equal(GoneInNorwegian, Alert(cut)));
        cut.WaitForAssertion(() => Assert.StartsWith(
            "munin-explorer-list-menu-toggle-", (string?)Assert.Single(module.Invocations["focusIfLost"]).Arguments[0], StringComparison.Ordinal));
    }

    [Fact]
    public async Task Link_WhenItsListIsGoneAndAnotherWasMadeElsewhere_ThenThatOneIsShown()
    {
        var munin = OneList();
        Register(munin);
        State.SetAuthenticated(true);
        await State.EnsureLoadedAsync();
        munin.DeletedElsewhere(FirstId);
        munin.Add(SecondId, SecondName, rows: 1);

        var cut = Render<VariableListView>(p => p
            .Add(c => c.IsAuthenticated, true)
            .Add(c => c.Language, "no")
            .Add(c => c.OwnListId, FirstId));

        cut.WaitForAssertion(() => Assert.Equal(SecondName, Heading(cut)));
        Assert.Equal(Texts.For("no").OwnListNotFound, Alert(cut));
    }

    // Both lists the page knew are gone, the shown one and the link's, so the one made elsewhere is only in a new read.
    [Fact]
    public void Link_WhenItsListAndTheShownOneAreGone_ThenTheOneMadeElsewhereIsShown()
    {
        var linked = new Guid("33333333-3333-3333-3333-333333333333");
        var munin = OneList();
        munin.Add(linked, "Lenket liste", rows: 1);
        Register(munin);
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        munin.DeletedElsewhere(FirstId);
        munin.DeletedElsewhere(linked);
        munin.Add(SecondId, SecondName, rows: 1);

        cut.Render(p => p.Add(c => c.OwnListId, linked));

        cut.WaitForAssertion(() => Assert.Equal(SecondName, Heading(cut)));
        Assert.Equal(Texts.For("no").OwnListNotFound, Alert(cut));
    }

    // A read of the outdated lists is out when the reader deletes one: the page picks the next from its answer.
    [Fact]
    public async Task Delete_WhenAReadOfTheListsIsOut_ThenTheNextListIsShownWhenItAnswers()
    {
        var munin = OneList();
        munin.Add(SecondId, SecondName, rows: 1);
        Register(munin);
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        munin.CreateUnanswered = new HttpRequestException("brutt");
        await Assert.ThrowsAsync<HttpRequestException>(() => cut.InvokeAsync(() => State.CreateAsync("Ny liste")));
        munin.HoldLists = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var read = cut.InvokeAsync(() => State.EnsureLoadedAsync());

        Do(cut, Press.Delete);
        await cut.InvokeAsync(() => munin.HoldLists.SetResult());
        await read;

        cut.WaitForAssertion(() => Assert.Equal(SecondName, Heading(cut)));
    }

    // The list is deleted whatever that read answers, so the page says so before it, and never that it could not be changed.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Delete_WhenAReadOfTheListsIsOutAndFails_ThenTheListIsSaidToBeDeleted(bool atTheTimeLimit)
    {
        var t = Texts.For("no");
        var munin = OneList();
        munin.Add(SecondId, SecondName, rows: 1);
        Register(munin);
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        munin.CreateUnanswered = new HttpRequestException("brutt");
        await Assert.ThrowsAsync<HttpRequestException>(() => cut.InvokeAsync(() => State.CreateAsync("Ny liste")));
        munin.HoldLists = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var read = cut.InvokeAsync(() => State.EnsureLoadedAsync());

        Do(cut, Press.Delete);
        cut.WaitForAssertion(() => Assert.Contains(t.ListDeleted(FirstName), cut.Markup, StringComparison.Ordinal));
        await cut.InvokeAsync(() => munin.HoldLists.SetException(
            atTheTimeLimit ? new TaskCanceledException("the client's time limit", new TimeoutException()) : new HttpRequestException("500")));
        await Assert.ThrowsAnyAsync<Exception>(() => read);

        cut.WaitForAssertion(() => Assert.DoesNotContain(FirstName, cut.FindAll("[id^=munin-explorer-list-heading-]").Select(h => h.TextContent.Trim())));
        Assert.Contains(t.ListDeleted(FirstName), cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(t.ListActionError, cut.Markup, StringComparison.Ordinal);
        Assert.Contains(cut.FindAll("button"), b => b.GetAttribute("aria-label") == t.RetryListsName);
    }

    // The next list is not known then, so the page may not say that there is none.
    [Fact]
    public void Delete_WhenTheListIsGoneAndTheListsCannotBeRead_ThenReadingThemAgainIsOffered()
    {
        var t = Texts.For("no");
        var munin = OneList();
        var cut = RenderView(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        munin.DeletedElsewhere(FirstId);
        munin.Add(SecondId, SecondName, rows: 1);
        munin.ListsReadFailure = new HttpRequestException("500");

        // The button to read them again stands in the alert too.
        Do(cut, Press.Delete);
        cut.WaitForAssertion(() => Assert.Equal(GoneInNorwegian + t.RetryLists, Alert(cut)));
        Assert.DoesNotContain(t.NoListsYet, cut.Markup, StringComparison.Ordinal);

        munin.ListsReadFailure = null;
        Button(cut, t.RetryListsName).Click();

        cut.WaitForAssertion(() => Assert.Equal(SecondName, Heading(cut)));
    }

    // A deliberate second list with a name in use is still the reader's to make: only an unanswered press is looked up.
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public void Create_WhenTheFormIsPressedAgainAfterNoAnswer_ThenTheListItMadeIsShown(bool unanswered, int creates)
    {
        var t = Texts.For("no");
        var munin = OneList();
        munin.CreateUnanswered = unanswered ? new HttpRequestException("brutt") : null;
        var cut = RenderView(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));

        PressCreate(cut, "Ny liste");
        cut.WaitForAssertion(() => Assert.Equal(unanswered ? FirstName : "Ny liste", Heading(cut)));

        if (unanswered)
        {
            cut.WaitForAssertion(() => Assert.NotEqual("", Alert(cut)));
            Button(cut, t.CreateList).Click();
        }
        else
        {
            PressCreate(cut, "Ny liste");
        }

        cut.WaitForAssertion(() => Assert.Equal(creates, munin.Creates));
        cut.WaitForAssertion(() => Assert.Equal("Ny liste", Heading(cut)));
        Assert.Equal(creates, munin.Stored.Count(l => l.Name == "Ny liste"));
        Assert.Equal(munin.Stored[^1].Id, State.ActiveListId);
    }

    [Fact]
    public async Task Create_WhenTheUnansweredPressMadeNoList_ThenTheNextPressMakesIt()
    {
        var munin = new Munin { CreateUnanswered = new HttpRequestException("brutt") };
        munin.Add(FirstId, "Ny liste", rows: 0);
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        await state.EnsureLoadedAsync();
        await Assert.ThrowsAsync<HttpRequestException>(() => state.CreateUnlessMadeAsync("Ny liste"));
        munin.DeletedElsewhere(munin.Stored[^1].Id);

        var made = await state.CreateUnlessMadeAsync("Ny liste");

        // Not the list with that name the reader had before the first press.
        Assert.NotEqual(FirstId, made?.Id);
        Assert.Equal(2, munin.Creates);
    }

    // Only the form's own press is answered for: a list a save made is one the reader has, and may want a namesake of.
    [Fact]
    public async Task Create_WhenASaveMadeAListWithTheNameAndGotNoAnswer_ThenTheFormStillMakesASecond()
    {
        var munin = new Munin { CreateUnanswered = new HttpRequestException("brutt") };
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        await Assert.ThrowsAsync<HttpRequestException>(() => state.ToggleSavedAsync(munin.Found.Id, "Min variabelliste"));
        Assert.True(await state.ToggleSavedAsync(munin.Found.Id, "Min variabelliste"));

        var made = await state.CreateUnlessMadeAsync("Min variabelliste");

        Assert.Equal(2, munin.Creates);
        Assert.Equal(munin.Stored[^1].Id, made?.Id);
    }

    [Fact]
    public async Task Create_WhenTheUnansweredNameHasBeenAnsweredForSince_ThenTheFormStillMakesASecond()
    {
        var munin = new Munin { CreateUnanswered = new HttpRequestException("brutt") };
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        await state.EnsureLoadedAsync();
        await Assert.ThrowsAsync<HttpRequestException>(() => state.CreateUnlessMadeAsync("Min variabelliste"));
        munin.DeletedElsewhere(munin.Stored[^1].Id);
        Assert.True(await state.ToggleSavedAsync(munin.Found.Id, "Min variabelliste"));

        await state.CreateUnlessMadeAsync("Min variabelliste");

        Assert.Equal(2, munin.Stored.Count);
    }

    // The lists were never read, so the list with the name may be one the reader had before.
    [Fact]
    public async Task Create_WhenTheListsWereNotReadBeforeTheUnansweredPress_ThenAnOldListIsNotTakenForTheNewOne()
    {
        var munin = OneList();
        munin.CreateUnanswered = new HttpRequestException("brutt");
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        await Assert.ThrowsAsync<HttpRequestException>(() => state.CreateUnlessMadeAsync(FirstName));
        munin.DeletedElsewhere(munin.Stored[^1].Id);

        var made = await state.CreateUnlessMadeAsync(FirstName);

        Assert.NotEqual(FirstId, made?.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Create_WhenAnotherReaderSignsIn_ThenTheListOfTheFirstReadersPressIsNotLookedFor(bool duringTheCreate)
    {
        var munin = new Munin { CreateUnanswered = new HttpRequestException("brutt") };
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        await state.EnsureLoadedAsync();
        munin.OnCreate = () =>
        {
            if (duringTheCreate)
            {
                ChangeReader(state);
                _ = state.EnsureLoadedAsync();
            }
        };
        await Assert.ThrowsAsync<HttpRequestException>(() => state.CreateUnlessMadeAsync("Ny liste"));
        munin.OnCreate = null;
        Assert.Equal(!duringTheCreate, state.ListsOutdated);

        if (!duringTheCreate)
        {
            ChangeReader(state);
        }

        await state.EnsureLoadedAsync();
        await state.CreateUnlessMadeAsync("Ny liste");

        Assert.Equal(2, munin.Creates);
    }

    private static void ChangeReader(VariableListState state)
    {
        state.SetAuthenticated(false);
        state.SetAuthenticated(true);
    }

    private static void PressCreate(IRenderedComponent<VariableListView> cut, string name)
    {
        cut.Find("button[id^='munin-explorer-create-toggle-']").Click();
        cut.Find("input[id^='munin-explorer-new-list-']").Change(name);
        Button(cut, Texts.For("no").CreateList).Click();
    }

    private static Munin WithSharedList(Exception refusal, int refusedAdd = 1, int rows = 3) => new()
    {
        Shared = new SharedList("Delt liste", [.. Enumerable.Range(0, rows).Select(_ => Item(Guid.NewGuid()))]),
        AddRefusal = (refusedAdd, refusal),
    };

    private void PressSaveShared(IRenderedComponent<VariableListView> cut, string language)
    {
        var t = Texts.For(language);
        Button(cut, t.SaveSharedList).Click();
        Button(cut, t.SaveSharedListSubmit).Click();
    }

    [Theory]
    [InlineData("no", "Listen «Delt liste» er laget, men ikke alle variablene kom med. Prøv igjen om litt, så blir resten lagt til.")]
    [InlineData("en", "The list “Delt liste” was made, but not every variable was added. Try again shortly to add the rest.")]
    public void SaveShared_WhenTheRowsFail_ThenTheListIsNamedAndTheNextPressFillsIt(string language, string sentence)
    {
        var munin = WithSharedList(new HttpRequestException("500"));
        var cut = RenderView(munin, language, "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));

        PressSaveShared(cut, language);
        cut.WaitForAssertion(() => Assert.Equal(sentence, Alert(cut)));

        Button(cut, Texts.For(language).SaveSharedListSubmit).Click();

        cut.WaitForAssertion(() => Assert.Equal("Delt liste", Heading(cut)));
        Assert.Equal("", Alert(cut));
        Assert.Equal(1, munin.Creates);
        Assert.Equal(3, Assert.Single(munin.Rows).Value.Count);
    }

    [Theory]
    [InlineData("no", "Listen «Delt liste» er laget, men ikke alle variablene kom med. Noen av dem kan ikke lagres i en liste lenger, så det hjelper ikke å prøve igjen.")]
    [InlineData("en", "The list “Delt liste” was made, but not every variable was added. Some of them can no longer be saved to a list, so trying again does not help.")]
    public void SaveShared_WhenMuninRefusesTheRows_ThenTheReaderIsNotAskedToTryAgain(string language, string sentence)
    {
        var munin = WithSharedList(new ListItemsRefusedException(null));
        var cut = RenderView(munin, language, "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));

        PressSaveShared(cut, language);

        cut.WaitForAssertion(() => Assert.Equal(sentence, Alert(cut)));
    }

    [Fact]
    public void SaveShared_WhenThePressAfterARefusalIsThrottled_ThenTryingAgainIsOfferedAgain()
    {
        var munin = WithSharedList(new ListItemsRefusedException(null));
        var cut = RenderView(munin, "no", "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));
        PressSaveShared(cut, "no");
        cut.WaitForAssertion(() => Assert.Contains("hjelper ikke", Alert(cut), StringComparison.Ordinal));

        munin.AddRefusal = (2, new MuninExplorerRateLimitedException());
        Button(cut, "Lagre listen").Click();

        cut.WaitForAssertion(() => Assert.EndsWith("Prøv igjen om litt, så blir resten lagt til.", Alert(cut), StringComparison.Ordinal));
    }

    [Fact]
    public void SaveShared_WhenTheFilledListsRowsCannotBeReadAtOnce_ThenItIsShownAllTheSame()
    {
        var munin = WithSharedList(new HttpRequestException("unused"), refusedAdd: 0);
        var cut = RenderView(munin, "no", "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));
        munin.RowsReadFailure = new HttpRequestException("500");

        PressSaveShared(cut, "no");

        cut.WaitForAssertion(() => Assert.Equal("Delt liste", Heading(cut)));
        Assert.Null(munin.RowsReadFailure);
        Assert.Equal("", Alert(cut));
        Assert.Equal(3, cut.FindAll("table.munin-explorer-data-list tbody tr").Count);
    }

    [Fact]
    public void SaveShared_WhenAnotherSharedListHasTheNameOfTheHalfSavedOne_ThenItIsNotFilledIntoIt()
    {
        var munin = WithSharedList(new HttpRequestException("500"));
        var cut = RenderView(munin, "no", "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));
        PressSaveShared(cut, "no");
        cut.WaitForAssertion(() => Assert.StartsWith("Listen «Delt liste» er laget", Alert(cut), StringComparison.Ordinal));

        cut.Render(p => p.Add(c => c.ShareCode, "XY34ZW"));
        cut.WaitForAssertion(() => Assert.Equal("", Alert(cut)));
        PressSaveShared(cut, "no");

        cut.WaitForAssertion(() => Assert.Contains(Texts.For("no").ListNameTaken, cut.Markup, StringComparison.Ordinal));
        Assert.Empty(Assert.Single(munin.Rows).Value);
    }

    [Fact]
    public void SaveShared_WhenTheLastBatchFails_ThenTheNextPressAddsTheRestToTheSameList()
    {
        var rows = IMuninExplorerClient.MaxVariablesPerBatch + 5;
        var munin = WithSharedList(new MuninExplorerRateLimitedException(), refusedAdd: 2, rows);
        var cut = RenderView(munin, "no", "AB12CD");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("table tbody tr")));

        PressSaveShared(cut, "no");
        cut.WaitForAssertion(() => Assert.StartsWith("Listen «Delt liste» er laget", Alert(cut), StringComparison.Ordinal));
        Assert.Equal(IMuninExplorerClient.MaxVariablesPerBatch, Assert.Single(munin.Rows).Value.Count);

        Button(cut, "Lagre listen").Click();

        cut.WaitForAssertion(() => Assert.Equal(rows, Assert.Single(munin.Rows).Value.Count));
        Assert.Equal(1, munin.Creates);
    }

    [Fact]
    public void SaveShared_WhenAnotherNameIsGivenAfterAHalfSave_ThenAListIsMadeWithThatName()
    {
        var munin = WithSharedList(new HttpRequestException("500"));
        var cut = RenderView(munin, "no", "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));
        PressSaveShared(cut, "no");
        cut.WaitForAssertion(() => Assert.StartsWith("Listen «Delt liste» er laget", Alert(cut), StringComparison.Ordinal));

        var field = cut.FindAll("label").Single(l => l.TextContent.Trim() == "Navn på din kopi av listen").GetAttribute("for");
        cut.Find($"#{field}").Change("Et annet navn");
        Button(cut, "Lagre listen").Click();

        cut.WaitForAssertion(() => Assert.Equal("Et annet navn", Heading(cut)));
        Assert.Equal(2, munin.Creates);
        Assert.Equal(3, munin.Rows[munin.Stored.Single(l => l.Name == "Et annet navn").Id].Count);
    }

    [Fact]
    public void SaveShared_WhenTheHalfSavedListIsDeletedElsewhere_ThenThePressAfterMakesItAnew()
    {
        var munin = WithSharedList(new HttpRequestException("500"));
        var cut = RenderView(munin, "no", "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));
        PressSaveShared(cut, "no");
        cut.WaitForAssertion(() => Assert.StartsWith("Listen «Delt liste» er laget", Alert(cut), StringComparison.Ordinal));

        munin.DeletedElsewhere(munin.Stored[0].Id);
        Button(cut, "Lagre listen").Click();
        cut.WaitForAssertion(() => Assert.Equal("Kunne ikke lagre nå. Prøv igjen om litt.", Alert(cut)));

        Button(cut, "Lagre listen").Click();

        cut.WaitForAssertion(() => Assert.Equal("Delt liste", Heading(cut)));
        Assert.Equal(3, Assert.Single(munin.Rows).Value.Count);
    }

    // The view is taken down when the reader goes to the search tab, and mounted anew when they come back.
    [Fact]
    public async Task SaveShared_WhenTheViewIsMountedAnewAfterAHalfSave_ThenTheNextPressFillsTheSameList()
    {
        var munin = WithSharedList(new HttpRequestException("500"));
        var cut = RenderView(munin, "no", "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));
        PressSaveShared(cut, "no");
        cut.WaitForAssertion(() => Assert.StartsWith("Listen «Delt liste» er laget", Alert(cut), StringComparison.Ordinal));

        await DisposeComponentsAsync();
        cut = Render<VariableListView>(p => p
            .Add(c => c.IsAuthenticated, true)
            .Add(c => c.Language, "no")
            .Add(c => c.ShareCode, "AB12CD"));
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));
        PressSaveShared(cut, "no");

        cut.WaitForAssertion(() => Assert.Equal("Delt liste", Heading(cut)));
        Assert.Equal(1, munin.Creates);
        Assert.Equal(3, Assert.Single(munin.Rows).Value.Count);
    }

    [Fact]
    public void SaveShared_WhenAnotherSharedListIsSavedInBetween_ThenTheHalfSavedOneCanStillBeFilled()
    {
        var munin = WithSharedList(new HttpRequestException("500"));
        var cut = RenderView(munin, "no", "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));
        PressSaveShared(cut, "no");
        cut.WaitForAssertion(() => Assert.StartsWith("Listen «Delt liste» er laget", Alert(cut), StringComparison.Ordinal));

        cut.Render(p => p.Add(c => c.ShareCode, "XY34ZW"));
        Button(cut, "Lagre som min liste").Click();
        var field = cut.FindAll("label").Single(l => l.TextContent.Trim() == "Navn på din kopi av listen").GetAttribute("for");
        cut.Find($"#{field}").Change("Den andre");
        Button(cut, "Lagre listen").Click();
        cut.WaitForAssertion(() => Assert.Equal("Den andre", Heading(cut)));

        cut.Render(p => p.Add(c => c.ShareCode, "AB12CD"));
        cut.WaitForAssertion(() => Assert.NotNull(Button(cut, "Lagre som min liste")));
        PressSaveShared(cut, "no");

        cut.WaitForAssertion(() => Assert.Equal("Delt liste", Heading(cut)));
        Assert.Equal(2, munin.Creates);
        Assert.All(munin.Rows.Values, rows => Assert.Equal(3, rows.Count));
    }

    [Fact]
    public void SaveShared_WhenAnotherReaderSignsInAfterAHalfSave_ThenTheFirstReadersListIsNotRemembered()
    {
        var munin = WithSharedList(new HttpRequestException("500"));
        var cut = RenderView(munin, "no", "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));
        PressSaveShared(cut, "no");
        cut.WaitForAssertion(() => Assert.StartsWith("Listen «Delt liste» er laget", Alert(cut), StringComparison.Ordinal));

        cut.Render(p => p.Add(c => c.IsAuthenticated, false));
        cut.Render(p => p.Add(c => c.IsAuthenticated, true));
        Assert.Empty(State.HalfSavedShared);
    }

    [Theory]
    [InlineData("no", true, false, "Listen «Delt liste» er laget, men ikke alle variablene kom med.")]
    [InlineData("en", true, false, "The list “Delt liste” was made, but not every variable was added.")]
    [InlineData("no", false, false, "Listen «Delt liste» er laget, men ikke alle variablene kom med.")]
    [InlineData("no", true, true, "Listen «Delt liste» er laget, men ikke alle variablene kom med. ")]
    public async Task SaveShared_WhenItEndsHalfwayAfterTheReaderMovedOn_ThenTheListIsNamedWhereTheyAre(
        string language, bool toOwnList, bool limit, string sentence)
    {
        // The limit's own delete fails, so its list stays: the sentence then says which limit it was.
        sentence += limit ? Texts.For(language).RowLimitReached(50) : "";
        var munin = WithSharedList(
            limit ? new MuninExplorerListQuotaException(ListQuotaKind.Rows, 50, apiText: null) : new HttpRequestException("500"));
        munin.DeleteFailure = limit ? new HttpRequestException("500") : null;
        munin.Add(FirstId, FirstName, rows: 1);
        munin.HoldAdds = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = RenderView(munin, language, "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));
        PressSaveShared(cut, language);

        if (toOwnList)
        {
            Button(cut, Texts.For(language).CloseSharedList).Click();
            cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        }
        else
        {
            cut.Render(p => p.Add(c => c.ShareCode, "XY34ZW"));
        }

        await cut.InvokeAsync(() => munin.HoldAdds.SetResult());

        cut.WaitForAssertion(() => Assert.Equal(sentence, Alert(cut)));

        cut.Render(p => p.Add(c => c.IsAuthenticated, false));
        cut.Render(p => p.Add(c => c.IsAuthenticated, true));
        Assert.DoesNotContain("Delt liste» er", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void SaveShared_WhenALimitStopsAHalfSavedList_ThenTheListTheReaderWasToldOfIsKept()
    {
        var munin = WithSharedList(new HttpRequestException("500"));
        var cut = RenderView(munin, "no", "AB12CD");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("table tbody tr").Count));
        PressSaveShared(cut, "no");
        cut.WaitForAssertion(() => Assert.StartsWith("Listen «Delt liste» er laget", Alert(cut), StringComparison.Ordinal));

        munin.AddRefusal = (2, new MuninExplorerListQuotaException(ListQuotaKind.Rows, 50, apiText: null));
        Button(cut, "Lagre listen").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            $"Listen «Delt liste» er laget, men ikke alle variablene kom med. {Texts.For("no").RowLimitReached(50)}", Alert(cut)));
        Assert.Single(munin.Stored);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(System.Net.HttpStatusCode.GatewayTimeout)]
    public async Task ToggleSavedAsync_WhenTheFirstListIsMadeButNotAnswered_ThenTheNextSaveUsesIt(System.Net.HttpStatusCode? status)
    {
        var munin = new Munin { CreateUnanswered = new HttpRequestException("brutt", null, status) };
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);

        await Assert.ThrowsAsync<HttpRequestException>(() => state.ToggleSavedAsync(munin.Found.Id, "Min variabelliste"));
        Assert.True(await state.ToggleSavedAsync(munin.Found.Id, "Min variabelliste"));

        Assert.Equal(1, munin.Creates);
        Assert.Equal([munin.Found.Id], Assert.Single(munin.Rows).Value);
    }

    [Fact]
    public async Task ToggleSavedAsync_WhenALiveReadWasAskedBeforeAnUnansweredCreate_ThenTheListsAreReadAgain()
    {
        var munin = new Munin { CreateUnanswered = new HttpRequestException("brutt") };
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        await state.EnsureLoadedAsync();

        munin.HoldLists = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var read = state.RefreshAsync();

        // From the form: a save would wait for the read.
        await Assert.ThrowsAsync<HttpRequestException>(() => state.CreateAsync("Min variabelliste"));
        munin.HoldLists.SetResult();
        await read;

        Assert.True(await state.ToggleSavedAsync(munin.Found.Id, "Min variabelliste"));
        Assert.Equal(1, munin.Creates);
    }

    [Fact]
    public async Task ToggleSavedAsync_WhenTheCreateTimesOut_ThenTheNextSaveUsesTheListItMade()
    {
        var munin = new Munin { CreateUnanswered = new TaskCanceledException("HttpClient.Timeout") };
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);

        await Assert.ThrowsAsync<TaskCanceledException>(() => state.ToggleSavedAsync(munin.Found.Id, "Min variabelliste"));
        Assert.True(await state.ToggleSavedAsync(munin.Found.Id, "Min variabelliste"));

        Assert.Equal(1, munin.Creates);
        Assert.Single(state.Lists);
    }
}
