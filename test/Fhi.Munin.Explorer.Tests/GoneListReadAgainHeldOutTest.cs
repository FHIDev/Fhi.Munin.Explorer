using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>Held-out: a list made in another tab after one was deleted there, and a half-saved list across a remount. (Fhi.Metadata-l9l2n.257)</summary>
public class GoneListReadAgainHeldOutTest : ExplorerTestContext
{
    private static readonly Guid GoneId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherTabId = new("44444444-4444-4444-4444-444444444444");

    private sealed class Munin : EmptyMuninExplorerClient
    {
        public readonly List<VariableList> Stored = [];
        public readonly Dictionary<Guid, HashSet<Guid>> Rows = [];

        public int Creates { get; private set; }

        /// <summary>Thrown by the add with this number, counted from 1.</summary>
        public int RefusedAdd { get; set; }

        public SharedList? Shared { get; init; }

        private int _adds;

        public void Add(Guid id, string name, int rows = 0)
        {
            Stored.Add(new VariableList { Id = id, Name = name });
            Rows[id] = [.. Enumerable.Range(0, rows).Select(_ => Guid.NewGuid())];
        }

        public void DeletedElsewhere(Guid id)
        {
            Stored.RemoveAll(l => l.Id == id);
            Rows.Remove(id);
        }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([.. Stored.Select(l => l with { VariableCount = Rows[l.Id].Count })]);

        public override Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default)
        {
            Creates++;
            Add(Guid.NewGuid(), name);
            return Task.FromResult(Stored[^1]);
        }

        public override Task<bool> AddVariablesToMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default)
        {
            if (RefusedAdd == ++_adds)
            {
                throw new HttpRequestException("500");
            }

            if (!Rows.TryGetValue(id, out var rows))
            {
                return Task.FromResult(false);
            }

            rows.UnionWith(variableIds);
            return Task.FromResult(true);
        }

        public override Task<bool> AddItemsToMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default) =>
            AddVariablesToMyListAsync(id, [.. items.Select(i => i.VariableId)], cancellationToken);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.TryGetValue(id, out var rows)
                ? new Page<VariableListItem>
                {
                    Items = [.. rows.Skip((page - 1) * pageSize).Take(pageSize).Select(Item)],
                    TotalCount = rows.Count,
                    PageNumber = page,
                    Size = pageSize,
                    TotalPages = Math.Max(1, (rows.Count + pageSize - 1) / pageSize),
                }
                : null);

        public override Task<SharedList?> GetSharedListAsync(string? code, CancellationToken cancellationToken = default) =>
            Task.FromResult(Shared);
    }

    private static VariableListItem Item(Guid id) =>
        new() { VariableId = id, AddedAt = DateTimeOffset.UtcNow, VariableName = $"Variabel {id:N}", VariableCode = "V" };

    private void Register(Munin munin)
    {
        Services.AddSingleton<IMuninExplorerClient>(munin);
        Services.AddScoped<VariableListState>();
        this.SetRendererInfo(new RendererInfo("Server", true));
    }

    private static IElement Button<T>(IRenderedComponent<T> cut, string text) where T : IComponent =>
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == text);

    private static string Alert(IRenderedComponent<VariableListView> cut) =>
        cut.Find("div[role=alert][aria-live=assertive]").TextContent.Trim();

    private static Munin OneListDeletedAndAnotherMade()
    {
        var munin = new Munin();
        munin.Add(GoneId, "Mine hjertevariabler");
        return munin;
    }

    // The circuit has read its lists and holds only the first; the reader then swaps it for another in a second tab.
    private static async Task<VariableListState> StateThatHasReadTheGoneList(Munin munin)
    {
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        await state.EnsureLoadedAsync();
        await state.EnsureActiveListAsync(readerAsked: true);
        munin.DeletedElsewhere(GoneId);
        munin.Add(OtherTabId, "Laget i den andre fanen");
        return state;
    }

    [Fact]
    public async Task ToggleSavedAsync_WhenTheListWasGoneAndAnotherMadeElsewhere_ThenTheNextSaveGoesToThatList()
    {
        var munin = OneListDeletedAndAnotherMade();
        var state = await StateThatHasReadTheGoneList(munin);
        var variable = Guid.NewGuid();

        Assert.False(await state.ToggleSavedAsync(variable, "Min variabelliste"));
        Assert.True(await state.ToggleSavedAsync(variable, "Min variabelliste"));

        Assert.Equal(0, munin.Creates);
        Assert.Equal([variable], munin.Rows[OtherTabId]);
    }

    [Fact]
    public async Task SaveAllAsync_WhenTheListWasGoneAndAnotherMadeElsewhere_ThenTheNextSaveGoesToThatList()
    {
        var munin = OneListDeletedAndAnotherMade();
        var state = await StateThatHasReadTheGoneList(munin);
        var variable = Guid.NewGuid();

        Assert.Null(await state.SaveAllAsync([variable], "Min variabelliste"));
        var result = await state.SaveAllAsync([variable], "Min variabelliste");

        Assert.NotNull(result);
        Assert.Equal(0, munin.Creates);
        Assert.Equal([variable], munin.Rows[OtherTabId]);
    }

    [Fact]
    public async Task SaveShared_WhenTheViewIsMountedAnewBetweenTheTwoPresses_ThenTheSecondPressFillsTheListFromTheFirst()
    {
        var munin = new Munin
        {
            Shared = new SharedList("Delt liste", [.. Enumerable.Range(0, 3).Select(_ => Item(Guid.NewGuid()))]),
            RefusedAdd = 1,
        };
        Register(munin);
        var t = Texts.For("no");

        IRenderedComponent<VariableListView> Mount() => Render<VariableListView>(p => p
            .Add(c => c.IsAuthenticated, true)
            .Add(c => c.Language, "no")
            .Add(c => c.ShareCode, "AB12CD"));

        var first = Mount();
        first.WaitForAssertion(() => Assert.Equal(3, first.FindAll("table tbody tr").Count));
        Button(first, t.SaveSharedList).Click();
        Button(first, t.SaveSharedListSubmit).Click();
        first.WaitForAssertion(() => Assert.StartsWith("Listen «Delt liste» er laget", Alert(first), StringComparison.Ordinal));

        await DisposeComponentsAsync();
        var second = Mount();
        second.WaitForAssertion(() => Assert.Equal(3, second.FindAll("table tbody tr").Count));
        Button(second, t.SaveSharedList).Click();
        Button(second, t.SaveSharedListSubmit).Click();

        second.WaitForAssertion(() => Assert.Equal(3, Assert.Single(munin.Rows).Value.Count));
        Assert.Equal(1, munin.Creates);
        Assert.DoesNotContain(t.ListNameTaken, second.Markup, StringComparison.Ordinal);
    }
}
