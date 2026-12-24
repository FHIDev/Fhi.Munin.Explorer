using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A saved list keyed by (variable, datasamling): one row per item, notes and "Ønskede data" by
/// item id, and the picker that resolves an item saved before lists named a datasamling
/// (Fhi.Metadata-d07al.1, acceptance A8, the RCL half).
/// </summary>
public class ListItemsPerDatasamlingTest : ExplorerTestContext
{
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Kreft = new("cccccccc-0000-0000-0000-000000000001");
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");
    private static readonly Guid Lungekreft = new("0c027ce6-2994-45bf-99ec-facad3d1703e");
    private static readonly Guid Livmorhals = new("4411873c-0367-4334-a7cf-8e763c8e3490");
    private static readonly Guid Barnekreft = new("7d1e0c55-3a2b-4f4e-9b8a-1f0e2d3c4b5a");

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static VariableListItem Item(Guid? datasamling, string? datasamlingName) => new()
    {
        ItemId = Guid.NewGuid(),
        VariableId = Variable,
        VariableName = "Operasjonsdato for primærtumor",
        VariableCode = "V_KREG.S_DATOOPRPRIMAR",
        KildeId = Kreft,
        KildeName = "Kreftregisteret",
        DatasamlingId = datasamling,
        DatasamlingName = datasamlingName,
    };

    private static VariableListItem Unresolved() => Item(null, null) with
    {
        DesiredDataFreeText = "C34",
        Notes = "Spør om 2012",
        CandidateDatasamlinger =
        [
            new DatasamlingCandidate { Id = Lungekreft, Name = "Lungekreft" },
            new DatasamlingCandidate { Id = Livmorhals, Name = "Livmorhals" },
            new DatasamlingCandidate { Id = Barnekreft, Name = "Barnekreft" },
        ],
    };

    private sealed class ItemClient(params VariableListItem[] all) : EmptyMuninExplorerClient
    {
        public List<VariableListItem> Items { get; } = [.. all];
        public List<string> Calls { get; } = [];
        public List<(Guid ItemId, string? Text)> NotesByItem { get; } = [];
        public List<(Guid ItemId, string? Text)> DesiredByItem { get; } = [];
        public int VariableRouteWrites { get; private set; }
        public bool FailAdd { get; init; }
        public Exception? AddRefusal { get; init; }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
            [
                new VariableList { Id = ListId, Name = "Kreft", VariableCount = Items.Count },
                .. OtherList is { } other ? [new VariableList { Id = other, Name = "Hjerte", VariableCount = 1 }] : Array.Empty<VariableList>(),
            ]);

        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            var read = new Page<VariableListItem>
            {
                Items = [.. Items.Where(i => pageSize == 1000 || OnPage(i))],
                TotalCount = Items.Count,
                PageNumber = 1,
                Size = pageSize,
                TotalPages = 1,
            };
            PageReads += pageSize == 1000 ? 0 : 1;
            if (pageSize == 1000)
            {
                OnCopyRead?.Invoke();
            }
            else if (FailPage)
            {
                throw new HttpRequestException("nede");
            }
            else if (HeldPage is { } held)
            {
                await held.Task;
            }

