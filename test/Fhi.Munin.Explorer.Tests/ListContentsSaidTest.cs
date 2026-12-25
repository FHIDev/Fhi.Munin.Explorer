using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// What goes with a list that is shared, saved as one's own or deleted, and what doesn't. Each sentence is a promise
/// about Munin's own code, so its whole wording is held here. (Fhi.Metadata-l9l2n.268)
/// </summary>
public class ListContentsSaidTest : ExplorerTestContext
{
    private static readonly Guid ListId = new("11111111-1111-1111-1111-111111111111");

    private static readonly VariableListItem Plain = new()
    {
        VariableId = new Guid("22222222-2222-2222-2222-222222222222"),
        AddedAt = DateTimeOffset.UnixEpoch,
        VariableName = "Alder",
        VariableCode = "ALDER",
    };

    private static readonly VariableListItem WithValues = Plain with
    {
        DesiredDataCodes = [new DesiredCodeView { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = "kode", Code = "E11" }],
    };

    private sealed class Munin(VariableListItem row) : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([new VariableList { Id = ListId, Name = "Min liste", VariableCount = 1 }]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>
            {
                Items = [row],
                TotalCount = 1,
                PageNumber = page,
                Size = pageSize,
                TotalPages = 1,
            });

        public override Task<string?> ShareMyListAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>("ABCDEFGH12");

        public override Task<string> ShareListAsync(
            string name, IReadOnlyCollection<VariableListItem> items, CancellationToken cancellationToken = default) =>
            Task.FromResult("ABCDEFGH12");

