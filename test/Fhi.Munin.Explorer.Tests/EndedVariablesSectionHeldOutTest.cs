using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// Held-out checks for the ended section: a failed read, the kilde empty text and focus after the reader moved on
// (Fhi.Metadata-qfvb4.2).
public sealed class EndedVariablesSectionHeldOutTest : ExplorerTestContext
{
    private const string EmptyText = "Denne listen er tom.";
    private const string NoKilderText = "Ingen variabler fra de valgte kildene.";
    private static readonly Guid Mine = Guid.NewGuid();
    private static readonly Guid KildeA = Guid.NewGuid();

    private sealed class Client(int active, int ended, bool endedThrows = false) : EmptyMuninExplorerClient
    {
        private readonly List<VariableListItem> _active = [.. Enumerable.Range(1, active).Select(i => Row($"Aktiv {i}", null))];
        private readonly List<VariableListItem> _ended = [.. Enumerable.Range(1, ended).Select(i => Row($"Utgått {i}", "historical"))];

        public TaskCompletionSource? HoldRemoval { get; set; }
        public TaskCompletionSource HeldReadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private static VariableListItem Row(string name, string? status) => new()
        {
            VariableId = Guid.NewGuid(),
            ItemId = Guid.NewGuid(),
            AddedAt = DateTimeOffset.UtcNow,
            VariableName = name,
            VariableCode = "V_" + name.Replace(' ', '_'),
            KildeId = KildeA,
            KildeName = "Kilde",
            DatasamlingId = Guid.NewGuid(),
            DatasamlingName = "Inklusjon",
            VersionStatus = status,
        };

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
            [
                new VariableList
                {
                    Id = Mine, Name = "Mine", VariableCount = _active.Count + _ended.Count,
                    HasEndedVariables = _ended.Count > 0, EndedVariableCount = _ended.Count,
                },
            ]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            GetMyListVariablesAsync(id, null, page, pageSize, kildeIds, cancellationToken);

        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, bool? ended, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            if (ended == true && endedThrows)
            {
                throw new HttpRequestException("ended read failed");
            }

            var rows = ended switch { true => _ended, false => _active, null => _ended.Concat(_active).ToList() };
            return new Page<VariableListItem>
            {
                Items = [.. rows.Skip((page - 1) * pageSize).Take(pageSize)],
                TotalCount = rows.Count,
                PageNumber = page,
                Size = pageSize,
                TotalPages = Math.Max(1, (rows.Count + pageSize - 1) / pageSize),
            };
        }

        public override async Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            if (HoldRemoval is { } hold)
            {
                HeldReadStarted.TrySetResult();
                await hold.Task;
            }

            foreach (var key in items)
            {
                _ended.RemoveAll(r => r.VariableId == key.VariableId);
            }

            return true;
        }
    }

    private IRenderedComponent<VariableListView> Mount(Client client, out VariableListState state)
    {
        Services.AddSingleton(new EndedVariablesSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        state = Services.GetRequiredService<VariableListState>();

        return Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no"));
    }

    private static bool SectionShown(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("div.margin-bottom").Any(s => s.QuerySelector("h1, h2, h3, h4, h5, h6")?.TextContent.Trim() == "Utgåtte variabler");

    [Fact]
    public void VariableListView_WhenTheEndedReadFails_ThenTheListIsNotCalledEmptyAndTheReaderIsTold()
    {
        var cut = Mount(new Client(active: 0, ended: 2, endedThrows: true), out _);

        cut.WaitForAssertion(() => Assert.Contains("Mine", cut.Markup, StringComparison.Ordinal));
        cut.WaitForState(() => cut.FindAll("[aria-busy=true]").Count == 0);

        Assert.DoesNotContain(EmptyText, cut.Markup, StringComparison.Ordinal);
        Assert.Contains(
            cut.FindAll("[role=status], [role=alert]"),
            e => e.TextContent.Contains("utgåtte", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task VariableListView_WhenAKildeIsTickedWhoseVariablesAllEnded_ThenTheTableDoesNotSayNoneComeFromThem()
    {
        var cut = Mount(new Client(active: 0, ended: 2), out var state);
        cut.WaitForAssertion(() => Assert.True(SectionShown(cut)));

        await cut.InvokeAsync(() => state.ToggleKildeFilter(KildeA));

        cut.WaitForAssertion(() => Assert.True(SectionShown(cut)));
        cut.WaitForState(() => cut.FindAll("[id^=munin-explorer-list-ended-region-] tbody tr").Count > 0);
        Assert.DoesNotContain(NoKilderText, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task VariableListView_WhenTheReaderOpensTheMenuWhileARemovalIsOut_ThenNoFocusMovesAfterwards()
    {
        var client = new Client(active: 1, ended: 2) { HoldRemoval = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        var cut = Mount(client, out _);
        cut.WaitForAssertion(() => Assert.True(SectionShown(cut)));

        cut.Find("[id^=munin-explorer-list-ended-region-] tbody button").Click();
        await client.HeldReadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await cut.InvokeAsync(() => cut.FindAll("button").First(b => b.TextContent.Trim() == "Flere valg").Click());
        var focusIfLost = module.Invocations["focusIfLost"].Count;
        var direct = JSInterop.Invocations.Count(i => i.Identifier == "Blazor._internal.domWrapper.focus");

        client.HoldRemoval!.SetResult();
        await cut.InvokeAsync(() => { });
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[id^=munin-explorer-list-ended-region-] tbody tr")));
        await cut.InvokeAsync(() => { });

        Assert.Equal(focusIfLost, module.Invocations["focusIfLost"].Count);
        Assert.Equal(direct, JSInterop.Invocations.Count(i => i.Identifier == "Blazor._internal.domWrapper.focus"));
    }
}
