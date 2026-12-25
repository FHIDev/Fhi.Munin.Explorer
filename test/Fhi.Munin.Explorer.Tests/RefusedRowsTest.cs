using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A list copied, or a shared list saved, with rows Munin refuses. Munin saves a batch whole or not at all, so
/// one such row left the new list empty. (Fhi.Metadata-l9l2n.267)
/// </summary>
public class RefusedRowsTest : ExplorerTestContext
{
    private static readonly Guid SourceId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherId = new("22222222-2222-2222-2222-222222222222");

    private const string SourceName = "Mine hjertevariabler";
    private const string OtherName = "Kreft og svulster";
    private const string CopyName = "Mine hjertevariabler - kopi";
    private const string SharedName = "Delt liste";

    /// <summary>A Munin that refuses a batch holding a refused row, naming those rows unless told not to.</summary>
    private sealed class Munin : EmptyMuninExplorerClient
    {
        public Munin(params VariableListItem[] rows)
        {
            Stored.Add(new VariableList { Id = SourceId, Name = SourceName });
            Stored.Add(new VariableList { Id = OtherId, Name = OtherName });
            Rows[SourceId] = [.. rows];
            Rows[OtherId] = [];
            Shared = new SharedList(SharedName, rows);
        }

        public List<VariableList> Stored { get; } = [];

        public Dictionary<Guid, List<VariableListItem>> Rows { get; } = [];

        public SharedList Shared { get; }

        public HashSet<VariableDatasamlingKey> Refused { get; } = [];

        /// <summary>The refusal says nothing about which rows, as one about the request itself does.</summary>
        public bool RefusesWithoutNames { get; init; }

        /// <summary>Thrown by the next add, once.</summary>
        public Exception? NextAddThrows { get; set; }

        public Exception? DeleteThrows { get; init; }

        /// <summary>Holds the answers to the adds until it is set.</summary>
        public TaskCompletionSource? HoldAdds { get; init; }

        public List<int> Batches { get; } = [];

        public List<VariableListItem> RowsOf(string name) => Rows[Stored.Single(l => l.Name == name).Id];

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([.. Stored.Select(l => l with { VariableCount = Rows[l.Id].Count })]);

        public override Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default)
        {
            var created = new VariableList { Id = Guid.NewGuid(), Name = name };
            Stored.Add(created);
            Rows[created.Id] = [];
            return Task.FromResult(created);
        }

        public override Task<bool> DeleteMyListAsync(Guid id, CancellationToken cancellationToken = default) =>
            DeleteThrows is { } failure ? throw failure : Task.FromResult(Stored.RemoveAll(l => l.Id == id) > 0 && Rows.Remove(id));

        public override async Task<bool> AddItemsToMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            Batches.Add(items.Count);

            if (HoldAdds is { } hold)
            {
                await hold.Task;
            }

            if (NextAddThrows is { } failure)
            {
                NextAddThrows = null;
                throw failure;
            }

            if (items.Where(Refused.Contains).ToList() is { Count: > 0 } refused)
            {
                throw RefusesWithoutNames
                    ? new ListItemsRefusedException(null)
                    : new ListItemsRefusedException([.. refused.Select(k => k.VariableId).Distinct()], refused);
            }

            if (!Rows.TryGetValue(id, out var rows))
            {
                return false;
            }