        public override Task<SharedList?> GetSharedListAsync(string? code, CancellationToken cancellationToken = default) =>
            Task.FromResult<SharedList?>(new SharedList("Delt liste", [row]));
    }

    private IRenderedComponent<VariableListView> RenderView(
        string language, VariableListItem row, string? shareCode = null, FakeBrowserList? browser = null)
    {
        var munin = new Munin(row);
        Services.AddSingleton<IMuninExplorerClient>(munin);
        Services.AddScoped(_ =>
        {
            var state = new VariableListState(munin);

            if (browser is not null)
            {
                state.OfferBrowserList(browser);
            }

            return state;
        });
        this.SetRendererInfo(new RendererInfo("Server", true));

        var cut = Render<VariableListView>(p => p
            .Add(c => c.IsAuthenticated, browser is null)
            .Add(c => c.Language, language)
            .Add(c => c.ShareCode, shareCode));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("table tbody tr")));
        return cut;
    }

    private static IElement Button(IRenderedComponent<VariableListView> cut, string text) =>
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == text);

    private static IEnumerable<string> Captions(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("p.caption").Select(p => p.TextContent.Trim());

    private static string Described(IRenderedComponent<VariableListView> cut, IElement control) =>
        string.Join(' ', (control.GetAttribute("aria-describedby") ?? "")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(id => cut.Find($"#{id}").TextContent.Trim()));

    [Theory]
    [InlineData("no",
        "Den som åpner listen, ser den slik den var da koden ble laget: navnet, variablene og verdiene du hadde valgt under Ønskede data. Teksten du har skrevet der og Egne notater blir ikke delt, og det du endrer senere, vises ikke.",
        "Koden slutter å virke hvis du sletter listen, og senest etter 90 dager.")]
    [InlineData("en",
        "Whoever opens the list sees it as it was when the code was made: its name, the variables and the values you had chosen under Desired data. What you have written there and Your notes are not shared, and what you change later is not shown.",
        "The code stops working if you delete the list, and after 90 days at the latest.")]
    public void Share_WhenASavedListIsShared_ThenWhatTheOtherReaderSeesIsSaid(string language, string contents, string validity)
    {
        var cut = RenderView(language, WithValues);

        Button(cut, Texts.For(language).ShareList).Click();

        cut.WaitForAssertion(() => Assert.Contains(contents, Captions(cut)));
        Assert.Contains(validity, Captions(cut));
    }

    // Munin ties the code to no list, and has no route that takes it back: only the 90 days end it.
    [Theory]
    [InlineData("no", "Koden virker i 90 dager, også om du tømmer listen her. Den kan ikke trekkes tilbake.")]
    [InlineData("en", "The code works for 90 days, even if you empty the list here. It cannot be withdrawn.")]
    public void Share_WhenTheBrowserListIsShared_ThenTheCodeIsNotSaidToEndWithTheList(string language, string sentence)
    {
        var browser = new FakeBrowserList();
        browser.Rows.Add(FakeBrowserList.Row("Alder"));
        var cut = RenderView(language, Plain, browser: browser);
        var t = Texts.For(language);

        Button(cut, t.ShareList).Click();

        cut.WaitForAssertion(() => Assert.Contains(sentence, Captions(cut)));
        Assert.DoesNotContain(t.ShareValidity, Captions(cut));
        Assert.DoesNotContain(t.ShareContents, Captions(cut));
    }

    [Theory]
    [InlineData("no", "Listen din får variablene, men ikke det som står under Ønskede verdier.")]
    [InlineData("en", "Your list gets the variables, but not what is under Desired values.")]
    public void SaveShared_WhenTheSharedListHasValues_ThenTheNameFieldIsDescribedByWhatStaysBehind(string language, string sentence)
    {
        var cut = RenderView(language, WithValues, shareCode: "AB12CD");
        var t = Texts.For(language);

        Button(cut, t.SaveSharedList).Click();
        Assert.Equal(sentence, Described(cut, cut.Find("input[id^='munin-explorer-save-shared-name-']")));

        cut.Find("input[id^='munin-explorer-save-shared-name-']").Change("");
        Button(cut, t.SaveSharedListSubmit).Click();

        cut.WaitForAssertion(() => Assert.Equal(
            $"{sentence} {t.ListNameRequired}", Described(cut, cut.Find("input[id^='munin-explorer-save-shared-name-']"))));
    }

    [Fact]
    public void SaveShared_WhenTheSharedListHasNoValues_ThenNothingIsSaidToStayBehind()
    {
        var cut = RenderView("no", Plain, shareCode: "AB12CD");

        Button(cut, "Lagre som min liste").Click();

        Assert.False(cut.Find("input[id^='munin-explorer-save-shared-name-']").HasAttribute("aria-describedby"));
        Assert.DoesNotContain("Ønskede verdier", cut.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("no", "Slett denne listen? Det som står under Ønskede data og Egne notater, blir også slettet. Det kan ikke angres.")]
    [InlineData("en", "Delete this list? What is under Desired data and Your notes is deleted too. It cannot be undone.")]
    public void Delete_WhenAsked_ThenTheQuestionSaysThatWhatTheReaderWroteGoesToo(string language, string question)
    {
        var cut = RenderView(language, WithValues);
        var t = Texts.For(language);

        Button(cut, t.DeleteList).Click();

        Assert.Equal(question, Described(cut, Button(cut, t.ConfirmDeleteYes)));
    }

    // The sentences name the fields by their labels, so a new label must not leave them naming the old one.
    [Theory]
    [InlineData("no")]
    [InlineData("en")]
    public void Texts_WhenTheyNameTheReadersFields_ThenTheyUseTheFieldsOwnLabels(string language)
    {
        var t = Texts.For(language);

        Assert.All([t.CopyListLeavesDesiredData, t.ShareContents, t.ConfirmEmptyList, t.ConfirmDeleteList], sentence =>
        {
            Assert.Contains(t.FieldDesiredData, sentence, StringComparison.Ordinal);
            Assert.Contains(t.NotesLabel, sentence, StringComparison.Ordinal);
        });
        Assert.Contains(t.CodeSummaryHeading, t.SaveSharedListLeavesValues, StringComparison.Ordinal);
    }
}
