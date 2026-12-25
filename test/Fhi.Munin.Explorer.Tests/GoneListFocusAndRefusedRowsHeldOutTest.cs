using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>Held out: focus after a list is found gone, and a list whose rows Munin refuses. (Fhi.Metadata-l9l2n.257)</summary>
public class GoneListFocusAndRefusedRowsHeldOutTest : ExplorerTestContext
{
    private static readonly Guid FirstId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SecondId = new("22222222-2222-2222-2222-222222222222");

    private sealed class FakeMunin : EmptyMuninExplorerClient
    {
        public readonly Dictionary<Guid, (string Name, List<Guid> Rows)> Lists = [];

        public SharedList? Shared { get; init; }

        public Exception? AddRefusal { get; init; }

        public void Put(Guid id, string name, int rows) => Lists[id] = (name, [.. Enumerable.Range(0, rows).Select(_ => Guid.NewGuid())]);

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
                [.. Lists.Select(l => new VariableList { Id = l.Key, Name = l.Value.Name, VariableCount = l.Value.Rows.Count })]);

        public override Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default)
        {
            var id = Guid.NewGuid();
            Put(id, name, rows: 0);
            return Task.FromResult(new VariableList { Id = id, Name = name });
        }

        public override Task<bool> AddVariablesToMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default) =>
            AddRefusal is { } refusal ? throw refusal : Task.FromResult(Lists.ContainsKey(id));

        public override Task<bool> RemoveVariablesFromMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default) =>
            Task.FromResult(Lists.ContainsKey(id));

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(Lists.TryGetValue(id, out var list)
                ? new Page<VariableListItem>
                {
                    Items = [.. list.Rows.Select(r => new VariableListItem
                    {
                        VariableId = r, AddedAt = DateTimeOffset.UtcNow, VariableName = $"Variabel {r:N}", VariableCode = "V",
                    })],
                    TotalCount = list.Rows.Count,
                    PageNumber = 1,
                    Size = pageSize,
                    TotalPages = 1,
                }
                : null);

        public override Task<SharedList?> GetSharedListAsync(string? code, CancellationToken cancellationToken = default) =>
            Task.FromResult(Shared);
    }

    private IRenderedComponent<VariableListView> RenderView(FakeMunin munin, string language = "no", string? shareCode = null)
    {
        Services.AddSingleton<IMuninExplorerClient>(munin);
        Services.AddScoped<VariableListState>();
        return Render<VariableListView>(p => p
            .Add(c => c.IsAuthenticated, true)
            .Add(c => c.Language, language)
            .Add(c => c.ShareCode, shareCode));
    }

    private static string Heading(IRenderedComponent<VariableListView> cut) =>
        cut.Find("[id^=munin-explorer-list-heading-]").TextContent.Trim();

    private static string Alert(IRenderedComponent<VariableListView> cut) =>
        cut.Find("div[role=alert][aria-live=assertive]").TextContent.Trim();

    private BunitJSModuleInterop PlanFocus()
    {
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        return module;
    }

    [Fact]
    public void Choose_WhenTheChosenListIsGoneAndOthersRemain_ThenFocusIsAskedForTheShownListsFlereValg()
    {
        var module = PlanFocus();
        var munin = new FakeMunin();
        munin.Put(FirstId, "Første", rows: 1);
        munin.Put(SecondId, "Andre", rows: 1);
        var cut = RenderView(munin);
        cut.WaitForAssertion(() => Assert.Equal("Første", Heading(cut)));
        munin.Lists.Remove(SecondId);

        cut.Find("select").Change(SecondId.ToString());

        cut.WaitForAssertion(() => Assert.Contains("finnes ikke lenger", Alert(cut), StringComparison.Ordinal));
        var menu = cut.Find("button[id^='munin-explorer-list-menu-toggle-']").Id;
        cut.WaitForAssertion(() => Assert.Equal(menu, Assert.Single(module.Invocations["focusIfLost"]).Arguments[0]));
    }

    [Fact]
    public void Remove_WhenTheOnlyListIsGone_ThenFocusIsAskedForLeggTilNyListe()
    {
        var module = PlanFocus();
        var munin = new FakeMunin();
        munin.Put(FirstId, "Første", rows: 1);
        var cut = RenderView(munin);
        cut.WaitForAssertion(() => Assert.Equal("Første", Heading(cut)));
        munin.Lists.Remove(FirstId);

        cut.Find("table tbody tr td:last-child button").Click();

        cut.WaitForAssertion(() => Assert.Contains("finnes ikke lenger", Alert(cut), StringComparison.Ordinal));
        var create = cut.Find("button[id^='munin-explorer-create-toggle-']").Id;
        cut.WaitForAssertion(() => Assert.Equal(create, Assert.Single(module.Invocations["focusIfLost"]).Arguments[0]));
    }

    private static FakeMunin WithSharedList(Exception refusal) => new()
    {
        Shared = new SharedList("Delt liste", [new VariableListItem
        {
            VariableId = Guid.NewGuid(), AddedAt = DateTimeOffset.UtcNow, VariableName = "Variabel", VariableCode = "V",
        }]),
        AddRefusal = refusal,
    };

    private static string SaveSharedAndReadAlert(IRenderedComponent<VariableListView> cut, string language)
    {
        var t = Texts.For(language);
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == t.SaveSharedList).Click();
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == t.SaveSharedListSubmit).Click();
        cut.WaitForAssertion(() => Assert.Contains("Delt liste", Alert(cut), StringComparison.Ordinal));
        return Alert(cut);
    }

    [Theory]
    [InlineData("no", "Prøv igjen")]
    [InlineData("en", "Try again")]
    public void SaveShared_WhenMuninRefusesTheRows_ThenTheListIsNamedAndNoRetryIsPromised(string language, string promise)
    {
        var cut = RenderView(WithSharedList(new ListItemsRefusedException([Guid.NewGuid()])), language, "AB12CD");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("table tbody tr")));

        var alert = SaveSharedAndReadAlert(cut, language);

        Assert.DoesNotContain(promise, alert, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("no", "Prøv igjen om litt")]
    [InlineData("en", "Try again shortly")]
    public void SaveShared_WhenTheRowsFailWithAServerError_ThenTheRetryIsStillPromised(string language, string promise)
    {
        var failure = new HttpRequestException("500", null, System.Net.HttpStatusCode.InternalServerError);
        var cut = RenderView(WithSharedList(failure), language, "AB12CD");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("table tbody tr")));

        var alert = SaveSharedAndReadAlert(cut, language);

        Assert.Contains(promise, alert, StringComparison.Ordinal);
    }
}