            rows.AddRange(Shared.Items.Where(i => items.Contains(VariableDatasamlingKey.Of(i)) && !rows.Contains(i)));
            return true;
        }

        /// <summary>Thrown by the next read of one row, which only asks whether a list is empty.</summary>
        public Exception? NextEmptyCheckThrows { get; set; }

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            if (pageSize == 1 && NextEmptyCheckThrows is { } failure)
            {
                NextEmptyCheckThrows = null;
                throw failure;
            }

            return Task.FromResult(Rows.TryGetValue(id, out var rows)
                ? new Page<VariableListItem>
                {
                    Items = [.. rows.Skip((page - 1) * pageSize).Take(pageSize)],
                    TotalCount = rows.Count,
                    PageNumber = page,
                    Size = pageSize,
                    TotalPages = Math.Max(1, (rows.Count + pageSize - 1) / pageSize),
                }
                : null);
        }

        public override Task<SharedList?> GetSharedListAsync(string? code, CancellationToken cancellationToken = default) =>
            Task.FromResult<SharedList?>(Shared);
    }

    private static VariableListItem Row(int number) => new()
    {
        VariableId = Guid.NewGuid(),
        AddedAt = DateTimeOffset.UtcNow,
        VariableName = $"Variabel {number}",
        VariableCode = $"V{number}",
        DatasamlingId = Guid.NewGuid(),
        DatasamlingName = $"Datasamling {number}",
    };

    private static Munin WithRows(int count, params int[] refused)
    {
        var munin = new Munin([.. Enumerable.Range(1, count).Select(Row)]);
        munin.Refused.UnionWith(refused.Select(n => VariableDatasamlingKey.Of(munin.Shared.Items[n - 1])));
        return munin;
    }

    private VariableListState State => Services.GetRequiredService<VariableListState>();

    private IRenderedComponent<VariableListView> RenderView(Munin munin, string language = "no", bool shared = false)
    {
        Services.AddSingleton<IMuninExplorerClient>(munin);
        Services.AddScoped<VariableListState>();
        this.SetRendererInfo(new RendererInfo("Server", true));

        var cut = Render<VariableListView>(p => p
            .Add(c => c.IsAuthenticated, true)
            .Add(c => c.Language, language)
            .Add(c => c.ShareCode, shared ? "AB12CD" : null));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("table tbody tr")));
        return cut;
    }

    private static IElement Button(IRenderedComponent<VariableListView> cut, string text) =>
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == text);

    private static string Alert(IRenderedComponent<VariableListView> cut) =>
        cut.Find("div[role=alert][aria-live=assertive]").TextContent.Trim();

    private static string Heading(IRenderedComponent<VariableListView> cut) =>
        cut.Find("[id^=munin-explorer-list-heading-]").TextContent.Trim();

    private static void PressCopy(IRenderedComponent<VariableListView> cut, string language = "no")
    {
        var t = Texts.For(language);
        Button(cut, t.CopyList).Click();
        cut.Find("input[id^='munin-explorer-copy-name-']").Change(CopyName);
        Button(cut, t.CopyListSubmit).Click();
    }

    private static void PressSaveShared(IRenderedComponent<VariableListView> cut, string language = "no")
    {
        var t = Texts.For(language);
        Button(cut, t.SaveSharedList).Click();
        Button(cut, t.SaveSharedListSubmit).Click();
    }

    [Theory]
    [InlineData("no", "Listen «Mine hjertevariabler - kopi» er laget, men 2 rader kunne ikke lagres i den: «Variabel 2» (Datasamling 2), «Variabel 4» (Datasamling 4).")]
    [InlineData("en", "The list “Mine hjertevariabler - kopi” was made, but 2 rows could not be saved in it: “Variabel 2” (Datasamling 2), “Variabel 4” (Datasamling 4).")]
    public void Copy_WhenMuninRefusesSomeRows_ThenTheOthersAreCopiedAndTheRefusedAreNamed(string language, string sentence)
    {
        var munin = WithRows(4, refused: [2, 4]);
        var cut = RenderView(munin, language);

        PressCopy(cut, language);

        cut.WaitForAssertion(() => Assert.Equal(CopyName, Heading(cut)));
        Assert.Equal(sentence, Alert(cut));
        Assert.Equal(["Variabel 1", "Variabel 3"], munin.RowsOf(CopyName).Select(r => r.VariableName));
        Assert.Equal([4, 2], munin.Batches);
        Assert.DoesNotContain(Texts.For(language).ListCopied(CopyName), cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Copy_WhenOneRowOfAVariableIsRefused_ThenItsRowFromAnotherDatasamlingIsCopied()
    {
        var kept = Row(1);
        var refused = kept with { DatasamlingId = Guid.NewGuid(), DatasamlingName = null };
        var munin = new Munin(kept, refused) { Refused = { VariableDatasamlingKey.Of(refused) } };
        var cut = RenderView(munin);

        PressCopy(cut);

        cut.WaitForAssertion(() => Assert.Equal(
            "Listen «Mine hjertevariabler - kopi» er laget, men 1 rad kunne ikke lagres i den: «Variabel 1».", Alert(cut)));
        Assert.Equal([kept], munin.RowsOf(CopyName));
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void Copy_WhenManyRowsAreRefused_ThenTheyAreCountedAndNotNamed(int refused, bool named)
    {
        var cut = RenderView(WithRows(8, [.. Enumerable.Range(1, refused)]));

        PressCopy(cut);

        cut.WaitForAssertion(() => Assert.Contains($"{refused} rader kunne ikke lagres", Alert(cut), StringComparison.Ordinal));
        Assert.Equal(named, Alert(cut).Contains("Variabel 1", StringComparison.Ordinal));
    }

    [Fact]
    public void Copy_WhenARefusedRowHasNoName_ThenNoneAreNamed()
    {
        var gone = Row(1) with { VariableName = null, VariableCode = null };
        var munin = new Munin(gone, Row(2), Row(3));
        munin.Refused.UnionWith(munin.Shared.Items.Take(2).Select(VariableDatasamlingKey.Of));
        var cut = RenderView(munin);

        PressCopy(cut);

        cut.WaitForAssertion(() => Assert.EndsWith("2 rader kunne ikke lagres i den.", Alert(cut), StringComparison.Ordinal));
    }

    [Fact]
    public void Copy_WhenAWholeBatchIsRefused_ThenTheOtherBatchesAreCopied()
    {
        var max = IMuninExplorerClient.MaxVariablesPerBatch;
        var munin = WithRows((2 * max) + 1, [.. Enumerable.Range(1, max)]);
        var cut = RenderView(munin);

        PressCopy(cut);

        cut.WaitForAssertion(() => Assert.Equal(CopyName, Heading(cut)));
        Assert.Equal(max + 1, munin.RowsOf(CopyName).Count);
        Assert.Equal([max, max, 1], munin.Batches);
    }

    [Theory]
    [InlineData("no", "Ingenting i «Mine hjertevariabler» kunne lagres i en ny liste, så det ble ikke laget noen.")]
    [InlineData("en", "Nothing in “Mine hjertevariabler” could be saved in a new list, so none was made.")]
    public void Copy_WhenEveryRowIsRefused_ThenNoListIsLeftAndTheReaderIsTold(string language, string sentence)
    {
        var munin = WithRows(3, refused: [1, 2, 3]);
        var cut = RenderView(munin, language);

        PressCopy(cut, language);

        cut.WaitForAssertion(() => Assert.Equal(sentence, Alert(cut)));
        Assert.Equal([SourceName, OtherName], munin.Stored.Select(l => l.Name));
        Assert.Equal(SourceName, Heading(cut));
        Assert.Equal([3], munin.Batches);
    }

    [Fact]
    public void Copy_WhenEveryRowIsRefusedAndTheEmptyListCannotBeDeleted_ThenTheListIsNamedAndShown()
    {
        var rows = Enumerable.Range(1, 2).Select(Row).ToArray();
        var munin = new Munin(rows) { DeleteThrows = new MuninExplorerRateLimitedException() };
        munin.Refused.UnionWith(rows.Select(VariableDatasamlingKey.Of));
        var cut = RenderView(munin);

        PressCopy(cut);

        cut.WaitForAssertion(() => Assert.Equal(CopyName, Heading(cut)));
        Assert.StartsWith("Listen «Mine hjertevariabler - kopi» er laget, men 2 rader kunne ikke lagres i den", Alert(cut), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Save_WhenEveryRowIsRefusedAndTheListGotARowElsewhereOrCannotBeRead_ThenItIsNotDeleted(bool shared, bool unread)
    {
        var rows = Enumerable.Range(1, 2).Select(Row).ToArray();
        var munin = new Munin(rows) { HoldAdds = new TaskCompletionSource() };
        munin.Refused.UnionWith(rows.Select(VariableDatasamlingKey.Of));
        var cut = RenderView(munin, shared: shared);

        if (shared)
        {
            PressSaveShared(cut);
        }
        else
        {
            PressCopy(cut);
        }

        cut.WaitForAssertion(() => Assert.Single(munin.Batches));
        var made = munin.Stored[^1];
        munin.Rows[made.Id].Add(Row(9));
        munin.NextEmptyCheckThrows = unread ? new HttpRequestException("500") : null;
        await cut.InvokeAsync(munin.HoldAdds.SetResult);

        cut.WaitForAssertion(() => Assert.Contains($"Listen «{made.Name}» er laget, men 2 rader kunne ikke lagres i den", Alert(cut), StringComparison.Ordinal));
        Assert.Null(munin.NextEmptyCheckThrows);
        Assert.Equal("Variabel 9", Assert.Single(munin.RowsOf(made.Name)).VariableName);
    }

    [Fact]
    public void Copy_WhenTheRefusalNamesNoRows_ThenTheCopyIsSaidToBeIncomplete()
    {
        var rows = Enumerable.Range(1, 3).Select(Row).ToArray();
        var munin = new Munin(rows) { RefusesWithoutNames = true, Refused = { VariableDatasamlingKey.Of(rows[0]) } };
        var cut = RenderView(munin);

        PressCopy(cut);

        cut.WaitForAssertion(() => Assert.Equal(Texts.For("no").CopyIncomplete, Alert(cut)));
        Assert.Equal([3], munin.Batches);
    }

    [Fact]
    public async Task Copy_WhenTheReaderHasGoneToAnotherList_ThenTheRefusedRowsAreSaidThere()
    {
        var rows = Enumerable.Range(1, 2).Select(Row).ToArray();
        var munin = new Munin(rows) { HoldAdds = new TaskCompletionSource(), Refused = { VariableDatasamlingKey.Of(rows[0]) } };
        var cut = RenderView(munin);
        PressCopy(cut);
        await cut.Find("select").ChangeAsync(OtherId.ToString());
        cut.WaitForAssertion(() => Assert.Equal(OtherName, Heading(cut)));

        munin.HoldAdds.SetResult();

        cut.WaitForAssertion(() => Assert.StartsWith("Listen «Mine hjertevariabler - kopi» er laget, men 1 rad", Alert(cut), StringComparison.Ordinal));
        Assert.Equal(OtherName, Heading(cut));
    }

    [Theory]
    [InlineData("no", "Listen «Delt liste» er laget, men 1 rad kunne ikke lagres i den: «Variabel 2» (Datasamling 2).")]
    [InlineData("en", "The list “Delt liste” was made, but 1 row could not be saved in it: “Variabel 2” (Datasamling 2).")]
    public void SaveShared_WhenMuninRefusesSomeRows_ThenTheOthersAreSavedAndTheRefusedAreNamed(string language, string sentence)
    {
        var munin = WithRows(3, refused: [2]);
        var cut = RenderView(munin, language, shared: true);

        PressSaveShared(cut, language);

        cut.WaitForAssertion(() => Assert.Equal(SharedName, Heading(cut)));
        cut.WaitForAssertion(() => Assert.Equal(sentence, Alert(cut)));
        Assert.Equal(["Variabel 1", "Variabel 3"], munin.RowsOf(SharedName).Select(r => r.VariableName));
        Assert.Equal([3, 2], munin.Batches);
    }

    [Fact]
    public void SaveShared_WhenEveryRowIsRefused_ThenNoListIsLeftAndTheReaderIsTold()
    {
        var munin = WithRows(3, refused: [1, 2, 3]);
        var cut = RenderView(munin, shared: true);

        PressSaveShared(cut);

        cut.WaitForAssertion(() => Assert.Equal(
            "Ingenting i «Delt liste» kunne lagres i en ny liste, så det ble ikke laget noen.", Alert(cut)));
        Assert.Equal([SourceName, OtherName], munin.Stored.Select(l => l.Name));
        Assert.NotNull(Button(cut, "Lagre listen"));
    }

    // The list a throttled save made is the reader's already, so the next press fills it and does not take it away.
    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 0)]
    public void SaveShared_WhenAHalfSavedListIsFilledAndRowsAreRefused_ThenTheListIsKeptAndTheRowsAreSaid(int refused, int saved)
    {
        var munin = WithRows(3, [.. Enumerable.Range(1, refused)]);
        munin.NextAddThrows = new MuninExplorerRateLimitedException();
        var cut = RenderView(munin, shared: true);
        PressSaveShared(cut);
        cut.WaitForAssertion(() => Assert.EndsWith("Prøv igjen om litt, så blir resten lagt til.", Alert(cut), StringComparison.Ordinal));

        Button(cut, "Lagre listen").Click();

        cut.WaitForAssertion(() => Assert.Equal(SharedName, Heading(cut)));
        cut.WaitForAssertion(() => Assert.StartsWith(
            $"Listen «Delt liste» er laget, men {refused} rad", Alert(cut), StringComparison.Ordinal));
        Assert.Equal(saved, munin.RowsOf(SharedName).Count);
    }

    [Fact]
    public void SaveShared_WhenAnotherReaderSignsInAfterRowsWereLeftOut_ThenTheyAreNotTold()
    {
        var cut = RenderView(WithRows(3, refused: [2]), shared: true);
        PressSaveShared(cut);
        cut.WaitForAssertion(() => Assert.Contains("Variabel 2", Alert(cut), StringComparison.Ordinal));

        cut.Render(p => p.Add(c => c.IsAuthenticated, false).Add(c => c.ShareCode, null));
        cut.Render(p => p.Add(c => c.IsAuthenticated, true));

        cut.WaitForAssertion(() => Assert.Equal(SourceName, Heading(cut)));
        Assert.Equal("", Alert(cut));
    }
}
