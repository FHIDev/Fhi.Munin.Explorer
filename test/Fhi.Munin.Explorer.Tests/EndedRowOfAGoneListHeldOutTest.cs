using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// Held-out: «Fjern» in the ended section of a list deleted in another tab must read as gone, like the table's (Fhi.Metadata-l9l2n.257).
public sealed class EndedRowOfAGoneListHeldOutTest : ExplorerTestContext
{
    private static readonly Guid FirstId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SecondId = new("22222222-2222-2222-2222-222222222222");

    private const string FirstName = "Mine hjertevariabler";
    private const string SecondName = "Kreft og svulster";
    private const string GoneInNorwegian = "Listen «Mine hjertevariabler» finnes ikke lenger. Den kan være slettet i en annen fane.";
    private const string GoneInEnglish = "The list “Mine hjertevariabler” no longer exists. It may have been deleted in another tab.";
    private const string NotChanged = "Kunne ikke endre listen nå. Prøv igjen om litt.";

    private sealed class Munin : EmptyMuninExplorerClient
    {
        public readonly Dictionary<Guid, string> Names = [];
        public readonly Dictionary<Guid, List<VariableListItem>> Rows = [];

        // Answers false to a removal although the list is still there.
        public bool RefuseRemovals { get; set; }

        public void Add(Guid id, string name, int ended, int active)
        {
            Names[id] = name;
            Rows[id] =
            [
                .. Enumerable.Range(1, ended).Select(i => Row($"Utgått {i}", "historical")),
                .. Enumerable.Range(1, active).Select(i => Row($"Aktiv {i}", null)),
            ];
        }

        public void DeletedElsewhere(Guid id)
        {
            Names.Remove(id);
            Rows.Remove(id);
        }

        private static VariableListItem Row(string name, string? status) => new()
        {
            VariableId = Guid.NewGuid(),
            ItemId = Guid.NewGuid(),
            AddedAt = DateTimeOffset.UtcNow,
            VariableName = name,
            VariableCode = "V_" + name.Replace(' ', '_'),
            KildeId = Guid.NewGuid(),
            KildeName = "Kilde",
            DatasamlingId = Guid.NewGuid(),
            DatasamlingName = "Inklusjon",
            VersionStatus = status,
        };

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
            [
                .. Names.Select(n => new VariableList
                {
                    Id = n.Key,
                    Name = n.Value,
                    VariableCount = Rows[n.Key].Count,
                    HasEndedVariables = Rows[n.Key].Any(r => r.VersionStatus == "historical"),
                    EndedVariableCount = Rows[n.Key].Count(r => r.VersionStatus == "historical"),
                }),
            ]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            GetMyListVariablesAsync(id, null, page, pageSize, kildeIds, cancellationToken);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, bool? ended, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            if (!Rows.TryGetValue(id, out var all))
            {
                return Task.FromResult<Page<VariableListItem>?>(null);
            }

            var rows = all.Where(r => ended is null || (r.VersionStatus == "historical") == ended).ToList();
            return Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [.. rows.Skip((page - 1) * pageSize).Take(pageSize)],
                TotalCount = rows.Count,
                PageNumber = page,
                Size = pageSize,
                TotalPages = Math.Max(1, (rows.Count + pageSize - 1) / pageSize),
            });
        }

        public override Task<bool> RemoveVariablesFromMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default)
        {
            if (RefuseRemovals || !Rows.TryGetValue(id, out var rows))
            {
                return Task.FromResult(false);
            }

            rows.RemoveAll(r => variableIds.Contains(r.VariableId));
            return Task.FromResult(true);
        }

        public override Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            if (RefuseRemovals || !Rows.TryGetValue(id, out var rows))
            {
                return Task.FromResult(false);
            }

            rows.RemoveAll(r => items.Any(k => k.VariableId == r.VariableId));
            return Task.FromResult(true);
        }
    }

    private IRenderedComponent<VariableListView> Mount(Munin munin, string language)
    {
        Services.AddSingleton(new EndedVariablesSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(munin);
        Services.AddScoped<VariableListState>();
        return Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, language));
    }

    private VariableListState State => Services.GetRequiredService<VariableListState>();

    private static string Alert(IRenderedComponent<VariableListView> cut) =>
        cut.Find("div[role=alert][aria-live=assertive]").TextContent.Trim();

    private static string Heading(IRenderedComponent<VariableListView> cut) =>
        cut.Find("[id^=munin-explorer-list-heading-]").TextContent.Trim();

    private static IElement EndedRemove(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("h1, h2, h3, h4, h5, h6")
            .Single(h => h.TextContent.Trim() is "Utgåtte variabler" or "Ended variables")
            .ParentElement!.QuerySelector("tbody button")!;

    private static string Options(IRenderedComponent<VariableListView> cut) =>
        string.Concat(cut.FindAll("option").Select(o => o.TextContent));

    [Theory]
    [InlineData("no", GoneInNorwegian)]
    [InlineData("en", GoneInEnglish)]
    public void RemoveEnded_WhenTheListIsDeletedElsewhereAndAnotherListExists_ThenTheViewSaysSoAndShowsTheNextList(
        string language, string sentence)
    {
        var munin = new Munin();
        munin.Add(FirstId, FirstName, ended: 1, active: 1);
        munin.Add(SecondId, SecondName, ended: 0, active: 1);
        var cut = Mount(munin, language);
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        var remove = EndedRemove(cut);

        munin.DeletedElsewhere(FirstId);
        remove.Click();

        cut.WaitForAssertion(() => Assert.Equal(SecondName, Heading(cut)));
        Assert.Equal(sentence, Alert(cut));
        Assert.DoesNotContain(FirstName, Options(cut), StringComparison.Ordinal);
        Assert.Equal(SecondId, State.ActiveListId);
    }

    [Theory]
    [InlineData("no", GoneInNorwegian)]
    [InlineData("en", GoneInEnglish)]
    public void RemoveEnded_WhenTheListIsDeletedElsewhereAndItWasTheOnlyOne_ThenTheViewSaysSoAndHoldsNoList(
        string language, string sentence)
    {
        var munin = new Munin();
        munin.Add(FirstId, FirstName, ended: 1, active: 1);
        var cut = Mount(munin, language);
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));
        var remove = EndedRemove(cut);

        munin.DeletedElsewhere(FirstId);
        remove.Click();

        cut.WaitForAssertion(() => Assert.Equal(sentence, Alert(cut)));
        Assert.Empty(State.Lists);
        Assert.DoesNotContain(FirstName, Options(cut), StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[id^=munin-explorer-list-heading-]"));
    }

    [Fact]
    public void RemoveEnded_WhenMuninRefusesButStillHasTheList_ThenTheViewSaysItCouldNotBeChangedAndTheListStays()
    {
        var munin = new Munin();
        munin.Add(FirstId, FirstName, ended: 1, active: 1);
        munin.Add(SecondId, SecondName, ended: 0, active: 1);
        var cut = Mount(munin, "no");
        cut.WaitForAssertion(() => Assert.Equal(FirstName, Heading(cut)));

        munin.RefuseRemovals = true;
        EndedRemove(cut).Click();

        cut.WaitForAssertion(() => Assert.Equal(NotChanged, Alert(cut)));
        Assert.Equal(FirstName, Heading(cut));
        Assert.Contains(FirstName, Options(cut), StringComparison.Ordinal);
        Assert.Equal(FirstId, State.ActiveListId);
    }
}