            return read;
        }

        public override async Task<bool> AddItemsToMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            Calls.Add($"add {string.Join(",", items.Select(i => i.DatasamlingId))}");
            await (HeldAdd?.Task ?? Task.CompletedTask);

            if (FailAdd)
            {
                throw new HttpRequestException("nede");
            }

            if (AddRefusal is not null)
            {
                throw AddRefusal;
            }

            // As the API: a pair already in the list is not added again.
            Items.AddRange(items.Where(i => !Items.Exists(held => VariableDatasamlingKey.Of(held) == i)).Select(i => Item(i.DatasamlingId, null)));
            return true;
        }

        public override async Task<bool> RemoveItemsFromMyListAsync(
            Guid id, IReadOnlyCollection<VariableDatasamlingKey> items, CancellationToken cancellationToken = default)
        {
            Calls.Add($"remove {string.Join(",", items.Select(i => i.DatasamlingId?.ToString() ?? "none"))}");
            await (HeldRemoval?.Task ?? Task.CompletedTask);
            if (RefuseRemoval)
            {
                return false;
            }

            Items.RemoveAll(i => items.Contains(VariableDatasamlingKey.Of(i)));
            return true;
        }

        public override Task<bool> RemoveVariablesFromMyListAsync(
            Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default)
        {
            Calls.Add("remove by variable");
            return Task.FromResult(true);
        }

        public override async Task<DesiredDataResult> SetMyListItemNotesAsync(
            Guid id, Guid itemId, string? text, CancellationToken cancellationToken = default)
        {
            Calls.Add("notes");
            NotesByItem.Add((itemId, text));
            OnNotes?.Invoke();
            await (HeldWords?.Task ?? Task.CompletedTask);
            Items.FindAll(i => i.ItemId == itemId && NotesAnswer.Outcome == DesiredDataOutcome.Saved).ForEach(i => Items[Items.IndexOf(i)] = i with { Notes = text });
            return NotesAnswer;
        }

        public override async Task<DesiredDataResult> SetMyListItemDesiredDataAsync(
            Guid id, Guid itemId, string? freeText, CancellationToken cancellationToken = default)
        {
            Calls.Add("desired");
            DesiredByItem.Add((itemId, freeText));
            if (GoneItem == itemId)
            {
                return Failure;
            }

            await (HeldWords?.Task ?? Task.CompletedTask);
            Items.FindAll(i => i.ItemId == itemId && TextAnswer.Outcome == DesiredDataOutcome.Saved).ForEach(i => Items[Items.IndexOf(i)] = i with { DesiredDataFreeText = freeText });
            return TextAnswer;
        }

        public List<(Guid ItemId, string? Text, string Codes)> CodesByItem { get; } = [];
        public DesiredDataResult CodesAnswer { get; init; } = new(DesiredDataOutcome.Saved);
        public Action? OnCodes { get; set; }
        public Action? OnNotes { get; set; }
        public Action? OnCopyRead { get; set; }
        public TaskCompletionSource? HeldPage { get; set; }
        public DesiredDataResult NotesAnswer { get; set; } = new(DesiredDataOutcome.Saved);
        public TaskCompletionSource? HeldWords { get; set; }
        public TaskCompletionSource? HeldAdd { get; init; }
        public Guid? OtherList { get; init; }
        public bool FailPage { get; set; }
        public Func<VariableListItem, bool> OnPage { get; set; } = _ => true;
        public int PageReads { get; private set; }
        public bool RefuseRemoval { get; init; }
        public DesiredDataResult TextAnswer { get; set; } = new(DesiredDataOutcome.Saved);

        /// <summary>An item taken out of the list in another window: the API answers «not found» for its text.</summary>
        public Guid? GoneItem { get; set; }
        public TaskCompletionSource? HeldRemoval { get; init; }

        public override async Task<DesiredDataResult> SetMyListItemDesiredCodesAsync(
            Guid id, Guid itemId, string? freeText, IReadOnlyList<DesiredCodeChoice> choices,
            CancellationToken cancellationToken = default)
        {
            Calls.Add("codes");
            CodesByItem.Add((itemId, freeText, string.Join(",", choices.Select(c => c.Code))));
            OnCodes?.Invoke();
            await (HeldWords?.Task ?? Task.CompletedTask);
            Items.FindAll(i => i.ItemId == itemId && CodesAnswer.Outcome == DesiredDataOutcome.Saved).ForEach(i =>
                Items[Items.IndexOf(i)] = i with { DesiredDataFreeText = freeText, DesiredDataCodes = [.. choices.Select(c => Code(c.Code))] });
            return CodesAnswer;
        }

        public List<Guid?> DetailsFrom { get; } = [];

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical, Guid? datasamlingId, CancellationToken cancellationToken = default)
        {
            DetailsFrom.Add(datasamlingId);
            return Task.FromResult<VariableDetail?>(new VariableDetail { Id = id, PreferredTerm = "Operasjonsdato for primærtumor", KodeverkLinks = [Icd10] });
        }

        // The call for a row that names no datasamling.
        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
            GetVariableAsync(id, includeHistorical, null, cancellationToken);

        public override Task<DesiredDataResult> SetMyListNotesAsync(
            Guid id, Guid variableId, string? text, CancellationToken cancellationToken = default)
        {
            VariableRouteWrites++;
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }

        public override Task<DesiredDataResult> SetMyListDesiredDataAsync(
            Guid id, Guid variableId, string? freeText, CancellationToken cancellationToken = default)
        {
            VariableRouteWrites++;
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }
    }

    private IRenderedComponent<VariableListView> RenderView(ItemClient client, bool pickerOn = false)
    {
        Services.AddSingleton(new CodePickerSwitch(pickerOn));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();

        return Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
    }

    private static IReadOnlyList<IElement> Rows(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("table.munin-explorer-data-list tbody tr.munin-explorer-data-list__item");

    private static string DatasamlingCell(IElement row) =>
        row.QuerySelector(".munin-explorer-dataitem-main__dataCollection .munin-explorer-dataitem-main__column__text")!.TextContent;

    // Found and pressed in one turn of the renderer: a render between the two would leave the element's handler behind.
    private static void InOneTurn(IRenderedComponent<VariableListView> cut, Action press) => cut.InvokeAsync(press).GetAwaiter().GetResult();

    private static void OpenRow(IRenderedComponent<VariableListView> cut, int row) =>
        InOneTurn(cut, () => Rows(cut)[row].QuerySelector("th[scope=row] button")!.Click(new MouseEventArgs { Detail = 1 }));

    private static IElement Picker(IRenderedComponent<VariableListView> cut) =>
        cut.Find("[id^='munin-explorer-list-panel-'][role=region] fieldset");

    private static void Tick(IRenderedComponent<VariableListView> cut, string name) =>
        InOneTurn(cut, () => Picker(cut).QuerySelectorAll("label.form-control")
            .Single(l => l.TextContent.Trim() == name)
            .QuerySelector("input[type=checkbox]")!
            .Change(true));

    private static IElement SaveChoice(IRenderedComponent<VariableListView> cut) =>
        Picker(cut).QuerySelector("button")!;

    private static void PressSaveChoice(IRenderedComponent<VariableListView> cut) => InOneTurn(cut, () => SaveChoice(cut).Click());

    [Fact]
    public void Render_WhenOneVariableIsInTheListFromTwoDatasamlinger_ThenEachItemIsARowOfItsOwn()
    {
        var cut = RenderView(new ItemClient(Item(Lungekreft, "Lungekreft"), Item(Livmorhals, "Livmorhals")));

        cut.WaitForAssertion(() => Assert.Equal(["Lungekreft", "Livmorhals"], Rows(cut).Select(DatasamlingCell)));
        Assert.Equal(2, cut.FindAll("th[scope=row] [id^='munin-explorer-list-name-']").Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    public void Remove_WhenOneOfTheTwoItemsIsRemoved_ThenOnlyItsPairIsSent()
    {
        var client = new ItemClient(Item(Lungekreft, "Lungekreft"), Item(Livmorhals, "Livmorhals"));
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));

        Rows(cut)[1].QuerySelector("[id^='munin-explorer-list-remove-']")!.Click();

        cut.WaitForAssertion(() => Assert.Equal([$"remove {Livmorhals}"], client.Calls));
        cut.WaitForAssertion(() => Assert.Equal(["Lungekreft"], Rows(cut).Select(DatasamlingCell)));
    }

    [Fact]
    public void DesiredData_WhenTheItemHasAnId_ThenItIsWrittenByItemAndNotByVariable()
    {
        // The variable's own route answers 409 once the variable is in the list twice.
        var lungekreft = Item(Lungekreft, "Lungekreft");
        var client = new ItemClient(lungekreft, Item(Livmorhals, "Livmorhals"));
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));

        Rows(cut)[0].QuerySelector("td.munin-explorer-dataitem-main__desiredData textarea")!.Change("C34.1");

        cut.WaitForAssertion(() => Assert.Equal([(lungekreft.ItemId!.Value, (string?)"C34.1")], client.DesiredByItem));
        Assert.Equal(0, client.VariableRouteWrites);
    }

    [Fact]
    public void Notes_WhenTheItemHasAnId_ThenTheyAreWrittenByItem()
    {
        var livmorhals = Item(Livmorhals, "Livmorhals");
        var client = new ItemClient(Item(Lungekreft, "Lungekreft"), livmorhals);
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));

        OpenRow(cut, 1);
        cut.WaitForElement("[role=tablist]");
        Assert.Equal([(Guid?)Livmorhals], client.DetailsFrom);
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Mine notater").Click();
        cut.Find("textarea[id^='munin-explorer-list-panel-notes-']").Change("Bare 2010");

        cut.WaitForAssertion(() => Assert.Equal([(livmorhals.ItemId!.Value, (string?)"Bare 2010")], client.NotesByItem));
        Assert.Equal(0, client.VariableRouteWrites);
    }

    [Fact]
    public void Unresolved_WhenTheListIsDrawn_ThenItsDatasamlingReadsNotChosenAndItsPanelOffersTheCandidates()
    {
        var cut = RenderView(new ItemClient(Unresolved()));
        cut.WaitForAssertion(() => Assert.Single(Rows(cut)));

        Assert.Equal("Datasamling ikke valgt", DatasamlingCell(Rows(cut)[0]));

        OpenRow(cut, 0);

        Assert.Equal("Velg datasamling", Picker(cut).QuerySelector("legend")!.TextContent);
        Assert.Equal(
            ["Lungekreft", "Livmorhals", "Barnekreft"],
            Picker(cut).QuerySelectorAll("label.form-control").Select(l => l.TextContent.Trim()));
        Assert.Equal(Picker(cut).GetAttribute("aria-describedby"), Picker(cut).QuerySelector("p.caption")!.Id);
    }

    [Fact]
    public void Unresolved_WhenTwoAreChosen_ThenTheyAreAddedTheNotesCopiedToBothAndOnlyThenTheOldItemRemoved()
    {
        var client = new ItemClient(Unresolved());
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Single(Rows(cut)));
        OpenRow(cut, 0);

        Tick(cut, "Lungekreft");
        Tick(cut, "Barnekreft");
        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal(
            [$"add {Lungekreft},{Barnekreft}", "desired", "notes", "desired", "notes", "remove none"],
            client.Calls));
        Assert.All(client.DesiredByItem, write => Assert.Equal("C34", write.Text));
        Assert.All(client.NotesByItem, write => Assert.Equal("Spør om 2012", write.Text));
        Assert.Equal(2, client.NotesByItem.Select(w => w.ItemId).Distinct().Count());
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));
    }

    [Fact]
    public void Unresolved_WhenItsDesiredDataWasEditedFirst_ThenTheEditIsWhatIsCopied()
    {
        // The words come from what the API holds at the choice, not from the page as first read.
        var client = new ItemClient(Unresolved());
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Single(Rows(cut)));

        Rows(cut)[0].QuerySelector("td.munin-explorer-dataitem-main__desiredData textarea")!.Change("C34.9");
        cut.WaitForAssertion(() => Assert.Single(client.DesiredByItem));
        OpenRow(cut, 0);
        Tick(cut, "Livmorhals");
        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal([$"desired", $"add {Livmorhals}", "desired", "notes", "remove none"], client.Calls));
        Assert.Equal("C34.9", client.DesiredByItem[^1].Text);
    }

    [Fact]
    public void Unresolved_WhenNoneIsChosen_ThenNothingIsSentAndTheReaderIsTold()
    {
        var client = new ItemClient(Unresolved());
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Single(Rows(cut)));
        OpenRow(cut, 0);

        PressSaveChoice(cut);

        Assert.Empty(client.Calls);
        Assert.Equal("Velg minst én datasamling.", Picker(cut).QuerySelector("[role=alert]")!.TextContent);
    }

    [Fact]
    public void Unresolved_WhenTheAddFails_ThenTheOldItemStaysWithItsWords()
    {
        // Nothing is removed until every copy landed, so a failure cannot lose the reader's notes.
        var client = new ItemClient(Unresolved()) { FailAdd = true };
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Single(Rows(cut)));
        OpenRow(cut, 0);

        Tick(cut, "Livmorhals");
        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal(
            "Kunne ikke lagre valget nå. Prøv igjen om litt.", Picker(cut).QuerySelector("[role=alert]")!.TextContent));
        Assert.Equal([$"add {Livmorhals}"], client.Calls);
        Assert.Equal("Datasamling ikke valgt", DatasamlingCell(Rows(cut)[0]));
    }

    [Fact]
    public void Unresolved_WhenMuninRefusesTheAddAtTheRowLimit_ThenThePickerSaysTheLimit()
    {
        var client = new ItemClient(Unresolved())
        {
            AddRefusal = new MuninExplorerListQuotaException(ListQuotaKind.Rows, 100_000, apiText: null)
        };
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Single(Rows(cut)));
        OpenRow(cut, 0);

        Tick(cut, "Livmorhals");
        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal(
            Texts.For("no").RowLimitReached(100_000), Picker(cut).QuerySelector("[role=alert]")!.TextContent));
        Assert.Equal("Datasamling ikke valgt", DatasamlingCell(Rows(cut)[0]));
    }

    private static DesiredCodeView Code(string code) =>
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = "code", Code = code, Name = $"navn på {code}" };

    // Livmorhals and Barnekreft chosen for the row at the top of the list.
    private IRenderedComponent<VariableListView> WithTwoChosen(ItemClient client, bool pickerOn = false)
    {
        var cut = RenderView(client, pickerOn);
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));
        OpenRow(cut, 0);
        Tick(cut, "Livmorhals");
        Tick(cut, "Barnekreft");
        if (pickerOn)
        {
            cut.WaitForElement("button[aria-controls$='-picker']");
        }

        return cut;
    }

    private const string Error = "Kunne ikke lagre valget nå. Prøv igjen om litt.";
    private const string NotCopied =
        "Ønskede data og notatene dine kunne ikke tas med til alle datasamlingene du valgte. Raden står som før, med tekst, koder og notater.";

    private const string TooLong =
        "Teksten eller notatene blir over 500 tegn sammen med det som står på en av datasamlingene fra før. Raden står som før. Kort ned en av tekstene og prøv igjen.";

    private static void AssertKept(IRenderedComponent<VariableListView> cut, ItemClient client, string said)
    {
        cut.WaitForAssertion(() => Assert.Equal(said, Picker(cut).QuerySelector("[role=alert]")!.TextContent));
        Assert.DoesNotContain("remove none", client.Calls);
        Assert.Equal("Datasamling ikke valgt", DatasamlingCell(Rows(cut)[0]));
    }

    [Theory]
    [InlineData("C34", "Spør om 2012")]
    [InlineData(null, null)]
    public void Unresolved_WhenItHasChosenCodes_ThenEveryNewItemGetsThemBeforeTheOldOneIsRemoved(string? freeText, string? notes)
    {
        var client = new ItemClient(Unresolved() with
        {
            DesiredDataFreeText = freeText,
            Notes = notes,
            DesiredDataCodes = [Code("C50"), Code("C61")],
        });
        var cut = WithTwoChosen(client);

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        Assert.All(client.CodesByItem, write => Assert.Equal((freeText, "C50,C61"), (write.Text, write.Codes)));
        Assert.Equal(2, client.CodesByItem.Select(write => write.ItemId).Distinct().Count());
        Assert.Equal(notes is null ? 0 : 2, client.NotesByItem.Count);
    }

    // The datasamlinger offered include those the variable is in the list from already.
    [Theory]
    [InlineData(null, null, "egen tekst", "eget notat")]
    [InlineData("C34", "Spør om 2012", "egen tekst, C34", "eget notat\nSpør om 2012")]
    public void Unresolved_WhenAChosenDatasamlingIsInTheListAlready_ThenItKeepsItsOwnCodesAndWords(
        string? freeText, string? notes, string text, string note)
    {
        var own = Item(Livmorhals, "Livmorhals") with
        {
            DesiredDataFreeText = "egen tekst",
            Notes = "eget notat",
            DesiredDataCodes = [Code("C53"), Code("C50")],
        };
        var client = new ItemClient(
            Unresolved() with { DesiredDataFreeText = freeText, Notes = notes, DesiredDataCodes = [Code("C50"), Code("C61")] }, own);
        var cut = WithTwoChosen(client);

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        var kept = client.Items.Single(i => i.DatasamlingId == Livmorhals);
        Assert.Equal((text, note), (kept.DesiredDataFreeText, kept.Notes));
        Assert.Equal(["C53", "C50", "C61"], kept.DesiredDataCodes.Select(c => c.Code));
    }

    [Fact]
    public void Unresolved_WhenTheRowHasNoCodesAndTheDatasamlingHasText_ThenBothTextsStand()
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals") with { DesiredDataFreeText = "egen tekst" });
        var cut = WithTwoChosen(client);

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        Assert.Equal(["egen tekst, C34", "C34"], client.DesiredByItem.Select(write => write.Text));
    }

    // «C34» is not said by «C341», and the row it stands on goes.
    [Theory]
    [InlineData("C341, C342", "C341, C342, C34")]
    [InlineData("C341, C34", "C341, C34")]
    [InlineData("C34", "C34")]
    public void Unresolved_WhenTheDatasamlingsTextHoldsTheRowsAsAPart_ThenItIsLeftOutOnlyWhenItStandsThereByItself(string own, string kept)
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals") with { DesiredDataFreeText = own });
        var cut = WithTwoChosen(client);

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        Assert.Equal(kept, client.Items.Single(i => i.DatasamlingId == Livmorhals).DesiredDataFreeText);
    }

    // The first datasamling has got its copy when the second is refused, and must not get the words twice.
    [Fact]
    public void Unresolved_WhenACopyStoppedHalfWay_ThenTheNextTryCompletesItWithoutRepeating()
    {
        var client = new ItemClient(Unresolved() with { DesiredDataCodes = [Code("C50")] });
        client.OnCodes = () =>
        {
            if (client.CodesByItem.Count == 2)
            {
                throw new HttpRequestException("nede");
            }
        };
        var cut = WithTwoChosen(client);
        PressSaveChoice(cut);
        AssertKept(cut, client, Error);

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        Assert.Equal(2, client.Items.Count);
        Assert.All(client.Items, i => Assert.Equal(
            ("C34", "Spør om 2012", "C50"), (i.DesiredDataFreeText, i.Notes, string.Join(",", i.DesiredDataCodes.Select(c => c.Code)))));
    }

    // Told to take a code out, the reader must have a picker on the row with that code in it.
    public static TheoryData<bool, DesiredDataResult, string> Refusals => new()
    {
        { true, new(DesiredDataOutcome.NotFound), Error },
        { true, new(DesiredDataOutcome.ListUnavailable), "Kodelisten kan ikke leses nå, så valgene er ikke lagret. Prøv igjen om litt." },
        { true, new(DesiredDataOutcome.Refused, InvalidIndex: 2), "C61 navn på C61 finnes ikke i kodelisten. Fjern det og lagre igjen." },
        { true, new(DesiredDataOutcome.Refused, InvalidIndex: 0), NotCopied },
        { true, new(DesiredDataOutcome.Refused, InvalidIndex: 3), NotCopied },
        { true, new(DesiredDataOutcome.Refused, MaxSelections: 1), "Høyst 1 valg per variabel." },
        { true, new(DesiredDataOutcome.Refused, MaxSelections: 2), NotCopied },
        { true, new(DesiredDataOutcome.Refused, MaxLength: 500), TooLong },
        { false, new(DesiredDataOutcome.Refused, InvalidIndex: 2), NotCopied },
        { false, new(DesiredDataOutcome.Refused, MaxSelections: 1), NotCopied },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Unresolved_WhenItsCodesCannotBeCopied_ThenTheOldItemStaysAndTheReaderIsToldWhatHolds(
        bool pickerOn, DesiredDataResult answer, string said)
    {
        var client = new ItemClient(
            Unresolved() with { DesiredDataCodes = [Code("C50"), Code("C61")] },
            Item(Livmorhals, "Livmorhals") with { DesiredDataCodes = [Code("C53")] })
        { CodesAnswer = answer };
        var cut = WithTwoChosen(client, pickerOn);

        PressSaveChoice(cut);

        AssertKept(cut, client, said);
    }

    // The API refuses every code there, also one that is in the code list.
    [Fact]
    public void Unresolved_WhenTheVariablesVersionsHaveEndedAndACodeIsRefused_ThenTheReaderIsNotToldToTakeItOut()
    {
        var client = new ItemClient(Unresolved() with { VersionStatus = "historical", DesiredDataCodes = [Code("C50")] })
        {
            CodesAnswer = new(DesiredDataOutcome.Refused, InvalidIndex: 0),
        };
        var cut = WithTwoChosen(client, pickerOn: true);

        PressSaveChoice(cut);

        AssertKept(cut, client, NotCopied);
    }

    [Fact]
    public void Unresolved_WhenItsTextIsRefused_ThenTheOldItemStaysAndTheReaderIsTold()
    {
        var client = new ItemClient(Unresolved()) { TextAnswer = new(DesiredDataOutcome.Refused, MaxLength: 500) };
        var cut = WithTwoChosen(client);

        PressSaveChoice(cut);

        AssertKept(cut, client, TooLong);
    }

    public static TheoryData<DesiredDataResult, string> NoteRefusals => new()
    {
        { new(DesiredDataOutcome.Refused, MaxLength: 500), TooLong },
        { new(DesiredDataOutcome.Refused), NotCopied },
        { new(DesiredDataOutcome.NotFound), Error },
    };

    // The notes are written last, after the codes and the text have landed.
    [Theory]
    [MemberData(nameof(NoteRefusals))]
    public void Unresolved_WhenItsNotesAreNotSaved_ThenTheOldItemStaysAndTheReaderIsTold(DesiredDataResult answer, string said)
    {
        var client = new ItemClient(Unresolved()) { NotesAnswer = answer };
        var cut = WithTwoChosen(client);

        PressSaveChoice(cut);

        AssertKept(cut, client, said);
    }

    [Fact]
    public void Unresolved_WhenTheOldItemCannotBeRemoved_ThenTheReaderIsTold()
    {
        var client = new ItemClient(Unresolved()) { RefuseRemoval = true };
        var cut = WithTwoChosen(client);

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal(Error, Picker(cut).QuerySelector("[role=alert]")!.TextContent));
        Assert.Contains("remove none", client.Calls);
    }

    private static CodeSave SaveOf(Guid? datasamling, Guid? list = null) => new(list ?? ListId, new VariableDatasamlingKey(Variable, datasamling), "");

    // The same variable can stand in several lists, each with codes of its own.
    [Fact]
    public void Unresolved_WhenCodesAreSavedInAnotherList_ThenTheChoiceNeitherWaitsNorStops()
    {
        var otherList = Guid.NewGuid();
        var client = new ItemClient(Unresolved() with { DesiredDataCodes = [Code("C50")] });
        var cut = WithTwoChosen(client);
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        saves.Begin(SaveOf(null, otherList));
        client.OnCodes = () => saves.Begin(SaveOf(Livmorhals, otherList));

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));
    }

    // The copy reads and replaces what the API holds, so codes on their way there would be lost, or land over the copy.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unresolved_WhenCodesAreBeingSavedOnOneOfTheVariablesRows_ThenTheChoiceWaitsForThem(bool onTheChosen)
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals"));
        var cut = WithTwoChosen(client);
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        var save = SaveOf(onTheChosen ? Livmorhals : null);
        await cut.InvokeAsync(() => saves.Begin(save));
        cut.Render();

        Assert.Equal("true", SaveChoice(cut).GetAttribute("aria-disabled"));
        PressSaveChoice(cut);
        Assert.Empty(client.Calls);

        await cut.InvokeAsync(() => saves.Stored(save, [Code("C50")]));
        cut.WaitForAssertion(() => Assert.False(SaveChoice(cut).HasAttribute("aria-disabled")));
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
    }

    // Said by the count of saves begun and not by one still out: that one can be answered, also with another list shown.
    [Theory]
    [InlineData(1, false, "Spør om 2012")]
    [InlineData(2, true, "Spør om 2012")]
    [InlineData(1, false, null)]
    public void Unresolved_WhenCodesAreSavedDuringTheCopy_ThenTheCopyStopsAndTheOldItemStays(int duringWrite, bool onTheChosen, string? notes)
    {
        var client = new ItemClient(Unresolved() with { DesiredDataCodes = [Code("C50")], Notes = notes });
        var cut = WithTwoChosen(client);
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        client.OnCodes = () =>
        {
            if (client.CodesByItem.Count == duringWrite)
            {
                var save = SaveOf(onTheChosen ? Livmorhals : null);
                saves.Begin(save);
                saves.Stored(save, [Code("C61")]);
            }
        };

        PressSaveChoice(cut);

        AssertKept(cut, client, WrittenOver);
        Assert.Equal(duringWrite, client.CodesByItem.Count);
    }

    // What may be gone is gone whatever is saved after it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Unresolved_WhenWordsAreSavedAfterAWarningOfWordsWrittenOver_ThenTheRowStillSaysIt(bool open)
    {
        var client = new ItemClient(Unresolved() with { DesiredDataCodes = [Code("C50")] }, Item(Lungekreft, "Lungekreft")) { HeldAdd = Gate() };
        var cut = WithTwoChosen(client);
        var state = Services.GetRequiredService<VariableListState>();
        client.OnCodes = () =>
        {
            var save = SaveOf(null);
            state.CodeSaves.Begin(save);
            state.CodeSaves.Stored(save, [Code("C61")]);
        };
        PressSaveChoice(cut);
        if (!open)
        {
            OpenRow(cut, 0);
        }

        client.HeldAdd!.SetResult();
        cut.WaitForState(() => state.RowWrites.Replacing is null);
        cut.WaitForAssertion(() => Assert.DoesNotContain(true, Locked(cut)));

        InOneTurn(cut, () => Rows(cut)[1].QuerySelector("textarea")!.Change("kort"));
        cut.WaitForAssertion(() => Assert.Contains(client.Items, item => item.DesiredDataFreeText == "kort"));
        if (!open)
        {
            OpenRow(cut, 0);
        }

        cut.WaitForAssertion(() => Assert.Equal(WrittenOver, Said(cut)));
    }

    // A row with nothing to copy is removed without a write, and must not take codes saved meanwhile with it.
    [Fact]
    public void Unresolved_WhenCodesAreSavedWhileARowWithNothingIsRead_ThenTheOldItemStays()
    {
        var client = new ItemClient(Unresolved() with { DesiredDataFreeText = null, Notes = null });
        var cut = WithTwoChosen(client);
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        client.OnCopyRead = () => saves.Begin(SaveOf(null));

        PressSaveChoice(cut);

        AssertKept(cut, client, Error);
    }

    // It told the reader to take the code out, which the save asked for next does.
    [Fact]
    public void Unresolved_WhenTheReaderSavesCodesAfterARefusal_ThenTheRefusalIsNotSaidAnyMore()
    {
        var client = new ItemClient(Unresolved() with { DesiredDataCodes = [Code("C50")] })
        {
            CodesAnswer = new(DesiredDataOutcome.Refused, InvalidIndex: 0),
        };
        var cut = WithTwoChosen(client, pickerOn: true);
        PressSaveChoice(cut);
        AssertKept(cut, client, "C50 navn på C50 finnes ikke i kodelisten. Fjern det og lagre igjen.");
        cut.WaitForAssertion(() => Assert.False(SaveChoice(cut).HasAttribute("aria-disabled")));

        cut.Find("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 });
        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button"), b => b.TextContent.Trim() == "Lagre"));
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Lagre").Click();

        cut.WaitForAssertion(() => Assert.Equal("", Picker(cut).QuerySelector("[role=alert]")!.TextContent));
    }

    // A picker opened on it now would start from the codes before the copy, and store them over it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unresolved_WhenTheRowIsBeingReplaced_ThenNoPickerOpensOnTheVariablesOtherRowsButOnOthers(bool sameVariable)
    {
        var other = Item(Livmorhals, "Livmorhals") with { VariableId = sameVariable ? Variable : Guid.NewGuid() };
        var client = new ItemClient(Unresolved(), other) { HeldRemoval = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var cut = WithTwoChosen(client, pickerOn: true);
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));

        OpenRow(cut, 1);

        cut.WaitForAssertion(() => Assert.Equal(
            sameVariable ? "true" : null, cut.Find("button[aria-controls$='-picker']").GetAttribute("aria-disabled")));
        client.HeldRemoval!.SetResult();
    }

    // The ticks are the open row's own by then.
    [Fact]
    public void Unresolved_WhenAnotherRowIsOpenAsItSucceeds_ThenThatRowKeepsItsTicks()
    {
        var other = Unresolved() with { VariableId = Guid.NewGuid(), VariableName = "Annen variabel" };
        var client = new ItemClient(Unresolved(), other);
        var cut = WithTwoChosen(client);
        client.OnCopyRead = () =>
        {
            client.OnCopyRead = null;
            OpenRow(cut, 1);
            Tick(cut, "Lungekreft");
        };

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Contains("remove none", client.Calls));
        cut.WaitForAssertion(() => Assert.False(SaveChoice(cut).HasAttribute("aria-disabled")));
        Assert.Single(Picker(cut).QuerySelectorAll("input[checked]"));
    }

    // ------------------------------------------------------- words the API does not have (Fhi.Metadata-l9l2n.250)

    private const string Unsaved =
        "Ønskede data eller notater er ikke lagret, på denne raden eller på en datasamling du valgte. Raden står som før. Kort ned teksten hvis den er for lang, og prøv igjen.";

    private const string WrittenOver =
        "Valget er ikke lagret. Noe du lagret på en av variabelens rader i mellomtiden, kan være erstattet. Se over radene og prøv igjen.";

    private const string Busy = "Et annet valg lagres nå. Vent litt før du lagrer dette.";

    private static readonly DesiredDataResult Stored = new(DesiredDataOutcome.Saved);
    private static readonly DesiredDataResult Failure = new(DesiredDataOutcome.NotFound);
    private static readonly DesiredDataResult OverTheLimit = new(DesiredDataOutcome.Refused, MaxLength: 500);

    private static TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    // The field in the opened row, on the tab shown.
    private static IElement Field(IRenderedComponent<VariableListView> cut) =>
        cut.Find("[id^='munin-explorer-list-panel-'][role=region] textarea");

    private static void ShowTab(IRenderedComponent<VariableListView> cut, string name) =>
        cut.FindAll("[id^='munin-explorer-list-panel-'][role=region] [role=tab]").Single(t => t.TextContent.Trim().StartsWith(name, StringComparison.Ordinal)).Click();

    private static void Write(IRenderedComponent<VariableListView> cut, string text, bool notes)
    {
        if (notes)
        {
            ShowTab(cut, "Mine notater");
        }

        Field(cut).Change(text);
        if (notes)
        {
            ShowTab(cut, "Data");
        }
    }

    private static string? Said(IRenderedComponent<VariableListView> cut) => Picker(cut).QuerySelector("[role=alert]")!.TextContent;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unresolved_WhenItsWordsWereRefused_ThenNothingIsAddedAndTheReaderIsTold(bool notes)
    {
        var client = new ItemClient(Unresolved()) { TextAnswer = OverTheLimit, NotesAnswer = OverTheLimit };
        var cut = WithTwoChosen(client);
        Write(cut, "for lang", notes);
        client.Calls.Clear();

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal(Unsaved, Said(cut)));
        Assert.Empty(client.Calls);
    }

    // The field saves only a text that has changed, so pressing again is the reader's one way to send the same words.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unresolved_WhenSavingItsWordsFailedAndNowSucceeds_ThenTheyAreSentAgainAndFollow(bool notes)
    {
        var client = new ItemClient(Unresolved()) { TextAnswer = Failure, NotesAnswer = Failure };
        var cut = WithTwoChosen(client);
        Write(cut, "nytt", notes);
        client.TextAnswer = client.NotesAnswer = Stored;

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        cut.WaitForAssertion(() => Assert.Equal(["nytt", "nytt"], client.Items.Select(i => notes ? i.Notes : i.DesiredDataFreeText)));
    }

    // Leaving the field to press the button sends the text, which is then on its way.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Unresolved_WhenItsWordsAreOnTheirWay_ThenTheChoiceWaitsForTheAnswer(bool notes, bool stored)
    {
        var client = new ItemClient(Unresolved()) { HeldWords = Gate() };
        var cut = WithTwoChosen(client);
        Write(cut, "nytt", notes);
        client.Calls.Clear();
        var held = client.HeldWords;

        PressSaveChoice(cut);

        Assert.Empty(client.Calls);
        Assert.Equal("true", SaveChoice(cut).GetAttribute("aria-disabled"));
        client.HeldWords = null;
        if (!stored)
        {
            client.TextAnswer = client.NotesAnswer = OverTheLimit;
        }

        held.SetResult();
        if (stored)
        {
            cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
            cut.WaitForAssertion(() => Assert.Equal(["nytt", "nytt"], client.Items.Select(i => notes ? i.Notes : i.DesiredDataFreeText)));
        }
        else
        {
            cut.WaitForAssertion(() => Assert.Equal(Unsaved, Said(cut)));
            Assert.Empty(client.Calls);
        }
    }

    // A chosen datasamling's own row is written over with what the copy read.
    [Fact]
    public void Unresolved_WhenAChosenDatasamlingsOwnTextWasRefused_ThenNothingIsAddedAndTheReaderIsTold()
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals")) { TextAnswer = OverTheLimit };
        var cut = WithTwoChosen(client);
        Rows(cut)[1].QuerySelector("textarea")!.Change("for lang");
        client.Calls.Clear();

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal(Unsaved, Said(cut)));
        Assert.Empty(client.Calls);
    }

    [Fact]
    public void Unresolved_WhenADatasamlingThatIsNotChosenHasAnUnsavedText_ThenTheChoiceGoesOn()
    {
        var client = new ItemClient(Unresolved(), Item(Lungekreft, "Lungekreft")) { TextAnswer = OverTheLimit };
        var cut = WithTwoChosen(client);
        Rows(cut)[1].QuerySelector("textarea")!.Change("for lang");
        client.TextAnswer = Stored;

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Contains("remove none", client.Calls));
    }

    // Written after the copy has read the rows: it would go with the old row, or be written over on a chosen one.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Unresolved_WhenWordsAreWrittenAfterTheCopyHasRead_ThenTheOldItemStays(int row)
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals"));
        var cut = WithTwoChosen(client);
        client.OnCopyRead = () => Rows(cut)[row].QuerySelector("textarea")!.Change("underveis");

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal(Error, Said(cut)));
        Assert.DoesNotContain("remove none", client.Calls);
        Assert.Equal("underveis", client.Items[row].DesiredDataFreeText);
    }

    // The page read again leaves the unsaved text in its field, so the choice saves it first, whether its save had failed or was still out.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Unresolved_WhenThePageIsReadAfterAnUnsavedText_ThenTheTextIsSentAgainAndTheChoiceGoesOn(bool answeredBeforeTheRead)
    {
        var held = answeredBeforeTheRead ? null : Gate();
        var client = new ItemClient(Unresolved()) { TextAnswer = Failure, HeldWords = held };
        var old = client.Items[0].ItemId!.Value;
        var cut = WithTwoChosen(client);
        Field(cut).Change("nytt");
        if (answeredBeforeTheRead)
        {
            Assert.Equal("nytt", Field(cut).GetAttribute("value"));
        }

        var extra = new VariableDatasamlingKey(Guid.NewGuid(), Lungekreft);
        await cut.InvokeAsync(() => Services.GetRequiredService<VariableListState>().AddItemsAsync(ListId, [extra]));
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));
        Assert.Equal("nytt", Field(cut).GetAttribute("value"));
        client.HeldWords = null;
        held?.SetResult();
        await Services.GetRequiredService<VariableListState>().RowWrites.AnsweredAsync(ListId, Variable);
        await cut.InvokeAsync(() => { });
        client.TextAnswer = Stored;
        client.DesiredByItem.Clear();

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        Assert.Equal("nytt", Assert.Single(client.DesiredByItem, w => w.ItemId == old).Text);
        Assert.All(client.DesiredByItem, w => Assert.Equal("nytt", w.Text));
    }

    // Its text went with it, so there is nothing left to save or to shorten.
    [Fact]
    public async Task Unresolved_WhenAChosenRowWithARefusedTextHasLeftTheList_ThenTheChoiceGoesOn()
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals")) { TextAnswer = OverTheLimit };
        var cut = WithTwoChosen(client);
        Rows(cut)[1].QuerySelector("textarea")!.Change("for lang");
        client.TextAnswer = Stored;
        await cut.InvokeAsync(() => Services.GetRequiredService<VariableListState>()
            .RemoveItemsAsync(ListId, [new VariableDatasamlingKey(Variable, Livmorhals)]));
        cut.WaitForAssertion(() => Assert.Single(Rows(cut)));

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
    }

    // Only the API can tell that the row is gone. Kept as unsaved, its text would refuse every choice from then on.
    [Fact]
    public async Task Unresolved_WhenAChosenRowWithARefusedTextWasRemovedInAnotherWindow_ThenTheChoiceGoesOn()
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals")) { TextAnswer = OverTheLimit };
        var cut = WithTwoChosen(client);
        Rows(cut)[1].QuerySelector("textarea")!.Change("for lang");
        client.TextAnswer = Stored;
        client.GoneItem = client.Items.Single(i => i.DatasamlingId == Livmorhals).ItemId;
        client.Items.RemoveAll(i => i.DatasamlingId == Livmorhals);
        await RereadAsync(cut, Services.GetRequiredService<VariableListState>());
        cut.WaitForAssertion(() => Assert.DoesNotContain(Rows(cut), r => DatasamlingCell(r) == "Livmorhals"));
        client.DesiredByItem.Clear();

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        Assert.Single(client.DesiredByItem, w => w.ItemId == client.GoneItem);
    }

    // The first save carries the second text, and is the one that is waited for.
    [Fact]
    public void Unresolved_WhenANoteIsChangedTwiceWhileTheFirstIsOut_ThenTheChoiceWaitsForTheLastAndGoesOn()
    {
        var client = new ItemClient(Unresolved()) { HeldWords = Gate() };
        var held = client.HeldWords;
        var cut = WithTwoChosen(client);
        ShowTab(cut, "Mine notater");
        Field(cut).Change("første");
        Field(cut).Change("andre");
        ShowTab(cut, "Data");
        client.HeldWords = null;

        PressSaveChoice(cut);
        held.SetResult();

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        cut.WaitForAssertion(() => Assert.Equal(["andre", "andre"], client.Items.Select(i => i.Notes)));
    }

    // The view knows only what is unsaved in the list it shows, so the choice cannot be sure of the words any more.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unresolved_WhenTheReaderChangesListWhileTheWordsAreWaitedFor_ThenNothingIsAddedAndTheRowSaysSoLater(bool backInTime)
    {
        var other = Guid.NewGuid();
        var client = new ItemClient(Unresolved()) { NotesAnswer = Failure, TextAnswer = OverTheLimit, OtherList = other };
        var cut = WithTwoChosen(client);

        // Sent once more after the wait, it would be written to the list shown by then.
        Write(cut, "notat", notes: true);
        var held = client.HeldWords = Gate();
        Field(cut).Change("for lang");
        client.Calls.Clear();
        PressSaveChoice(cut);

        ShowList(cut, other);
        if (backInTime)
        {
            ShowList(cut, ListId);
        }

        held.SetResult();
        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);

        Assert.Empty(client.Calls);
        if (!backInTime)
        {
            ShowList(cut, ListId);
        }

        OpenRow(cut, 0);
        cut.WaitForAssertion(() => Assert.Equal(Error, Said(cut)));
    }

    // The row that was written shows what it got, and a picker opened on it before that would store the codes it had.
    [Fact]
    public void Unresolved_WhenTheCopyStopsHalfWay_ThenThePageIsReadAgainBeforeAPickerOpens()
    {
        var client = new ItemClient(Unresolved() with { DesiredDataCodes = [Code("C50")] }) { RefuseRemoval = true, HeldRemoval = Gate() };
        var cut = WithTwoChosen(client, pickerOn: true);
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        client.HeldPage = Gate();

        client.HeldRemoval!.SetResult();

        cut.WaitForAssertion(() => Assert.Equal(Error, Said(cut)));
        Assert.Equal("true", SaveChoice(cut).GetAttribute("aria-disabled"));
        OpenRow(cut, 1);
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("button[aria-controls$='-picker']").GetAttribute("aria-disabled")));
        client.HeldPage.SetResult();
        cut.WaitForAssertion(() => Assert.Null(cut.Find("button[aria-controls$='-picker']").GetAttribute("aria-disabled")));
        Assert.Contains("C50", cut.Find("[id^='munin-explorer-list-panel-'][role=region]").TextContent);
        Assert.Equal("C34", Rows(cut)[1].QuerySelector("textarea")!.GetAttribute("value"));
    }

    // The rows go with a page that cannot be read, the open one and its message too.
    [Fact]
    public async Task Unresolved_WhenThePageCannotBeReadAfterACopyThatStopped_ThenTheRowSaysWhyWhenItIsBack()
    {
        var client = new ItemClient(Unresolved()) { RefuseRemoval = true, HeldRemoval = Gate() };
        var cut = WithTwoChosen(client);
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        client.FailPage = true;
        client.HeldRemoval!.SetResult();
        cut.WaitForAssertion(() => Assert.Empty(Rows(cut)));
        var state = Services.GetRequiredService<VariableListState>();
        cut.WaitForState(() => state.RowWrites.Replacing is null);

        client.FailPage = false;
        await cut.InvokeAsync(() => state.AddItemsAsync(ListId, [new VariableDatasamlingKey(Guid.NewGuid(), Lungekreft)]));
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));
        OpenRow(cut, 0);

        cut.WaitForAssertion(() => Assert.Equal(Error, Said(cut)));
    }

    // The view that asked is gone, and the one in its place read the rows before the copy wrote to them.
    [Fact]
    public async Task Unresolved_WhenTheCopyStopsHalfWayInAViewThatIsGone_ThenTheNewOneReadsThePageAgain()
    {
        var client = new ItemClient(Unresolved() with { DesiredDataCodes = [Code("C50")] }) { HeldAdd = Gate(), RefuseRemoval = true };
        var first = WithTwoChosen(client, pickerOn: true);
        PressSaveChoice(first);
        await first.InvokeAsync(first.Instance.Dispose);
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.Single(Rows(cut)));

        client.HeldAdd!.SetResult();

        cut.WaitForAssertion(() => Assert.Equal(3, Rows(cut).Count));
        OpenRow(cut, 1);
        cut.WaitForAssertion(() => Assert.Contains("C50", cut.Find("[id^='munin-explorer-list-panel-'][role=region]").TextContent));
    }

    // On the row that is looked at last, so that no later row's look sees the change.
    [Fact]
    public void Unresolved_WhenTheReaderChangesListWhileAFailedTextIsSentAgain_ThenNothingIsAdded()
    {
        var other = Guid.NewGuid();
        var client = new ItemClient(Unresolved(), Item(Barnekreft, "Barnekreft")) { TextAnswer = Failure, OtherList = other };
        var cut = WithTwoChosen(client);
        Rows(cut)[1].QuerySelector("textarea")!.Change("nytt");
        var held = client.HeldWords = Gate();
        client.Calls.Clear();
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal(["desired"], client.Calls));

        ShowList(cut, other);
        held.SetResult();

        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);
        Assert.Equal(["desired"], client.Calls);
    }

    // A change can be on its way from a field that has just been locked, and the copy's note was read before it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unresolved_WhenANoteIsSavedOnAChosenRowWhileItsCodesOrTextAreCopied_ThenItIsNotWrittenOver(bool codes)
    {
        var chosen = Item(Livmorhals, "Livmorhals") with { Notes = "Egen" };
        var client = new ItemClient(Unresolved() with { DesiredDataCodes = codes ? [Code("C50")] : [] }, chosen);
        var cut = WithTwoChosen(client);
        var held = client.HeldWords = Gate();
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal(codes ? "codes" : "desired", client.Calls[^1]));

        client.HeldWords = null;
        OpenRow(cut, 1);
        cut.WaitForElement("[role=tablist]");
        Write(cut, "Ny", notes: true);
        cut.WaitForAssertion(() => Assert.Equal([(chosen.ItemId!.Value, (string?)"Ny")], client.NotesByItem));
        held.SetResult();

        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);
        Assert.Equal([(chosen.ItemId!.Value, (string?)"Ny")], client.NotesByItem);
        Assert.DoesNotContain("remove none", client.Calls);
        OpenRow(cut, 0);
        cut.WaitForAssertion(() => Assert.Equal(WrittenOver, Said(cut)));
    }

    // ------------------------------------------- after the choice, and in other rows and views (Fhi.Metadata-l9l2n.252)

    private static bool[] Locked(IRenderedComponent<VariableListView> cut) =>
        [.. Rows(cut).Select(row => row.QuerySelector("textarea")!.HasAttribute("readonly"))];

    // Replaced, with the page read after the add on screen and the one after the removal held.
    private static TaskCompletionSource Replaced(IRenderedComponent<VariableListView> cut, ItemClient client)
    {
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        var read = client.HeldPage = Gate();
        client.HeldRemoval!.SetResult();
        return read;
    }

    // Until then the new rows can show what they held before the copy, and a text written there replaces the copied one.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Unresolved_WhenTheOldRowIsRemoved_ThenTheFieldsAreLockedUntilThePageIsRead(bool failed)
    {
        var client = new ItemClient(Unresolved()) { HeldRemoval = Gate() };
        var cut = WithTwoChosen(client);
        var read = Replaced(cut, client);
        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);

        Assert.DoesNotContain(false, Locked(cut));

        if (failed)
        {
            read.SetException(new HttpRequestException("nede"));
            cut.WaitForAssertion(() => Assert.Empty(Rows(cut)));
            client.HeldPage = null;
            Services.GetRequiredService<VariableListState>().ToggleKildeFilter(Kreft);
        }
        else
        {
            read.SetResult();
        }

        cut.WaitForAssertion(() => Assert.Equal([false, false], Locked(cut)));
    }

    [Fact]
    public async Task Unresolved_WhenANewerPageReadOvertakesTheOneAfterTheRemoval_ThenTheFieldsAreLockedUntilThatOneLands()
    {
        var client = new ItemClient(Unresolved()) { HeldRemoval = Gate() };
        var cut = WithTwoChosen(client);
        var overtaken = Replaced(cut, client);
        var newer = client.HeldPage = Gate();
        await cut.InvokeAsync(() => Services.GetRequiredService<VariableListState>().ToggleKildeFilter(Kreft));

        overtaken.SetResult();
        await cut.InvokeAsync(() => { });
        await Task.Yield();
        InOneTurn(cut, () => { });

        Assert.DoesNotContain(false, Locked(cut));
        newer.SetResult();
        cut.WaitForAssertion(() => Assert.Equal([false, false], Locked(cut)));
    }

    // That answer was read before the copy, whether the choice then succeeds or stops at the removal.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Unresolved_WhenTheReadAfterTheAddLandsAfterTheRemoval_ThenTheFieldsAreLockedUntilTheNextOneLands(bool stops)
    {
        var client = new ItemClient(Unresolved()) { HeldAdd = Gate(), HeldRemoval = Gate(), RefuseRemoval = stops };
        var cut = WithTwoChosen(client);
        PressSaveChoice(cut);
        var early = client.HeldPage = Gate();
        client.HeldAdd!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        var reads = client.PageReads;
        var after = client.HeldPage = Gate();
        client.HeldRemoval!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(reads + 1, client.PageReads));
        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);

        early.SetResult();

        cut.WaitForAssertion(() => Assert.True(Rows(cut).Count > 1));
        InOneTurn(cut, () => { });
        Assert.DoesNotContain(false, Locked(cut));
        after.SetResult();
        cut.WaitForAssertion(() => Assert.DoesNotContain(true, Locked(cut)));
    }

    // The read after the add answers last, with the rows as they were before the copy. Its gate goes on in the same turn.
    [Fact]
    public async Task Unresolved_WhenTheReadAfterTheAddLandsLast_ThenTheRowsKeepWhatWasCopied()
    {
        var client = new ItemClient(Unresolved()) { HeldAdd = Gate(), HeldRemoval = Gate() };
        var cut = WithTwoChosen(client);
        string[] Shown() => [.. Rows(cut).Select(row => row.QuerySelector("textarea")!.GetAttribute("value")!)];
        PressSaveChoice(cut);
        var early = client.HeldPage = new TaskCompletionSource();
        client.HeldAdd!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        client.HeldPage = null;
        client.HeldRemoval!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(["C34", "C34"], Shown()));

        await cut.InvokeAsync(early.SetResult);

        Assert.Equal(["C34", "C34"], Shown());
        Assert.Equal([false, false], Locked(cut));
    }

    // A choice in a second view on the page must not open what the first is still reading.
    [Fact]
    public void Unresolved_WhenAnotherVariablesRowIsReplacedBeforeThePageIsRead_ThenBothStayLocked()
    {
        var other = Guid.NewGuid();
        var client = new ItemClient(Unresolved(), Item(Lungekreft, "Lungekreft") with { VariableId = other }) { HeldRemoval = Gate() };
        var cut = WithTwoChosen(client);
        var read = Replaced(cut, client);
        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);

        InOneTurn(cut, () => writes.BeginReplacing(ListId, other));
        Assert.DoesNotContain(false, Locked(cut));
        InOneTurn(cut, () => writes.EndReplacing(wrote: true, removed: true));
        Assert.DoesNotContain(false, Locked(cut));

        read.SetResult();
        cut.WaitForAssertion(() => Assert.DoesNotContain(true, Locked(cut)));
    }

    // Off for a reason the row itself does not show, also when it has a failure of its own to tell.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Unresolved_WhenAnotherVariablesChoiceIsBeingSaved_ThenTheRowSaysWhyItsButtonIsOff(bool failed)
    {
        var other = Unresolved() with { VariableId = Guid.NewGuid(), VariableName = "Annen variabel" };
        var client = new ItemClient(Unresolved(), other) { HeldRemoval = Gate() };
        var cut = WithTwoChosen(client);
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));

        if (failed)
        {
            Services.GetRequiredService<VariableListState>().RowWrites.KeepFailure(ListId, VariableDatasamlingKey.Of(other), Error);
        }

        OpenRow(cut, 1);

        Assert.Equal("true", SaveChoice(cut).GetAttribute("aria-disabled"));
        Assert.Equal(Busy, Said(cut));
        var line = cut.Find($"#{SaveChoice(cut).GetAttribute("aria-describedby")}");
        Assert.Equal(Busy, line.TextContent);
        Assert.Equal("caption", line.ClassName);
        client.HeldRemoval!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(failed ? Error : "", Said(cut)));
        Assert.False(SaveChoice(cut).HasAttribute("aria-describedby"));
    }

    // The row's own line says that its codes are being saved, and a description with nothing in it says nothing.
    [Fact]
    public void Unresolved_WhenTheRowsOwnCodesAreBeingSaved_ThenItsButtonHasNoEmptyDescription()
    {
        var client = new ItemClient(Unresolved());
        var cut = WithTwoChosen(client);
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;

        InOneTurn(cut, () => saves.Begin(SaveOf(null)));

        cut.WaitForAssertion(() => Assert.Equal("true", SaveChoice(cut).GetAttribute("aria-disabled")));
        Assert.Equal("", Said(cut));
        Assert.False(SaveChoice(cut).HasAttribute("aria-describedby"));
    }

    // Two list views on one page share the saves, and the other one draws nothing on its own.
    [Fact]
    public void Unresolved_WhenAnotherViewBeginsToSave_ThenThisOneShowsItAtOnce()
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals")) { HeldRemoval = Gate() };
        var first = WithTwoChosen(client);
        var second = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        second.WaitForAssertion(() => Assert.Equal(2, Rows(second).Count));
        OpenRow(second, 0);
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        var save = SaveOf(Livmorhals);

        InOneTurn(first, () => saves.Begin(save));

        second.WaitForAssertion(() => Assert.Equal("true", SaveChoice(second).GetAttribute("aria-disabled")));
        InOneTurn(first, () => saves.End(save, null));
        second.WaitForAssertion(() => Assert.False(SaveChoice(second).HasAttribute("aria-disabled")));

        var held = client.HeldWords = Gate();
        client.HeldPage = Gate();
        PressSaveChoice(first);
        second.WaitForAssertion(() => Assert.DoesNotContain(false, Locked(second)));
        held.SetResult();
        client.HeldPage.SetResult();
        client.HeldRemoval!.SetResult();
    }

    // Open, its «Lagre» would be refused both there and in the list.
    [Fact]
    public void Unresolved_WhenTheRowIsRemovedInOneView_ThenItsPickerClosesInTheOther()
    {
        var client = new ItemClient(Unresolved()) { HeldAdd = Gate(), HeldRemoval = Gate() };
        var first = WithTwoChosen(client, pickerOn: true);
        var second = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        second.WaitForAssertion(() => Assert.NotEmpty(Rows(second)));
        OpenRow(second, 0);
        second.WaitForElement("button[aria-controls$='-picker']");
        InOneTurn(second, () => second.Find("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 }));
        Assert.Single(second.FindComponents<DesiredCodePicker>());
        client.HeldPage = Gate();

        PressSaveChoice(first);
        client.HeldAdd!.SetResult();
        first.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));

        second.WaitForAssertion(() => Assert.Empty(second.FindComponents<DesiredCodePicker>()));
        client.HeldPage.SetResult();
        client.HeldRemoval!.SetResult();
    }

    // The add and the removal each read the page; one more would only hold the fields locked for longer.
    [Fact]
    public void Unresolved_WhenTheOldRowIsReplaced_ThenThePageIsNotReadOnceMore()
    {
        var client = new ItemClient(Unresolved());
        var cut = WithTwoChosen(client);
        var reads = client.PageReads;

        PressSaveChoice(cut);

        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null && Rows(cut).Count == 2);
        Assert.Equal(reads + 2, client.PageReads);
    }

    [Fact]
    public void Unresolved_WhenAnotherListIsShownAsTheCopyStops_ThenThatListIsNotReadAgain()
    {
        var other = Guid.NewGuid();
        var client = new ItemClient(Unresolved()) { HeldRemoval = Gate(), RefuseRemoval = true, OtherList = other };
        var cut = WithTwoChosen(client);
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        ShowList(cut, other);
        var reads = client.PageReads;

        client.HeldRemoval!.SetResult();

        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);
        Assert.Equal(reads, client.PageReads);
    }

    private static Task RereadAsync(IRenderedComponent<VariableListView> cut, VariableListState state) =>
        cut.InvokeAsync(() => state.AddItemsAsync(ListId, [new VariableDatasamlingKey(Guid.NewGuid(), Lungekreft)]));

    // The note is sent for a row that is not the open one, whose field is another's.
    [Fact]
    public void Unresolved_WhenAChosenRowsNoteFailsAgain_ThenTheOpenRowsNoteStaysInItsField()
    {
        var client = new ItemClient(Unresolved() with { Notes = "egen" }, Item(Livmorhals, "Livmorhals")) { NotesAnswer = Failure };
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));
        OpenRow(cut, 1);
        ShowTab(cut, "Mine notater");
        Field(cut).Change("den andres");
        OpenRow(cut, 0);
        Tick(cut, "Livmorhals");
        client.Calls.Clear();

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal(Unsaved, Said(cut)));
        Assert.Equal(["notes"], client.Calls);
        ShowTab(cut, "Mine notater");
        Assert.Equal("egen", Field(cut).GetAttribute("value"));
    }

    // No field on the page can save it, so the choice is the reader's one way on; and a row that is gone has no note to lose.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task Unresolved_WhenAChosenRowWithAnUnsavedNoteIsNotOnThePage_ThenItIsSentAgainAndTheChoiceGoesOn(bool gone, bool tooLong)
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals")) { NotesAnswer = tooLong ? OverTheLimit : Failure };
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));
        OpenRow(cut, 1);
        ShowTab(cut, "Mine notater");
        Field(cut).Change("notat");
        client.OnPage = i => i.DatasamlingId != Livmorhals;
        await RereadAsync(cut, Services.GetRequiredService<VariableListState>());
        cut.WaitForAssertion(() => Assert.DoesNotContain(Rows(cut), r => DatasamlingCell(r) == "Livmorhals"));
        OpenRow(cut, 0);
        Tick(cut, "Livmorhals");
        client.NotesAnswer = gone ? Failure : Stored;
        if (gone)
        {
            client.Items.RemoveAll(i => i.DatasamlingId == Livmorhals);
            client.OnNotes = () => client.OnNotes = () => client.NotesAnswer = Stored;
        }

        client.NotesByItem.Clear();
        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        Assert.Equal("notat", client.NotesByItem[0].Text);
    }

    // Its note would be written to the list shown by then.
    [Fact]
    public void Unresolved_WhenTheReaderChangesListWhileARowsTextIsSentAgain_ThenItsNoteIsNotSent()
    {
        var other = Guid.NewGuid();
        var client = new ItemClient(Unresolved()) { TextAnswer = Failure, NotesAnswer = Failure, OtherList = other };
        var cut = WithTwoChosen(client);
        Write(cut, "notat", notes: true);
        Field(cut).Change("tekst");
        var held = client.HeldWords = Gate();
        client.Calls.Clear();
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal(["desired"], client.Calls));

        ShowList(cut, other);
        held.SetResult();

        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);
        Assert.Equal(["desired"], client.Calls);
    }

    // A closed view hears of no new sign-in, and still holds what the reader before it wrote.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task Unresolved_WhenAnotherReaderSignsInAfterTheViewIsClosed_ThenTheChoiceSendsNothingMore(bool note, bool failed)
    {
        var gate = Gate();
        var client = new ItemClient(Unresolved()) { HeldWords = gate };
        var cut = RenderView(client);
        cut.WaitForAssertion(() => Assert.Single(Rows(cut)));
        OpenRow(cut, 0);
        if (note)
        {
            InOneTurn(cut, () => cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Mine notater").Click());
            InOneTurn(cut, () => cut.Find("textarea[id^='munin-explorer-list-panel-notes-']").Change("ny"));
            InOneTurn(cut, () => cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Data").Click());
        }
        else
        {
            InOneTurn(cut, () => Rows(cut)[0].QuerySelector("td.munin-explorer-dataitem-main__desiredData textarea")!.Change("ny"));
        }

        Tick(cut, "Livmorhals");
        PressSaveChoice(cut);
        string[] sent = [note ? "notes" : "desired"];
        Assert.Equal(sent, client.Calls);

        var state = Services.GetRequiredService<VariableListState>();
        await DisposeComponentsAsync();
        state.SetAuthenticated(false);
        state.SetAuthenticated(true);
        if (failed)
        {
            client.TextAnswer = client.NotesAnswer = Failure;
        }

        gate.SetResult();
        await Task.Delay(100);

        Assert.Equal(sent, client.Calls);
    }

    // Typed in a field just before it was locked, or in another view.
    [Fact]
    public void Unresolved_WhenAnotherTextIsSavedWhileAFailedOneIsSentAgain_ThenTheChoiceWaitsForItToo()
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals")) { TextAnswer = Failure };
        var cut = WithTwoChosen(client);
        Field(cut).Change("nytt");
        client.TextAnswer = Stored;
        var again = client.HeldWords = Gate();
        PressSaveChoice(cut);
        var late = client.HeldWords = Gate();
        InOneTurn(cut, () => Rows(cut)[1].QuerySelector("textarea")!.Change("sent"));
        client.HeldWords = null;
        client.Calls.Clear();

        again.SetResult();

        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForAssertion(() => Assert.Equal("nytt", client.Items[0].DesiredDataFreeText));
        InOneTurn(cut, () => { });
        Assert.Empty(client.Calls);
        late.SetResult();
        cut.WaitForState(() => writes.Replacing is null);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        cut.WaitForAssertion(() => Assert.Contains(client.Items, i => i.DesiredDataFreeText == "sent, nytt"));
    }

    // The text is still in the field, which is all the reader sees of it.
    [Fact]
    public async Task Unresolved_WhenThePageIsReadAfterARefusedText_ThenItIsStillUnsaved()
    {
        var client = new ItemClient(Unresolved()) { TextAnswer = OverTheLimit };
        var cut = WithTwoChosen(client);
        Field(cut).Change("for lang");
        await RereadAsync(cut, Services.GetRequiredService<VariableListState>());
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));
        Assert.Equal("for lang", Field(cut).GetAttribute("value"));
        client.Calls.Clear();

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal(Unsaved, Said(cut)));
        Assert.Empty(client.Calls);
    }

    // Removed and added again elsewhere, a row is a new item, and a note sent to the old one never lands.
    [Fact]
    public async Task Unresolved_WhenARowWithAFailedNoteIsANewItem_ThenTheNoteIsSentToThatOne()
    {
        var client = new ItemClient(Unresolved()) { NotesAnswer = Failure };
        var cut = WithTwoChosen(client);
        Write(cut, "notat", notes: true);
        var item = Guid.NewGuid();
        client.Items[0] = client.Items[0] with { ItemId = item };
        await RereadAsync(cut, Services.GetRequiredService<VariableListState>());
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));
        client.NotesAnswer = Stored;
        client.NotesByItem.Clear();

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Contains("remove none", client.Calls));
        Assert.Equal((item, "notat"), client.NotesByItem[0]);
    }

    // Read once, it is not said again; and a kept one that no longer holds gives way to one that does.
    [Theory]
    [InlineData("closed")]
    [InlineData("another row")]
    [InlineData("another list")]
    public void Unresolved_WhenTheReaderLeavesTheRowWhileThePageIsReadAgain_ThenTheFailureIsNotSaidTwice(string how)
    {
        var other = Guid.NewGuid();
        var client = new ItemClient(Unresolved(), Unresolved() with { VariableId = Guid.NewGuid() }) { HeldRemoval = Gate(), RefuseRemoval = true, OtherList = other };
        var cut = WithTwoChosen(client);
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        var page = client.HeldPage = Gate();
        client.HeldRemoval!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(Error, Said(cut)));

        client.HeldPage = null;
        if (how == "another list")
        {
            ShowList(cut, other);
        }
        else
        {
            OpenRow(cut, how == "closed" ? 0 : 1);
        }

        page.SetResult();
        cut.WaitForAssertion(() => Assert.DoesNotContain(cut.FindAll("textarea"), t => t.HasAttribute("readonly")));
        if (how == "another list")
        {
            ShowList(cut, ListId);
        }

        OpenRow(cut, 0);
        cut.WaitForAssertion(() => Assert.Equal("", Said(cut)));
    }

    // The answer that is dropped is not the one with the copied codes on the page.
    [Fact]
    public async Task Unresolved_WhenANewerPageReadOvertakesTheOneAfterAStop_ThenTheRowsStayLockedUntilItLands()
    {
        var client = new ItemClient(Unresolved()) { HeldRemoval = Gate(), RefuseRemoval = true };
        var cut = WithTwoChosen(client);
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        var dropped = client.HeldPage = Gate();
        client.HeldRemoval!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(Error, Said(cut)));
        var newer = client.HeldPage = Gate();
        await cut.InvokeAsync(() => Services.GetRequiredService<VariableListState>().ToggleKildeFilter(Kreft));

        dropped.SetResult();
        await cut.InvokeAsync(() => { });
        await Task.Yield();
        InOneTurn(cut, () => { });

        Assert.True(Rows(cut)[0].QuerySelector("textarea")!.HasAttribute("readonly"));
        newer.SetResult();
        cut.WaitForAssertion(() => Assert.False(Rows(cut)[0].QuerySelector("textarea")!.HasAttribute("readonly")));
    }

    // It would name words that have been changed since, but the choice is still not made.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unresolved_WhenWordsAreSavedAfterAKeptFailure_ThenTheRowSaysOnlyThatTheChoiceWasNotSaved(bool sameVariable)
    {
        var client = new ItemClient(Unresolved(), Item(Lungekreft, "Lungekreft") with { VariableId = sameVariable ? Variable : Guid.NewGuid() })
        {
            TextAnswer = OverTheLimit,
        };
        var cut = WithTwoChosen(client);
        var held = client.HeldWords = Gate();
        Field(cut).Change("for lang");
        PressSaveChoice(cut);
        OpenRow(cut, 0);
        held.SetResult();
        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);
        client.HeldWords = null;
        client.TextAnswer = Stored;

        InOneTurn(cut, () => Rows(cut)[1].QuerySelector("textarea")!.Change("kort"));
        OpenRow(cut, 0);

        cut.WaitForAssertion(() => Assert.Equal(sameVariable ? Error : Unsaved, Said(cut)));
    }

    // Those words are not what the message is about, and it is still true.
    [Fact]
    public void Unresolved_WhenAnotherVariablesTextIsSavedAfterARefusal_ThenTheRowStillSaysWhatIsUnsaved()
    {
        var client = new ItemClient(Unresolved(), Item(Lungekreft, "Lungekreft") with { VariableId = Guid.NewGuid() }) { TextAnswer = OverTheLimit };
        var cut = WithTwoChosen(client);
        Field(cut).Change("for lang");
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal(Unsaved, Said(cut)));
        client.TextAnswer = Stored;

        InOneTurn(cut, () => Rows(cut)[1].QuerySelector("textarea")!.Change("kort"));

        cut.WaitForAssertion(() => Assert.Equal("kort", client.Items[1].DesiredDataFreeText));
        Assert.Equal(Unsaved, Said(cut));
    }

    // The mark stands on the last refused row only, but both texts are the reader's to shorten.
    [Fact]
    public void Unresolved_WhenTwoTextsWereRefused_ThenNeitherIsSentAgain()
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals")) { TextAnswer = OverTheLimit };
        var cut = WithTwoChosen(client);
        Rows(cut)[1].QuerySelector("textarea")!.Change("for lang");
        Rows(cut)[0].QuerySelector("textarea")!.Change("også for lang");
        client.Calls.Clear();

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal(Unsaved, Said(cut)));
        Assert.Empty(client.Calls);
    }

    // The new rows can push the old one to the next page.
    [Fact]
    public async Task Unresolved_WhenTheRowIsNoLongerOnThePageAfterACopyThatStopped_ThenItSaysWhyWhenItIsBack()
    {
        var client = new ItemClient(Unresolved()) { RefuseRemoval = true, HeldRemoval = Gate() };
        var cut = WithTwoChosen(client);
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        client.OnPage = i => i.DatasamlingId is not null;
        client.HeldRemoval!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));

        client.OnPage = _ => true;
        await RereadAsync(cut, Services.GetRequiredService<VariableListState>());
        cut.WaitForAssertion(() => Assert.Equal(4, Rows(cut).Count));
        OpenRow(cut, 0);

        cut.WaitForAssertion(() => Assert.Equal(Error, Said(cut)));
    }

    // It is about the row that was there, and the reader who was.
    [Theory]
    [InlineData("row removed")]
    [InlineData("variable removed")]
    [InlineData("list deleted")]
    [InlineData("signed out")]
    [InlineData("signed out before the failure")]
    public async Task RowWrites_WhenTheRowOrTheReaderIsGone_ThenAKeptFailureIsForgotten(string how)
    {
        var client = new ItemClient(Unresolved()) { HeldAdd = Gate(), FailAdd = true };
        var cut = WithTwoChosen(client);
        var state = Services.GetRequiredService<VariableListState>();
        var row = new VariableDatasamlingKey(Variable, null);
        PressSaveChoice(cut);
        OpenRow(cut, 0);
        if (how == "signed out before the failure")
        {
            await cut.InvokeAsync(() => state.SetAuthenticated(false));
        }

        client.HeldAdd!.SetResult();
        cut.WaitForState(() => state.RowWrites.Replacing is null);
        await cut.InvokeAsync(() => how switch
        {
            "row removed" => state.RemoveItemsAsync(ListId, [row]),
            "variable removed" => state.RemoveVariablesAsync(ListId, [Variable]),
            _ => Task.CompletedTask,
        });
        if (how == "list deleted")
        {
            await cut.InvokeAsync(() => state.ForgetDeletedList(ListId));
        }

        if (how == "signed out")
        {
            await cut.InvokeAsync(() => state.SetAuthenticated(false));
        }

        Assert.Null(state.RowWrites.TakeFailure(ListId, row));
    }

    private static void ShowList(IRenderedComponent<VariableListView> cut, Guid list)
    {
        InOneTurn(cut, () => cut.FindAll("select").Single(s => s.TextContent.Contains("Hjerte", StringComparison.Ordinal)).Change(list.ToString()));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[id^='munin-explorer-list-panel-'][role=region]")));
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));
    }

    [Fact]
    public void Unresolved_WhenItIsBeingReplaced_ThenTheVariablesFieldsAreReadOnlyAndTheOthersAreNot()
    {
        var other = Item(Livmorhals, "Livmorhals") with { VariableId = Guid.NewGuid() };
        var client = new ItemClient(Unresolved(), Item(Barnekreft, "Barnekreft"), other) { HeldRemoval = Gate() };
        var cut = WithTwoChosen(client);

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        cut.WaitForAssertion(() => Assert.Equal([true, true, false], Rows(cut).Take(3).Select(r => r.QuerySelector("textarea")!.HasAttribute("readonly"))));
        Assert.True(Field(cut).HasAttribute("readonly"));
        Assert.Equal("Lagrer …", Said(cut));
        ShowTab(cut, "Mine notater");
        Assert.True(Field(cut).HasAttribute("readonly"));
        client.HeldRemoval!.SetResult();
        cut.WaitForAssertion(() => Assert.DoesNotContain(cut.FindAll("textarea"), t => t.HasAttribute("readonly")));
    }

    // The search tab and back makes the list view a new one.
    [Fact]
    public async Task Unresolved_WhenTheViewIsMadeAnewWhileItIsReplaced_ThenTheNewOneKnowsAndSaysTheFailure()
    {
        var client = new ItemClient(Unresolved()) { HeldRemoval = Gate(), RefuseRemoval = true };
        var first = WithTwoChosen(client, pickerOn: true);
        PressSaveChoice(first);
        first.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        await first.InvokeAsync(first.Instance.Dispose);

        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));
        OpenRow(cut, 0);

        Assert.Equal("true", SaveChoice(cut).GetAttribute("aria-disabled"));
        Assert.Equal("true", cut.Find("button[aria-controls$='-picker']").GetAttribute("aria-disabled"));
        Assert.True(Field(cut).HasAttribute("readonly"));

        // A second choice would end the first one's hold on the row that goes.
        Tick(cut, "Livmorhals");
        var calls = client.Calls.Count;
        PressSaveChoice(cut);
        Assert.Equal(calls, client.Calls.Count);
        cut.Find("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 });
        Assert.Equal("false", cut.Find("button[aria-controls$='-picker']").GetAttribute("aria-expanded"));
        client.HeldRemoval!.SetResult();

        cut.WaitForAssertion(() => Assert.Equal(Error, Said(cut)));
        Assert.Null(SaveChoice(cut).GetAttribute("aria-disabled"));
    }

    [Fact]
    public async Task Unresolved_WhenItsRowIsOpenedAfterTheFailureInAnOlderView_ThenTheFailureIsSaidOnce()
    {
        var client = new ItemClient(Unresolved()) { HeldRemoval = Gate(), RefuseRemoval = true };
        var first = WithTwoChosen(client);
        PressSaveChoice(first);
        first.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        await first.InvokeAsync(first.Instance.Dispose);
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));
        client.HeldRemoval!.SetResult();
        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);

        OpenRow(cut, 0);

        cut.WaitForAssertion(() => Assert.Equal(Error, Said(cut)));
        OpenRow(cut, 0);
        OpenRow(cut, 0);
        Assert.Equal("", Said(cut));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unresolved_WhenTheReaderHasLeftTheRowAsTheCopyFails_ThenTheRowSaysItWhenItIsOpenedAgain(bool toAnotherRow)
    {
        var other = Unresolved() with { VariableId = Guid.NewGuid(), VariableName = "Annen variabel" };
        var client = new ItemClient(Unresolved(), other) { HeldRemoval = Gate(), RefuseRemoval = true };
        var cut = WithTwoChosen(client);
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        OpenRow(cut, toAnotherRow ? 1 : 0);

        client.HeldRemoval!.SetResult();

        var writes = Services.GetRequiredService<VariableListState>().RowWrites;
        cut.WaitForState(() => writes.Replacing is null);
        if (toAnotherRow)
        {
            Assert.Equal("", Said(cut));
        }

        OpenRow(cut, 0);
        cut.WaitForAssertion(() => Assert.Equal(Error, Said(cut)));
    }

    // The open row's own line says it for its own codes.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Unresolved_WhenCodesAreOnTheirWay_ThenTheChoiceSaysSoWhenTheRowsOwnLineDoesNot(bool fromAnotherRow)
    {
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals"));
        var cut = WithTwoChosen(client);
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        var save = SaveOf(fromAnotherRow ? Livmorhals : null);

        saves.Begin(save);
        cut.Render();

        Assert.Equal(fromAnotherRow ? "Lagrer …" : "", Said(cut));
        await cut.InvokeAsync(() => saves.End(save, null));
        cut.WaitForAssertion(() => Assert.Equal("", Said(cut)));
    }

    // Its ticks have nothing to do with the row that goes.
    [Fact]
    public void Unresolved_WhenAnotherVariablesPickerIsOpenAsTheRowIsRemoved_ThenItStaysOpen()
    {
        var other = Item(Livmorhals, "Livmorhals") with { VariableId = Guid.NewGuid(), VariableName = "Annen variabel" };
        var client = new ItemClient(Unresolved(), other) { HeldRemoval = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var cut = WithTwoChosen(client, pickerOn: true);
        client.HeldPage = new(TaskCreationOptions.RunContinuationsAsynchronously);
        client.OnCopyRead = () =>
        {
            client.OnCopyRead = null;
            OpenRow(cut, 1);
            cut.Find("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 });
        };

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        Assert.Equal("true", cut.Find("button[aria-controls$='-picker']").GetAttribute("aria-expanded"));
        client.HeldPage.SetResult();
        client.HeldRemoval!.SetResult();
    }

    // A «Lagre» in the picker while the row is being removed would be answered as saved, and be gone. The page read after
    // the add closes it too, but may come later. The add yields, so that nothing but the closing itself draws the page.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unresolved_WhenTheRowIsBeingRemoved_ThenItsCodePickerIsClosedAndOpensNoMore(bool pageReadLate)
    {
        var client = new ItemClient(Unresolved())
        {
            HeldAdd = new(TaskCreationOptions.RunContinuationsAsynchronously),
            HeldRemoval = new(TaskCreationOptions.RunContinuationsAsynchronously),
        };
        var cut = WithTwoChosen(client, pickerOn: true);
        cut.Find("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 });
        Assert.Equal("true", cut.Find("button[aria-controls$='-picker']").GetAttribute("aria-expanded"));

        client.HeldPage = pageReadLate ? new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
        PressSaveChoice(cut);
        client.HeldAdd.SetResult();
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find("button[aria-controls$='-picker']").GetAttribute("aria-expanded")));
        Assert.Equal("true", cut.Find("button[aria-controls$='-picker']").GetAttribute("aria-disabled"));
        cut.Find("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 });

        Assert.Equal("false", cut.Find("button[aria-controls$='-picker']").GetAttribute("aria-expanded"));
        client.HeldPage?.SetResult();
        client.HeldRemoval!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));
    }

    // Both orders around the last look for new saves: before it the copy stops, after it the save is refused. A press can be
    // on its way from a picker that has just been drawn away, so it is made through the session.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Unresolved_WhenCodesAreSavedAroundTheLastLookBeforeTheRemoval_ThenNoneAreStoredOnTheRowThatGoes(bool before)
    {
        var old = Unresolved() with { DesiredDataFreeText = null };
        var client = new ItemClient(old) { HeldRemoval = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var cut = WithTwoChosen(client, pickerOn: true);
        cut.Find("button[aria-controls$='-picker']").Click(new MouseEventArgs { Detail = 1 });
        var picker = cut.FindComponent<DesiredCodePicker>().Instance;
        var session = cut.FindComponent<CascadingValue<CodePickerSession>>().Instance.Value!;
        client.HeldPage = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (before)
        {
            // The last write of the copy: only the last look comes after it.
            client.OnNotes = () =>
            {
                if (client.NotesByItem.Count == 2)
                {
                    session.SaveAsked(session);
                }
            };
        }

        PressSaveChoice(cut);
        if (before)
        {
            cut.WaitForAssertion(() => Assert.Equal(WrittenOver, Picker(cut).QuerySelector("[role=alert]")!.TextContent));
            Assert.DoesNotContain("remove none", client.Calls);
            return;
        }

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        DesiredDataResult? answer = null;
        await cut.InvokeAsync(async () =>
        {
            session.SaveAsked(session);
            answer = await picker.Save([Code("C61")]);
        });

        Assert.Equal(DesiredDataOutcome.NotFound, answer!.Outcome);
        Assert.Empty(client.CodesByItem);
        cut.WaitForAssertion(() => Assert.Contains("Kunne ikke lagre ønskede data nå.", cut.Find("div[role=alert][aria-live='assertive']").TextContent));
        client.HeldPage.SetResult();
        client.HeldRemoval!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));
        Assert.Contains("Kunne ikke lagre ønskede data nå.", cut.Markup);
    }

    // The refusal asks the reader to shorten the old row's words, and an empty row that had got them would keep the long ones.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unresolved_WhenAChosenRowHasWordsOfItsOwn_ThenItIsWrittenBeforeTheEmptyOne(bool notes)
    {
        var own = Item(Barnekreft, "Barnekreft") with { DesiredDataFreeText = notes ? null : "C50", Notes = notes ? "Ring" : null };
        var client = new ItemClient(Unresolved(), Item(Livmorhals, "Livmorhals"), own)
        {
            TextAnswer = new(notes ? DesiredDataOutcome.Saved : DesiredDataOutcome.Refused, MaxLength: 500),
            NotesAnswer = new(DesiredDataOutcome.Refused, MaxLength: 500),
        };
        var cut = WithTwoChosen(client);

        PressSaveChoice(cut);

        AssertKept(cut, client, TooLong);
        Assert.Equal([own.ItemId!.Value], (notes ? client.NotesByItem : client.DesiredByItem).Select(w => w.ItemId));
    }

    // Two rows' codes can be too many together, as their words can be too long.
    [Fact]
    public void Unresolved_WhenAChosenRowHasOnlyCodesOfItsOwn_ThenItIsWrittenBeforeTheEmptyOne()
    {
        var own = Item(Barnekreft, "Barnekreft") with { DesiredDataCodes = [Code("C53")] };
        var client = new ItemClient(Unresolved() with { DesiredDataCodes = [Code("C50")] }, Item(Livmorhals, "Livmorhals"), own)
        {
            CodesAnswer = new(DesiredDataOutcome.Refused, MaxSelections: 1),
        };
        var cut = WithTwoChosen(client);

        PressSaveChoice(cut);

        AssertKept(cut, client, NotCopied);
        Assert.Equal([own.ItemId!.Value], client.CodesByItem.Select(w => w.ItemId));
    }

    // Only the variable whose row goes, and only in that list, is refused; and the failure is said of the row it is about.
    [Theory]
    [InlineData("old row", false)]
    [InlineData("chosen row", false)]
    [InlineData("another variable", true)]
    [InlineData("another list", true)]
    public void Unresolved_WhenCodesAreSavedAsTheRowIsRemoved_ThenOnlyTheVariablesRowsInThatListAreRefused(string where, bool taken)
    {
        var client = new ItemClient(Unresolved()) { HeldRemoval = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var cut = WithTwoChosen(client);
        PressSaveChoice(cut);
        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        var saves = Services.GetRequiredService<VariableListState>().CodeSaves;
        var list = where == "another list" ? Guid.NewGuid() : ListId;
        var row = where switch
        {
            "chosen row" => new VariableDatasamlingKey(Variable, Barnekreft),
            "another variable" => new VariableDatasamlingKey(Guid.NewGuid(), Livmorhals),
            _ => new VariableDatasamlingKey(Variable, null),
        };

        Assert.Equal(!taken, saves.RefuseLate(list, row, Error));

        // The old row is about to go, so its failure is kept under the first of the datasamlinger chosen.
        VariableDatasamlingKey[] said = taken ? [] : [row.DatasamlingId is null ? new VariableDatasamlingKey(Variable, Livmorhals) : row];
        Assert.Equal(said, saves.Failures(list).Select(f => f.Row));
        client.HeldRemoval!.SetResult();
        cut.WaitForAssertion(() => Assert.Equal(2, Rows(cut).Count));
    }

    // Whether the row went or stayed, the variable's rows take codes again.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unresolved_WhenTheRemovalIsOver_ThenASaveOnTheVariablesRowsIsNotRefused(bool removed)
    {
        var client = new ItemClient(Unresolved()) { RefuseRemoval = !removed };
        var cut = WithTwoChosen(client);

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.Equal("remove none", client.Calls[^1]));
        var state = Services.GetRequiredService<VariableListState>();
        cut.WaitForAssertion(() => Assert.False(
            state.CodeSaves.RefuseLate(ListId, new VariableDatasamlingKey(Variable, Livmorhals), Error)));
    }

    // Its sentence can name a code, which the row opened meanwhile does not have.
    [Fact]
    public void Unresolved_WhenAnotherRowIsOpenAsTheCopyFails_ThenThatRowSaysNothingAndKeepsItsTicks()
    {
        var other = Unresolved() with { VariableId = Guid.NewGuid(), VariableName = "Annen variabel" };
        var client = new ItemClient(Unresolved() with { DesiredDataCodes = [Code("C50")] }, other)
        {
            CodesAnswer = new(DesiredDataOutcome.NotFound),
        };
        var cut = WithTwoChosen(client);
        client.OnCodes = () =>
        {
            client.OnCodes = null;
            OpenRow(cut, 1);
            Tick(cut, "Lungekreft");
        };

        PressSaveChoice(cut);

        cut.WaitForAssertion(() => Assert.False(SaveChoice(cut).HasAttribute("aria-disabled")));
        Assert.Equal("", Picker(cut).QuerySelector("[role=alert]")!.TextContent);
        Assert.Single(Picker(cut).QuerySelectorAll("input[checked]"));
    }
}
