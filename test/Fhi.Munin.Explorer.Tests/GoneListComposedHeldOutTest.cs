using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>Held-out: the list picked after one is found gone, and a create after an unanswered save. (Fhi.Metadata-l9l2n.257)</summary>
public class GoneListComposedHeldOutTest : ExplorerTestContext
{
    private static readonly Guid GoneId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherTabId = new("44444444-4444-4444-4444-444444444444");
    private const string Name = "Min variabelliste";

    private sealed class Munin : EmptyMuninExplorerClient
    {
        public readonly List<VariableList> Stored = [];
        public readonly Dictionary<Guid, HashSet<Guid>> Rows = [];

        public int Creates { get; private set; }

        public bool CreateUnanswered { get; set; }

        public TaskCompletionSource? HoldLists { get; set; }

        public void Add(Guid id, string name)
        {
            Stored.Add(new VariableList { Id = id, Name = name });
            Rows[id] = [];
        }

        public void DeletedElsewhere(Guid id)
        {
            Stored.RemoveAll(l => l.Id == id);
            Rows.Remove(id);
        }

        public override async Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default)
        {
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
            Add(Guid.NewGuid(), name);

            if (CreateUnanswered)
            {
                CreateUnanswered = false;
                throw new HttpRequestException("connection lost");
            }

            return Task.FromResult(Stored[^1]);
        }

        // Answered after a real hop, as the network does: a render then runs between the answer and what follows it.
        public override async Task<bool> RenameMyListAsync(Guid id, string name, CancellationToken cancellationToken = default)
        {
            await Task.Delay(20, cancellationToken);
            return Rows.ContainsKey(id);
        }

        public override Task<bool> AddVariablesToMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default)
        {
            if (!Rows.TryGetValue(id, out var rows))
            {
                return Task.FromResult(false);
            }

            rows.UnionWith(variableIds);
            return Task.FromResult(true);
        }

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.TryGetValue(id, out var rows)
                ? new Page<VariableListItem>
                {
                    Items = [.. rows.Select(r => new VariableListItem
                    {
                        VariableId = r, AddedAt = DateTimeOffset.UtcNow, VariableName = $"Variabel {r:N}", VariableCode = "V",
                    })],
                    TotalCount = rows.Count,
                    PageNumber = page,
                    Size = pageSize,
                    TotalPages = 1,
                }
                : null);
    }

    private void Register(Munin munin)
    {
        Services.AddSingleton<IMuninExplorerClient>(munin);
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddScoped<VariableListState>();
        SetRendererInfo(new RendererInfo("Server", true));
    }

    [Fact]
    public async Task Rename_WhenTheListIsGoneAndAnotherWasMadeElsewhere_ThenFocusWaitsForTheListsAndGoesToThatListsMenu()
    {
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        var munin = new Munin();
        munin.Add(GoneId, "Mine hjertevariabler");
        Register(munin);
        var t = Texts.For("no");
        var cut = Render<VariableExplorer>(p => p
            .Add(c => c.IsAuthenticated, true)
            .Add(c => c.Language, "no"));
        cut.FindAll("[role=tab]").Single(x => x.TextContent.Trim() == "Variabelliste").Click();
        cut.WaitForAssertion(() => Assert.Contains("Mine hjertevariabler", cut.Markup, StringComparison.Ordinal));

        munin.DeletedElsewhere(GoneId);
        munin.Add(OtherTabId, "Laget i den andre fanen");
        munin.HoldLists = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == t.RenameList).Click();
        cut.Find("input[id*=rename]").Change("Nytt navn");
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == t.SaveListName).Click();
        await Task.Delay(700);

        var early = module.Invocations.Where(i => i.Identifier == "focusIfLost").Select(i => i.Arguments[0]).ToList();
        Assert.True(early.Count == 0, $"focus was asked for {string.Join(",", early)} before the lists were answered");

        munin.HoldLists.SetResult();
        cut.WaitForAssertion(() => Assert.Contains("Laget i den andre fanen", cut.Markup, StringComparison.Ordinal));
        var menu = cut.Find("button[id^='munin-explorer-list-menu-toggle-']").Id;
        cut.WaitForAssertion(() => Assert.Equal(menu, Assert.Single(module.Invocations["focusIfLost"]).Arguments[0]));
    }

    [Fact]
    public async Task CreateUnlessMadeAsync_WhenTheNameWasSavedAfterAnUnansweredSave_ThenTheReadersOwnCreateIsSent()
    {
        var munin = new Munin { CreateUnanswered = true };
        var state = new VariableListState(munin);
        state.SetAuthenticated(true);
        var variable = Guid.NewGuid();

        await Assert.ThrowsAsync<HttpRequestException>(() => state.ToggleSavedAsync(variable, Name));
        Assert.True(await state.ToggleSavedAsync(variable, Name));
        Assert.Equal(1, munin.Creates);

        var made = await state.CreateUnlessMadeAsync(Name);

        Assert.True(munin.Creates == 2, $"the form sent {munin.Creates - 1} more creates, and the reader has {munin.Stored.Count} list(s)");
        Assert.NotNull(made);
        Assert.Equal(2, munin.Stored.Count);
    }
}
