using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class HeldOutListPickerEarlyActionTest : ExplorerTestContext
{
    private static readonly DateTimeOffset Day = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly string[] Names =
        ["Zeta", "Åsane", "alfa", "Hjerteinfarkt", "Hjerte og kar", "Øre", "Beta", "Gamma", "Delta"];

    private sealed class ListsClient(IReadOnlyList<VariableList> lists) : EmptyMuninExplorerClient
    {
        public List<Guid> PagesAskedFor { get; } = [];

        public bool Creates { get; set; }

        private readonly List<VariableList> _made = [];

        public override Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default)
        {
            var list = new VariableList { Id = Guid.NewGuid(), Name = name, CreatedAt = Day };
            _made.Add(list);
            return Creates ? Task.FromResult(list) : base.CreateMyListAsync(name, cancellationToken);
        }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([.. lists, .. _made]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            PagesAskedFor.Add(id);

            return Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem> { PageNumber = 1, Size = pageSize });
        }
    }

    private static List<VariableList> MakeLists(int count) =>
    [
        .. Names.Take(count).Select((name, i) => new VariableList
        {
            Id = new Guid(i + 1, 0, 0, new byte[8]),
            Name = name,
            CreatedAt = Day.AddDays(i),
            VariableCount = i + 1,
            ImportedFrom = name == "Beta" ? "helsedata-legacy" : null,
        }),
    ];

    private (IRenderedComponent<VariableListView> Cut, ListsClient Client) RenderView(
        int count = 9, bool flag = true, string language = "no")
    {
        var client = new ListsClient(MakeLists(count));
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton(new ListPickerSwitch(flag));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, language));
        cut.WaitForState(() => cut.FindAll("select, .munin-explorer-list-picker__button").Count > 0);

        return (cut, client);
    }

    private static List<string> OptionNames(IRenderedComponent<VariableListView> cut) =>
        [.. cut.FindAll("[role=option] > span:first-child").Select(e => e.TextContent)];

    private static void Open(IRenderedComponent<VariableListView> cut) =>
        cut.Find(".munin-explorer-list-picker__button").Click();

    private static string Status(IRenderedComponent<VariableListView> cut) => cut.Find("[aria-live=polite]").TextContent;

    [Fact]
    public void ReadPreferencesAsync_WhenTheReaderSearchesBeforeTheReadsAnswer_ThenTheStoredSortAndRecentsStillApply()
    {
        // A search typed before the reads answer is no sort choice, so it must not discard what the browser kept.
        var module = PlanExplorerModule();
        var sort = module.Setup<string?>("readPreference", ListPicker.SortKey);
        var recent = module.Setup<string?>("readPreference", ListPicker.RecentKey);
        var (cut, _) = RenderView();
        cut.Find(".munin-explorer-list-picker__button").Click();

        cut.Find("input[role=combobox]").Input("e");
        cut.InvokeAsync(() =>
        {
            sort.SetResult("created");
            recent.SetResult($"{MakeLists(9)[2].Id:N}");
        });
        cut.Find("input[role=combobox]").Input("");

        cut.WaitForAssertion(() => Assert.Equal(["Nylig brukt", "Alle lister, nyeste først"],
            cut.FindAll(".munin-explorer-list-picker__heading").Select(h => h.TextContent)), TimeSpan.FromSeconds(2));
    }
}
