using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

using static Fhi.Munin.Explorer.Tests.SortHeader;

namespace Fhi.Munin.Explorer.Tests;

public class VariableSearchTest : ExplorerTestContext
{

    private static Page<VariableSummary> OnePage(params VariableSummary[] rows) =>
        new() { Items = rows, TotalCount = rows.Length, PageNumber = 1, Size = 25, TotalPages = 1 };

    private static VariableSummary Variable(string name, string code, string? kilde = "Als registeret") =>
        new()
        {
            Id = Guid.NewGuid(),
            Code = code,
            PreferredTerm = name,
            KildeName = kilde,
            DatasamlingName = "Inklusjon",
            DataFrom = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
            DataTo = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
        };

    /// <summary>The same variable with a data period of its own, in whole years.</summary>
    /// <remarks>
    /// Years rather than dates because the fixture is about ORDER, and a year is the shortest thing
    /// that reads as out of order on the page. A null <paramref name="to"/> is an open-ended period,
    /// which is the normal case rather than the exception; a null <paramref name="from"/> is a
    /// variable whose period was never recorded.
    /// </remarks>
    private static VariableSummary Period(VariableSummary variable, int? from, int? to) => variable with
    {
        DataFrom = from is { } start ? new DateTimeOffset(start, 1, 1, 0, 0, 0, TimeSpan.Zero) : null,
        DataTo = to is { } end ? new DateTimeOffset(end, 12, 31, 0, 0, 0, TimeSpan.Zero) : null,
    };

    private sealed class FakeClient(Page<VariableSummary> answer) : EmptyMuninExplorerClient
    {
        public string? LastSearch { get; private set; }
        public int LastPage { get; private set; }
        public SortField LastSort { get; private set; }
        public SortDirection LastDirection { get; private set; }
        public int Calls { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            LastSearch = search;
            LastPage = page;
            LastSort = sort;
            LastDirection = direction;
            Calls++;
            return Task.FromResult(answer);
        }
    }

    /// <summary>
    /// Fails every call. Given a <paramref name="firstAnswer"/> it answers the first one and fails
    /// only from the second — the case where a sort fails over rows already on screen.
    /// </summary>
    private sealed class FailingClient(Page<VariableSummary>? firstAnswer = null) : EmptyMuninExplorerClient
    {
        public SortField LastSort { get; private set; }
        public SortDirection LastDirection { get; private set; }
        public int Calls { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            LastSort = sort;
            LastDirection = direction;
            Calls++;

            return Calls == 1 && firstAnswer is not null
                ? Task.FromResult(firstAnswer)
                : throw new HttpRequestException("nede");
        }
    }

    /// <summary>
    /// Answers every search with the API's 429, the way a reader who asked too often meets it.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="FailingClient"/> on purpose: the point of the tests using it is
    /// that the component tells the two apart. A fake that threw
    /// <see cref="HttpRequestException"/> for both would pass whatever the component said.
    /// </remarks>
    private sealed class RateLimitedClient : EmptyMuninExplorerClient
    {
        public int Calls { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Calls++;

            throw new MuninExplorerRateLimitedException(TimeSpan.FromSeconds(30));
        }
    }

    /// <summary>
    /// A client that never answers until the test lets it, so the loading state can be inspected.
    /// Given a <paramref name="firstAnswer"/> it answers the first call at once and stalls only on
    /// the next one — the case where a second search is in flight over rows already on screen.
    /// </summary>
    private sealed class SlowClient(Page<VariableSummary>? firstAnswer = null) : EmptyMuninExplorerClient
    {
        private readonly TaskCompletionSource<Page<VariableSummary>> _answer =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Calls { get; private set; }
        public SortField LastSort { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            LastSort = sort;
            return Calls == 1 && firstAnswer is not null ? Task.FromResult(firstAnswer) : _answer.Task;
        }

        public void Answer(Page<VariableSummary> page) => _answer.TrySetResult(page);
    }

    private IRenderedComponent<VariableSearch> RenderWith(
        IMuninExplorerClient client, Action<ComponentParameterCollectionBuilder<VariableSearch>>? p = null)
    {
        Services.AddSingleton(client);
        return Render<VariableSearch>(b => p?.Invoke(b));
    }

    /// <summary>The same render in a context of its own. A context refuses a second service
    /// registration once a render has resolved one, so two payloads in one test need two
    /// contexts.</summary>
    private static IRenderedComponent<VariableSearch> RenderApart(
        BunitContext context, IMuninExplorerClient client)
    {
        context.Services.AddSingleton(client);
        return context.Render<VariableSearch>();
    }

    [Fact]
    public void Render_WhenTheSearchHasHits_ThenACardIsShownPerVariable()
    {
        var client = new FakeClient(OnePage(Variable("1. Tale", "V_ALS.F1.ALSFRSR1TALE"),
                                           Variable("2. Spyttsekresjon", "V_ALS.F1.ALSFRSR2SPYTT")));

        var cut = RenderWith(client);

        Assert.Equal(2, cut.FindAll("ul.munin-explorer-data-list > li").Count);
        Assert.Contains("1. Tale", cut.Markup);
        Assert.Contains("2. Spyttsekresjon", cut.Markup);
        Assert.Contains("2 variabler", cut.Markup);
    }

    [Fact]
    public async Task Render_WhenTheFirstModuleImportIsRefused_ThenALaterRenderMarksTheHalfTicksAgain()
    {
        // A refused import is asked for again, and the half-ticks are marked once the host serves the module
        // (Fhi.Metadata-emsc0.3.29).
        var module = new RecordingModule();
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(new RefusingFirstJsRuntime(1, module));
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "V_ALS.F1.ALSFRSR1TALE"))));

        cut.Render();

        Assert.True(await module.ReachedAsync("markMixed"));
    }

    [Fact]
    public async Task Render_WhenTheModuleIsNotThere_ThenARenderAsksForItOnce()
    {
        // The title and the half-ticks share one ask a render: asking for each would use the interop's refusals up
        // in half the renders. A reconnect is never a refusal, so here every ask is an import.
        var runtime = new ReconnectingJsRuntime();
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(runtime);
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "V_ALS.F1.ALSFRSR1TALE"))),
            p => p.Add(c => c.TitleTemplate, "{0} – Variabelutforsker"));
        await cut.InvokeAsync(() => { });
        var imports = runtime.Imports;

        cut.Render();
        await cut.InvokeAsync(() => { });

        Assert.Equal(1, runtime.Imports - imports);
    }

    [Fact]
    public void Render_WhenThereAreNoHits_ThenTheEmptyMessageIsShown()
    {
        var cut = RenderWith(new FakeClient(OnePage()));

        Assert.Empty(cut.FindAll("ul.munin-explorer-data-list > li"));
        Assert.Contains("Ingen variabler passet søket", cut.Markup);
    }

    [Fact]
    public void Render_WhenTheApiFails_ThenAnErrorMessageIsShownRatherThanThrowing()
    {
        var cut = RenderWith(new FailingClient());

        Assert.Contains("Kunne ikke hente variabler", cut.Markup);
        Assert.Empty(cut.FindAll("ul.munin-explorer-data-list > li"));
    }

    [Fact]
    public void Render_WhenTheApiRateLimits_ThenTheReaderIsToldTheyAskedTooOftenRatherThanThatItFailed()
    {
        // "Prøv igjen om litt" is the wrong advice for a throttled reader — trying again is what
        // the limiter counts. The two failures have to read differently or the reader cannot act.
        var cut = RenderWith(new RateLimitedClient());

        var alert = cut.Find("[role='alert']");

        Assert.Contains("for mange forespørsler", alert.TextContent);
        Assert.DoesNotContain("Kunne ikke hente variabler", alert.TextContent);
    }

    [Fact]
    public void Render_WhenTheApiRateLimits_ThenItIsNotShownAsASearchWithNoHits()
    {
        // The trap, seen from the page: a throttled search must never read as "ingen variabler
        // passet søket". That sentence is a claim about the catalogue, and no search was run.
        var cut = RenderWith(new RateLimitedClient(), b => b.Add(c => c.Search, "tale"));

        Assert.DoesNotContain("Ingen variabler passet søket", cut.Markup);
        Assert.Empty(cut.FindAll("ul.munin-explorer-data-list > li"));
    }

    [Fact]
    public void Render_WhenTheApiRateLimitsAndTheLanguageIsEn_ThenTheEnglishRateLimitTextIsUsed()
    {
        var cut = RenderWith(new RateLimitedClient(), b => b.Add(c => c.Language, "en"));

        var alert = cut.Find("[role='alert']");

        Assert.Contains("too many requests", alert.TextContent);
        Assert.DoesNotContain("Could not load variables", alert.TextContent);
    }

    [Fact]
    public void Render_WhenTheApiRateLimits_ThenTheComponentDoesNotAskAgainByItself()
    {
        // No retry anywhere in the package, and the component is the other place one could hide.
        // helsedata's cluster shares one address bucket, so every reader's component retrying on
        // the same Retry-After would rebuild the burst that caused the 429.
        var client = new RateLimitedClient();

        RenderWith(client);

        Assert.Equal(1, client.Calls);
    }

    [Fact]
    public void Render_WhenTheLanguageIsEn_ThenTheEnglishTextsAreUsed()
    {
        // helsedata's culture token is "en"/"no", not "nb" — worth pinning.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                         b => b.Add(c => c.Language, "en"));

        Assert.Contains("Variable explorer", cut.Markup);
        Assert.Contains("1 variable", cut.Markup);
        Assert.DoesNotContain("Variabelutforsker", cut.Markup);
    }

    [Fact]
    public void Render_WhenTheHostSetsTheSearch_ThenItIsSentToTheApi()
    {
        var client = new FakeClient(OnePage());

        RenderWith(client, b => b.Add(c => c.Search, "tale"));

        Assert.Equal("tale", client.LastSearch);
        Assert.Equal(1, client.Calls);
    }

    [Fact]
    public void Render_WhenTwoInstancesShareAPage_ThenTheirDomIdsDoNotCollide()
    {
        // Duplicate ids break label association and fail WCAG 4.1.1. helsedata can
        // legitimately put more than one explorer on a page.
        Services.AddSingleton<IMuninExplorerClient>(new FakeClient(OnePage()));

        var a = Render<VariableSearch>();
        var b = Render<VariableSearch>();

        var idA = a.Find(".searchbox__freetext").Id;
        var idB = b.Find(".searchbox__freetext").Id;

        Assert.False(string.IsNullOrWhiteSpace(idA));
        Assert.NotEqual(idA, idB);
    }

    [Fact]
    public void Search_WhenTheUserTypesInTheField_ThenNoServerRoundTripIsMade()
    {
        // Regression guard. The field used to be value="@_sok" + @oninput, which on
        // helsedata's Blazor Server circuit is one round-trip per keystroke — and the
        // re-render each round-trip triggers rewrote the element while more input was
        // still arriving, so a fast fill lost characters ("svelging" arrived as "sng").
        // No registered oninput handler means the browser event never reaches the circuit,
        // and bUnit says so by refusing to dispatch it.
        var client = new FakeClient(OnePage());
        var cut = RenderWith(client);

        var input = cut.Find(".searchbox__freetext");

        Assert.Throws<MissingEventHandlerException>(() => input.Input("svelging"));
        Assert.Equal(1, client.Calls); // only the initial load
    }

    [Fact]
    public void Search_WhenTheWholeTextIsTypedBeforeSubmitting_ThenItSearchesOnceWithAllOfIt()
    {
        var client = new FakeClient(OnePage());
        var cut = RenderWith(client);

        // onchange carries the finished value, however fast it was typed or pasted.
        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        Assert.Equal("svelging", client.LastSearch);
        Assert.Equal(2, client.Calls); // initial load + this one search
    }

    [Fact]
    public void Search_WhenTheUserClicksSearchWithoutLeavingTheFieldFirst_ThenTheWholeTextIsSearchedFor()
    {
        // The case onchange has to survive: type, then go straight for the Søk button
        // without tabbing away. The browser blurs the field as the button takes focus, so
        // change reaches the circuit before the click turns into a submit — this test
        // pins that order, and would fail if the value only ever arrived on blur-by-tab.
        var client = new FakeClient(OnePage());
        var cut = RenderWith(client);

        cut.Find(".searchbox__freetext").Change("svelging"); // blur caused by the click
        cut.Find("button[type=submit]").Click();

        Assert.Equal("svelging", client.LastSearch);
        Assert.Equal(2, client.Calls);
    }

    [Fact]
    public void Render_Always_ThenTheSearchFieldHasAnAssociatedLabel()
    {
        var cut = RenderWith(new FakeClient(OnePage()));

        var input = cut.Find(".searchbox__freetext");
        var label = cut.Find("label");

        Assert.Equal(input.Id, label.GetAttribute("for"));
    }

    // ---------------------------------------------------------------------------------
    // Sorting. Runa sorts by clicking a column header, and so does this: one press per
    // column that says something about the variable, all eight of them, the last four
    // from Fhi.Metadata-0ayti on. The rules are Runa's — the API's own default ascending
    // to start with, the active field reverses, and any change goes back to page one.
    // Which column sorts by WHAT is the API's business and is asserted against the tokens
    // sent, in MuninExplorerClientTest; the cases here are about the row of headers.
    // ---------------------------------------------------------------------------------

    // SortControl, SortButtons and ClickSort come from SortHeader, which ShareableStateTest
    // presses sorts through too. The selector and the "whatever direction suffix it carries"
    // matching live there, once, with the note on why both are scoped to the header.

    [Fact]
    public void Render_WhenNoSortIsChosen_ThenTheApisOwnOrderIsAskedForAscending()
    {
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));

        var cut = RenderWith(client);

        Assert.Equal(SortField.Default, client.LastSort);
        Assert.Equal(SortDirection.Ascending, client.LastDirection);

        // The curated order is not a name sort, so no header claims it (Fhi.Metadata-bgvdh).
        Assert.Equal("Navn", SortButtons(cut)[0].TextContent);
        Assert.Empty(cut.FindAll("[role=columnheader][aria-sort]"));
    }

    [Fact]
    public void Sort_WhenNameIsPressed_ThenANameSortIsAskedForRatherThanTheDefaultOrder()
    {
        // Fhi.Metadata-bgvdh (ADO 121360): pressing Navn from the opening order used to reverse the
        // default order instead, and ascending it sent no sort at all — so the list stayed curated.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickSort(cut, "Navn");

        Assert.Equal(SortField.Name, client.LastSort);
        Assert.Equal(SortDirection.Ascending, client.LastDirection);
        Assert.Equal("Navn ↑", SortButtons(cut)[0].TextContent);
        Assert.Equal("ascending", cut.Find("[role=columnheader][aria-sort]").GetAttribute("aria-sort"));

        ClickSort(cut, "Navn");

        Assert.Equal(SortField.Name, client.LastSort);
        Assert.Equal(SortDirection.Descending, client.LastDirection);
    }

    [Fact]
    public void Render_Always_ThenTheDefaultOrderIsNotLabelledAsANameSort()
    {
        // The list opens in the curated order (SortField.Default), not by name: `name` is an
        // alphabetical sort only when Navn is pressed (Fhi.Metadata-bgvdh). So the Navn header
        // carries no arrow here, and the status line names the order as Standard, not Navn.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        var labels = SortButtons(cut).Select(k => k.TextContent).ToList();

        Assert.Equal(["Navn", "Kilde", "Datasamling", "Variabelgruppe", "Datatype", "Dataperiode"],
                     labels);
        Assert.Contains("sortert på Standard", cut.Find(".munin-explorer-results__toolbar > p.caption").TextContent);
    }

    [Fact]
    public void Render_WhenEveryColumnIsOnScreen_ThenEverySortFieldTheContractOffersHasAButton()
    {
        // ResultHeader writes each header cell out by hand with a literal SortField, so the row
        // CAN fall behind the enum — this count is what catches it. A member added to SortField
        // with no cell to press it fails here, and the fix is a cell rather than a longer list.
        //
        // Every column on first: some start off, and counting the default state would pin a
        // smaller number against the enum's and say nothing about either.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        TurnEveryColumnOn(cut);

        Assert.Equal(HeaderSortFields.Length, SortButtons(cut).Count);
    }

    [Theory]
    [InlineData("Kilde", SortField.Kilde)]
    [InlineData("Datasamling", SortField.Datasamling)]
    [InlineData("Variabelgruppe", SortField.Variabelgruppe)]
    [InlineData("Datatype", SortField.DataType)]
    [InlineData("Dataperiode", SortField.DataPeriod)]
    public void Sort_WhenAnotherFieldIsChosen_ThenThatFieldIsFetchedAscending(string label, SortField expected)
    {
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickSort(cut, label);

        Assert.Equal(expected, client.LastSort);
        Assert.Equal(SortDirection.Ascending, client.LastDirection);
        Assert.Equal(2, client.Calls); // initial load + this one
    }

    [Theory]
    [InlineData("Kode", SortField.Code)]
    [InlineData("Status", SortField.Status)]
    public void Sort_WhenAColumnThatStartsOffIsShownAndPressed_ThenThatFieldIsFetchedAscending(
        string label, SortField expected)
    {
        // The two columns a reader has to ask for before they can order by them: Kode is seeded
        // hidden and Status follows the historical filter until pressed. Their headers are worth
        // a case of their own because showing the column is the only way to reach the press, and
        // an ordering offered nowhere the reader can get to is the defect over again.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ToggleColumn(cut, label);
        ClickSort(cut, label);

        Assert.Equal(expected, client.LastSort);
        Assert.Equal(SortDirection.Ascending, client.LastDirection);
    }

    [Fact]
    public void Sort_WhenEveryColumnIsOnScreen_ThenTheHeadersOfferTheOrdersInRunasColumnOrder()
    {
        // SortField's remarks name the order a control should offer: Name first, then Code through
        // DataPeriod by value. Pressed in DOM order and read back from what each header asked the
        // API for, so a header wired to the wrong member fails here.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        TurnEveryColumnOn(cut);

        var pressed = new List<SortField>();

        for (var at = 0; at < HeaderSortFields.Length; at++)
        {
            // Re-found on every pass: each press re-renders the row, so a node held across one is
            // stale. Pressing the already-active header only reverses the direction, which leaves
            // the field it reports unchanged.
            SortButtons(cut)[at].Click();
            pressed.Add(client.LastSort);
        }

        Assert.Equal(HeaderSortFields, pressed);
    }

    // Runa's column order: Name first, where its column is, though its value is last; Default,
    // the order a list opens in, has no header (Fhi.Metadata-bgvdh).
    private static SortField[] HeaderSortFields =>
        [SortField.Name, .. Enum.GetValues<SortField>().Where(sort => sort is not (SortField.Default or SortField.Name))];

    [Fact]
    public void Sort_WhenEachColumnIsPressedInTurn_ThenOnlyThatOneCarriesAriaSort()
    {
        // The rule for all eight at once rather than for one of them: aria-sort says which column
        // the rows are ordered by, so two of them carrying it says nothing, and the attribute
        // landing on a cell other than the one pressed says something false. A newly sortable
        // header wired up by hand could do either.
        //
        // What this cannot see is a browser RESOLVING the attribute: bUnit builds no accessibility
        // tree and applies no stylesheet. Nothing headless in this repository does either —
        // Chrome's own tree, over CDP, exposes no sort property at all — so the comment above the
        // Table_* cases below is where the hand measurement of that half is recorded, and the
        // cell's role is the part of it that IS asserted, right here.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        TurnEveryColumnOn(cut);

        // Navn is the column the list arrives sorted on, so a first press there REVERSES rather
        // than starting a new ordering. One press elsewhere first puts every label in the loop on
        // the same footing: a column that was not already active starts ascending.
        ClickSort(cut, "Kilde");

        foreach (var label in new[]
                 {
                     "Navn", "Kode", "Kilde", "Datasamling", "Variabelgruppe",
                     "Datatype", "Status", "Dataperiode"
                 })
        {
            ClickSort(cut, label);

            var sorted = Assert.Single(cut.FindAll("[aria-sort]"));

            Assert.Equal("columnheader", sorted.GetAttribute("role"));
            Assert.Equal("ascending", sorted.GetAttribute("aria-sort"));
            Assert.StartsWith(label, sorted.TextContent);

            // And reversing it moves the direction without multiplying the attribute.
            ClickSort(cut, label);

            sorted = Assert.Single(cut.FindAll("[aria-sort]"));

            Assert.Equal("descending", sorted.GetAttribute("aria-sort"));
            Assert.StartsWith(label, sorted.TextContent);
        }
    }

    [Fact]
    public void Sort_WhenEachColumnIsPressedInTurn_ThenTheAnnouncementNamesThatColumnsOwnWord()
    {
        // Texts.FieldLabel is a second switch over the members the header row writes out by hand.
        // A MISSING arm throws during the render and is caught above; a WRONG one — the one-token
        // Status => FieldDataType — renders, and announces another column's word to a screen reader.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        TurnEveryColumnOn(cut);

        foreach (var label in new[]
                 {
                     "Navn", "Kode", "Kilde", "Datasamling", "Variabelgruppe", "Datatype", "Status", "Dataperiode"
                 })
        {
            ClickSort(cut, label);

            Assert.Equal(label, AnnouncedSortField(cut));
        }
    }

    /// <summary>The field the live region says the list is ordered by, out of "…, sortert på X, Y".</summary>
    private static string AnnouncedSortField(IRenderedComponent<VariableSearch> cut)
    {
        const string Names = "sortert på ";

        var line = StatusLine(cut);
        var at = line.IndexOf(Names, StringComparison.Ordinal);

        Assert.True(at >= 0, $"The status line named no sort field at all: '{line}'");

        var field = line[(at + Names.Length)..];
        var ends = field.IndexOf(',');

        Assert.True(ends >= 0, $"The status line's sort field ran to the end of the line: '{line}'");

        return field[..ends];
    }

    [Fact]
    public void Render_WhenEveryColumnIsOnScreen_ThenEveryColumnHeaderIsABareButtonInTheTabOrder()
    {
        // WCAG 2.1.1, and the half of it a render tree can actually answer. Enter and Space on a
        // <button> are the browser's own activation, so what has to hold here is that nothing
        // takes them away: a real <button type="button">, no tabindex moving it out of the tab
        // order, no aria-disabled, and no keydown handler of ours to swallow the Space — which is
        // what MissingEventHandlerException is asserting. A header built as a <div onclick> would
        // pass every other case in this file and be unreachable without a mouse.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        TurnEveryColumnOn(cut);

        Assert.Equal(HeaderSortFields.Length, SortButtons(cut).Count);

        foreach (var button in SortButtons(cut))
        {
            Assert.Equal("button", button.LocalName);
            Assert.Equal("button", button.GetAttribute("type"));
            Assert.False(button.HasAttribute("tabindex"));
            Assert.False(button.HasAttribute("disabled"));
            Assert.False(button.HasAttribute("aria-disabled"));
            Assert.Throws<MissingEventHandlerException>(() => button.KeyDown("Enter"));
            Assert.Throws<MissingEventHandlerException>(() => button.KeyDown(" "));
        }
    }

    [Fact]
    public void Sort_WhenTheApiAnswers_ThenTheRowsKeepTheOrderItSentThem()
    {
        // The reason nothing in this package compares two rows, and the reason the Dataperiode and
        // Datatype columns could be made sortable without a comparison being written here at all.
        //
        // Both halves of that are in this one payload. The periods are deliberately out of order as
        // TEXT — the 2021 row comes first and the 1999 row second — so a client-side re-sort of the
        // displayed range would be visible as the two swapping. And the names run Z, Æ, Ø, Å, which
        // is their Norwegian order and not their code-point order: Å is U+00C5 and sorts before Æ
        // and Ø ordinally, so an ordinal comparison anywhere on this path would move Årstall up to
        // second and this case would catch it.
        var rows = new[]
        {
            Period(Variable("Zink", "K1"), 2021, null),
            Period(Variable("Ærlighet", "K2"), 1999, 2004),
            Period(Variable("Økonomi", "K3"), 2010, null),
            Period(Variable("Årstall", "K4"), null, null),
        };

        var cut = RenderWith(new FakeClient(OnePage(rows)));

        ClickSort(cut, "Dataperiode");

        const string names = "button.munin-explorer-dataitem-main__name"
                             + " .munin-explorer-dataitem-main__column__text";

        Assert.Equal(["Zink", "Ærlighet", "Økonomi", "Årstall"],
                     cut.FindAll(names).Select(c => c.TextContent.Trim()));
    }

    [Fact]
    public void Sort_WhenTheActiveFieldIsChosenAgain_ThenTheDirectionReverses()
    {
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickSort(cut, "Navn");
        ClickSort(cut, "Navn");

        Assert.Equal(SortField.Name, client.LastSort);
        Assert.Equal(SortDirection.Descending, client.LastDirection);
        Assert.Equal("Navn ↓", SortButtons(cut)[0].TextContent);

        ClickSort(cut, "Navn");

        Assert.Equal(SortDirection.Ascending, client.LastDirection);
    }

    [Fact]
    public void Sort_WhenANewFieldIsChosenAfterDescending_ThenItStartsAscendingAgain()
    {
        // Runa's rule: a new column always starts ascending rather than inheriting the direction
        // of the one before it.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickSort(cut, "Navn");    // ascending
        ClickSort(cut, "Navn");    // descending
        ClickSort(cut, "Kilde");   // a different field

        Assert.Equal(SortField.Kilde, client.LastSort);
        Assert.Equal(SortDirection.Ascending, client.LastDirection);
    }

    [Fact]
    public void Sort_WhenTheOrderChanges_ThenTheFirstPageIsFetchedAgain()
    {
        // Reordering renumbers every page, so page 7 of the old order is not page 7 of the new one.
        // There is no pager yet (bead Fhi.Metadata-l9l2n.12), which is exactly why this is pinned
        // now: the reset has to already be in place when one arrives.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickSort(cut, "Datasamling");

        Assert.Equal(1, client.LastPage);
    }

    [Fact]
    public void Sort_WhenAFetchIsAlreadyRunning_ThenTheClickIsIgnored()
    {
        // The buttons are never disabled, like the submit button, because disabling the
        // element that has focus drops focus to <body>. Changing the state and skipping the fetch
        // would leave a button claiming an order the list is not in, so the guard comes first.
        var client = new SlowClient();
        var cut = RenderWith(client);

        ClickSort(cut, "Kilde");

        Assert.Equal(1, client.Calls);
        Assert.Equal("Navn", SortButtons(cut)[0].TextContent);
    }

    [Fact]
    public void Sort_WhenTheFetchFails_ThenTheOrderRollsBackToTheOneTheListIsActuallyIn()
    {
        // The buttons and the status line describe the order the list is in, and a failed fetch
        // delivered no order at all. Left moved, the state would have them claim one the API never
        // returned — and pressing the same button again would take the reversal branch and ask for
        // descending, leaving no way back to the ascending fetch that just failed short of cycling
        // twice. Same invariant as the _laster guard, on the path that guard cannot see.
        var client = new FailingClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickSort(cut, "Kilde");

        Assert.Equal(SortField.Kilde, client.LastSort);
        Assert.Contains("Kunne ikke hente variabler", cut.Markup);
        Assert.Equal("Navn", SortButtons(cut)[0].TextContent);
        Assert.DoesNotContain(SortButtons(cut), k => k.HasAttribute("aria-current"));

        ClickSort(cut, "Kilde"); // the same retry, not its reversal

        Assert.Equal(SortField.Kilde, client.LastSort);
        Assert.Equal(SortDirection.Ascending, client.LastDirection);
        Assert.Equal(3, client.Calls);
    }

    [Fact]
    public void Sort_WhenTheBoxHoldsTextNobodySubmitted_ThenSortingDoesNotSearchForIt()
    {
        // A sort click blurs the field first — the same ordering the Søk button relies on — so the
        // change event has already written the box's contents to _sok by the time the click is
        // handled. Fetching with that would run a search nobody asked for, and the status line
        // would then describe the accidental search instead of saying anything had moved.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client, b => b.Add(c => c.Search, "tale"));

        cut.Find(".searchbox__freetext").Change("noe helt annet");
        ClickSort(cut, "Kilde");

        Assert.Equal("tale", client.LastSearch);
        Assert.Contains("«tale»", cut.Find("p[role='status']").TextContent);
    }

    [Fact]
    public void Sort_Always_ThenTheHostIsNotToldTheSearchChanged()
    {
        // SearchChanged is the host's URL contract, and sorting is not searching. Raising it here
        // would put text the user never submitted into the host's URL.
        var reported = new List<string?>();
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                            b => b.Add(c => c.Search, "tale")
                                  .Add(c => c.SearchChanged, (string? s) => reported.Add(s)));

        reported.Clear(); // the initial load's own notification

        cut.Find(".searchbox__freetext").Change("noe helt annet");
        ClickSort(cut, "Kilde");

        Assert.Empty(reported);
    }

    [Fact]
    public void Sort_WhenTheLanguageIsEn_ThenTheSortControlIsEnglishToo()
    {
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                            b => b.Add(c => c.Language, "en"));

        var labels = SortButtons(cut).Select(k => k.TextContent).ToList();

        Assert.Equal(["Name", "Source", "Data collection", "Variable group", "Data type", "Data period"],
                     labels);
        Assert.NotNull(cut.Find($"{SortControl} .munin-explorer-data-list__item__row--header"));
    }

    // ---------------------------------------------------------------------------------
    // SearchChanged — the host's URL contract. The Search/SearchChanged pair gives a host
    // @bind-Search, and helsedata's CMS host is what turns that into a shareable link, so when
    // it fires is part of the contract rather than an implementation detail.
    // ---------------------------------------------------------------------------------

    [Fact]
    public void Search_WhenTheUserSearches_ThenTheHostIsToldWhatWasSearchedFor()
    {
        var reported = new List<string?>();
        var cut = RenderWith(new FakeClient(OnePage()),
                            b => b.Add(c => c.SearchChanged, (string? s) => reported.Add(s)));

        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        // The initial load reports the parameter it was given, then the search reports itself.
        Assert.Equal([null, "svelging"], reported);
    }

    [Fact]
    public void Search_WhenTheFetchFailsOnASearch_ThenTheHostIsStillToldWhatWasSearchedFor()
    {
        // Unconditional, as the parameter's own doc says. A host whose URL kept the previous query
        // after a failed search would hand out a link that reloads into a different search than
        // the box on screen is showing.
        var reported = new List<string?>();
        var cut = RenderWith(new FailingClient(),
                            b => b.Add(c => c.SearchChanged, (string? s) => reported.Add(s)));

        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        Assert.Contains("Kunne ikke hente variabler", cut.Markup);
        Assert.Equal([null, "svelging"], reported);
    }

    [Fact]
    public void Search_WhenTheHostsOwnHandlerThrows_ThenItDoesNotEscapeIntoTheHost()
    {
        // The handler this exists for is a NavigationManager call or a CMS URL rewrite, which is
        // exactly the kind that throws. Unhandled it would propagate out of Blazor's event
        // dispatch — and out of the initial render, since OnInitializedAsync runs this path too —
        // which in helsedata's legacy Blazor Server host tears down the circuit for the whole CMS
        // page. Nothing is shown to the reader either: the search itself worked, and reporting a
        // host bug as "Kunne ikke hente variabler" would blame the API for it.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));

        var cut = RenderWith(client,
                            b => b.Add<string?>(c => c.SearchChanged,
                                                _ => throw new InvalidOperationException("vertsfeil")));

        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        Assert.Equal("svelging", client.LastSearch);
        Assert.DoesNotContain("Kunne ikke hente variabler", cut.Markup);
        Assert.Single(cut.FindAll("ul.munin-explorer-data-list > li"));
    }

    [Fact]
    public void Search_WhenTheHostChangesSearchOrPageAfterTheFirstRender_ThenNothingIsFetched()
    {
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client, b => b.Add(c => c.Search, "tale"));
        var calls = client.Calls;

        cut.Render(b => b.Add(c => c.Search, "røyk").Add(c => c.Page, 3));

        Assert.Equal(calls, client.Calls);
        Assert.Equal("tale", client.LastSearch);
        Assert.Equal(1, client.LastPage);
    }

    // ---------------------------------------------------------------------------------
    // Accessibility. helsedata.no is a public-sector site, so WCAG 2.1 AA is a legal
    // requirement there — and this is our markup on their page. Each test below pins one
    // property a screen-reader or keyboard user depends on, so it cannot quietly go away.
    // ---------------------------------------------------------------------------------

    [Fact]
    public void Sort_WhenTheOrderChanges_ThenTheStatusLineSaysWhatTheListIsOrderedBy()
    {
        // There are no column headers, so there is no aria-sort to carry this. The chosen order
        // rides on the status line instead — already a polite, atomic live region, so changing the
        // sentence is what announces the new ordering.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        Assert.Contains("sortert på Standard, stigende", cut.Find("p[role='status']").TextContent);

        ClickSort(cut, "Kilde");

        Assert.Contains("sortert på Kilde, stigende", cut.Find("p[role='status']").TextContent);

        ClickSort(cut, "Kilde");

        Assert.Contains("sortert på Kilde, synkende", cut.Find("p[role='status']").TextContent);
    }

    [Fact]
    public void Render_WhenTheSearchHasHits_ThenTheListNameNamesTheOrderingToo()
    {
        // The table's accessible name is the same sentence as the status line, so the two cannot
        // drift apart and say the result is ordered two different ways. It moved off the <ul> when
        // the list became the table's body rowgroup: one element names the whole thing, and a
        // named rowgroup inside a named table has the sentence read out twice.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        Assert.Contains("sortert på Standard, stigende",
                        cut.Find(".munin-explorer-data-list__result[role='table']").GetAttribute("aria-label")!);
    }

    [Fact]
    public void Render_Always_ThenOnlyTheActiveSortFieldIsMarked()
    {
        // aria-current rather than aria-pressed: pressing the active button does not release it,
        // it reverses the direction, and a toggle that never toggles off misdescribes itself.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        Assert.DoesNotContain(SortButtons(cut), k => k.HasAttribute("aria-current"));

        ClickSort(cut, "Kilde");

        var marked = SortButtons(cut).Where(k => k.HasAttribute("aria-current")).ToList();

        Assert.Equal("Kilde ↑", Assert.Single(marked).TextContent);
        Assert.Equal("true", marked[0].GetAttribute("aria-current"));
    }

    [Fact]
    public void Render_WhenThereAreNoHits_ThenTheSortControlStaysAnyway()
    {
        // Removing the control after a search that found nothing would take the button the user
        // just pressed out of the document, dropping focus to <body> — the same failure the Søk
        // button is never disabled to avoid.
        var cut = RenderWith(new FakeClient(OnePage()));

        // That the row survives at all, not how long it is: how many headers are drawn is the
        // picker's business and is pinned where the picker is.
        Assert.NotEmpty(SortButtons(cut));
    }

    [Fact]
    public void Render_Always_ThenTheSortFieldsAreGroupedAndNamed()
    {
        // The grouping used to be a fieldset with a legend reading "Sorter etter". It is a column
        // header row now, which is what both helsedata and Runa use: each button names its own
        // column, so the group needs no separate name. What still has to hold is that they are
        // real buttons and that the header sits above the list rather than floating beside it.
        var cut = RenderWith(new FakeClient(OnePage()));

        Assert.NotNull(cut.Find($"{SortControl} .munin-explorer-data-list__item__row--header"));
        Assert.All(SortButtons(cut), k => Assert.Equal("button", k.GetAttribute("type")));
    }

    [Fact]
    public void Render_Always_ThenTheStatusLineIsAPoliteAtomicStatusRegion()
    {
        var cut = RenderWith(new FakeClient(OnePage()));

        var status = cut.Find("p[role='status']");

        // role + aria-live together, because older screen readers honour one or the other.
        // aria-atomic so the whole sentence is read: hearing "12" on its own is not news.
        Assert.Equal("status", status.GetAttribute("role"));
        Assert.Equal("polite", status.GetAttribute("aria-live"));
        Assert.Equal("true", status.GetAttribute("aria-atomic"));
    }

    // ---------------------------------------------------------------------------------
    // The column picker. Runa's rules, not helsedata's: Navn is always on screen, the other
    // seven can be turned off one at a time, and the last one left refuses. The choice is not
    // persisted and is not in the host's URL — Runa loses it on a refresh too, and whether it
    // should be remembered is a decision of its own.
    // ---------------------------------------------------------------------------------

    /// <summary>The picker's checkboxes, in the order it lists them.</summary>
    private static IReadOnlyList<IElement> ColumnToggles(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("[aria-labelledby^='munin-explorer-columns-toggle-'] input[type=checkbox]");

    /// <summary>A checkbox's column, which is the label beside it rather than its own text.</summary>
    private static string ColumnName(IElement toggle) =>
        toggle.ParentElement!.TextContent.Trim();

    /// <summary>Whether the column is on screen, as the rendered attribute has it.</summary>
    private static bool Ticked(IElement toggle) => toggle.HasAttribute("checked");

    /// <summary>The toggle for one named column, refetched so it is never a stale node.</summary>
    private static IElement ColumnToggle(IRenderedComponent<VariableSearch> cut, string label) =>
        ColumnToggles(cut).Single(b => ColumnName(b) == label);

    /// <remarks>
    /// <c>Change</c> and not <c>Click</c>: bUnit raises MissingEventHandlerException for a click
    /// on an element handling only <c>onchange</c>, and names the event it does handle.
    /// </remarks>
    private static void ToggleColumn(IRenderedComponent<VariableSearch> cut, string label)
    {
        var box = ColumnToggle(cut, label);

        box.Change(!Ticked(box));
    }

    /// <summary>Every column the picker has not already got on screen.</summary>
    /// <remarks>
    /// Named rather than held, since each tick re-renders the picker and a node carried across
    /// that render is stale. Swept rather than by name because <see cref="ToggleColumn"/> toggles
    /// rather than ensures-on, so naming today's two would hide one the day a default moves.
    /// </remarks>
    private static void TurnEveryColumnOn(IRenderedComponent<VariableSearch> cut)
    {
        foreach (var label in ColumnToggles(cut).Where(box => !Ticked(box)).Select(ColumnName).ToList())
        {
            ToggleColumn(cut, label);
        }
    }

    [Fact]
    public void Render_Always_ThenThePickerOffersRunasSevenColumnsAndNotTheName()
    {
        // Runa's set, in Runa's order. It is deliberately not helsedata's five: the variable page
        // is the thing this component REPLACES, so it decides how a row looks and Runa decides
        // what a row says. Navn is missing on purpose — it is the row's disclosure button as well
        // as its first column, so turning it off would take the control that opens the panel away.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        Assert.Equal(
            ["Kode", "Kilde", "Datasamling", "Variabelgruppe", "Datatype", "Status", "Dataperiode"],
            ColumnToggles(cut).Select(ColumnName));
    }

    [Fact]
    public void Render_Always_ThenEveryColumnButKodeAndStatusStartsOnScreen()
    {
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        // Two exceptions, for two different reasons. Kode is off because a code does not help a
        // reader choose a variable and is the widest column in the row — it is in the open panel
        // and in the picker instead. Status is the filter's doing rather than the picker's: with
        // historical variables excluded every row would say "Active", and a column that says the
        // same word on every row is furniture. See ShowStatusColumn.
        Assert.Equal([false, true, true, true, true, false, true],
                     ColumnToggles(cut).Select(Ticked));
        Assert.NotNull(cut.Find(".munin-explorer-dataitem-main__dataCollection"));
    }

    [Fact]
    public void Columns_WhenAColumnIsTurnedOff_ThenBothItsHeaderAndItsCellsGo()
    {
        // Both, or neither. helsedata's row is a flex container and the header row is a second
        // one beside it, so a header cell left behind by its values does not merely look odd —
        // every column after it in every row sits under the wrong name.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        ToggleColumn(cut, "Kilde");

        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-header__source"));
        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-main__source"));
        Assert.False(Ticked(ColumnToggle(cut, "Kilde")));
    }

    [Fact]
    public void Columns_WhenTheListIsFirstDrawn_ThenTheCodeIsNotAColumnButIsInTheOpenPanel()
    {
        // The three states the code has to be in, asserted together because the whole change is
        // that they differ: gone from the hit list, still reachable, and still offered. A code
        // identifies a variable rather than helping anyone choose one, and it is the widest of the
        // eight columns, so the width goes to the name and the datasamling.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "V_ALS.F1.TALE"))));

        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-header__code"));
        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-main__code"));
        Assert.False(Ticked(ColumnToggle(cut, "Kode")));

        // Offered, and it comes on when pressed — a picker entry that did nothing would be worse
        // than not offering the column at all.
        ToggleColumn(cut, "Kode");

        Assert.NotNull(cut.Find(".munin-explorer-dataitem-header__code"));
        Assert.Equal("V_ALS.F1.TALE", CellText(cut, "code"));

        ToggleColumn(cut, "Kode");

        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-main__code"));
    }

    /// <summary>The text of one named column's cell in the first result row.</summary>
    private static string CellText(IRenderedComponent<VariableSearch> cut, string key) =>
        cut.Find($".munin-explorer-dataitem-main__{key} .munin-explorer-dataitem-main__column__text")
           .TextContent;

    [Fact]
    public void Columns_WhenOneIsTurnedOffAndOnAgain_ThenEveryCellStillHoldsItsOwnValue()
    {
        // The cells are built with explicit sequence numbers, which Blazor uses positionally to
        // diff one render against the next. A number that repeats or goes backwards patches one
        // column's node with another's — and only from the second render, never the first.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "V_ALS.F1.TALE") with
        {
            KildeShortName = "ALS",
            VariabelgruppeName = "Bakgrunn"
        })));

        // Kode first, because it starts off: the sequence numbers have to hold for the cell that
        // arrives late as much as for the ones that were there from the first render.
        ToggleColumn(cut, "Kode");
        ToggleColumn(cut, "Kilde");
        ToggleColumn(cut, "Kilde");

        Assert.Equal("V_ALS.F1.TALE", CellText(cut, "code"));
        Assert.Equal("ALS", CellText(cut, "source"));
        Assert.Equal("Inklusjon", CellText(cut, "dataCollection"));
        Assert.Equal("Bakgrunn", CellText(cut, "theme"));

        // The hidden field name travels with the value, not with the position it was drawn in.
        Assert.Equal("Datasamling: ",
                     cut.Find(".munin-explorer-dataitem-main__dataCollection .screenreader-only").TextContent);
    }

    [Fact]
    public void Columns_WhenAColumnIsTurnedOffAndOnAgain_ThenItComesBack()
    {
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        ToggleColumn(cut, "Variabelgruppe");
        ToggleColumn(cut, "Variabelgruppe");

        Assert.NotNull(cut.Find(".munin-explorer-dataitem-main__theme"));
        Assert.True(Ticked(ColumnToggle(cut, "Variabelgruppe")));
    }

    [Fact]
    public void Columns_WhenDatasamlingIsPressed_ThenItRefusesToHideAndSaysWhy()
    {
        // Two rows of one variable differ by their datasamling alone (Fhi.Metadata-d07al.1), so it
        // is locked on, and with it on no other column is ever the last one left.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        foreach (var column in new[] { "Kilde", "Variabelgruppe", "Datatype", "Dataperiode" })
        {
            ToggleColumn(cut, column);
        }

        var locked = ColumnToggle(cut, "Datasamling");

        // Inert rather than disabled, the same treatment the pager's buttons get: `disabled` would
        // take it out of the tab order, so the one column a reader might ask about would be the
        // one they could not reach.
        Assert.Equal("true", locked.GetAttribute("aria-disabled"));
        Assert.False(locked.HasAttribute("disabled"));
        Assert.Equal(
            ["Datasamling"],
            ColumnToggles(cut).Where(box => box.GetAttribute("aria-disabled") == "true").Select(ColumnName));

        var hint = locked.GetAttribute("aria-describedby");
        Assert.Equal("Datasamling vises alltid, fordi den skiller radene for samme variabel.", cut.Find($"#{hint}").TextContent);

        // A render tree never experiences the browser flipping the box before the handler runs, so
        // deleting SetUpdatesAttributeName("checked") leaves this file green. Measured in a browser
        // instead, on Fhi.Metadata-f6az7; the missing guard is Fhi.Metadata-1s7z1.
        locked.Change(!Ticked(locked));

        Assert.True(Ticked(ColumnToggle(cut, "Datasamling")));
        Assert.Equal("Inklusjon", CellText(cut, "dataCollection"));
    }

    [Fact]
    public void Columns_WhenEverythingElseIsOff_ThenTheNameColumnIsStillThere()
    {
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        foreach (var column in new[] { "Kilde", "Variabelgruppe", "Datatype", "Dataperiode" })
        {
            ToggleColumn(cut, column);
        }

        Assert.NotNull(cut.Find("button.munin-explorer-dataitem-main__name"));
        Assert.NotNull(cut.Find(".munin-explorer-dataitem-header__name"));
    }

    [Fact]
    public void Columns_WhenEveryOptionalOneIsOn_ThenEveryCellNameIsOneSomeStylesheetDefines()
    {
        // The column cells are the only class names the package composes at runtime -
        // $"munin-explorer-dataitem-main__{key}" and $"sortable-header
        // munin-explorer-dataitem-header__{key}" - and neither guard could see them.
        //
        // The shell guard reads literals out of src/, finds only the
        // munin-explorer-dataitem-main__ stem, and drops it, correctly: a stem is not a name. And
        // the Orphans call further down renders the DEFAULT column set, which leaves Kode and
        // Status out until a reader turns them on. So the composed names went unchecked from both
        // directions.
        //
        // That was harmless while they were helsedata's names, listed in host-class-names.txt and
        // styled by their stylesheet. After the rename they are ours, the sample stylesheet is the
        // only thing that defines them, and an unstyled name is the failure this repo has now hit
        // twice. Rendering with every optional column on is what makes them exist to be checked.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        foreach (var column in new[] { "Kode", "Status" })
        {
            ToggleColumn(cut, column);
        }

        Assert.Equal([], HostClassNames.Orphans(HostClassNames.Of(cut.FindAll("[class]"))));
    }

    [Fact]
    public void Columns_WhenStatusIsTurnedOnByHand_ThenItIsDrawnDespiteTheFilter()
    {
        // The filter decides where Status STARTS, not where it stays. A reader who wants the
        // column anyway can have it: otherwise the picker would show a choice that does nothing,
        // which is worse than not offering it.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-main__status"));

        ToggleColumn(cut, "Status");

        Assert.NotNull(cut.Find(".munin-explorer-dataitem-main__status"));
        Assert.NotNull(cut.Find(".munin-explorer-dataitem-header__status"));
    }

    [Fact]
    public void Columns_WhenStatusIsTurnedOffByHand_ThenTheFilterDoesNotPutItBack()
    {
        // The other direction of the same press, and the one the flag exists for: with historical
        // variables in the list the filter is drawing Status, so turning it off has to record that
        // the reader has chosen as well as hide it. Without the record the press is a visible
        // no-op — the box unticks over a column that is still on screen — and every
        // later trip through the filter puts it back.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        ClickFacet(cut, "Vis historiske");

        Assert.NotNull(cut.Find(".munin-explorer-dataitem-main__status"));

        ToggleColumn(cut, "Status");

        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-main__status"));
        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-header__status"));
        Assert.False(Ticked(ColumnToggle(cut, "Status")));

        // And it stays off through the filter that used to own it: their choice wins from here.
        ClickFacet(cut, "Vis historiske");
        ClickFacet(cut, "Vis historiske");

        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-main__status"));
        Assert.False(Ticked(ColumnToggle(cut, "Status")));
    }

    [Fact]
    public void Columns_WhenHistoricalVariablesAreIncluded_ThenStatusStartsOnScreen()
    {
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                             b => b.Add(c => c.Filter, new VariableFilter { IncludeHistorical = true }));

        Assert.True(Ticked(ColumnToggle(cut, "Status")));
        Assert.NotNull(cut.Find(".munin-explorer-dataitem-main__status"));
    }

    /// <summary>A row with every column filled, so no cell falls back to "Ikke oppgitt".</summary>
    private static VariableSummary FilledRow() => Variable("1. Tale", "KODE") with
    {
        KildeShortName = "ALS",
        VariabelgruppeName = "Diagnose",
        DataType = "1",
        VersionStatus = "Active"
    };

    private static IElement Cell(IRenderedComponent<VariableSearch> cut, string key) =>
        cut.Find($".munin-explorer-dataitem-main__{key} .munin-explorer-dataitem-main__column__text");

    /// <summary>The columns whose values are the catalogue's Norwegian keep their marking.</summary>
    private static void AssertCatalogueCellsMarkedNorwegian(IRenderedComponent<VariableSearch> cut)
    {
        foreach (var key in new[] { "source", "dataCollection", "theme" })
        {
            Assert.NotNull(Cell(cut, key).QuerySelector("span[lang='no']"));
        }

        // A code is an identifier, not Norwegian to pronounce (CatalogueProperties.Foreign, Fhi.Metadata-e1qeo).
        Assert.Empty(Cell(cut, "code").QuerySelectorAll("[lang]"));
    }

    [Fact]
    public void Cells_WhenTheLanguageIsEn_ThenTheDataTypeCellIsNotMarkedNorwegian()
    {
        // The datatype name is resolved in the reader's language, so lang="no" would have an
        // English reader hear "String" in a Norwegian voice (Fhi.Metadata-13xf8).
        var cut = RenderWith(new FakeClient(OnePage(FilledRow())), b => b.Add(c => c.Language, "en"));
        TurnEveryColumnOn(cut);

        var cell = Cell(cut, "dataType");

        Assert.False(string.IsNullOrWhiteSpace(cell.TextContent));
        Assert.Empty(cell.QuerySelectorAll("[lang='no']"));
        AssertCatalogueCellsMarkedNorwegian(cut);
    }

    [Theory]
    [InlineData(null, "Active", "Aktiv")]
    [InlineData(null, "Historical", "Historisk")]
    // The lower-case rows prove the cell goes through Texts.VersionStatusLabel at all: the API's
    // own tokens already spell the English labels, so only a token differing in case — or, as
    // Norwegian-spelled "aktiv" and "historisk" do, in language — tells a translating row apart.
    [InlineData("en", "active", "Active")]
    [InlineData("en", "aktiv", "Active")]
    [InlineData("en", "historisk", "Historical")]
    [InlineData("en", "Active", "Active")]
    [InlineData("en", "Historical", "Historical")]
    // A token the map has not seen is shown as it arrived, and an absent one is the cell's usual
    // fallback — both the same as on the whole-variable page, which shares the map.
    [InlineData(null, "Draft", "Draft")]
    [InlineData(null, null, "Ikke oppgitt")]
    [InlineData("en", null, "Not specified")]
    public void Cells_WhenStatusIsTurnedOn_ThenItReadsTheTranslatedLabelAndIsNotMarkedNorwegian(
        string? language, string? token, string expected)
    {
        // A null language is the parameter left unset, which is the Norwegian default a host gets
        // without asking — not a language named "null".
        Action<ComponentParameterCollectionBuilder<VariableSearch>>? parameters = null;
        if (language is { } chosen)
        {
            parameters = b => b.Add(c => c.Language, chosen);
        }

        var cut = RenderWith(new FakeClient(OnePage(FilledRow() with { VersionStatus = token })), parameters);
        TurnEveryColumnOn(cut);

        var cell = Cell(cut, "status");

        Assert.Equal(expected, cell.TextContent.Trim());

        // Our own word in the reader's language, so the marking that keeps a Norwegian voice on
        // the catalogue's own text would be the wrong claim here (Fhi.Metadata-13xf8).
        Assert.Empty(cell.QuerySelectorAll("[lang='no']"));
        AssertCatalogueCellsMarkedNorwegian(cut);
    }

    [Fact]
    public void Columns_WhenTheListIsSearchedAgain_ThenTheChoiceSurvives()
    {
        // The choice belongs to the reader, not to the result. Rebuilding it on every search would
        // put back the columns they had just cleared away, on the page where they cleared them.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        ToggleColumn(cut, "Kilde");
        cut.Find("form").Submit();

        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-main__source"));
    }

    // ---------------------------------------------------------------------------------
    // Table semantics. Fhi.Metadata-3b1l4: the result list drew a grid of columns out of
    // <div>s and told assistive technology nothing about it — measured in Chrome's own
    // accessibility tree against the sample stylesheet, every row, column and header of it
    // resolved to `generic`, and the aria-sort on the sorted header sat on an element with no
    // role that may carry one. WCAG 1.3.1 and 4.1.2, both Level A.
    //
    // What these cases can and cannot prove is worth being precise about, because the bug they
    // guard hid behind exactly that gap. They assert the ATTRIBUTES are emitted and that the
    // structure they describe is well formed. They cannot assert that a browser resolves them,
    // since the CSS that lays this list out lives in Fhi.Helsedata.Stiler and bUnit applies no
    // stylesheet at all. That half was checked by hand, in Chrome, against both the sample
    // stylesheet and Stiler's own compiled main.css: `table`, `rowGroup`, `row`, `columnHeader`,
    // `rowHeader`, `cell` and `sortDirection=ascending` all appear in the internal accessibility
    // tree with `display: flex` applied. See the bead for the measurements.
    // ---------------------------------------------------------------------------------

    [Fact]
    public void Table_WhenTheSearchHasHits_ThenTheResultListExposesRowsAndColumns()
    {
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        var table = cut.Find(".munin-explorer-data-list__result[role='table']");

        // A header rowgroup and a body rowgroup, which is what <thead> and <tbody> are.
        Assert.Equal("rowgroup", table.QuerySelector(".munin-explorer-data-list__header")!.GetAttribute("role"));
        Assert.Equal("rowgroup", table.QuerySelector("ul.munin-explorer-data-list")!.GetAttribute("role"));

        // One header row of column headers, and one data row per result.
        Assert.Equal("row", cut.Find(".munin-explorer-dataitem-header").GetAttribute("role"));
        // Navn and the five optional columns that start on — Kode and Status start off. No
        // chevron column: the chevron is inside the name button (Fhi.Metadata-35w0p.78). Then the
        // open panel's own column, spoken only, so NVDA names it (Fhi.Metadata-mhqx0.19).
        Assert.Equal(7, cut.FindAll("[role='columnheader']").Count);
        Assert.Equal("Åpen variabel", cut.FindAll("[role='columnheader']")[^1].TextContent.Trim());

        var row = cut.Find("li.munin-explorer-data-list__item");

        Assert.Equal("row", row.GetAttribute("role"));

        // The name is the row's header, the way Kelda's <th scope="row"> is.
        Assert.Equal("rowheader",
                     row.QuerySelector(".munin-explorer-dataitem-main__name")!.GetAttribute("role"));
        // The five optional columns: one cell per header after the name's.
        Assert.Equal(5, row.QuerySelectorAll("[role='cell']").Length);

        // The two wrappers between the row and its cells are layout only. They have to say so, or
        // they sit in the tree as anonymous groups between a row and the columns it owns.
        Assert.Equal("none", row.QuerySelector(".munin-explorer-data-list__item__row")!.GetAttribute("role"));
        Assert.Equal("none", row.QuerySelector(".munin-explorer-dataitem-main")!.GetAttribute("role"));
    }

    [Fact]
    public void Table_WhenAColumnIsSorted_ThenAriaSortSitsOnAColumnHeader()
    {
        // The bug axe caught. aria-sort is allowed on columnheader and rowheader and nowhere else,
        // and the cell carrying it had no role at all — so the attribute was discarded and the
        // sort state was announced to nobody.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        ClickSort(cut, "Navn");

        var sorted = cut.Find("[aria-sort]");

        Assert.Equal("columnheader", sorted.GetAttribute("role"));
        Assert.Equal("ascending", sorted.GetAttribute("aria-sort"));

        ClickSort(cut, "Navn");

        sorted = cut.Find("[aria-sort]");

        Assert.Equal("columnheader", sorted.GetAttribute("role"));
        Assert.Equal("descending", sorted.GetAttribute("aria-sort"));
    }

    [Fact]
    public void Table_Always_ThenNothingButCellsSitsInsideARow()
    {
        // The rule that shaped the markup: a row owns cells and nothing else. It is why the name
        // and the save button are wrapped, why the two layout boxes wear role="none", and why the
        // open panel is a cell rather than a region loose in the rowgroup. Get it wrong and axe
        // reports aria-required-children — which is how the first attempt at this was caught.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        Toggles(cut)[0].Click();

        var cells = new[] { "cell", "columnheader", "rowheader" };
        var rows = cut.FindAll("[role='row']");

        // The header row and the one result row. Asserted, because a walk over no rows at all
        // passes without looking at anything.
        Assert.Equal(2, rows.Count);

        foreach (var row in rows)
        {
            Assert.NotEmpty(Owned(row));

            foreach (var owned in Owned(row))
            {
                Assert.Contains(owned.GetAttribute("role"), cells);
            }
        }

        // Every element a row owns, looking through the ones that stepped aside and past the ones
        // hidden from assistive technology — the same walk axe does.
        static IEnumerable<AngleSharp.Dom.IElement> Owned(AngleSharp.Dom.IElement element)
        {
            foreach (var child in element.Children)
            {
                if (child.GetAttribute("aria-hidden") == "true")
                {
                    continue;
                }

                if (child.GetAttribute("role") is "none" or "presentation")
                {
                    foreach (var deeper in Owned(child))
                    {
                        yield return deeper;
                    }

                    continue;
                }

                yield return child;
            }
        }
    }

    [Fact]
    public void Table_WhenARowIsOpen_ThenThePanelIsThatRowsLastCellAndStillARegion()
    {
        // The panel is the list item's second child, so the row has to start above both — and then
        // the panel is something a row owns, which may only be a cell. It is a bare wrapper rather
        // than a role on the panel itself so the panel goes on being the landmark that tells a
        // reader which variable they opened.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        Toggles(cut)[0].Click();

        var row = cut.Find("li.munin-explorer-data-list__item");
        var last = row.Children[^1];

        Assert.Equal("cell", last.GetAttribute("role"));
        Assert.False(last.HasAttribute("class"));
        Assert.Equal("region", last.Children[0].GetAttribute("role"));
        Assert.Contains("munin-explorer-detail", last.Children[0].ClassName!);
    }

    [Fact]
    public void Table_WhenThereIsAPager_ThenTheSkipLinkIsOutsideTheTable()
    {
        // It used to sit between the header row and the rows, which is inside the table now — and
        // a link is not something a table may own. Still in the results column, still beside the
        // list it skips.
        var cut = RenderWith(new FakeClient(ResultPage(40)));

        var link = cut.Find("a.munin-explorer-skiplink-pagination");

        Assert.Null(link.Closest("[role='table']"));
        Assert.NotNull(link.Closest(".munin-explorer-results"));
    }

    [Fact]
    public void Columns_WhenTheSortedColumnIsHidden_ThenTheOrderingStaysAndIsStillAnnounced()
    {
        // A decision rather than an oversight, and this is where it is written down. Hiding the
        // column the list is ordered by takes its header cell away, and with it the aria-sort and
        // the arrow — leaving the cell behind would put every row out of line with its own column,
        // which is the rule the header already obeys. The ordering itself is left alone: sorting is
        // server-side, so resetting it here would make a press in the picker fire a query and
        // reorder the list underneath the reader. Excel keeps a sort on a hidden column too.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickSort(cut, "Kilde");
        ClickSort(cut, "Kilde");

        var calls = client.Calls;

        ToggleColumn(cut, "Kilde");

        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-header__source"));
        Assert.Empty(cut.FindAll("[aria-sort]"));

        // The list is still in that order, nothing was re-fetched to get there, and the live
        // region still says so — which is what makes this survivable rather than silent.
        Assert.Equal(calls, client.Calls);
        Assert.Equal(SortField.Kilde, client.LastSort);
        Assert.Equal(SortDirection.Descending, client.LastDirection);
        Assert.Contains("sortert på Kilde, synkende", cut.Find("p[role='status']").TextContent);

        // And the way back is the control that took it away.
        ToggleColumn(cut, "Kilde");

        Assert.Equal("descending",
                     cut.Find(".munin-explorer-dataitem-header__source").GetAttribute("aria-sort"));
    }

    [Fact]
    public void Columns_WhenTheFilterTakesTheSortedStatusColumnAway_ThenTheOrderingStaysAndIsStillAnnounced()
    {
        // The same decision as the picker's route above, by the one route that is not the picker's:
        // until the reader ticks Status themselves it follows «Vis historiske», so it is the only
        // sorted header a control that says nothing about columns can take away.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickFacet(cut, "Vis historiske");
        ClickSort(cut, "Status");

        var calls = client.SearchCalls;

        ClickFacet(cut, "Vis historiske");

        // The header goes with the filter, aria-sort and the arrow with it.
        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-header__status"));
        Assert.Empty(cut.FindAll("[aria-sort]"));

        // The ordering does not: sorting is the API's, so dropping it here would reorder the list
        // underneath a reader who only asked to hide historical variables.
        Assert.Equal(SortField.Status, client.LastSort);
        Assert.Contains("sortert på Status", StatusLine(cut));

        // And the way back is the facet that took it away, not the picker.
        ClickFacet(cut, "Vis historiske");

        Assert.Equal("ascending",
                     cut.Find(".munin-explorer-dataitem-header__status").GetAttribute("aria-sort"));
        Assert.True(client.SearchCalls > calls);
    }

    [Theory]
    [InlineData(SortField.Code, "Kode", "code")]
    [InlineData(SortField.Status, "Status", "status")]
    public void Columns_WhenARestoredSortIsOnAColumnThatStartsOff_ThenThatColumnIsShownCarryingAriaSort(
        SortField sort, string label, string key)
    {
        // Both columns start off — Kode seeded, Status following the historical filter — so a link
        // ordered by either would otherwise open on a list with no header saying how it is ordered,
        // and no press of the reader's to explain it. (Fhi.Metadata-jqarq)
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))), b => b
            .Add(c => c.Sort, sort)
            .Add(c => c.Direction, SortDirection.Descending));

        var sorted = Assert.Single(cut.FindAll("[aria-sort]"));

        Assert.Contains($"munin-explorer-dataitem-header__{key}", sorted.ClassList);
        Assert.Equal("descending", sorted.GetAttribute("aria-sort"));
        Assert.NotEmpty(cut.FindAll($".munin-explorer-dataitem-main__{key}"));

        // The picker reads it as shown, so the reader's first press on it hides it rather than
        // appearing to do nothing.
        Assert.True(Ticked(ColumnToggle(cut, label)));
    }

    [Fact]
    public void Columns_WhenNoSortIsRestored_ThenKodeStaysOff()
    {
        // The seed still means what it says: only a sort on Kode brings it on.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-header__code"));
        Assert.False(Ticked(ColumnToggle(cut, "Kode")));
    }

    [Theory]
    [InlineData(SortField.Code, "Kode", "code")]
    [InlineData(SortField.Status, "Status", "status")]
    public void Columns_WhenARestoredSortColumnIsHiddenThroughThePicker_ThenTheOrderingStaysAndAriaSortGoes(
        SortField sort, string label, string key)
    {
        // Showing it is a restore's doing, not a rule that outvotes the picker: the reader's press
        // still wins, on ToggleColumn's terms — no refetch, the order kept and still announced.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client, b => b.Add(c => c.Sort, sort));
        var calls = client.Calls;

        ToggleColumn(cut, label);

        Assert.Empty(cut.FindAll($".munin-explorer-dataitem-header__{key}"));
        Assert.Empty(cut.FindAll("[aria-sort]"));
        Assert.False(Ticked(ColumnToggle(cut, label)));
        Assert.Equal(calls, client.Calls);
        Assert.Equal(sort, client.LastSort);
        Assert.Contains($"sortert på {label}", StatusLine(cut));
    }

    [Theory]
    [InlineData(SortField.Code, "code")]
    [InlineData(SortField.Status, "status")]
    public void Columns_WhenTheHostChangesSortToAColumnThatIsOffAfterTheFirstRender_ThenTheListIsReorderedAndThatColumnShown(
        SortField sort, string key)
    {
        // A host that moves the Sort parameter after mount — its own back button, say — reached no
        // fetch and no column before, so the list stayed in the old order under the new link.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);
        var calls = client.Calls;

        cut.Render(b => b.Add(c => c.Sort, sort).Add(c => c.Direction, SortDirection.Descending));

        var sorted = Assert.Single(cut.FindAll("[aria-sort]"));

        Assert.Contains($"munin-explorer-dataitem-header__{key}", sorted.ClassList);
        Assert.Equal("descending", sorted.GetAttribute("aria-sort"));
        Assert.Equal(calls + 1, client.Calls);
        Assert.Equal(sort, client.LastSort);
        Assert.Equal(SortDirection.Descending, client.LastDirection);
    }

    [Fact]
    public void Columns_WhenTheHostSortsOnAColumnTheReaderHidThroughThePicker_ThenItStaysHidden()
    {
        // The reader's press outranks the host's parameter: a column they turned off coming back
        // on its own would be the picker undoing itself.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ToggleColumn(cut, "Kode");
        ToggleColumn(cut, "Kode");

        cut.Render(b => b.Add(c => c.Sort, SortField.Code));

        Assert.Equal(SortField.Code, client.LastSort);
        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-header__code"));
        Assert.Empty(cut.FindAll("[aria-sort]"));
        Assert.False(Ticked(ColumnToggle(cut, "Kode")));
    }

    [Fact]
    public void Columns_WhenTheHostChangesOnlyDirectionAfterTheFirstRender_ThenNothingIsFetchedOrRaised()
    {
        // The XML docs promise Direction follows only with Sort; following it alone would look
        // like a fix and turn them false with every other test green.
        var directions = new List<SortDirection>();
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client, b => b.Add(c => c.DirectionChanged, d => directions.Add(d)));
        var calls = client.Calls;

        cut.Render(b => b.Add(c => c.Direction, SortDirection.Descending));

        Assert.Equal(calls, client.Calls);
        Assert.Equal(SortDirection.Ascending, client.LastDirection);
        Assert.Empty(directions);
    }

    [Fact]
    public void Columns_WhenTheHostChangesSortAndTheFetchFails_ThenTheOldOrderStaysAndTheHostIsToldSo()
    {
        // The host is holding an order the API never delivered; without the callback its URL would
        // describe rows nobody can see, and Kode would be on screen over a list not ordered by it.
        var raised = new List<SortField>();
        var directions = new List<SortDirection>();
        var client = new FailingClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client, b => b
            .Add(c => c.SortChanged, f => raised.Add(f))
            .Add(c => c.DirectionChanged, d => directions.Add(d)));

        cut.Render(b => b.Add(c => c.Sort, SortField.Code).Add(c => c.Direction, SortDirection.Descending));

        Assert.Equal([SortField.Default], raised);
        Assert.Equal([SortDirection.Ascending], directions);
        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-header__code"));
        Assert.False(Ticked(ColumnToggle(cut, "Kode")));
    }

    [Fact]
    public void Columns_WhenTheHostChangesSortOffPageOne_ThenTheListGoesBackToPageOneAndTheHostIsTold()
    {
        // Reordering renumbers every page, and a host mirroring the page into its URL is holding 3.
        var pages = new List<int>();
        var client = new PagedClient(312);
        var cut = RenderWith(client, b => b
            .Add(c => c.Page, 3)
            .Add(c => c.PageChanged, p => pages.Add(p)));

        pages.Clear(); // the mount echoes the page it was given

        cut.Render(b => b.Add(c => c.Sort, SortField.Code));

        Assert.Equal(1, client.LastPage);
        Assert.Equal([1], pages);
        Assert.Equal("1/13", Position(cut));
    }

    [Fact]
    public void Columns_WhenTheHostChangesSortOffPageOneAndTheFetchFails_ThenTheOrderAndThePageStay()
    {
        // The whole rollback, not just the field: the request was page 3 in the old order, so no
        // PageChanged moves the host off 3 and both callbacks name the order still in force.
        var sorts = new List<SortField>();
        var directions = new List<SortDirection>();
        var pages = new List<int>();
        var client = new PagedClient(312);
        var cut = RenderWith(client, b => b
            .Add(c => c.Page, 3)
            .Add(c => c.SortChanged, f => sorts.Add(f))
            .Add(c => c.DirectionChanged, d => directions.Add(d))
            .Add(c => c.PageChanged, p => pages.Add(p)));

        pages.Clear();
        client.Fail = true;

        cut.Render(b => b.Add(c => c.Sort, SortField.Code).Add(c => c.Direction, SortDirection.Descending));

        Assert.Equal([SortField.Default], sorts);
        Assert.Equal([SortDirection.Ascending], directions);
        Assert.Empty(pages);
        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-header__code"));
    }

    [Fact]
    public void Columns_WhenTheHostChangesSortWhileAFetchIsInFlight_ThenItIsFollowedOnceThatFetchLands()
    {
        // A host that does not bind must still see its Sort applied once the stalled fetch lands.
        // (Fhi.Metadata-jqarq)
        var sorts = new List<SortField>();
        var client = new SlowClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client, b => b.Add(c => c.SortChanged, f => sorts.Add(f)));

        ClickSort(cut, "Kilde"); // stalls
        cut.Render(b => b.Add(c => c.Sort, SortField.Code));

        Assert.Equal(2, client.Calls);
        Assert.Empty(sorts);

        client.Answer(OnePage(Variable("1. Tale", "KODE")));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(3, client.Calls);
            Assert.Equal(SortField.Code, client.LastSort);
            Assert.Equal("ascending",
                         cut.Find(".munin-explorer-dataitem-header__code").GetAttribute("aria-sort"));
        });

        // The reader's press is reported when it lands; the host's own Sort needs no echo.
        Assert.Equal([SortField.Kilde], sorts);
    }

    [Fact]
    public void Columns_WhenARestoredStatusSortIsFollowedByTheHistoricalFilter_ThenTheFilterTakesStatusOver()
    {
        // Shown for the sort, not chosen by the reader: the same link with «Vis historiske» on would
        // let the filter take Status away, so this one does too once that filter has been in force.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client, b => b.Add(c => c.Sort, SortField.Status));

        Assert.NotEmpty(cut.FindAll(".munin-explorer-dataitem-header__status"));

        ClickFacet(cut, "Vis historiske");
        ClickFacet(cut, "Vis historiske");

        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-header__status"));
        Assert.Equal(SortField.Status, client.LastSort);
        Assert.Contains("sortert på Status", StatusLine(cut));
    }

    [Fact]
    public void Columns_WhenTheHostHandsBackTheSortTheReaderPressed_ThenNothingIsFetchedAgain()
    {
        // @bind-Sort echoes every press straight back as a parameter; treating the echo as a change
        // would send each sort twice.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickSort(cut, "Kilde");
        var calls = client.Calls;

        cut.Render(b => b.Add(c => c.Sort, SortField.Kilde));

        Assert.Equal(calls, client.Calls);
    }

    [Fact]
    public void Columns_WhenEveryOtherOfferedOneIsOff_ThenTheFilterStillTakesStatus()
    {
        // Status was once held on screen when it was the last column, so a filter could not empty a
        // row to its name. Datasamling now always stays, so Status is the filter's to take again.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        ClickFacet(cut, "Vis historiske");

        foreach (var column in new[] { "Kilde", "Variabelgruppe", "Datatype", "Dataperiode" })
        {
            ToggleColumn(cut, column);
        }

        Assert.Null(ColumnToggle(cut, "Status").GetAttribute("aria-disabled"));

        ClickFacet(cut, "Vis historiske");

        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-main__status"));
        Assert.NotNull(cut.Find(".munin-explorer-dataitem-main__dataCollection"));
    }

    [Fact]
    public void Columns_WhenAnotherColumnComesBack_ThenTheFilterTakesStatusAgain()
    {
        // The other half of the rule above: Status is held only for as long as it is all there is.
        // Give the reader a real column back and Status returns to being the filter's, otherwise
        // one trip through an empty picker would pin it on for the rest of the session.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        ClickFacet(cut, "Vis historiske");

        foreach (var column in new[] { "Kilde", "Variabelgruppe", "Datatype", "Dataperiode" })
        {
            ToggleColumn(cut, column);
        }

        ClickFacet(cut, "Vis historiske");
        ToggleColumn(cut, "Kode");

        Assert.NotNull(cut.Find(".munin-explorer-dataitem-main__code"));
        Assert.Empty(cut.FindAll(".munin-explorer-dataitem-main__status"));
    }

    [Fact]
    public void Render_WhenThereAreNoHits_ThenThePickerStaysAnyway()
    {
        // The same rule the sort control has, for the same reason: a control that leaves the
        // document when a search comes back empty takes the reader's place in it with it, dropping
        // focus to <body>. Moving @ColumnPicker() inside the "there are hits" block would break
        // nothing else in this file, so the rule is asserted here rather than only in prose.
        // A count and no more: which columns the picker offers is
        // Render_Always_ThenThePickerOffersRunasSevenColumnsAndNotTheName's to say, and asserting
        // the list twice would make a change to Runa's set fail here too, reading as "the picker
        // vanished on an empty search" when it did nothing of the kind.
        var cut = RenderWith(new FakeClient(OnePage()));

        Assert.Equal(7, ColumnToggles(cut).Count);
    }

    [Fact]
    public void Render_Always_ThenThePickerBorrowsItsClassNamesAndInventsNone()
    {
        // Every name the picker wears outside the munin-explorer prefix is Stiler's, and inside it a list menu's:
        // an invented one would render as a browser default inside a styled page (Fhi.Metadata-mhqx0.8).
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));
        var picker = cut.Find("[aria-labelledby^='munin-explorer-columns-toggle-']").ParentElement!;

        var names = picker.QuerySelectorAll("[class]")
            .Prepend(picker)
            .SelectMany(e => e.ClassName!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(
        [
            "button-square--ghost",                  // Stiler, the ghost colour
            "hd-button-square",                      // Stiler, the square shape
            "icon",                                  // Stiler, the 1.5rem icon box
            "icon--right",                           // Stiler, the chevron's margin on the other side
            "icon-keyboard-arrow-down",              // the chevron for the state the component holds
            "icon-layout",                           // helsedata, leading their own "Vis kolonner"
            "munin-explorer-header__actions-button", // ours, Stiler components/munin-explorer/
            "munin-explorer-list-menu",              // the list menus' own names, since Fhi.Metadata-mhqx0.8
            "munin-explorer-list-menu__check",
            "munin-explorer-list-menu__close",
            "munin-explorer-list-menu__panel",
            "munin-explorer-list-menu__panel--rows",
            "screenreader-only",                     // Stiler: the sentence on why the last column will not turn off
        ], names);

        // Every box inside the label that names it, which makes the whole row a target as well as a name.
        Assert.Equal(picker.QuerySelectorAll(".munin-explorer-list-menu__check").Length,
                     picker.QuerySelectorAll("label.munin-explorer-list-menu__check > input[type=checkbox]").Length);
    }

    [Fact]
    public void Render_Always_ThenThePickerIsAListMenuThatOpensAndClosesFromItsButton()
    {
        // One of the list menus, so it opens in the page on a desktop and as a bottom sheet on a phone as
        // «Last ned utvalg» beside it does (Fhi.Metadata-mhqx0.8), and no longer Stiler's <details> dropdown.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));
        IElement Toggle() => cut.Find("button[id^='munin-explorer-columns-toggle-']");
        IElement Panel() => cut.Find($"#{Toggle().GetAttribute("aria-controls")}");

        Assert.Empty(cut.FindAll(".munin-explorer-header__actions details"));
        Assert.Contains("munin-explorer-list-menu", Toggle().ParentElement!.ClassList);
        Assert.Equal("Kolonner", Toggle().TextContent.Trim());
        Assert.Equal("false", Toggle().GetAttribute("aria-expanded"));
        Assert.True(Panel().HasAttribute("hidden"));
        Assert.Equal("group", Panel().GetAttribute("role"));
        Assert.Equal(Toggle().Id, Panel().GetAttribute("aria-labelledby"));
        Assert.Equal(7, Panel().QuerySelectorAll("label.munin-explorer-list-menu__check > input[type=checkbox]").Length);

        Toggle().Click();
        Assert.Equal("true", Toggle().GetAttribute("aria-expanded"));
        Assert.False(Panel().HasAttribute("hidden"));

        Panel().ParentElement!.KeyDown(new KeyboardEventArgs { Key = "Escape" });
        Assert.Equal("false", Toggle().GetAttribute("aria-expanded"));
        Assert.True(Panel().HasAttribute("hidden"));
    }

    [Fact]
    public void Columns_WhenOpened_ThenLastNedUtvalgShuts_AndTheOtherWayRound()
    {
        // One menu at a time in the row: two open crowd each other's targets on a phone (WCAG 2.5.8).
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));
        IElement Columns() => cut.Find("button[id^='munin-explorer-columns-toggle-']");
        IElement Download() => cut.Find(".munin-explorer-header__actions > .munin-explorer-list-menu > button[aria-controls^='munin-explorer-download-panel-']");

        Download().Click();
        Columns().Click();
        Assert.Equal("true", Columns().GetAttribute("aria-expanded"));
        Assert.Equal("false", Download().GetAttribute("aria-expanded"));

        Download().Click();
        Assert.Equal("true", Download().GetAttribute("aria-expanded"));
        Assert.Equal("false", Columns().GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Render_Always_ThenTheDataperiodeColumnSaysWhatThePanelSays()
    {
        // The same two dates the open panel draws above its bar, from the same fields. The column
        // is text rather than helsedata's bar because a bar is drawn entirely by rules this
        // package does not ship: unstyled it is an empty cell, which reads as a variable with no
        // period recorded rather than as a host that has not styled it.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        var cell = cut.Find(".munin-explorer-dataitem-main__period");

        Assert.Equal("Dataperiode: ", cell.QuerySelector(".screenreader-only")!.TextContent);
        Assert.Contains("2010", cell.TextContent);
        Assert.Contains("2025", cell.TextContent);

        // Unmarked, unlike every other column: see the English test below for why.
        Assert.Empty(cell.QuerySelectorAll("span[lang]"));
    }

    [Fact]
    public void Render_WhenTheLanguageIsEn_ThenTheDataperiodeColumnIsNotAnnouncedAsNorwegian()
    {
        // The one column whose value the component composes rather than repeats. Its month names
        // are formatted for the reader and the word for a period still running is a UI string, so
        // marking it lang="no" the way a variable name is marked would hand an English sentence to
        // a Norwegian speech synthesiser — the WCAG 3.1.2 argument the marker exists for, running
        // backwards. Left unmarked, it inherits the host page's language like every other string
        // this component writes itself.
        var stillRunning = new VariableSummary
        {
            Id = Guid.NewGuid(),
            Code = "KODE",
            PreferredTerm = "1. Tale",
            KildeName = "Als registeret",
            DataFrom = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero)
        };

        var cut = RenderWith(new FakeClient(OnePage(stillRunning)),
                             b => b.Add(c => c.Language, "en"));

        var cell = cut.Find(".munin-explorer-dataitem-main__period");

        Assert.Contains("Ongoing", cell.TextContent, StringComparison.Ordinal);
        Assert.Empty(cell.QuerySelectorAll("[lang]"));

        // The neighbouring columns still are Norwegian, so this is a distinction the markup draws
        // rather than a marker that went missing everywhere.
        Assert.Equal("no", cut.Find(".munin-explorer-dataitem-main__source span[lang]").GetAttribute("lang"));
    }

    [Fact]
    public void Render_WhenTheCatalogueRecordsNoPeriod_ThenTheCellSaysItIsNotGivenRatherThanOngoing()
    {
        // Neither date, which the two dates PeriodText is otherwise built from cannot express: an
        // open-ended period and an unknown one are different claims, and running them together
        // would print "? – Pågående" over a variable whose period nobody recorded — a statement
        // that data collection is ongoing, made about a variable we know nothing about. Null from
        // PeriodText instead, which the column writes out as "Ikke oppgitt" like every other
        // missing value.
        var noPeriod = new VariableSummary
        {
            Id = Guid.NewGuid(),
            Code = "KODE",
            PreferredTerm = "1. Tale",
            KildeName = "Als registeret"
        };

        var cut = RenderWith(new FakeClient(OnePage(noPeriod)));

        var cell = cut.Find(".munin-explorer-dataitem-main__period");

        Assert.Equal("Dataperiode: Ikke oppgitt", cell.TextContent);
        Assert.DoesNotContain("Pågående", cell.TextContent, StringComparison.Ordinal);

        // "Ikke oppgitt" is this component's word, not the catalogue's, so it is unmarked for the
        // reason the dates beside it are — see the English test above.
        Assert.Empty(cell.QuerySelectorAll("[lang]"));
    }

    [Fact]
    public void Render_WhenOnlyTheEndOfThePeriodIsKnown_ThenTheStartIsAQuestionMark()
    {
        // The substitute PeriodBar already writes above its bar, so the column and the open panel
        // never describe one variable's period two ways. A blank where the start should be would
        // read as a period that began at the left edge of the row.
        var endedOnly = new VariableSummary
        {
            Id = Guid.NewGuid(),
            Code = "KODE",
            PreferredTerm = "1. Tale",
            KildeName = "Als registeret",
            DataTo = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
        };

        var cut = RenderWith(new FakeClient(OnePage(endedOnly)));

        var cell = cut.Find(".munin-explorer-dataitem-main__period");

        Assert.StartsWith("Dataperiode: ? – ", cell.TextContent, StringComparison.Ordinal);
        Assert.Contains("2025", cell.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Pågående", cell.TextContent, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------------------------
    // Styling contract. The package ships no CSS, so every class name it emits has to be
    // one Fhi.Helsedata.Stiler already defines — otherwise the host stylesheet has never
    // heard of it and the element renders as a raw browser default inside a styled page.
    // ---------------------------------------------------------------------------------

    [Fact]
    public void Render_Always_ThenStilersOwnClassNamesAreUsedOnTheSearchField()
    {
        var cut = RenderWith(new FakeClient(OnePage()));

        Assert.Equal("form-element__label", cut.Find("label").ClassName);
        Assert.Equal("searchbox__freetext", cut.Find(".searchbox__freetext").ClassName);
        Assert.NotNull(cut.Find("div.searchbox__freetext-container"));

        // hd-button-square carries the shape, button-square--primary the colour, and
        // searchbox__freetext-submit-button places it inside the field's reserved padding.
        var submit = cut.Find("button[type=submit]").ClassName!;
        Assert.Contains("hd-button-square", submit);
        Assert.Contains("button-square--primary", submit);
        Assert.Contains("searchbox__freetext-submit-button", submit);
    }

    [Fact]
    public void Render_Always_ThenEveryClassNameIsOneSomeStylesheetActuallyDefines()
    {
        // The companion to the assertion below, and the wider of the two. That one pins the names in
        // the munin-explorer prefix exactly, which is the right shape for names we invent — a
        // ninth appearing is news. This one asks the different question, of every class in the DOM
        // and not just that prefix: does any stylesheet, ours or helsedata's, define it at all?
        //
        // Borrowed names needed their own check because nothing was watching them. Their `variable-meta__body`
        // came off this view: it wore the look of helsedata's `variable-meta` family, they define the
        // family but not that member, and so it promised a rule that has never existed anywhere.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                            b => b.Add(c => c.Search, "tale"));

        Assert.Equal([], HostClassNames.Orphans(HostClassNames.Of(cut.FindAll("[class]"))));
    }

    [Fact]
    public void Render_Always_ThenNoClassNamesAreInventedApartFromTheDomHandles()
    {
        // The munin-explorer prefix for a closed result list, pinned name by name so a new one is
        // news. Each is annotated below with who defines it; an invented name, or one no stylesheet
        // can point at, is the failure this package exists to avoid, and it has happened twice.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                            b => b.Add(c => c.Search, "tale"));

        var invented = cut.FindAll("[class]")
            .SelectMany(e => e.ClassName!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(HostClassNames.IsOwnStructureName)
            .Distinct()
            .ToList();

        Assert.Equal(
        [
            "munin-explorer",            // ours, a handle
            // The clear control, inside the field. Present here because this render carries a
            // search — it is drawn only when there is something to clear. (Fhi.Metadata-ag4n7)
            "munin-explorer-search__clear",
            // Vis avgrensning, beside the panel it folds on a narrow screen, as the kilde explorer's
            // does; the panel wears __facets for Stiler's [hidden] rules. (Fhi.Metadata-l9l2n.102)
            "munin-explorer-filters__toggle",
            "munin-explorer-filters__collapse", // the wide screen's fold (Fhi.Metadata-amp8c)
            "munin-explorer-filters",    // ours, a handle
            "munin-explorer-filters__facets",
            // The toolbar row: a container of its own, because in inline flow the last button's
            // trailing margin counted against the line and the row broke apart under a scrollbar.
            "munin-explorer-filters__toolbar",
            // Nivålinjer and Ikoner, the toolbar's two switches, drawn from one shape and so one
            // name here. Each wears it ALONE — the toolbar rule above selects hd-button-square,
            // and the house classes squeeze a switch to one character wide. (Fhi.Metadata-l9l2n.87)
            "munin-explorer-switch",
            "munin-explorer-switch__track",
            "munin-explorer-switch__thumb",
            // The number beside a facet value, in an element of its own so a host can dim it —
            // the same name the kilde explorer's facets wear. (Fhi.Metadata-cgk85)
            "munin-explorer-filters__count",
            // The Ikonforklaring legend under the facets. Its glyph wears the facet value's own
            // name, which no value row in this render draws, so the legend is what brings it into
            // this list — and it wears that name alone, having no slot. (Fhi.Metadata-zllxt)
            "munin-explorer-filters__legend",
            "munin-explorer-filters__legend-item",
            "munin-explorer-filters__icon",
            // The row the count shares with the column picker, above the results container and
            // outside it — the name the kildeutforsker already emits. (Fhi.Metadata-l9l2n.68)
            "munin-explorer-results__toolbar",
            // The column picker, all four theirs, all four read off the compiled variables.css
            // rather than guessed at. The one they do NOT include is `sortable-dropdown`, which
            // the bead pointed at: that is their mobile sort control, `display: none` above
            // 1280px, so a picker wearing it would be invisible on every desktop.
            "munin-explorer-header",                  // ours, Stiler components/munin-explorer/
            "munin-explorer-header__actions",         // ours, Stiler components/munin-explorer/
            // «Last ned utvalg», in the picker's row ahead of it, with the menu rows Stiler 0.1.178 styles
            // after helsedata's own top menu. (Fhi.Metadata-idusm, Fhi.Metadata-ht2gj)
            "munin-explorer-list-menu",
            "munin-explorer-list-menu__panel",
            "munin-explorer-list-menu__panel--rows",
            "munin-explorer-list-menu__check",
            "munin-explorer-list-menu__item",
            "munin-explorer-list-menu__hint",
            "munin-explorer-list-menu__close",        // «Lukk», on a phone's bottom sheet only (Fhi.Metadata-mhqx0.8)
            "munin-explorer-header__actions-button",  // ours, Stiler components/munin-explorer/
            "munin-explorer-container",  // ours, Stiler components/munin-explorer/
            "munin-explorer-results",    // ours, Stiler components/munin-explorer/
        ], invented);
        Assert.Equal("munin-explorer", cut.Find("section").ClassName);

        // The filter panel wears Stiler's fieldset alongside the handle, so a host that styles
        // nothing still gets the fieldset the sort control gets.
        Assert.Contains("form-fieldset", cut.Find(".munin-explorer-filters").ClassName!);
    }

    [Fact]
    public void Render_WhenTheSearchHasHits_ThenStilersCardLayoutIsUsedForTheResults()
    {
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        Assert.NotNull(cut.Find("ul.munin-explorer-data-list > li.munin-explorer-data-list__item > div.munin-explorer-data-list__item__row"));
        Assert.NotNull(cut.Find("button.munin-explorer-dataitem-main__name"));
        Assert.NotNull(cut.Find(".munin-explorer-dataitem-main__column > .munin-explorer-dataitem-main__column__text"));
    }

    [Fact]
    public void Render_WhenTheApiFails_ThenTheErrorMessageGetsStilersInfobox()
    {
        var cut = RenderWith(new FailingClient());

        Assert.Contains("infobox", cut.Find("[role='alert'] p").ClassName!);
    }

    [Fact]
    public void Render_WhenNothingIsWrong_ThenNoEmptyInfoboxIsDrawn()
    {
        // The alert container is always in the document (see below), so it must carry no
        // class of its own — an `infobox` there would paint an empty coloured box on every
        // page that has nothing to report.
        var cut = RenderWith(new FakeClient(OnePage()));

        Assert.False(cut.Find("[role='alert']").HasAttribute("class"));
    }

    [Fact]
    public void Render_WhenTheSearchHasHits_ThenTheStatusLineNamesBothTheCountAndTheSearchTerm()
    {
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                            b => b.Add(c => c.Search, "tale"));

        var status = cut.Find("p[role='status']").TextContent;

        Assert.Contains("1 variabel funnet", status);
        Assert.Contains("«tale»", status);
    }

    [Fact]
    public void Render_WhenThereAreNoHits_ThenTheMessageSaysWhichSearchFoundNothing()
    {
        var cut = RenderWith(new FakeClient(OnePage()), b => b.Add(c => c.Search, "svelging"));

        Assert.Contains("Ingen variabler passet søket «svelging»",
                        cut.Find("p[role='status']").TextContent);
    }

    [Fact]
    public void Render_WhenOnlyTheFirstPageIsShown_ThenTheSummarySaysHowManyOfTheTotal()
    {
        // 25 rows captioned "312 variabler" would be a lie to whoever cannot see the table — and
        // once there is a pager, so would "25 av 312" on page 2. The sentence says which rows.
        var page = new Page<VariableSummary>
        {
            Items = [Variable("1. Tale", "K1"), Variable("2. Spytt", "K2")],
            TotalCount = 312,
            PageNumber = 1,
            Size = 25,
            TotalPages = 156
        };

        var cut = RenderWith(new FakeClient(page));

        Assert.Contains("Viser 1–2 av 312 variabler funnet",
                        cut.Find("p[role='status']").TextContent);
    }

    [Fact]
    public void Search_WhenTheFieldChangesWithoutBeingSubmitted_ThenTheStatusStillDescribesTheSearchTheRowsCameFrom()
    {
        // @bind writes the field on blur, so the box can hold an unsubmitted query while the
        // table still shows the previous result. The announcement follows the table.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                            b => b.Add(c => c.Search, "tale"));

        cut.Find(".searchbox__freetext").Change("noe helt annet");

        Assert.Contains("«tale»", cut.Find("p[role='status']").TextContent);
    }

    [Fact]
    public void Render_WhenTheApiFails_ThenTheErrorIsAnnouncedAssertivelyAndSaysWhatCanBeDone()
    {
        var cut = RenderWith(new FailingClient());

        var alert = cut.Find("[role='alert']");

        Assert.Equal("assertive", alert.GetAttribute("aria-live"));
        Assert.Equal("true", alert.GetAttribute("aria-atomic"));
        Assert.Contains("Kunne ikke hente variabler", alert.TextContent);
        Assert.Contains("Prøv igjen", alert.TextContent); // a way out, not just bad news
    }

    [Fact]
    public void Render_WhenNothingIsWrong_ThenTheAlertRegionIsStillPresentAndEmpty()
    {
        // A role="alert" element inserted and filled in the same DOM update is announced
        // unreliably; one already sitting in the document is not. So it is always rendered.
        var cut = RenderWith(new FakeClient(OnePage()));

        var alert = cut.Find("[role='alert']");

        Assert.Equal(string.Empty, alert.TextContent.Trim());
    }

    [Fact]
    public void Render_WhenTheSearchHasHits_ThenTheResultListHasAnAccessibleName()
    {
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                            b => b.Add(c => c.Search, "tale"));

        // aria-label rather than a clipped <caption>: Stiler has no visually-hidden rule, so
        // markup that needs one is markup that shows its scaffolding on helsedata's page. On the
        // table rather than the <ul> under it, which is now the body rowgroup.
        var name = cut.Find(".munin-explorer-data-list__result[role='table']").GetAttribute("aria-label")!;

        Assert.Contains("1 variabel funnet", name);
        Assert.Contains("«tale»", name);
    }

    [Fact]
    public void Render_WhenTheSearchHasHits_ThenTheNameIsTheDisclosureAndNotAHeading()
    {
        // This guarded the opposite until the row became a flex container. A heading per result
        // would let a screen-reader user move between them with the heading rotor, which is why it
        // was there — but helsedata sizes the name cell with `munin-explorer-dataitem-main__name`, and a
        // heading in between becomes the flex item, so the column stops lining up with its header.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                            b => b.Add(c => c.HeadingLevel, 3));

        // No heading per result. An earlier version wrapped the name in one so results could be
        // walked with a heading rotor, but their row is `display: flex` and the name cell is sized
        // by `.munin-explorer-dataitem-main__name` — a heading in between becomes the flex item and the
        // column falls out of line with its header. Neither reference wraps it: helsedata puts the
        // button straight in the row, and Runa's rows are table rows. The rows are a list of list
        // items, each with a named disclosure carrying aria-expanded.
        Assert.Empty(cut.FindAll("li h1, li h2, li h3, li h4, li h5, li h6"));

        var name = cut.Find("li button.munin-explorer-dataitem-main__name");

        Assert.Equal("1. Tale", name.TextContent);
        Assert.Equal("BUTTON", name.TagName);
    }

    [Fact]
    public void Render_WhenTheSearchHasHits_ThenEveryFieldIsLabelledWithWhatItIs()
    {
        // A table had column headers doing this job. A card has nothing, and "Inklusjon" on
        // its own does not say which field it is.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "V_ALS.F1.TALE"))));

        // Kode is the column this rule is asserted on, and it starts off, so it is turned on here
        // rather than the assertion being moved to a column that happens to be visible: the label
        // has to travel with a cell the reader asked for as much as with one that was there.
        ToggleColumn(cut, "Kode");

        var info = cut.Find(".munin-explorer-dataitem-main").TextContent;

        // The column header names the field on screen, so no cell shows its own label. The label
        // is still in the DOM for a screen reader moving down a column, inside Stiler's
        // screenreader-only span — visible to assistive technology, not to the eye.
        Assert.Contains("V_ALS.F1.TALE", info);
        Assert.Contains("Als registeret", info);
        Assert.Contains("Inklusjon", info);

        var cell = cut.Find(".munin-explorer-dataitem-main__code");

        Assert.Equal("Kode: ", cell.QuerySelector(".screenreader-only")!.TextContent);
        Assert.Equal("V_ALS.F1.TALE",
                     cell.QuerySelector(".munin-explorer-dataitem-main__column__text")!.TextContent);
        // Periode is not a Runa column, so it is not a row column here either — it is in the panel.
        Assert.DoesNotContain("Periode:", info);
    }

    [Fact]
    public void Render_WhenTheResultsAreShown_ThenTheListIsMarkedBusyWithoutAnExtraTabStop()
    {
        // The table version wrapped itself in a focusable scroll box, because a box that
        // scrolls sideways and cannot be focused cannot be scrolled from the keyboard. Cards
        // wrap instead of scrolling, so that tab stop is gone rather than merely moved.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        var list = cut.Find("ul.munin-explorer-data-list");

        Assert.Equal("false", list.GetAttribute("aria-busy"));
        Assert.False(list.HasAttribute("tabindex"));
        Assert.Empty(cut.FindAll("[tabindex]"));
    }

    [Fact]
    public void Render_Always_ThenTheKildeColumnShowsTheShortNameWithTheFullOneOnHover()
    {
        // Runa's column reads "ALS" and carries "Als registeret" as its title. A kilde name is long
        // and repeats down every row of one register's variables, so the short form is what makes
        // the column readable — and the full name has to stay reachable, not be thrown away.
        var cut = RenderWith(new FakeClient(OnePage(new VariableSummary
        {
            Id = Guid.NewGuid(),
            Code = "V_ALS.F1.TALE",
            PreferredTerm = "1. Tale",
            KildeName = "Als registeret",
            KildeShortName = "ALS",
        })));

        var cell = cut.Find(".munin-explorer-dataitem-main__source");

        Assert.Equal("ALS", cell.QuerySelector(".munin-explorer-dataitem-main__column__text")!.TextContent);
        Assert.Equal("Als registeret", cell.GetAttribute("title"));
    }

    [Fact]
    public void Render_WhenTheNameIsLong_ThenItCarriesNoTooltip()
    {
        const string name = "Utleveringens ICD10-refusjonskode (beskrivelse) iht. klassifisering i Farmalogg";
        var cut = RenderWith(new FakeClient(OnePage(Variable(name, "V_LMR.KODE"))));

        var button = cut.Find("button.munin-explorer-dataitem-main__name");

        Assert.Equal(name, button.QuerySelector(".munin-explorer-dataitem-main__column__text")!.TextContent);
        Assert.Empty(button.QuerySelectorAll("[title]"));
        Assert.False(button.HasAttribute("title"));
    }

    [Fact]
    public void Header_Always_ThenEveryColumnHeaderCarriesItsLabelOnHover()
    {
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        // The chevron's column is heard and not seen, so it has nothing to show on hover.
        var headers = cut.FindAll("[role='columnheader']:not(.screenreader-only)");

        Assert.Equal(["Navn", "Kilde", "Datasamling", "Variabelgruppe", "Datatype", "Dataperiode"],
                     headers.Select(h => h.QuerySelector("span[title]")?.GetAttribute("title")));

        // Not on the header or its button, where Edge repeats the sorted column's name as its description.
        Assert.All(headers, h => Assert.False(h.HasAttribute("title")));
        Assert.Empty(cut.FindAll("[role='columnheader'] button[title]"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Render_WhenAKildeHasNoShortName_ThenTheColumnFallsBackToTheFullName(string? shortName)
    {
        // Not every kilde has a short name, and a blank cell would be worse than a long one. The
        // API sends an omitted kortnavn as "", which the `??` this replaced kept, so the column
        // said "Ikke oppgitt" over a name held on the same row.
        var cut = RenderWith(new FakeClient(OnePage(new VariableSummary
        {
            Id = Guid.NewGuid(),
            Code = "V_X.1",
            PreferredTerm = "Uten kortnavn",
            KildeName = "Norsk register for gastrokirurgi",
            KildeShortName = shortName,
        })));

        var cell = cut.Find(".munin-explorer-dataitem-main__source");

        Assert.Equal("Norsk register for gastrokirurgi",
                     cell.QuerySelector(".munin-explorer-dataitem-main__column__text")!.TextContent);
        Assert.Equal("Norsk register for gastrokirurgi", cell.GetAttribute("title"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Render_WhenTheShortNameIsBlankAndSoIsTheKildeName_ThenTheColumnStillSaysNotSpecified(string? kildeName)
    {
        // The fallback must not turn an unknown kilde into a blank cell: with neither name there is
        // nothing to fall back to, and "Ikke oppgitt" is still the right answer. Both absences
        // reach here, since the property is nullable and the API also sends "".
        var cut = RenderWith(new FakeClient(OnePage(new VariableSummary
        {
            Id = Guid.NewGuid(),
            Code = "V_X.2",
            PreferredTerm = "Uten kilde",
            KildeName = kildeName,
            KildeShortName = "",
        })));

        var cell = cut.Find(".munin-explorer-dataitem-main__source");

        Assert.Equal("Ikke oppgitt",
                     cell.QuerySelector(".munin-explorer-dataitem-main__column__text")!.TextContent);
    }

    [Fact]
    public void Render_WhenAValueIsMissing_ThenNotSpecifiedIsWrittenVisiblyForEveryone()
    {
        // "—" is either read as "em dash" or skipped in silence, depending on the reader's
        // punctuation setting. Neither says "we do not know". The words used to be there but
        // clipped out of sight for everyone except a screen reader; now they are simply there,
        // which needs no visually-hidden rule from the host — and Stiler has none to give.
        var withoutKilde = new VariableSummary { Id = Guid.NewGuid(), Code = "K", PreferredTerm = "Uten kilde" };

        var cut = RenderWith(new FakeClient(OnePage(withoutKilde)));

        var info = cut.Find(".munin-explorer-dataitem-main");

        Assert.Contains("Ikke oppgitt", info.TextContent);
        // The field name is present for assistive technology, hidden from the eye.
        Assert.Equal("Kilde: ",
                     cut.Find(".munin-explorer-dataitem-main__source .screenreader-only").TextContent);
        Assert.DoesNotContain("—", info.TextContent);
    }

    [Fact]
    public void Render_WhenTheVariableHasADescription_ThenItStandsOnItsOwnBelowTheKeyFacts()
    {
        // The code and the description used to be two adjacent spans in one table cell, and
        // Razor eats the whitespace between them: "…ALSFRSR1TALEHvordan er talen?". They are
        // now different parts of the card, so nothing can run them together.
        var withDescription = new VariableSummary
        {
            Id = Guid.NewGuid(),
            Code = "V_ALS.F1.TALE",
            PreferredTerm = "1. Tale",
            Description = "Hvordan er talen?"
        };

        var cut = RenderWith(new FakeClient(OnePage(withDescription)));
        // The description is not in the row any more — see the panel.
        Assert.DoesNotContain("Hvordan er talen?", cut.Find(".munin-explorer-dataitem-main").TextContent);
    }

    [Fact]
    public void Render_WhenTheLanguageIsEn_ThenTheMetadataItselfIsStillMarkedAsNorwegian()
    {
        // The UI turns English; Munin's variable names do not. An English synthesiser
        // reading Norwegian terms is unintelligible (WCAG 3.1.2). The mark sits on the data
        // rather than on the whole list, so the English field labels around it are not
        // announced as Norwegian too.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                            b => b.Add(c => c.Language, "en"));

        Assert.Equal("no", cut.Find("button.munin-explorer-dataitem-main__name .munin-explorer-dataitem-main__column__text").GetAttribute("lang"));
        Assert.Equal("no", cut.Find(".munin-explorer-dataitem-main__column__text span[lang]").GetAttribute("lang"));
        Assert.False(cut.Find("ul.munin-explorer-data-list").HasAttribute("lang"));
    }

    [Fact]
    public void Render_WhenTheHostSaysNothing_ThenTheTitleIsAnH2()
    {
        var cut = RenderWith(new FakeClient(OnePage()));

        Assert.Equal("Variabelutforsker", cut.Find("h2").TextContent);
    }

    [Fact]
    public void Render_WhenTheHostSetsTheHeadingLevel_ThenThatLevelIsUsedAndTheSectionPointsAtIt()
    {
        // The level that keeps a page outline unbroken is only knowable at the mount site.
        var cut = RenderWith(new FakeClient(OnePage()), b => b.Add(c => c.HeadingLevel, 3));

        var heading = cut.Find("h3");

        Assert.Equal("Variabelutforsker", heading.TextContent);
        Assert.Empty(cut.FindAll("h2"));
        Assert.Equal(heading.Id, cut.Find("section").GetAttribute("aria-labelledby"));
    }

    [Fact]
    public void Render_WhenTheHeadingLevelIsOutOfRange_ThenItIsClampedTo1Through6()
    {
        // An <h9> is not a heading at all, which would be a worse failure than an
        // approximately-right level.
        Services.AddSingleton<IMuninExplorerClient>(new FakeClient(OnePage()));

        var low = Render<VariableSearch>(b => b.Add(c => c.HeadingLevel, 0));
        var high = Render<VariableSearch>(b => b.Add(c => c.HeadingLevel, 9));

        Assert.NotEmpty(low.FindAll("h1"));
        Assert.NotEmpty(high.FindAll("h6"));
    }

    [Fact]
    public void Render_Always_ThenTheSearchLandmarkIsNamedAfterTheInstance()
    {
        // Two explorers on one page otherwise leave two identical, unnamed "search"
        // entries in a screen reader's landmark list.
        var cut = RenderWith(new FakeClient(OnePage()));

        var form = cut.Find("form[role='search']");

        Assert.Equal(cut.Find("h2").Id, form.GetAttribute("aria-labelledby"));
    }

    [Fact]
    public void Render_WhenTwoInstancesShareAPage_ThenTheHeadingsAreUniqueToo()
    {
        Services.AddSingleton<IMuninExplorerClient>(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        var a = Render<VariableSearch>();
        var b = Render<VariableSearch>();

        // The title id is what both the section and the search landmark are named by, so a
        // collision would leave a screen reader with two identically named landmarks.
        Assert.NotEqual(a.Find("h2").Id, b.Find("h2").Id);
    }

    [Fact]
    public void Search_WhileASearchIsRunning_ThenTheSearchButtonIsNotDisabled()
    {
        // Disabling the element that has focus drops focus to <body>: press Enter on Søk
        // and a keyboard user starts tabbing from the top of the page again.
        var cut = RenderWith(new SlowClient());

        Assert.False(cut.Find("button[type=submit]").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Search_WhenTheAnswerIsFast_ThenTheStatusSaysNothingUntilTheCountWhichIsOneChange()
    {
        // NVDA dropped the count when «Henter variabler …» came 200 ms before it (Fhi.Metadata-mhqx0.18).
        var clock = new ManualClock();
        Services.AddSingleton<TimeProvider>(clock);
        var client = new SlowClient();
        var cut = RenderWith(client);

        clock.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Equal("", cut.Find("p[role='status']").TextContent.Trim());
        Assert.Equal("", RowsStatus(cut).TextContent.Trim()); // empty on screen too

        await cut.InvokeAsync(() => client.Answer(OnePage(Variable("1. Tale", "KODE"))));
        cut.WaitForAssertion(() => Assert.Contains("1 variabel funnet", cut.Find("p[role='status']").TextContent));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.DoesNotContain("Henter variabler", RowsStatus(cut).TextContent);
        Assert.Equal("", cut.FindAll(".munin-explorer-results__toolbar > p.screenreader-only[role=status]")[1].TextContent.Trim());
    }

    [Fact]
    public async Task Search_WhenThePageIsLeftWhileItRuns_ThenTheLateAnswerThrowsNothing()
    {
        // Dispose cancels and disposes the slow-load source; the fetch's finally must not cancel it again (Opus on mhqx0.18).
        var client = new SlowClient();
        var cut = RenderWith(client);

        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        await cut.InvokeAsync(() => client.Answer(OnePage(Variable("1. Tale", "KODE"))));
        // The answer resumes the fetch on the renderer after this; two empty turns of its queue let it finish.
        await cut.InvokeAsync(() => { });
        await cut.InvokeAsync(() => { });

        // A throw in the fetch's finally reaches the renderer as an unhandled exception, not this await.
        Assert.False(Renderer.UnhandledException.IsCompleted);
    }

    [Fact]
    public async Task Search_WhenTheLanguageIsEnAndTheAnswerIsSlow_ThenTheEnglishCountIsSpokenFromItsOwnRegion()
    {
        // Pins that the English count has the same region and timing as the Norwegian one (Fhi.Metadata-mhqx0.23);
        // it cannot say whether NVDA reads it, which only a screen-reader run can.
        var clock = new ManualClock();
        Services.AddSingleton<TimeProvider>(clock);
        var client = new SlowClient();
        var cut = RenderWith(client, b => b.Add(c => c.Language, "en"));
        string Count() => cut.FindAll(".munin-explorer-results__toolbar > p.screenreader-only[role=status]")[0].TextContent.Trim();
        string Loading() => cut.FindAll(".munin-explorer-results__toolbar > p.screenreader-only[role=status]")[1].TextContent.Trim();

        clock.Advance(TimeSpan.FromMilliseconds(500));
        cut.WaitForAssertion(() => Assert.Equal("Loading variables …", Loading()));
        clock.Advance(TimeSpan.FromMilliseconds(190));
        await cut.InvokeAsync(() => client.Answer(OnePage(Variable("1. Tale", "KODE"))));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("ul.munin-explorer-data-list > li")));
        Assert.Equal("", Count());

        clock.Advance(TimeSpan.FromMilliseconds(810));
        cut.WaitForAssertion(() => Assert.StartsWith("1 variable found", Count(), StringComparison.Ordinal));
        Assert.Equal("polite", cut.FindAll(".munin-explorer-results__toolbar > p.screenreader-only[role=status]")[0].GetAttribute("aria-live"));
    }

    [Fact]
    public async Task Search_WhenTheAnswerIsSlow_ThenTheCountIsSpokenFromARegionThatWasEmptyAndHenterIsNotClearedWithIt()
    {
        // NVDA dropped the count whenever it followed «Henter …» in a region that had just said it, aria-hidden or not
        // (Loki on the rig, Fhi.Metadata-mhqx0.18): the caption is seen only, the count and «Henter» have a region each.
        var clock = new ManualClock();
        Services.AddSingleton<TimeProvider>(clock);
        var client = new SlowClient();
        var cut = RenderWith(client);
        AngleSharp.Dom.IElement Caption() => cut.Find(".munin-explorer-results__toolbar > p.caption");
        string Count() => cut.FindAll(".munin-explorer-results__toolbar > p.screenreader-only[role=status]")[0].TextContent.Trim();
        string Loading() => cut.FindAll(".munin-explorer-results__toolbar > p.screenreader-only[role=status]")[1].TextContent.Trim();

        Assert.Equal("true", Caption().GetAttribute("aria-hidden"));
        Assert.Null(Caption().GetAttribute("role"));

        clock.Advance(TimeSpan.FromMilliseconds(500));
        cut.WaitForAssertion(() => Assert.Contains("Henter variabler", Caption().TextContent));
        Assert.Equal(("", "Henter variabler …"), (Count(), Loading()));

        // The answer 190 ms later: the rows show at once; the count waits out «Henter»'s second.
        clock.Advance(TimeSpan.FromMilliseconds(190));
        await cut.InvokeAsync(() => client.Answer(OnePage(Variable("1. Tale", "KODE"))));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("ul.munin-explorer-data-list > li")));
        Assert.Equal("", Count());

        clock.Advance(TimeSpan.FromMilliseconds(810));
        cut.WaitForAssertion(() => Assert.Contains("1 variabel funnet", Count()));
        // Not in the render the count arrived in: «Henter» goes quiet a second later, on its own.
        Assert.Equal("Henter variabler …", Loading());
        Assert.Contains("1 variabel funnet", Caption().TextContent);

        clock.Advance(TimeSpan.FromSeconds(1));
        cut.WaitForAssertion(() => Assert.Equal("", Loading()));
        Assert.Contains("1 variabel funnet", Count());
    }

    // What a screen reader gets from a live region: its text without the aria-hidden parts.
    private static string SpokenStatus(AngleSharp.Dom.IElement region)
    {
        var copy = (AngleSharp.Dom.IElement)region.Clone();
        foreach (var hidden in copy.QuerySelectorAll("[aria-hidden=true]").ToList())
        {
            hidden.Remove();
        }
        return copy.TextContent.Trim();
    }

    [Fact]
    public async Task Search_WhenThePageIsLeftTwiceWhileItRuns_ThenNeitherDisposeThrows()
    {
        // Copilot on #719: the first Dispose cleared nothing, so the second cancelled a disposed source.
        var client = new SlowClient();
        var cut = RenderWith(client);

        await cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask());
        var second = await Record.ExceptionAsync(() => cut.InvokeAsync(() => cut.Instance.DisposeAsync().AsTask()));

        Assert.Null(second);
    }

    [Fact]
    public void Search_WhenASearchIsAlreadyRunning_ThenANewSubmitSendsNothingBesideIt()
    {
        // What the disabled attribute used to do, without taking focus away to do it.
        var client = new SlowClient();
        var cut = RenderWith(client);

        cut.Find("form").Submit();
        cut.Find("form").Submit();

        Assert.Equal(1, client.Calls);
    }

    [Fact]
    public async Task Search_WhenTheResultsAreStaleFromANewSearch_ThenTheListIsMarkedBusy()
    {
        // The previous cards stay on screen while the next search runs, so they are stale
        // rather than current — aria-busy is what says so to a screen reader.
        var hits = OnePage(Variable("1. Tale", "KODE"));
        var client = new SlowClient(hits);
        var cut = RenderWith(client);

        Assert.Equal("false", cut.Find("ul.munin-explorer-data-list").GetAttribute("aria-busy"));

        cut.Find("form").Submit(); // second search, still in flight

        Assert.Equal("true", cut.Find("ul.munin-explorer-data-list").GetAttribute("aria-busy"));

        await cut.InvokeAsync(() => client.Answer(hits));

        cut.WaitForAssertion(() =>
            Assert.Equal("false", cut.Find("ul.munin-explorer-data-list").GetAttribute("aria-busy")));
    }

    [Fact]
    public async Task Search_WhenTheAnswerArrives_ThenTheResultReplacesTheLoadingMessage()
    {
        // One shared status region, so the messages replace each other instead of stacking.
        var client = new SlowClient();
        var cut = RenderWith(client);

        await cut.InvokeAsync(() => client.Answer(OnePage(Variable("1. Tale", "KODE"))));

        cut.WaitForAssertion(() =>
        {
            var status = RowsStatus(cut).TextContent;
            Assert.Contains("1 variabel funnet", status);
            Assert.DoesNotContain("Henter variabler", status);
        });
    }

    // ---------------------------------------------------------------------------------
    // Paging. The result set is 18 000 variables and a page is 25 of them, so without a
    // pager the other 17 975 are unreachable. Runa's rules are kept: Forrige/Neste with
    // the position between them, no infinite scrolling, and any change of search or of
    // ordering starts again at page one. The two things that are ours rather than Runa's
    // are pinned here too — the buttons are never `disabled`, and the pager is left out
    // when the whole result already fits on one page.
    // ---------------------------------------------------------------------------------

    /// <summary>One page of a <paramref name="totalCount"/>-row result, as the API would return it.</summary>
    private static Page<VariableSummary> ResultPage(int totalCount, int page = 1, int pageSize = 25)
    {
        var first = (page - 1) * pageSize;
        var count = Math.Clamp(totalCount - first, 0, pageSize);

        return new Page<VariableSummary>
        {
            Items = [.. Enumerable.Range(1, count).Select(i => Variable($"Variabel {first + i}", $"K{first + i}"))],
            TotalCount = totalCount,
            PageNumber = page,
            Size = pageSize,
            TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
        };
    }

    /// <summary>
    /// A client with more rows than fit on one page, answering with whichever slice it is asked for.
    /// </summary>
    /// <remarks>
    /// It has to answer per page rather than return one fixed <see cref="Page{T}"/>, because what
    /// these tests are about is the row range and the position moving as the pages turn — a fake
    /// that answered page 1 forever would agree with a component that never sent the page number.
    /// </remarks>
    private sealed class PagedClient(int totalCount, int rowsPerPage = 25) : EmptyMuninExplorerClient
    {
        public string? LastSearch { get; private set; }
        public int LastPage { get; private set; }
        public int LastPageSize { get; private set; }
        public SortField LastSort { get; private set; }
        public SortDirection LastDirection { get; private set; }
        public int Calls { get; private set; }

        /// <summary>Fail every search from the next one on.</summary>
        public bool Fail { get; set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            LastSearch = search;
            LastPage = page;
            LastPageSize = pageSize;
            LastSort = sort;
            LastDirection = direction;
            Calls++;

            if (Fail)
            {
                throw new HttpRequestException("nede");
            }

            return Task.FromResult(ResultPage(totalCount, page, rowsPerPage));
        }
    }

    /// <summary>
    /// A client whose index shrinks under the reader: the first <paramref name="calmCalls"/> calls
    /// are answered out of <paramref name="totalCount"/> rows and every one after them out of
    /// <paramref name="afterwards"/>, so the page the pager offered is past the end by the time it
    /// is asked for. A moment in time rather than a property of a page number, which is what makes
    /// the request that straddles it come back empty.
    /// </summary>
    private sealed class ShrinkingPagedClient(int totalCount, int calmCalls, int afterwards)
        : EmptyMuninExplorerClient
    {
        public int LastPage { get; private set; }
        public int Calls { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            LastPage = page;
            Calls++;

            return Task.FromResult(ResultPage(Calls <= calmCalls ? totalCount : afterwards, page));
        }
    }

    /// <summary>
    /// Answers page 1 and hands back an entirely empty <see cref="Page{T}"/> for anything after it —
    /// which is what <c>MuninExplorerClient</c> produces from a 404 on an out-of-range page: no
    /// exception, no rows, and a count and page total of zero.
    /// </summary>
    private sealed class NotFoundPagedClient(int totalCount) : EmptyMuninExplorerClient
    {
        public int LastPage { get; private set; }
        public int Calls { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            LastPage = page;
            Calls++;

            return Task.FromResult(page == 1 ? ResultPage(totalCount) : new Page<VariableSummary>());
        }
    }

    /// <summary>
    /// Answers page 1, 404s anything after it into an empty <see cref="Page{T}"/> the same way
    /// <see cref="NotFoundPagedClient"/> does — and then fails outright, so the retreat's own fetch
    /// is the call that throws. The transient blip the retreat has to survive, arriving in the one
    /// window where the result on screen is the empty page the retreat is trying to escape.
    /// </summary>
    private sealed class RetreatFailingClient(int totalCount) : EmptyMuninExplorerClient
    {
        public int Calls { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Calls++;

            return Calls switch
            {
                1 => Task.FromResult(ResultPage(totalCount)),
                2 => Task.FromResult(new Page<VariableSummary>()),
                _ => throw new HttpRequestException("nede")
            };
        }
    }

    /// <summary>
    /// A client that hands back rows but describes nothing about the paging it did them by:
    /// <see cref="Page{T}.Size"/>, <see cref="Page{T}.PageNumber"/> and
    /// <see cref="Page{T}.TotalPages"/> all stay at zero.
    /// </summary>
    /// <remarks>
    /// Which is what a substituted <see cref="IMuninExplorerClient"/> leaves them at — a host's mock,
    /// or a stand-in over a different backend — and is the case the arithmetic fallbacks in
    /// <c>TotalPages</c>, <c>ResultPageSize</c> and <c>ResultPage</c> exist for. Every other fake here
    /// echoes <c>Size = pageSize</c> back, which makes the fallback and the server's own answer
    /// indistinguishable and so pins neither.
    /// </remarks>
    private sealed class SizelessPagedClient(int totalCount) : EmptyMuninExplorerClient
    {
        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                ResultPage(totalCount, page, pageSize) with { PageNumber = 0, Size = 0, TotalPages = 0 });
        }
    }

    /// <summary>
    /// A server that clamps an out-of-range page rather than 404ing it: asked for page 12 of 8 it
    /// answers page 8, and says so in the page it echoes back.
    /// </summary>
    private sealed class ClampingPagedClient(int totalCount, int maxPage) : EmptyMuninExplorerClient
    {
        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
            => Task.FromResult(ResultPage(totalCount, Math.Min(page, maxPage)));
    }

    /// <summary>Forrige and Neste, which are not the only buttons in the pager.</summary>
    /// <remarks>
    /// A child selector, so neither the numbered pages nor the size control is caught by it: those
    /// sit one level down inside their own wrappers, and every caller here counts on this being
    /// exactly the pair.
    /// </remarks>
    private static IReadOnlyList<AngleSharp.Dom.IElement> PagerButtons(
        IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("div.munin-explorer-pagination .munin-explorer-pagination-content > button");

    private static AngleSharp.Dom.IElement Previous(IRenderedComponent<VariableSearch> cut) =>
        PagerButtons(cut)[0];

    private static AngleSharp.Dom.IElement Next(IRenderedComponent<VariableSearch> cut) =>
        PagerButtons(cut)[^1];

    /// <summary>The numbered buttons, in the order they are drawn.</summary>
    private static IReadOnlyList<AngleSharp.Dom.IElement> PageNumberButtons(
        IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("div.munin-explorer-pagination-pages > button");

    /// <summary>Where the pager says the reader is, as <c>"2/13"</c>.</summary>
    /// <remarks>
    /// Read off the run of numbers rather than off a caption, which is where the position moved to
    /// under Fhi.Metadata-ejcbi: the filled number is the page in force, and the run always ends on
    /// the last page. The separator is this helper's own and not the component's — nothing on
    /// screen says "2/13", so no caller can mistake this for an assertion about prose, and the one
    /// English test asserts the numbers' own labels instead. <c>Single</c> is load-bearing: two
    /// filled numbers, or none, is a pager that has stopped saying where the reader is.
    /// </remarks>
    private static string Position(IRenderedComponent<VariableSearch> cut)
    {
        var numbers = PageNumberButtons(cut);
        var current = numbers.Single(number => number.GetAttribute("aria-current") == "page");

        return $"{current.TextContent}/{numbers[^1].TextContent}";
    }

    private static string StatusLine(IRenderedComponent<VariableSearch> cut) =>
        cut.Find("p[role='status']").TextContent;

    [Fact]
    public void Page_WhenNextIsPressed_ThenTheNextPageIsFetchedWithTheSearchAndOrderIntact()
    {
        // Turning a page must not quietly become a new search: the rows would change for two
        // reasons at once and the user would have no way to tell which.
        var client = new PagedClient(312);
        var cut = RenderWith(client, b => b.Add(c => c.Search, "tale"));

        ClickSort(cut, "Kilde"); // something for the page turn to preserve

        Next(cut).Click();

        Assert.Equal(2, client.LastPage);
        Assert.Equal("tale", client.LastSearch);
        Assert.Equal(SortField.Kilde, client.LastSort);
        Assert.Equal(SortDirection.Ascending, client.LastDirection);
        Assert.Equal(3, client.Calls); // initial load, the sort, this page turn
        Assert.Equal("2/13", Position(cut));
    }

    [Fact]
    public void Page_WhenPreviousIsPressed_ThenThePageBeforeIsFetched()
    {
        var client = new PagedClient(312);
        var cut = RenderWith(client);

        Next(cut).Click();
        Next(cut).Click();
        Assert.Equal("3/13", Position(cut));

        Previous(cut).Click();

        Assert.Equal(2, client.LastPage);
        Assert.Equal("2/13", Position(cut));
        Assert.Contains("Variabel 26", cut.Markup);
    }

    [Fact]
    public void Page_WhenOnTheFirstPage_ThenPreviousIsUnavailableAndAsksForNothing()
    {
        var client = new PagedClient(312);
        var cut = RenderWith(client);

        Assert.Equal("true", Previous(cut).GetAttribute("aria-disabled"));
        Assert.Null(Next(cut).GetAttribute("aria-disabled"));

        Previous(cut).Click();

        Assert.Equal(1, client.Calls); // the initial load, and nothing since
        Assert.Equal("1/13", Position(cut));
    }

    [Fact]
    public void Page_WhenOnTheLastPage_ThenNextIsUnavailableAndAsksForNothing()
    {
        // An exact multiple of the page size: 50 rows at 25 a page is two full pages, which is
        // where an off-by-one in the page count offers a third page with nothing on it.
        var client = new PagedClient(50);
        var cut = RenderWith(client);

        Next(cut).Click();

        Assert.Equal("2/2", Position(cut));
        Assert.Equal("true", Next(cut).GetAttribute("aria-disabled"));
        Assert.Null(Previous(cut).GetAttribute("aria-disabled"));

        Next(cut).Click();

        Assert.Equal(2, client.Calls); // initial load and the one page turn
        Assert.Equal("2/2", Position(cut));
    }

    [Fact]
    public void Page_AtEitherEndOfTheList_ThenTheButtonsAreNotDisabledAndKeepTheirFocus()
    {
        // The reason aria-disabled is used instead of the disabled attribute. Pressing Neste until
        // the last page is the ordinary way to reach it, and disabling the element that currently
        // has focus drops focus to <body> — so the reward for finishing the list would be tabbing
        // from the top of the host's page again. Same decision as the never-disabled Søk button.
        var client = new PagedClient(50);
        var cut = RenderWith(client);

        Assert.All(PagerButtons(cut), button => Assert.False(button.HasAttribute("disabled")));

        Next(cut).Click();

        Assert.All(PagerButtons(cut), button => Assert.False(button.HasAttribute("disabled")));
        Assert.Equal("true", Next(cut).GetAttribute("aria-disabled"));
    }

    [Fact]
    public void Page_WhenTheWholeResultFitsOnOnePage_ThenThereIsNoPagerAtAll()
    {
        // "Side 1 av 1" between two buttons that can never do anything is furniture, and the skip
        // link would be a tab stop leading nowhere.
        var cut = RenderWith(new PagedClient(3));

        Assert.Empty(cut.FindAll("div.munin-explorer-pagination"));
        Assert.Empty(cut.FindAll("a.munin-explorer-skiplink-pagination"));
    }

    [Fact]
    public void Page_WhenThereAreNoHitsAtAll_ThenThereIsNoPager()
    {
        var cut = RenderWith(new PagedClient(0));

        Assert.Empty(cut.FindAll("div.munin-explorer-pagination"));
        Assert.DoesNotContain("Viser", StatusLine(cut));
        Assert.Contains("Ingen variabler passet søket", StatusLine(cut));
    }

    [Fact]
    public void Page_WhenANewSearchIsMade_ThenItStartsAtPageOneAgain()
    {
        // A different search is a different result set, and page 3 of the old one means nothing
        // in it. Without this the user searches and lands in the middle of the answer.
        var client = new PagedClient(312);
        var cut = RenderWith(client);

        Next(cut).Click();
        Next(cut).Click();

        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        Assert.Equal(1, client.LastPage);
        Assert.Equal("svelging", client.LastSearch);
        Assert.Equal("1/13", Position(cut));
    }

    [Fact]
    public void Page_WhenTheOrderChanges_ThenItStartsAtPageOneAgain()
    {
        // Reordering renumbers every page, so page 3 of the old order holds rows from the middle
        // of a sequence the reader never saw the start of.
        var client = new PagedClient(312);
        var cut = RenderWith(client);

        Next(cut).Click();
        Next(cut).Click();

        ClickSort(cut, "Datasamling");

        Assert.Equal(1, client.LastPage);
        Assert.Equal("1/13", Position(cut));
    }

    [Fact]
    public void Page_WhenAFetchIsAlreadyRunning_ThenTheClickIsIgnored()
    {
        // Same rule as a second sort click: dropped rather than queued, so two
        // impatient clicks cannot leave the position saying one page while the rows are another.
        var client = new SlowClient(ResultPage(312));
        var cut = RenderWith(client);

        cut.Find("form").Submit(); // second search, still in flight
        Next(cut).Click();

        Assert.Equal(2, client.Calls); // the initial load and the stalled search, not the page turn
        Assert.Equal("1/13", Position(cut));
    }

    [Fact]
    public void Page_WhenTheFetchFails_ThenTheFailureIsReportedInsteadOfEscaping()
    {
        var client = new FailingClient(ResultPage(312));
        var cut = RenderWith(client);

        Next(cut).Click();

        Assert.Contains("Kunne ikke hente variabler", cut.Markup);
    }

    [Fact]
    public void Page_WhenTheFetchFails_ThenTheRowsAndThePagerStayOnScreen()
    {
        // The component's standing rule: a control the user just pressed is never taken out of the
        // document, because that drops focus to <body> and a keyboard user restarts from the top of
        // helsedata's CMS page. It is why Søk is never disabled and why the pager uses
        // aria-disabled — and the pager is the only pressable control here that is rendered
        // conditionally, so a page turn that cleared the rows is the one way left to break it.
        var client = new FailingClient(ResultPage(312));
        var cut = RenderWith(client);

        Next(cut).Click();

        Assert.NotEmpty(cut.FindAll("div.munin-explorer-pagination"));
        Assert.Equal("1/13", Position(cut)); // rolled back, and still describing real rows
        Assert.Contains("Variabel 1", cut.Markup);
        Assert.Contains("Viser 1–25 av 312 variabler funnet", StatusLine(cut));
    }

    [Fact]
    public void Search_WhenTheFetchFails_ThenThePreviousSearchesRowsAreNotLeftBehind()
    {
        // The other half of the same rule. A page turn keeps its rows because they came from the
        // search still on screen; a failed *search* has none of its own, and leaving the previous
        // one's rows under the error would say they answered the new query.
        var client = new FailingClient(ResultPage(312));
        var cut = RenderWith(client);

        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        Assert.Contains("Kunne ikke hente variabler", cut.Markup);
        Assert.Empty(cut.FindAll("ul.munin-explorer-data-list > li"));
        Assert.Empty(cut.FindAll("div.munin-explorer-pagination"));
    }

    [Fact]
    public void Page_WhenTheResultShrankBetweenTheTwoRequests_ThenItLandsOnTheLastPageThatExists()
    {
        // The clamp in GoToPageAsync measures against the count the *previous* answer carried, so
        // it can offer a page that has since stopped existing. Left alone the reader would be told
        // "Ingen variabler passet søket" over a search that matched 200 rows, with no pager left
        // to press.
        // Eleven answers out of 312 rows carry the reader to page 11; the twelfth request — for
        // page 12 of the 13 the pager is still offering — arrives after the index dropped to 200.
        var client = new ShrinkingPagedClient(312, calmCalls: 11, afterwards: 200);
        var cut = RenderWith(client);

        for (var i = 0; i < 11; i++)
        {
            Next(cut).Click();
        }

        Assert.Equal(8, client.LastPage); // asked for 12, told it was gone, went to the last real one
        Assert.Equal("8/8", Position(cut));
        Assert.Contains("Viser 176–200 av 200 variabler funnet", StatusLine(cut));
        Assert.Equal(25, cut.FindAll("ul.munin-explorer-data-list > li").Count);
    }

    [Fact]
    public void Page_WhenTheApiReportsAnOutOfRangePageAsNotFound_ThenItFallsBackToTheFirstPage()
    {
        // MuninExplorerClient maps 404 to an empty Page rather than throwing, so nothing rolls the
        // page number back: the count and the page total arrive as zero, which describes no page at
        // all. Page 1 is the one page that can never be out of range.
        var client = new NotFoundPagedClient(312);
        var cut = RenderWith(client);

        Next(cut).Click();

        Assert.Equal(1, client.LastPage);
        Assert.Equal(3, client.Calls); // the initial load, the missing page 2, and the way back
        Assert.Equal("1/13", Position(cut));
        Assert.Contains("Viser 1–25 av 312 variabler funnet", StatusLine(cut));
    }

    [Fact]
    public void Page_WhenAPageArrivesWithNoRowsOnIt_ThenThePagerIsStillThereToGetBackFrom()
    {
        // Belt to the retreat's braces: the pager is rendered from the page count and not from the
        // rows, so an answer carrying a count but no rows leaves something to press instead of a
        // dead end. Past page one RetreatFromEmptyPageAsync steps out of that state; on page one
        // there is nowhere to step to, so the pager staying is the whole of the recovery.
        var cut = RenderWith(new FakeClient(new Page<VariableSummary>
        {
            Items = [],
            TotalCount = 312,
            PageNumber = 1,
            Size = 25,
            TotalPages = 13
        }));

        Assert.NotEmpty(cut.FindAll("div.munin-explorer-pagination"));
        Assert.Equal("1/13", Position(cut));
        Assert.Null(Next(cut).GetAttribute("aria-disabled"));
    }

    [Fact]
    public void Page_WhenTheServerAnswersADifferentPageThanItWasAsked_ThenTheRangeFollowsTheAnswer()
    {
        // The same treatment the page size already gets: an API that clamps page 12 to page 8 and
        // says so has described itself truthfully, and the row range has to be counted from what
        // arrived rather than from what was asked for — otherwise the status line offers rows the
        // reader is not looking at.
        var cut = RenderWith(new ClampingPagedClient(312, maxPage: 1));

        Next(cut).Click();

        Assert.Contains("Viser 1–25 av 312 variabler funnet", StatusLine(cut));

        // And the caption between the buttons counts from the same answer. Pinning only the range
        // would leave the pager free to say "Side 2 av 13" over page 1's rows — the row range and
        // the position describing two different pages of one result.
        Assert.Equal("1/13", Position(cut));
    }

    [Fact]
    public void Page_WhenTheServerKeepsAnsweringTheSamePage_ThenThePositionDoesNotWalkAwayFromTheRows()
    {
        // The half that only shows up on the second press. With the position taken from the number
        // that was asked for, Neste stays enabled against a page the server disowned, so every
        // further press bumps the caption — "Side 3 av 13", "Side 4 av 13" — while the same 25 rows
        // sit underneath it.
        var cut = RenderWith(new ClampingPagedClient(312, maxPage: 1));

        Next(cut).Click();
        Next(cut).Click();
        Next(cut).Click();

        Assert.Equal("1/13", Position(cut));
        Assert.Contains("Viser 1–25 av 312 variabler funnet", StatusLine(cut));
        Assert.Contains("Variabel 1", cut.Markup);
    }

    [Fact]
    public void Page_WhenTheRetreatLandsOnASinglePageResult_ThenThePagerIsStillUnderTheFinger()
    {
        // The pager is normally left out of a single-page result, on the grounds that one is only
        // ever reached by a new search or a new ordering — neither started from a pager button. The
        // retreat is the exception: an index that shrank to one page's worth between two requests
        // answers Neste with an empty page and puts the reader back on page 1 of 1. Dropping the
        // pager in that render would take Neste out of the document under the finger that pressed
        // it, which is the failure the retreat exists to avoid rather than a new one to introduce.
        var cut = RenderWith(new ShrinkingPagedClient(312, calmCalls: 1, afterwards: 10));

        Next(cut).Click();

        Assert.NotEmpty(cut.FindAll("div.munin-explorer-pagination"));
        Assert.NotEmpty(cut.FindAll("a.munin-explorer-skiplink-pagination"));
        Assert.Equal("1/1", Position(cut));
        Assert.Contains("10 variabler funnet", StatusLine(cut)); // the whole result, so no range
        Assert.Equal(10, cut.FindAll("ul.munin-explorer-data-list > li").Count);

        // Both ends of a one-page result: neither button can go anywhere, and both say so without
        // being taken away.
        Assert.Equal("true", Previous(cut).GetAttribute("aria-disabled"));
        Assert.Equal("true", Next(cut).GetAttribute("aria-disabled"));
    }

    [Fact]
    public void Page_WhenANewSearchFollowsARetreatToOnePage_ThenTheOneButtonPagerIsGoneAgain()
    {
        // The other half of the same rule: the pager is kept because a button was pressed, not
        // forever. A search is not started from one, so a single-page answer to it costs no
        // furniture — and the reader's focus is in the search box, not on a pager button.
        var cut = RenderWith(new ShrinkingPagedClient(312, calmCalls: 1, afterwards: 10));

        Next(cut).Click();

        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        Assert.Empty(cut.FindAll("div.munin-explorer-pagination"));
        Assert.Empty(cut.FindAll("a.munin-explorer-skiplink-pagination"));
    }

    [Fact]
    public void Page_WhenTheRetreatsOwnFetchFails_ThenTheRowsItWasEscapingBackToAreRestored()
    {
        // The retreat turns a second page, so it can fail the same way the first one can — and its
        // failure is the worse of the two, because the result it would otherwise keep is the empty
        // page it was called to escape from. Left unchecked the reader gets "Ingen variabler passet
        // søket" over a search that matched 312, and no pager either: a zero count makes TotalPages
        // 1 and takes the guard's other branch with it. So the whole page turn is undone, back to
        // the page that had rows on it.
        var client = new RetreatFailingClient(312);
        var cut = RenderWith(client);

        Next(cut).Click();

        Assert.Equal(3, client.Calls); // the initial load, the missing page 2, and the failed way back
        Assert.Contains("Kunne ikke hente variabler", cut.Markup);
        Assert.NotEmpty(cut.FindAll("div.munin-explorer-pagination"));
        Assert.Equal("1/13", Position(cut));
        Assert.Contains("Viser 1–25 av 312 variabler funnet", StatusLine(cut));
        Assert.Contains("Variabel 1", cut.Markup);
        Assert.DoesNotContain("Ingen variabler passet", StatusLine(cut));
    }

    [Fact]
    public void Page_Always_ThenTheHostIsNotToldTheSearchChanged()
    {
        // SearchChanged is the host's URL contract and turning a page did not change what was
        // searched for. The page number belongs in that URL too, but through its own contract.
        var reported = new List<string?>();
        var cut = RenderWith(new PagedClient(312),
                            b => b.Add(c => c.Search, "tale")
                                  .Add(c => c.SearchChanged, (string? s) => reported.Add(s)));

        reported.Clear(); // the initial load's own notification

        Next(cut).Click();

        Assert.Empty(reported);
    }

    [Fact]
    public void Page_WhenThePageTurns_ThenTheStatusLineSaysWhichRowsAreOnScreen()
    {
        // "Viser 25 av 312" was true only of the first page. The live region is what announces a
        // page change, so this sentence is also the announcement — hence one sentence, not two.
        var cut = RenderWith(new PagedClient(312));

        Assert.Contains("Viser 1–25 av 312 variabler funnet", StatusLine(cut));

        Next(cut).Click();

        Assert.Contains("Viser 26–50 av 312 variabler funnet", StatusLine(cut));
        Assert.Contains("sortert på Standard, stigende", StatusLine(cut));
    }

    [Fact]
    public void Page_WhenTheLastPageIsPartlyFull_ThenTheRangeStopsAtTheRowsThatExist()
    {
        // 13 pages of 25 over 312 rows leaves 12 on the last one. Counting the range as
        // page × size would caption it "301–325 av 312".
        var cut = RenderWith(new PagedClient(312));

        for (var i = 0; i < 12; i++)
        {
            Next(cut).Click();
        }

        Assert.Equal("13/13", Position(cut));
        Assert.Contains("Viser 301–312 av 312 variabler funnet", StatusLine(cut));
        Assert.Equal(12, cut.FindAll("ul.munin-explorer-data-list > li").Count);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(500, 100)]
    [InlineData(int.MaxValue, 100)]
    public void Page_WhenTheHostAsksForAnImpossiblePageSize_ThenItIsClampedToWhatTheApiAccepts(
        int asked, int sent)
    {
        // Both ends of the documented 1–100 range. A zero page size would make every page count a
        // division by zero, and the server clamps regardless, so asking for something outside that
        // only desynchronises the two: it would answer with 100 rows while the component counted
        // the pages — and wrote the row range — as if it had asked for half a billion.
        var client = new PagedClient(312, rowsPerPage: 1);

        RenderWith(client, b => b.Add(c => c.PageSize, asked));

        Assert.Equal(sent, client.LastPageSize);
    }

    [Theory]
    [InlineData(500, "2/4", "Viser 101–200 av 312")]
    [InlineData(0, "2/312", "Viser 2–2 av 312")]
    public void Page_WhenTheServerDescribesNoPageSize_ThenTheArithmeticUsesTheClampedOneNotTheAsked(
        int asked, string position, string range)
    {
        // The row range and the page count are counted client-side whenever the server leaves
        // `size` at zero, and they have to be counted against the size the rows were actually
        // requested with — the clamped one, which is what went out on the wire. Counting against
        // the raw PageSize parameter instead is a one-keystroke slip that no other test would
        // catch, because every other fake echoes the size back and hides the fallback: 500 would
        // make this one page of 312 and take the pager off screen entirely, and 0 would divide by
        // zero. Both ends of the clamp, so neither direction of the slip survives.
        var cut = RenderWith(new SizelessPagedClient(312), b => b.Add(c => c.PageSize, asked));

        Next(cut).Click();

        Assert.Equal(position, Position(cut));
        Assert.Contains(range, StatusLine(cut));
    }

    [Fact]
    public void Page_WhenTheLanguageIsEn_ThenThePagerIsEnglishToo()
    {
        var cut = RenderWith(new PagedClient(312), b => b.Add(c => c.Language, "en"));

        Assert.Equal("Previous", Previous(cut).TextContent);
        Assert.Equal("Next", Next(cut).TextContent);

        // The numbers themselves are digits in any language; what has to be translated is what a
        // screen reader hears instead of "one", and the two say different things.
        Assert.Equal("Showing page 1", AccessibleName.Of(PageNumberButtons(cut)[0]));
        Assert.Equal("Go to page 2", AccessibleName.Of(PageNumberButtons(cut)[1]));

        Assert.Equal(
            "Variables per page",
            AccessibleName.Of(cut.Find(".munin-explorer-pagination-size select")));
        Assert.Equal("Skip to pagination", cut.Find("a.munin-explorer-skiplink-pagination").TextContent);
        Assert.Contains("Showing 1–25 of 312 variables found", StatusLine(cut));
    }

    // ---------------------------------------------------------------------------------
    // The shape decided in Fhi.Metadata-ejcbi: Forrige, numbered pages, Neste, and a
    // page-size dropdown. What it replaced was "Side 1 av 907" between two buttons, which
    // says where the reader is and gives them nowhere to go — page 453 was 452 presses
    // away, and the last page was unreachable in any practical sense.
    // ---------------------------------------------------------------------------------

    [Fact]
    public void Page_WhenTheListIsLong_ThenTheLastPageIsOnePressAwayRatherThanTwelve()
    {
        // The defect itself. Forrige and Neste move by one, so before this the only route to the
        // end of a 13-page list was pressing Neste twelve times.
        var client = new PagedClient(312);
        var cut = RenderWith(client);

        var last = PageNumberButtons(cut)[^1];

        Assert.Equal("13", last.TextContent);

        last.Click();

        Assert.Equal(13, client.LastPage);
        Assert.Equal("13/13", Position(cut));
    }

    [Fact]
    public void Page_WhenTheRunIsDrawn_ThenExactlyOneNumberSaysItIsThePageInForce()
    {
        // Two would be a pager describing two places at once; none would be a row of numbers with
        // nothing saying which one the reader is standing on, which is what a screen reader gets
        // when the fill is the only marker.
        var cut = RenderWith(new PagedClient(312));

        Assert.Single(PageNumberButtons(cut), n => n.GetAttribute("aria-current") == "page");

        Next(cut).Click();

        var current = PageNumberButtons(cut).Single(n => n.GetAttribute("aria-current") == "page");

        Assert.Equal("2", current.TextContent);
    }

    [Fact]
    public void Page_WhenAScreenReaderMeetsTheRun_ThenEachNumberSaysWhetherItMovesOrMarks()
    {
        // "1" and "2" are the same word to a screen reader reading a row of digits. What tells them
        // apart is the sentence each carries, and the two sentences are deliberately different in
        // kind: where pressing would go, and where the reader already is.
        var cut = RenderWith(new PagedClient(312));

        var numbers = PageNumberButtons(cut);

        Assert.Equal("Viser side 1", AccessibleName.Of(numbers[0]));
        Assert.Equal("Gå til side 2", AccessibleName.Of(numbers[1]));

        // The visible digit is inside the sentence, or a speech-input user saying "2" reaches
        // nothing (WCAG 2.5.3).
        Assert.All(numbers, number => Assert.Contains(number.TextContent, AccessibleName.Of(number)));
    }

    [Fact]
    public void Page_WhenTheRunSkipsPages_ThenTheSkipIsNotSomethingToPressOrHear()
    {
        // The ellipsis stands for pages, not for a page. Left announced it is a control that does
        // nothing; left as a button it is a tab stop that does nothing.
        var cut = RenderWith(new PagedClient(312));

        var skip = cut.Find(".munin-explorer-pagination-pages > span");

        Assert.Equal("…", skip.TextContent);
        Assert.Equal("true", skip.GetAttribute("aria-hidden"));

        // 13 pages, the run showing 1 2 3 … 13: six numbers would mean the skip became one.
        Assert.Equal(["1", "2", "3", "13"], PageNumberButtons(cut).Select(n => n.TextContent));
    }

    [Fact]
    public void Page_WhenTheSizeIsChosen_ThenItIsADropdownRatherThanARowOfButtons()
    {
        // The other half of the decision, taken from Runa: helsedata.no has no page-size control at
        // all, and three buttons plus a label was three names wide in a row that already carries a
        // pager. A <select> is one control, and one an unstyled host still draws as a dropdown.
        var cut = RenderWith(new PagedClient(312));

        var size = cut.Find(".munin-explorer-pagination-size");

        Assert.Empty(size.QuerySelectorAll("button"));
        Assert.Equal(["10", "20", "50"], size.QuerySelectorAll("option").Select(o => o.TextContent));
        Assert.Equal("Variabler per side", AccessibleName.Of(size.QuerySelector("select")!));
    }

    // ---------------------------------------------------------------------------------
    // The pager's own accessibility and styling contract. The class names here are ours,
    // under the munin-explorer prefix, and were helsedata's `variables-pagination*` until
    // Fhi.Metadata-hyyxl: Stiler defines no pagination rule of its own, their variable
    // page's stylesheet does, and borrowing it left every host outside their estate with an
    // unstyled pager. Pinning the names is what keeps someone from "tidying" them into
    // names no stylesheet has ever heard of — back into helsedata's prefix included.
    // ---------------------------------------------------------------------------------

    [Fact]
    public void Render_WhenThereIsMoreThanOnePage_ThenThePagerWearsOurOwnPrefixedClassNames()
    {
        var cut = RenderWith(new PagedClient(312));

        var content = cut.Find("div.munin-explorer-pagination > div.munin-explorer-pagination-content");

        Assert.NotNull(content);
        Assert.Equal(2, PagerButtons(cut).Count);
        Assert.All(PagerButtons(cut), button => Assert.Contains("hd-button-square", button.ClassName!));
    }

    [Fact]
    public void Render_WhenThereIsMoreThanOnePage_ThenThePagerWearsTheClassesHelsedatasOwnPagerWears()
    {
        // Read off https://helsedata.no/no/variabler/?page=search on 2026-09-03: page turns are
        // `hd-button-square button-square--ghost`, numbers are `hd-button-reset`, the one in force
        // is marked `current`. First shipped version used the square pair (Fhi.Metadata-ejcbi).
        var cut = RenderWith(new PagedClient(312));

        Assert.All(
            PagerButtons(cut),
            button => Assert.Equal("hd-button-square button-square--ghost", button.ClassName));

        var numbers = PageNumberButtons(cut);

        Assert.NotEmpty(numbers);
        Assert.All(numbers, number => Assert.Contains("hd-button-reset", number.ClassName!));
        Assert.All(numbers, number => Assert.DoesNotContain("hd-button-square", number.ClassName!));

        var inForce = Assert.Single(numbers, number => number.ClassList.Contains("current"));

        Assert.Equal("1", inForce.TextContent);
        Assert.Equal("page", inForce.GetAttribute("aria-current"));
    }

    [Fact]
    public void Render_WhenThereIsMoreThanOnePage_ThenThePagerBorrowsNothingFromHelsedatasOwnStylesheet()
    {
        // The whole subtree, not just the two names above, because what this guards against is a
        // helsedata name creeping back in beside them. That is not hypothetical: the pager wore
        // `variables-pagination*` for as long as it did precisely because their variables.css had
        // the rule and Stiler had none, and the argument for borrowing reads as sound right up
        // until the component is mounted somewhere that stylesheet is not.
        //
        // An exact list rather than a prefix check: the buttons are deliberately Stiler's own, so
        // "everything here is ours" would be false, and "nothing here is helsedata's" is only
        // checkable by naming what is here.
        var cut = RenderWith(new PagedClient(312));

        var pager = cut.Find("div.munin-explorer-pagination");

        var names = HostClassNames.Of(pager.QuerySelectorAll("[class]").Prepend(pager))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(
        [
            "button-square--ghost",               // Stiler, the two page turns
            "caption",                            // Stiler, the size label and the run's ellipsis
            "current",                            // the page in force; Stiler scopes its own .current to .page-tabs__tab
            "hd-button-reset",                    // Stiler, the numbered pages
            "hd-button-square",                   // Stiler, the square shape of the two page turns
            "margin-right",                       // Stiler, what keeps the numbers apart
            "munin-explorer-pagination",          // ours, Stiler components/munin-explorer/
            "munin-explorer-pagination-content",  // ours, Stiler components/munin-explorer/
            "munin-explorer-pagination-pages",    // ours, and outstanding with Stiler
            "munin-explorer-pagination-size",     // ours, and outstanding with Stiler
        ], names);
    }

    [Fact]
    public void Render_WhenThereIsMoreThanOnePage_ThenEveryClassNameInThePagerIsOneSomeStylesheetDefines()
    {
        // The pager is drawn only when there is more than one page, so it slips past every other
        // Orphans check in this file — each of those renders a single page and the pager is not in
        // the DOM to be read. That mattered less while its names were helsedata's, listed in
        // host-class-names.txt: they were defined whatever this repository did. They are ours now,
        // the sample stylesheet is the only thing here that defines them, and a name with no rule
        // renders at raw browser defaults inside an otherwise styled page.
        //
        // The whole render rather than the pager subtree, because the pager is not the only thing
        // gated on more than one page: `munin-explorer-skiplink-pagination` is too, and it sits
        // outside div.munin-explorer-pagination, so a subtree check would leave the one other name
        // in this branch unread — as would anything a later >1-page branch adds.
        var cut = RenderWith(new PagedClient(312));

        // The pager has to actually be in this render, or the check below passes on an empty set.
        cut.Find("div.munin-explorer-pagination");

        Assert.Equal([], HostClassNames.Orphans(HostClassNames.Of(cut.FindAll("[class]"))));
    }

    [Fact]
    public void Render_WhenThereIsMoreThanOnePage_ThenTheSkipLinkComesBeforeTheCardsAndTargetsThePager()
    {
        // Without it a keyboard user tabs through 25 cards to reach Neste. It has to sit ahead of
        // the list to save anything, and its target has to be focusable programmatically, or
        // following it moves the viewport while focus stays behind.
        var cut = RenderWith(new PagedClient(312));

        var skiplink = cut.Find("a.munin-explorer-skiplink-pagination");
        var pager = cut.Find("div.munin-explorer-pagination");

        Assert.Equal($"#{pager.Id}", skiplink.GetAttribute("href"));
        Assert.Equal("-1", pager.GetAttribute("tabindex"));
        Assert.Equal("Hopp til paginering", skiplink.TextContent);

        // Ahead of the results, otherwise it skips nothing.
        var markup = cut.Markup;
        // Ahead of the ROWS, not ahead of the header: the header holds a sort button per column on
        // screen and is worth tabbing through. It is the twenty-five variables the link skips.
        Assert.True(markup.IndexOf("munin-explorer-skiplink-pagination", StringComparison.Ordinal)
                    < markup.IndexOf("<ul class=\"munin-explorer-data-list\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Render_WhenThereIsMoreThanOnePage_ThenTheSkipLinkIsOursAndSitsOutsideTheColumnPickerHeader()
    {
        // The two facts Stiler's rule for this link stands on, neither of which any other check
        // here can see. Both guards in this repository ask whether a NAME has a rule, and both
        // look in the same two places: the capture of helsedata's live page and the sample
        // stylesheet. Neither reads Stiler. The borrowed `skiplink-pagination` was in both — it is
        // helsedata's own name and both samples style it themselves — while a host on Stiler alone
        // drew a permanently visible "Hopp til paginering" over every multi-page result list, and
        // nothing here could tell. The failure runs backwards from an ordinary missing rule: what
        // was missing was the rule that HIDES the link, so it showed up as an extra link rather
        // than as an unstyled one.
        //
        // So: the name is ours, whole, under our prefix — a borrowed name here means a host
        // outside helsedata has nowhere to get the rule from. And the anchor is no descendant of
        // munin-explorer-header, which opens and closes entirely inside ColumnPicker() well before
        // this link is rendered, which is why Stiler's rule for it is unscoped.
        var cut = RenderWith(new PagedClient(312));

        var skiplink = cut.Find("a.munin-explorer-skiplink-pagination");

        Assert.Equal("munin-explorer-skiplink-pagination", skiplink.GetAttribute("class"));

        // The header is in this render — so the check below is about where the anchor sits, not
        // about an element that happens to be absent.
        Assert.NotEmpty(cut.FindAll("div.munin-explorer-header"));
        Assert.Empty(cut.FindAll(".munin-explorer-header a.munin-explorer-skiplink-pagination"));
    }

    [Fact]
    public void SkipLink_WhenTheSampleStylesheetHidesIt_ThenItGoesOffScreenRatherThanOutOfTheTabOrder()
    {
        // The half of the bug no other check in this repository can see. The guards ask whether a
        // name has a rule that declares SOMETHING — HostClassNames.Orphans and
        // scripts/assert-sample-css-in-step.sh both read the block now, so an empty one no longer
        // reads as coverage — but neither can ask WHICH declarations, because they are asked of all
        // ~75 names at once and the answer differs for every one. The skip link satisfied them the
        // whole time it was broken and would satisfy them still: its resting rule was never empty.
        // What was missing on a Stiler-only host was one particular DECLARATION, the one that takes
        // the link off screen until it is focused, and only a test about this link can name it.
        //
        // `display: none` is the way the invariant gets broken, and it is the tempting way: it
        // looks like hiding, and it reads as tidier than a negative offset. It also takes the
        // anchor out of the tab order, which deletes the link for exactly the reader it exists for
        // — the keyboard user who would otherwise tab through twenty-five cards to reach the next
        // page. That is a WCAG 2.1 AA regression on a site where AA is a legal requirement, and it
        // is invisible to anyone using a mouse.
        //
        // Whitespace is squeezed out first, so `position:absolute` answers for `position: absolute`
        // and a reformat of the samples does not read as a regression.
        var rules = HostClassNames.SampleDeclarationsFor("munin-explorer-skiplink-pagination");
        static string Squeezed(string css) => new([.. css.Where(c => !char.IsWhiteSpace(c))]);

        // Each rule is picked by its exact selector and then read in file order, and the first is
        // the base one. Not `Assert.Single`: this file writes responsive overrides under the
        // identical selector inside an `@media`, and those come back as rules of their own — three
        // names already appear twice that way. Adding such an override here breaks nothing, and it
        // must not report as "the collection contained 2 matching elements" against an invariant
        // it leaves intact.
        IReadOnlyList<string> BlocksFor(string selector) =>
            [.. rules.Where(r => r.Selector == selector).Select(r => Squeezed(r.Declarations))];

        var resting = BlocksFor(".munin-explorer-skiplink-pagination");
        var focused = BlocksFor(".munin-explorer-skiplink-pagination:focus");

        Assert.NotEmpty(resting);
        Assert.Contains("position:absolute", resting[0], StringComparison.Ordinal);
        Assert.Contains("left:-10000px", resting[0], StringComparison.Ordinal);

        // The twin has to exist and has to undo the offset, which is the half an assertion about
        // the resting rule alone cannot see. Delete the `:focus` block and everything above still
        // passes, while the link stays at -10000px forever: the keyboard reader tabs onto a
        // focused link they can neither see nor read. That is the mirror image of the shipped bug
        // and the same WCAG 2.1 AA failure, 2.4.7 Focus Visible instead of a link nobody wanted.
        Assert.NotEmpty(focused);
        Assert.Contains("position:static", focused[0], StringComparison.Ordinal);

        // Across every rule: hiding it on focus would be the same regression arriving one keypress
        // later.
        Assert.All(rules, r => Assert.DoesNotContain("display:none", Squeezed(r.Declarations), StringComparison.Ordinal));
    }

    [Fact]
    public void Render_WhenThereIsMoreThanOnePage_ThenThePagerIsANamedLandmarkWithLabelledButtons()
    {
        // A second navigation landmark on the host's page has to say what it navigates, and
        // "Forrige" on its own does not say forrige what. Each accessible name starts with the
        // word on the button, so a speech-input user saying what they see still hits it (2.5.3).
        var cut = RenderWith(new PagedClient(312));

        var pager = cut.Find("div.munin-explorer-pagination");

        Assert.Equal("navigation", pager.GetAttribute("role"));
        Assert.Equal("Paginering", pager.GetAttribute("aria-label"));
        Assert.Equal("Forrige side", Previous(cut).GetAttribute("aria-label"));
        Assert.Equal("Neste side", Next(cut).GetAttribute("aria-label"));
        Assert.All(PagerButtons(cut), button => Assert.Equal("button", button.GetAttribute("type")));
    }

    [Fact]
    public void Render_WhenTwoInstancesShareAPage_ThenEachSkipLinkTargetsItsOwnPager()
    {
        // Duplicate DOM ids would send both skip links to the same pager — and fail WCAG 4.1.1.
        Services.AddSingleton<IMuninExplorerClient>(new PagedClient(312));

        var a = Render<VariableSearch>();
        var b = Render<VariableSearch>();

        Assert.NotEqual(a.Find("div.munin-explorer-pagination").Id, b.Find("div.munin-explorer-pagination").Id);
        Assert.Equal($"#{a.Find("div.munin-explorer-pagination").Id}",
                     a.Find("a.munin-explorer-skiplink-pagination").GetAttribute("href"));
    }

    // ---------------------------------------------------------------------------------
    // The filter panel. Two things have to hold for it to be worth anything: choosing a
    // facet narrows the list, and the counts beside the facets describe that same narrowed
    // list rather than the catalogue. Both come from the API — the component's part is to
    // ask both endpoints with the same selection, and to hand that selection to the host so
    // a filtered search can be linked to.
    // ---------------------------------------------------------------------------------

    private static readonly Guid Dodsarsak = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Tromso = new("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid Tromso4 = new("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly Guid Tromso4Visit = new("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly Guid Bakgrunn = new("cccccccc-0000-0000-0000-000000000001");
    private static readonly Guid Levekaar = new("cccccccc-0000-0000-0000-000000000002");

    /// <summary>Holds the facets read until the test answers it.</summary>
    private sealed class HeldFacetsClient(Page<VariableSummary> answer) : EmptyMuninExplorerClient
    {
        private readonly TaskCompletionSource<FilterOptions> _facets = new();
        private bool _failedOnce;

        /// <summary>Fail the first facets read, then hold every later one.</summary>
        public bool FailFirst { get; init; }

        public void Answer() => _facets.SetResult(Facets());

        public int SearchCalls { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            SearchCalls++;
            return Task.FromResult(answer);
        }

        public override Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default)
        {
            if (FailFirst && !_failedOnce)
            {
                _failedOnce = true;
                return Task.FromException<FilterOptions>(new HttpRequestException("nede"));
            }

            return _facets.Task;
        }
    }

    [Fact]
    public void Filters_BeforeTheFacetsHaveArrived_ThenTheColumnSaysItIsFetchingThem()
    {
        // Loki's review saw the filter column blank for ~2.4 s on first visit.
        var cut = RenderWith(new HeldFacetsClient(OnePage(Variable("1. Tale", "KODE"))));

        var column = cut.Find(".munin-explorer-filters");

        Assert.Equal("true", column.GetAttribute("aria-busy"));
        Assert.Equal("Henter filtre …", column.TextContent.Trim());
        Assert.Empty(cut.FindAll("fieldset.munin-explorer-filters"));
    }

    [Fact]
    public async Task Filters_WhenTheFacetsArrive_ThenTheFetchingLineGivesWayToThePanel()
    {
        var client = new HeldFacetsClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        await cut.InvokeAsync(client.Answer);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("fieldset.munin-explorer-filters")));
        Assert.DoesNotContain("Henter filtre", cut.Markup, StringComparison.Ordinal);
    }

    // The rows and the facets are two reads; the line over the rows reports the first alone (Fhi.Metadata-ur7iu).

    private static VariableSummary Typed(string name, string code) => Variable(name, code) with { DataType = "1" };

    private static IElement RowsStatus(IRenderedComponent<VariableSearch> cut) =>
        cut.Find(".munin-explorer-results__toolbar > p.caption");

    [Fact]
    public void Status_WhenTheRowsHaveLandedAndTheFacetsHaveNot_ThenItReportsTheRows()
    {
        // It said «Henter variabler» over rows already on screen until the counts came, ~2.4 s on test.
        var cut = RenderWith(new HeldFacetsClient(OnePage(Typed("1. Tale", "KODE"))));

        Assert.DoesNotContain("Henter variabler", RowsStatus(cut).TextContent, StringComparison.Ordinal);
        Assert.Contains("variabel funnet", RowsStatus(cut).TextContent, StringComparison.Ordinal);
        Assert.Equal("false", cut.Find("ul.munin-explorer-data-list").GetAttribute("aria-busy"));
    }

    [Fact]
    public void Status_WhileTheFacetsAreStillOut_ThenAPressIsStillDroppedAsBefore()
    {
        // Only what the line says moved: a second search while the counts are out would race them.
        var client = new HeldFacetsClient(OnePage(Typed("1. Tale", "KODE"), Typed("2. Syn", "KODE2")));
        var cut = RenderWith(client);
        var calls = client.SearchCalls;

        ClickSort(cut, "Navn");

        Assert.Equal(calls, client.SearchCalls);
    }

    [Fact]
    public void DataType_WhileTheFirstFacetsAreStillOut_ThenTheCellSaysSoRatherThanShowTheCode()
    {
        // The names come with the counts; the bare code «1» before them read as a value.
        var cut = RenderWith(new HeldFacetsClient(OnePage(Typed("1. Tale", "KODE"))));

        Assert.Equal("Henter …", CellText(cut, "dataType"));
    }

    [Fact]
    public async Task DataType_WhenTheFacetsArrive_ThenTheCellTakesTheirName()
    {
        var client = new HeldFacetsClient(OnePage(Typed("1. Tale", "KODE")));
        var cut = RenderWith(client);

        await cut.InvokeAsync(client.Answer);

        cut.WaitForAssertion(() => Assert.Equal("Tekst", CellText(cut, "dataType")));
    }

    [Fact]
    public void Filters_WhileTheirCountsAreReadAgain_ThenThePanelIsBusyAndTheRowsAreNot()
    {
        // The panel's aria-busy stays on the shared lock the browser gates wait on; only the rows' moved to their own flag.
        var client = new FilteringClient(OnePage(Typed("1. Tale", "KODE")));
        var cut = RenderWith(client);
        client.HoldFacets = true;

        cut.Find(".searchbox__freetext").Change("tale");
        cut.Find("form").Submit();

        Assert.Equal("true", cut.Find("fieldset.munin-explorer-filters").GetAttribute("aria-busy"));
        Assert.Equal("false", cut.Find("ul.munin-explorer-data-list").GetAttribute("aria-busy"));
        Assert.DoesNotContain("Henter variabler", RowsStatus(cut).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void DataType_WhenTheHostSortsAfterAFailedFirstRead_ThenTheCountsAreReadAndTheNameShown()
    {
        // The only rows read that did not go on to the counts, which would have left «Henter …» standing.
        var client = new FilteringClient(OnePage(Typed("1. Tale", "KODE"))) { FailSearch = true };
        var cut = RenderWith(client);
        client.FailSearch = false;

        cut.Render(b => b.Add(c => c.Sort, SortField.Code));

        cut.WaitForAssertion(() => Assert.Equal("Tekst", CellText(cut, "dataType")));
    }

    [Fact]
    public void Sort_WhenTheHostSortsAfterAFailedFirstSearch_ThenItKeepsTheSearchTerm()
    {
        // Nothing had been answered yet, so the last good term was none: the sort read the whole catalogue under «tale».
        var client = new FilteringClient(OnePage(Typed("1. Tale", "KODE"))) { FailSearch = true };
        var cut = RenderWith(client, b => b.Add(c => c.Search, "tale"));
        client.FailSearch = false;

        cut.Render(b => b.Add(c => c.Search, "tale").Add(c => c.Sort, SortField.Code));

        cut.WaitForAssertion(() => Assert.Equal(SortField.Code, client.LastSort));
        Assert.Equal("tale", client.LastSearch);
        Assert.Equal("tale", client.FacetSearch);
    }

    [Fact]
    public void Sort_WhenTheHostSortsAfterALaterSearchFailed_ThenTheCountsFollowTheRowsTerm()
    {
        // The rows go out for the failed term in the box; counts left from the earlier one would describe other rows.
        var client = new FilteringClient(OnePage(Typed("1. Tale", "KODE")));
        var cut = RenderWith(client);
        client.FailSearch = true;
        cut.Find(".searchbox__freetext").Change("syn");
        cut.Find("form").Submit();
        client.FailSearch = false;

        cut.Render(b => b.Add(c => c.Sort, SortField.Code));

        cut.WaitForAssertion(() => Assert.Equal(SortField.Code, client.LastSort));
        Assert.Equal("syn", client.LastSearch);
        Assert.Equal("syn", client.FacetSearch);
    }

    [Fact]
    public void Sort_WhenTheHostSortsAfterAnUntrimmedSearch_ThenItSendsTheTrimmedTerm()
    {
        var client = new FilteringClient(OnePage(Typed("1. Tale", "KODE")));
        var cut = RenderWith(client);
        cut.Find(".searchbox__freetext").Change("  tale ");
        cut.Find("form").Submit();

        cut.Render(b => b.Add(c => c.Sort, SortField.Code));

        cut.WaitForAssertion(() => Assert.Equal(SortField.Code, client.LastSort));
        Assert.Equal("tale", client.LastSearch);
    }

    [Fact]
    public void Sort_WhenTheHostSortsWithTheCountsAlreadyIn_ThenTheyAreNotReadAgain()
    {
        // An ordering does not move the counts, so asking again would only spend the reader's limit.
        var client = new FilteringClient(OnePage(Typed("1. Tale", "KODE")));
        var cut = RenderWith(client);
        var facetCalls = client.FacetCalls;

        cut.Render(b => b.Add(c => c.Sort, SortField.Code));

        cut.WaitForAssertion(() => Assert.Equal(SortField.Code, client.LastSort));
        Assert.Equal(facetCalls, client.FacetCalls);
    }

    [Fact]
    public void DataType_WhenTheFacetsReadFailed_ThenTheCellFallsBackToTheCode()
    {
        // Nothing is on its way any more, so «Henter …» would never go; the code is the fallback it always was.
        var cut = RenderWith(new HeldFacetsClient(OnePage(Typed("1. Tale", "KODE"))) { FailFirst = true });

        Assert.Equal("1", CellText(cut, "dataType"));
    }

    [Fact]
    public void Filters_WhenTheFirstFacetsReadFails_ThenNoFetchingLineIsLeftBehind()
    {
        // The failure is said in the alert region; a "fetching" line beside it would contradict it.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))) { FailFacets = true });

        Assert.DoesNotContain("Henter filtre", cut.Markup, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".munin-explorer-filters"));
    }

    [Fact]
    public void Filters_WhenTheFacetsFailedAndANewSearchRuns_ThenNoFetchingLineSitsBesideTheFailure()
    {
        // The alert still says the filters could not be read; "Henter filtre" beside it would say the opposite.
        var cut = RenderWith(new HeldFacetsClient(OnePage(Variable("1. Tale", "KODE"))) { FailFirst = true });

        cut.Find(".searchbox__freetext").Change("tale");
        cut.Find("form").Submit();

        Assert.Contains("Kunne ikke oppdatere filtrene", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Henter filtre", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>Facets shaped like the real ones: two kildetyper, a kilde each, a nested delkilde.</summary>
    private static FilterOptions Facets() => new()
    {
        KildeTyper =
        [
            new() { Value = "sentraltHelseregister", DisplayName = "SentraltHelseregister", Count = 30 },
            new() { Value = "biobank", DisplayName = "Biobank", Count = 12 }
        ],
        Kilder =
        [
            new() { Id = Dodsarsak, Name = "Dødsårsaksregisteret", KildeType = "sentraltHelseregister", Count = 30 },
            new() { Id = Tromso, Name = "Tromsøundersøkelsen", KildeType = "biobank", Count = 12 }
        ],
        Delkilder =
        [
            new() { Id = Tromso4, Name = "Tromsø 4", KildeId = Tromso, Count = 8 },
            new() { Id = Tromso4Visit, Name = "Første besøk", KildeId = Tromso, ParentDelkildeId = Tromso4, Count = 3 }
        ],
        Variabelgrupper = [new() { Id = Bakgrunn, Name = "Bakgrunn", Count = 7 }],
        DataTypes = [new() { Value = "1", DisplayName = "Tekst", Count = 9 }],
        KildeKodeverkCount = 4,
        TotalCount = 42
    };

    /// <summary>Answers both endpoints and remembers what each was asked with.</summary>
    /// <remarks>
    /// <paramref name="filteredAnswer"/> is what a narrowing request gets back, when a test supplies
    /// one: without it every filter answers with the same number of pages, and a narrowing that
    /// lands on a single page — the state the pager flag exists for — cannot be reached at all.
    /// </remarks>
    private sealed class FilteringClient(
        Page<VariableSummary> answer,
        FilterOptions? facets = null,
        Page<VariableSummary>? filteredAnswer = null,
        IReadOnlyList<PropertyMetadataEntry>? vocabulary = null)
        : EmptyMuninExplorerClient
    {
        private readonly FilterOptions _facets = facets ?? Facets();
        private readonly IReadOnlyList<PropertyMetadataEntry> _vocabulary = vocabulary ?? [];

        /// <summary>How many times the datakategori words were asked for.</summary>
        public int VocabularyCalls { get; private set; }

        /// <summary>Fail the vocabulary fetch — the degraded-labels path.</summary>
        public bool FailVocabulary { get; set; }

        public override Task<IReadOnlyList<PropertyMetadataEntry>> GetKildePropertyMetadataAsync(
            CancellationToken cancellationToken = default)
        {
            VocabularyCalls++;

            return FailVocabulary
                ? Task.FromException<IReadOnlyList<PropertyMetadataEntry>>(
                    new HttpRequestException("the API is down"))
                : Task.FromResult(_vocabulary);
        }

        // Never completed. A search asked for while this is set stays in flight for the rest of
        // the test, which is the only way to press a second facet while the first is still running.
        private TaskCompletionSource<Page<VariableSummary>> _stalled =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public VariableFilter? SearchFilter { get; private set; }
        public VariableFilter? FacetFilter { get; private set; }
        public string? FacetSearch { get; private set; }
        public string? LastSearch { get; private set; }
        public int SearchCalls { get; private set; }
        public int FacetCalls { get; private set; }
        public int LastPage { get; private set; }
        public SortField LastSort { get; private set; }
        public SortDirection LastDirection { get; private set; }

        /// <summary>Fail every search from the next one on — the rollback path.</summary>
        public bool FailSearch { get; set; }

        /// <summary>Answer every search from the next one on with the API's 429.</summary>
        /// <remarks>
        /// Its own switch rather than a mode of <see cref="FailSearch"/>, for the same reason
        /// <see cref="RateLimitFacets"/> is: the tests using it are about the two being told apart.
        /// </remarks>
        public bool RateLimitSearch { get; set; }

        /// <summary>Fail every facet refresh from the next one on.</summary>
        public bool FailFacets { get; set; }

        /// <summary>Answer every facet refresh from the next one on with the API's 429.</summary>
        /// <remarks>
        /// Its own switch rather than a mode of <see cref="FailFacets"/>, for the reason the
        /// separate <c>RateLimitedClient</c> exists: the point of the test using it is that the
        /// panel tells the two apart, which a single flag could not show.
        /// </remarks>
        public bool RateLimitFacets { get; set; }

        /// <summary>Never answer a search from the next one on — the in-flight path.</summary>
        public bool StallSearch { get; set; }

        /// <summary>Answer the stalled search after all, so what was held behind it can run.</summary>
        /// <remarks>A later stalled search waits on a fresh stall, so each can be answered in turn.</remarks>
        public void AnswerStalled(Page<VariableSummary> page)
        {
            var stalled = _stalled;

            _stalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
            stalled.TrySetResult(page);
        }

        /// <summary>How many times a kilde's hierarchy was asked for.</summary>
        /// <remarks>
        /// Nought on every path this component has. Counted so that a tree drawn from a second
        /// request rather than from the filters answer fails a test instead of merely being slow.
        /// (Fhi.Metadata-adog5)
        /// </remarks>
        public int HierarchyCalls { get; private set; }

        public override Task<KildeHierarchy?> GetKildeHierarchyAsync(
            Guid id, CancellationToken cancellationToken = default)
        {
            HierarchyCalls++;

            return base.GetKildeHierarchyAsync(id, cancellationToken);
        }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            SearchCalls++;

            // Recorded before the failure, so a test can see what was asked for as well as what
            // the component was left holding afterwards.
            SearchFilter = filter;
            LastSearch = search;
            LastPage = page;
            LastSort = sort;
            LastDirection = direction;

            if (StallSearch)
            {
                return _stalled.Task;
            }

            if (RateLimitSearch)
            {
                throw new MuninExplorerRateLimitedException(TimeSpan.FromSeconds(30));
            }

            var body = filter is { ActiveCount: > 0 } && filteredAnswer is not null
                ? filteredAnswer
                : answer;

            // The page it was asked for, so the component's own paging state moves the way it does
            // against the real API rather than being reset to 1 by a fixture that always says 1.
            return FailSearch
                ? throw new HttpRequestException("nede")
                : Task.FromResult(body with { PageNumber = page });
        }

        public override Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null, CancellationToken cancellationToken = default)
        {
            FacetCalls++;
            FacetFilter = filter;
            FacetSearch = search;

            if (RateLimitFacets)
            {
                throw new MuninExplorerRateLimitedException(TimeSpan.FromSeconds(30));
            }

            if (HoldFacets)
            {
                return _heldFacets.Task;
            }

            return FailFacets
                ? throw new HttpRequestException("nede")
                : Task.FromResult(_facets);
        }

        /// <summary>Leave every facet refresh from the next one on unanswered.</summary>
        public bool HoldFacets { get; set; }

        private readonly TaskCompletionSource<FilterOptions> _heldFacets = new();
    }

    /// <summary>
    /// Every control in the panel a label can name: a facet value's own label, and the toolbar
    /// buttons, which are the panel's only buttons now the values are checkboxes.
    /// </summary>
    private static IReadOnlyList<AngleSharp.Dom.IElement> FacetControls(
        IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll(".munin-explorer-filters button, .munin-explorer-filters li > label");

    /// <summary>
    /// The control in the panel whose visible text starts with <paramref name="label"/>: a facet value, or a
    /// toolbar button, which this also reaches. A variabelgruppe both surfaces offer wears a checkbox on each,
    /// so <see cref="SurfaceBox"/> reads those; no other label collides, and <c>Single</c> says so.
    /// </summary>
    /// <remarks>
    /// Still <c>StartsWith</c> on the raw text: ignoring leading whitespace would widen every
    /// lookup here to suit one control, and the strictness is what makes <c>Single</c> worth
    /// having. Nivålinjer, whose label is on its own line, has <see cref="LevelLinesSwitch"/>.
    /// </remarks>
    private static AngleSharp.Dom.IElement Facet(IRenderedComponent<VariableSearch> cut, string label)
    {
        ExpandBranches(cut);

        return FacetControls(cut).Single(b => b.TextContent.StartsWith(label, StringComparison.Ordinal));
    }

    /// <summary>Open every branch of every facet tree, so a value nested under one can be found.</summary>
    /// <remarks>
    /// Branches start shut, and a shut one renders no children at all — so a lookup by label has to
    /// open them first, where the panel used to draw them unasked. A press here writes no filter and
    /// asks the API for nothing, which is what makes it invisible to everything else a test
    /// measures. (Fhi.Metadata-adog5)
    /// </remarks>
    private static void ExpandBranches(IRenderedComponent<VariableSearch> cut)
    {
        // Bounded, because opening one branch reveals the disclosures under it: a panel that kept
        // drawing shut branches is a message rather than a hang.
        for (var guard = 0; guard < 500; guard++)
        {
            var shut = cut.FindAll(".munin-explorer-filters button[aria-expanded=false]");

            if (shut.Count == 0)
            {
                return;
            }

            shut[0].Click();
        }

        throw new InvalidOperationException("the filter panel never ran out of shut branches");
    }

    /// <summary>The words one row of a facet tree carries: its own label or heading, and no more.</summary>
    /// <remarks>
    /// Direct children, so neither the arrow inside the row's disclosure nor anything the reader has
    /// opened underneath it joins the answer. (Fhi.Metadata-adog5)
    /// </remarks>
    private static string RowWords(AngleSharp.Dom.IElement row) =>
        row.Children
            .Where(child => child.TagName is "LABEL" or "SPAN")
            .Select(child => child.TextContent)
            .FirstOrDefault(string.Empty);

    /// <summary>The disclosure on the branch whose value reads <paramref name="label"/>.</summary>
    private static IElement Branch(IRenderedComponent<VariableSearch> cut, string label) =>
        cut.FindAll(".munin-explorer-filters__branch")
            .Single(li => RowWords(li).StartsWith(label, StringComparison.Ordinal))
            .QuerySelector(".munin-explorer-filters__disclosure")!;

    /// <summary>The toolbar switch whose label reads <paramref name="label"/>.</summary>
    /// <remarks>
    /// The role is what the toolbar's two switches have in common and the label is what tells them
    /// apart, so a press cannot land on the other one — and <c>Single</c> is what says so if a
    /// third ever shares a label. <see cref="Facet"/> reaches neither: the track markup comes first.
    /// </remarks>
    private static IElement ToolbarSwitch(IRenderedComponent<VariableSearch> cut, string label) =>
        cut.FindAll(".munin-explorer-filters__toolbar [role=switch]")
            .Single(control => control.TextContent.Contains(label, StringComparison.Ordinal));

    private static IElement LevelLinesSwitch(IRenderedComponent<VariableSearch> cut) =>
        ToolbarSwitch(cut, "Nivålinjer");

    private static IElement NodeIconsSwitch(IRenderedComponent<VariableSearch> cut) =>
        ToolbarSwitch(cut, "Ikoner");

    /// <summary>The checkbox a facet value is chosen with.</summary>
    private static IElement FacetBox(IRenderedComponent<VariableSearch> cut, string label) =>
        Facet(cut, label).QuerySelector("input[type=checkbox]")!;

    /// <summary>The figure a facet value carries, or null where the panel drew none.</summary>
    private static string? FacetCount(IRenderedComponent<VariableSearch> cut, string label) =>
        Facet(cut, label).QuerySelector(".munin-explorer-filters__count")?.TextContent;

    /// <summary>The <c>lang</c> the facet row reading <paramref name="label"/> puts on those words.</summary>
    /// <remarks>
    /// Read off the name span rather than the <c>label</c> around it, which is asserted bare: the
    /// row also holds this package's own prose — the spoken datakategorier, the count — which is the
    /// reader's language and not the catalogue's, and <c>lang</c> inherits. (WCAG 3.1.2)
    /// </remarks>
    private static string? FacetLang(IRenderedComponent<VariableSearch> cut, string label)
    {
        var row = Facet(cut, label);

        Assert.False(row.HasAttribute("lang"));

        return FacetName(row).GetAttribute("lang");
    }

    /// <summary>The span holding a facet row's own name, the one element in it the catalogue wrote.</summary>
    /// <remarks>
    /// By the absence of a class: every other span in the row wears one, and a marker class of its
    /// own would be a <c>munin-explorer</c> name needing a rule in Stiler for nothing.
    /// </remarks>
    private static IElement FacetName(IElement row) =>
        row.Children.First(child => child.TagName == "SPAN" && !child.HasAttribute("class"));

    /// <summary>Whether a facet value is ticked — the fact <c>aria-pressed</c> used to carry.</summary>
    private static bool FacetChosen(IRenderedComponent<VariableSearch> cut, string label) =>
        FacetBox(cut, label).HasAttribute("checked");

    /// <summary>
    /// Press a control: a toolbar button is clicked, a facet value is ticked or unticked.
    /// </summary>
    /// <remarks>
    /// <c>Change</c> and not <c>Click</c>: bUnit raises MissingEventHandlerException for a click
    /// on an element handling only <c>onchange</c>, and names the event it does handle.
    /// </remarks>
    private static void ClickFacet(IRenderedComponent<VariableSearch> cut, string label)
    {
        var control = Facet(cut, label);

        if (control.QuerySelector("input[type=checkbox]") is { } box)
        {
            box.Change(!box.HasAttribute("checked"));

            return;
        }

        control.Click();
    }

    // ---- datakategori and dataperiode (Fhi.Metadata-uidue) ----

    private static readonly DataCategoryFacet[] TwoCategories =
    [
        new() { Value = "ehds-cat:population-health-surveys", Count = 12 },
        new() { Value = "ehds-cat:biobanks", Count = 3 }
    ];

    /// <summary>The vocabulary the API serves, holding the catalogue's word for one of the two.</summary>
    /// <remarks>
    /// Deliberately covering only one token. The other is what proves an unresolved code is shown
    /// rather than dropped — a facet that hid what it could not name would silently offer fewer
    /// choices than the catalogue has.
    /// </remarks>
    private static IReadOnlyList<PropertyMetadataEntry> CategoryWords() =>
    [
        new()
        {
            Key = "healthCategory",
            OptionsJson = """
                [{"value":"ehds-cat:population-health-surveys","label":"Befolkningsundersøkelser","labelEn":"Population health surveys"}]
                """
        }
    ];

    /// <summary>The same vocabulary with no English curation, and one option whose label is blank.</summary>
    /// <remarks>
    /// The two halves of the marking, which the fixture above cannot show: it curates both
    /// languages for its one option, so an English reader is served English and a Norwegian one
    /// Norwegian, and neither is ever marked.
    /// <para>
    /// The second option's label is present and blank rather than absent, which is the only shape
    /// where the two halves differ: an option with no <c>label</c> key at all is reported in the
    /// reader's own language, so a <c>lang</c> taken off it is null however the label was arrived
    /// at. A blank one falls to Norwegian the way a curated Norwegian label does, and it is a bare
    /// CURIE that reaches the screen.
    /// </para>
    /// </remarks>
    private static IReadOnlyList<PropertyMetadataEntry> CategoryWordsWithoutEnglish() =>
    [
        new()
        {
            Key = "healthCategory",
            OptionsJson = """
                [{"value":"ehds-cat:population-health-surveys","label":"Befolkningsundersøkelser"},
                 {"value":"ehds-cat:biobanks","label":""}]
                """
        }
    ];

    /// <summary>A vocabulary curating a label spelled exactly like the code it belongs to.</summary>
    /// <remarks>
    /// The one shape where "did the vocabulary curate a label?" and "is the label unlike the
    /// value?" answer differently, and so the whole behavioural difference between
    /// <see cref="CatalogueProperties.Option"/> and the comparison that used to stand in for it.
    /// A code a vocabulary curates its own spelling of is a code that reads as a word — a CURIE
    /// never does — and what reaches the screen is the catalogue's Norwegian either way.
    /// </remarks>
    private static IReadOnlyList<PropertyMetadataEntry> CategoryWordSpelledLikeItsCode() =>
    [
        new()
        {
            Key = "healthCategory",
            OptionsJson = """
                [{"value":"Prøvesamling","label":"Prøvesamling"}]
                """
        }
    ];

    private static FilterOptions FacetsWith(
        IReadOnlyList<DataCategoryFacet>? categories = null, DateInterval? range = null) =>
        Facets() with { DataCategories = categories ?? [], DateRange = range };

    /// <summary>The facet disclosure headings, which is where a facet is present or absent.</summary>
    /// <remarks>
    /// Scoped to the panel rather than asserted over the whole markup: "Dataperiode" is also a
    /// results column, so a DoesNotContain over cut.Markup can never pass and would have to be
    /// weakened into meaninglessness to try.
    /// <para>
    /// Direct children only, for the reason <see cref="Disclosures"/> has: the kildetype groups
    /// inside the kilde facet are disclosures too, and counting their summaries here would report
    /// "Biobank 1" as a facet of the panel. (Fhi.Metadata-l9l2n.67)
    /// </para>
    /// <para>
    /// The Ikonforklaring legend is a direct child too and is dropped: it narrows nothing, and
    /// counting it here would report the key to the glyphs as an eleventh facet. (Fhi.Metadata-zllxt)
    /// </para>
    /// </remarks>
    private static IReadOnlyList<string> FacetHeadings(IRenderedComponent<VariableSearch> cut) =>
        [.. cut.FindAll(".munin-explorer-filters > details")
            .Where(facet => facet.QuerySelector(".munin-explorer-filters__legend") is null)
            .Select(facet => facet.QuerySelector("summary")!.TextContent)];

    private static IReadOnlyList<AngleSharp.Dom.IElement> DateInputs(
        IRenderedComponent<VariableSearch> cut) =>
        [.. cut.FindAll(".munin-explorer-filters input[id^=munin-explorer-date-]")];

    /// <summary>The filter panel. <c>Panel</c> further down is the opened row's detail panel.</summary>
    private static AngleSharp.Dom.IElement FilterPanel(IRenderedComponent<VariableSearch> cut) =>
        cut.Find(".munin-explorer-filters");

    /// <summary>The facet disclosures, and the ones of them drawn open.</summary>
    /// <remarks>
    /// Direct children only: the column picker is a <c>&lt;details&gt;</c> too, and the delkilde
    /// tree nests lists rather than disclosures, so a descendant query would count neither honestly.
    /// </remarks>
    private static IReadOnlyList<AngleSharp.Dom.IElement> Disclosures(
        IRenderedComponent<VariableSearch> cut) =>
        [.. cut.FindAll(".munin-explorer-filters > details")];

    /// <inheritdoc cref="Disclosures"/>
    private static IReadOnlyList<AngleSharp.Dom.IElement> OpenDisclosures(
        IRenderedComponent<VariableSearch> cut) =>
        [.. cut.FindAll(".munin-explorer-filters > details[open]")];

    /// <summary>The kilde facet's own disclosure — the one facet drawn open at first paint.</summary>
    /// <remarks>
    /// Matched on the summary rather than on position, because the panel's order is a decision of
    /// its own and this helper must not quietly follow it somewhere else. <c>StartsWith</c> because
    /// the heading gains a "(1)" as soon as something inside it is ticked.
    /// </remarks>
    private static AngleSharp.Dom.IElement KildeFacet(IRenderedComponent<VariableSearch> cut) =>
        Disclosures(cut).Single(d => IsKildeHeading(d.FirstElementChild!.TextContent.Trim()));

    private static bool IsKildeHeading(string heading) =>
        heading == "Kilde" || heading.StartsWith("Kilde (", StringComparison.Ordinal);

    /// <summary>What the kilde facet's own summary says, count and all.</summary>
    private static string KildeHeading(IRenderedComponent<VariableSearch> cut) =>
        KildeFacet(cut).FirstElementChild!.TextContent.Trim();

    // ---------------------------------------------------------------------------------
    // The cap on a long facet, and the control that lifts it. (Fhi.Metadata-35w0p.31)
    // ---------------------------------------------------------------------------------

    /// <summary>A payload whose kilde facet is longer than the panel draws: one kildetype, many kilder.</summary>
    /// <remarks>
    /// One kildetype on purpose. The panel lifts the kilder out of a group heading that would be
    /// the only one, so this is the shape that puts them at the facet's top level — which is where
    /// the cap applies and where Runa's own mockup draws its "Vis 40 til".
    /// </remarks>
    private static FilterOptions FacetsWithManyKilder(int kilder = 24) => new()
    {
        KildeTyper =
        [
            new() { Value = "sentraltHelseregister", DisplayName = "Sentralt helseregister", Count = kilder }
        ],
        Kilder =
        [
            // Qualified because a helper in this class answers to the same name.
            .. Enumerable.Range(0, kilder).Select(index => new Contracts.KildeFacet
            {
                Id = new Guid($"cccccccc-0000-0000-0000-{index:000000000000}"),
                Name = $"Kilde {index:00}",
                KildeType = "sentraltHelseregister",
                Count = 1,
            })
        ],
        TotalCount = kilder,
    };

    /// <summary>The kilde facet's own value list — its top level, never a branch nested in it.</summary>
    private static IElement KildeList(IRenderedComponent<VariableSearch> cut) =>
        KildeFacet(cut).Children.First(child => child.TagName == "UL");

    /// <summary>The names the kilde facet is drawing at its top level, in order.</summary>
    private static IReadOnlyList<string> KildeRows(IRenderedComponent<VariableSearch> cut) =>
        [.. KildeList(cut).Children
            .Where(item => item.TagName == "LI")
            .Select(item => FacetName(item.QuerySelector("label")!).TextContent)];

    /// <summary>
    /// The kilde facet's "Vis N til", or null where it is hiding nothing.
    /// </summary>
    /// <remarks>
    /// A direct child of the facet, which is what tells it from the branch disclosures: those sit
    /// inside a row of the list. Found by the attribute rather than by a class, because the control
    /// wears Stiler's own ghost square and invents no name of ours.
    /// </remarks>
    private static IElement? RestControl(IRenderedComponent<VariableSearch> cut) =>
        KildeFacet(cut).Children
            .FirstOrDefault(child => child.TagName == "BUTTON" && child.HasAttribute("aria-expanded"));

    /// <summary>
    /// The activation a native <c>&lt;button&gt;</c> reports for Enter and for Space: a click
    /// carrying no count.
    /// </summary>
    /// <remarks>
    /// <c>detail</c> is how many clicks a pointer gesture was, so nought is the browser saying no
    /// pointer produced this one — which is how the keyboard and assistive tooling activate a
    /// button. <c>RowPress</c> reads the same field to tell the two apart.
    /// </remarks>
    private static void KeyboardPress(IElement control) =>
        control.Click(new MouseEventArgs { Detail = 0 });

    private static void SearchKilder(IRenderedComponent<VariableSearch> cut, string text) =>
        KildeFacet(cut).QuerySelector("input.munin-explorer-filters__search")!.Change(text);

    private static void TickKilde(IRenderedComponent<VariableSearch> cut, string name) =>
        KildeList(cut).Children
            .Where(item => item.TagName == "LI")
            .Select(item => item.QuerySelector("label")!)
            .Single(label => FacetName(label).TextContent == name)
            .QuerySelector("input[type=checkbox]")!
            .Change(true);

    [Theory]
    [InlineData("mfr")]
    [InlineData("MFR")]
    [InlineData("fødsel")]
    public void KildeSearch_WhenTheTermIsTheShortNameOrPartOfTheName_ThenTheKildeIsFound(string term)
    {
        // Fhi.Metadata-99slh (innmeldt #6836): readers know kilder by their short name, but only the name shown was searched.
        var facets = FacetsWithManyKilder();
        facets = facets with
        {
            Kilder =
            [
                new Contracts.KildeFacet
                {
                    Id = new Guid("cccccccc-0000-0000-0000-999999999999"),
                    Name = "Medisinsk fødselsregister",
                    ShortName = "MFR",
                    KildeType = "sentraltHelseregister",
                    Count = 1,
                },
                .. facets.Kilder,
            ],
        };
        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        SearchKilder(cut, term);

        Assert.Equal(["Medisinsk fødselsregister"], KildeRows(cut));
    }

    [Fact]
    public void KildeSearch_WhenOnlyAHiddenNameUnderAShutBranchMatches_ThenTheBranchIsOpenedToIt()
    {
        // An English reader searching a datasamling's Norwegian name: the kilde is kept, so the branch must open to the match.
        var facets = ManyDatasamlinger(kilder: 24, each: 1) is var many
            ? many with
            {
                Datasamlinger =
                [
                    many.Datasamlinger[0] with { Name = "Birth data", NameNo = "Fødselsdata" },
                    .. many.Datasamlinger.Skip(1),
                ],
            }
            : null!;
        var cut = RenderWith(new FilteringClient(OnePage(), facets), b => b.Add(c => c.Language, "en"));

        IElement Source() => Disclosures(cut).Single(d => d.FirstElementChild!.TextContent.Trim().StartsWith("Source", StringComparison.Ordinal));

        Source().QuerySelector("input.munin-explorer-filters__search")!.Change("fødsels");

        var drawn = Source().QuerySelectorAll("li > label").Select(label => FacetName(label).TextContent).ToList();
        Assert.Equal(["Kilde 0", "Birth data"], drawn);
    }

    [Fact]
    public void FacetCap_WhenTheKildeFacetIsLong_ThenItDrawsTheThresholdManyAndOffersTheRest()
    {
        // The defect: nothing capped the list, so a catalogue of 24 kilder drew 24 rows and the
        // filter panel grew longer than the results it filters.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithManyKilder()));

        Assert.Equal(FacetLimits.FacetSearchThreshold, KildeRows(cut).Count);
        Assert.Equal("Vis 14 til Kilde", AccessibleName.Of(RestControl(cut)!));

        KeyboardPress(RestControl(cut)!);

        Assert.Equal(24, KildeRows(cut).Count);
        Assert.Equal("Vis færre Kilde", AccessibleName.Of(RestControl(cut)!));

        KeyboardPress(RestControl(cut)!);

        Assert.Equal(FacetLimits.FacetSearchThreshold, KildeRows(cut).Count);
    }

    [Fact]
    public void FacetCap_WhenTheFacetSitsOnTheThreshold_ThenNothingIsHiddenAndNoControlIsDrawn()
    {
        var cut = RenderWith(
            new FilteringClient(OnePage(), FacetsWithManyKilder(FacetLimits.FacetSearchThreshold)));

        Assert.Equal(FacetLimits.FacetSearchThreshold, KildeRows(cut).Count);
        Assert.Null(RestControl(cut));
    }

    [Fact]
    public void FacetCap_WhenUtvidAlleIsPressed_ThenItReachesPastTheCapAndSkjulAllePutsItBack()
    {
        // Utvid alle already walks the branches; a cap it stopped at would leave the one control
        // that offers to open everything opening ten values and saying nothing about the rest.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithManyKilder()));

        ClickToolbar(cut, "Utvid alle");

        Assert.Equal(24, KildeRows(cut).Count);
        Assert.Equal("true", RestControl(cut)!.GetAttribute("aria-expanded"));

        ClickToolbar(cut, "Skjul alle");

        Assert.Equal(FacetLimits.FacetSearchThreshold, KildeRows(cut).Count);
        Assert.Equal("false", RestControl(cut)!.GetAttribute("aria-expanded"));
    }

    [Fact]
    public void FacetCap_WhenAKildePastTheCapIsTicked_ThenItIsDrawnWithoutPressingTheControl()
    {
        // The reader ticks the twentieth kilde through the facet's own search, clears the box and
        // must still see their choice. A cap that swallowed it would leave a filter in force with
        // no ticked control on screen to explain the narrowed list.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithManyKilder()));

        SearchKilder(cut, "Kilde 19");
        TickKilde(cut, "Kilde 19");
        SearchKilder(cut, string.Empty);

        var drawn = KildeRows(cut);

        Assert.Contains("Kilde 19", drawn);
        Assert.DoesNotContain("Kilde 20", drawn);
        Assert.Equal(FacetLimits.FacetSearchThreshold + 1, drawn.Count);

        // The remainder is one smaller than it was, because the ticked kilde is now above the cap.
        Assert.Equal("Vis 13 til Kilde", AccessibleName.Of(RestControl(cut)!));
    }

    [Fact]
    public void FacetCap_WhenADatasamlingUnderAKildePastTheCapIsTicked_ThenItsKildeIsDrawnAnyway()
    {
        // The cap keeps a value with anything ticked anywhere beneath it, and this is the arm that
        // says so: a ticked datasamling is reachable only through the kilde above it, so a cap that
        // dropped the ancestor would hide the filter and leave the narrowed result list unexplained.
        var cut = RenderWith(new FilteringClient(OnePage(), ManyDatasamlinger(kilder: 24, each: 3)));

        // Past the cap and shut at rest, so both have to be opened to reach the row at all.
        ClickToolbar(cut, "Utvid alle");
        TickWhereItStands(cut, "Datasamling 20-0");
        ClickToolbar(cut, "Skjul alle");

        var drawn = KildeRows(cut);

        Assert.Contains("Kilde 20", drawn);
        Assert.DoesNotContain("Kilde 21", drawn);
        Assert.Equal(FacetLimits.FacetSearchThreshold + 1, drawn.Count);
    }

    [Fact]
    public void FacetCap_WhenUtvidAlleIsPressedWhileTheFacetIsSearched_ThenClearingTheTermKeepsItLifted()
    {
        // Utvid alle records how long each facet was, and a searched facet's values are the term's
        // own survivors: recording those would put the cap back over the whole list the moment the
        // reader cleared the box they had just asked to see everything through.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithManyKilder()));

        SearchKilder(cut, "Kilde 1");
        ClickToolbar(cut, "Utvid alle");
        SearchKilder(cut, string.Empty);

        Assert.Equal(24, KildeRows(cut).Count);
        Assert.Equal("true", RestControl(cut)!.GetAttribute("aria-expanded"));
    }

    [Fact]
    public void FacetCap_WhenALaterAnswerLengthensTheFacet_ThenTheLiftedCapGoesBackOn()
    {
        // A lifted cap is keyed on the facet, and the key outlives the values: "show me all 14 of
        // these" must not become "show me all 39 of the next search's", which is the tall panel the
        // cap exists to prevent, back after any later search.
        var cut = RenderWith(new GrowingFacetsClient(
            OnePage(), FacetsWithManyKilder(24), FacetsWithManyKilder(40)));

        KeyboardPress(RestControl(cut)!);

        Assert.Equal(24, KildeRows(cut).Count);

        SearchAgain(cut);

        Assert.Equal(FacetLimits.FacetSearchThreshold, KildeRows(cut).Count);
        Assert.Equal("Vis 30 til Kilde", AccessibleName.Of(RestControl(cut)!));

        // And the way back out: the re-capped facet is still carrying the length the reader agreed
        // to, so one press has to reach the whole of the longer answer rather than drop that length
        // and leave the cap on — a control the reader has to press twice does nothing the first time.
        KeyboardPress(RestControl(cut)!);

        Assert.Equal(40, KildeRows(cut).Count);
        Assert.Equal("true", RestControl(cut)!.GetAttribute("aria-expanded"));
    }

    [Fact]
    public void FacetCap_WhenALaterAnswerShortensTheFacet_ThenTheLiftedCapStaysOff()
    {
        // The mirror image, and deliberately not symmetrical: a reader who asked to see 24 has
        // already asked for more than the 16 now on offer, so re-capping would take back a control
        // they pressed without anything having happened that they could see.
        var cut = RenderWith(new GrowingFacetsClient(
            OnePage(), FacetsWithManyKilder(24), FacetsWithManyKilder(16)));

        KeyboardPress(RestControl(cut)!);
        SearchAgain(cut);

        Assert.Equal(16, KildeRows(cut).Count);
        Assert.Equal("true", RestControl(cut)!.GetAttribute("aria-expanded"));
    }

    /// <summary>Run another search, which is what asks the API for a fresh facet payload.</summary>
    private static void SearchAgain(IRenderedComponent<VariableSearch> cut)
    {
        cut.Find(".searchbox__freetext").Change("noe annet");
        cut.Find("form").Submit();
    }

    /// <summary>A client whose second and later answers carry a different facet payload.</summary>
    /// <remarks>
    /// <see cref="FilteringClient"/> hands back one payload for the life of a test, which is right
    /// for everything else here and cannot show a facet whose length changed under a key the reader
    /// had already lifted the cap on.
    /// </remarks>
    private sealed class GrowingFacetsClient(
        Page<VariableSummary> answer, FilterOptions first, FilterOptions later)
        : EmptyMuninExplorerClient
    {
        private int _asked;

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(answer with { PageNumber = page });

        public override Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(_asked++ == 0 ? first : later);
    }

    [Fact]
    public void FacetCap_WhenTheFacetIsSearched_ThenEveryMatchIsDrawnAndTheControlIsGone()
    {
        // The facet's two narrowing controls must not fight: a term matching the twentieth kilde has
        // to show it, and a button offering to reveal more while every match is on screen offers
        // nothing.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithManyKilder()));

        SearchKilder(cut, "Kilde 19");

        Assert.Equal(["Kilde 19"], KildeRows(cut));
        Assert.Null(RestControl(cut));

        // A term every kilde answers draws all 24, well past what the facet draws at rest.
        SearchKilder(cut, "Kilde ");

        Assert.Equal(24, KildeRows(cut).Count);
        Assert.Null(RestControl(cut));

        SearchKilder(cut, string.Empty);

        Assert.Equal(FacetLimits.FacetSearchThreshold, KildeRows(cut).Count);
        Assert.NotNull(RestControl(cut));
    }

    [Fact]
    public void FacetCap_Always_ThenTheControlIsAButtonTheKeyboardCanReachAndOperate()
    {
        // No pointer gesture anywhere in this test. A native <button> is in the tab order without
        // being given a tabindex, and the platform activates it on Enter and on Space — which it
        // delivers as a click carrying no count. That is what KeyboardPress sends.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithManyKilder()));
        var control = RestControl(cut)!;

        Assert.Equal("BUTTON", control.TagName);
        Assert.Equal("button", control.GetAttribute("type"));
        Assert.False(control.HasAttribute("disabled"));
        Assert.Null(control.GetAttribute("tabindex"));
        Assert.Equal("false", control.GetAttribute("aria-expanded"));
        Assert.Equal(KildeList(cut).GetAttribute("id"), control.GetAttribute("aria-controls"));

        KeyboardPress(RestControl(cut)!);

        Assert.Equal("true", RestControl(cut)!.GetAttribute("aria-expanded"));

        KeyboardPress(RestControl(cut)!);

        Assert.Equal("false", RestControl(cut)!.GetAttribute("aria-expanded"));

        // And nothing of ours listens for the keys themselves: a keydown handler beside the
        // platform's own activation would fire twice on Enter, which reads as a control that does
        // nothing at all.
        // bUnit refuses an event the markup handles nowhere, so the refusal IS the assertion.
        Assert.Throws<MissingEventHandlerException>(
            () => RestControl(cut)!.KeyDown(new KeyboardEventArgs { Key = "Enter" }));
        Assert.Throws<MissingEventHandlerException>(
            () => RestControl(cut)!.KeyUp(new KeyboardEventArgs { Key = " " }));

        Assert.Equal("false", RestControl(cut)!.GetAttribute("aria-expanded"));
    }

    /// <summary>The kildetype groups inside the kilde facet, in the order they are drawn.</summary>
    /// <remarks>
    /// The rows of the facet's own list, read as its direct children rather than by a descendant
    /// selector: every branch under a group is a row of a list nested inside it, so a selector
    /// would enrol the kilder too once the reader opens one. (Fhi.Metadata-adog5)
    /// </remarks>
    private static IReadOnlyList<AngleSharp.Dom.IElement> KildeTypeGroups(
        IRenderedComponent<VariableSearch> cut) =>
        KildeFacet(cut).QuerySelector("ul") is { } list
            ? [.. list.Children.Where(child => child.TagName.Equals("LI", StringComparison.OrdinalIgnoreCase))]
            : [];

    /// <summary>The same, with every branch opened first, for a lookup by something nested in one.</summary>
    private static IReadOnlyList<AngleSharp.Dom.IElement> UnfoldedKildeTypeGroups(
        IRenderedComponent<VariableSearch> cut)
    {
        ExpandBranches(cut);

        return KildeTypeGroups(cut);
    }

    /// <summary>The heading words on a branch row that is a group rather than a value.</summary>
    /// <remarks>
    /// The row's own spans, so neither the arrow the disclosure draws nor anything the reader has
    /// opened underneath joins the answer.
    /// </remarks>
    private static string GroupHeadingWords(AngleSharp.Dom.IElement row) => RowWords(row).Trim();

    /// <summary>The disclosure on a branch row.</summary>
    private static IElement BranchDisclosure(AngleSharp.Dom.IElement row) =>
        row.QuerySelector(".munin-explorer-filters__disclosure")!;

    /// <summary>Press one of the toolbar's buttons, without opening anything on the way to it.</summary>
    /// <remarks>
    /// <see cref="Facet"/> opens every branch before it looks, which is right for a value nested in
    /// the tree and wrong for the two controls whose whole job is to fold it. (Fhi.Metadata-adog5)
    /// </remarks>
    private static void ClickToolbar(IRenderedComponent<VariableSearch> cut, string label) =>
        cut.FindAll(".munin-explorer-filters__toolbar button")
            .Single(b => b.TextContent.Trim().StartsWith(label, StringComparison.Ordinal))
            .Click();

    /// <summary>The box that narrows the kilde facet's own values.</summary>
    private static AngleSharp.Dom.IElement KildeSearchField(IRenderedComponent<VariableSearch> cut) =>
        cut.Find(".munin-explorer-filters input.munin-explorer-filters__search");

    /// <summary>An answer with nothing in any facet, which is what a selection matching nothing gets.</summary>
    private static FilterOptions NothingLeft() => new() { TotalCount = 0 };

    /// <summary>Answers with the full facets first, then with nothing, as narrowing to zero does.</summary>
    private sealed class EmptyingClient(Page<VariableSummary> answer, FilterOptions? first = null)
        : EmptyMuninExplorerClient
    {
        private readonly FilterOptions _first = first ?? Facets();

        public bool Exhausted { get; set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Exhausted ? OnePage() : answer);

        public override Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Exhausted ? NothingLeft() : _first);
    }

    [Theory]
    [InlineData("Dødsårsaksregisteret")]
    [InlineData("Bakgrunn")]
    [InlineData("Tekst")]
    public void Filter_WhenASelectionLeavesNothing_ThenTheFacetThatMadeItSurvivesAndCanBeUndone(string chosen)
    {
        // THE TRAP, and why a case per facet: the ten groups are built by ten separate methods.
        // At zero rows the API reports nothing for any of them, the chosen value included — so
        // there is nothing left to press. (Fhi.Metadata-v2bgr)
        VariableFilter? reported = null;
        var client = new EmptyingClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client, b => b.Add(c => c.FilterChanged, f => reported = f));

        ClickFacet(cut, chosen);
        client.Exhausted = true;
        ClickFacet(cut, "Vis historiske");

        Assert.Contains("0 variabler", cut.Markup, StringComparison.Ordinal);

        // The control is still there and still ticked.
        Assert.True(FacetChosen(cut, chosen));

        // And the counts are gone rather than stale: they described a selection no longer on screen.
        Assert.DoesNotContain("(", Facet(cut, chosen).TextContent, StringComparison.Ordinal);

        // Undone, which is the whole point — present but inert would be the same dead end with
        // more furniture. Unticking it takes the choice off the filter the host is given.
        ClickFacet(cut, chosen);

        Assert.False(FacetChosen(cut, chosen));
        Assert.True(reported!.ActiveCount < 2, $"the choice should be off the filter, got {reported}");
    }

    /// <summary>Answers nothing for the reader's filter, and the full facets for no filter.</summary>
    private sealed class ColdEmptyClient(Page<VariableSummary> answer) : EmptyMuninExplorerClient
    {
        public int UnfilteredAsks { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(answer);

        public override Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default)
        {
            if (filter is null || filter.IsEmpty)
            {
                UnfilteredAsks++;

                return Task.FromResult(Facets());
            }

            return Task.FromResult(NothingLeft());
        }
    }

    // Arriving from the Kildeutforsker with a kilde chosen left it under a shut kildetype heading: the reader
    // could not see the filter in force (#6756, Fhi.Metadata-lzrgg). Only the branches above a chosen value open.
    [Fact]
    public void Arrival_WithAKildeChosen_ThenItsBranchIsOpenAndTheOthersAreNot()
    {
        var cut = RenderWith(new FilteringClient(OnePage(), Facets()),
            b => b.Add(c => c.Filter, new VariableFilter { KildeIds = [Dodsarsak] }));

        cut.WaitForAssertion(() => Assert.Contains(DrawnValues(cut), v => v.StartsWith("Dødsårsaksregisteret", StringComparison.Ordinal)));
        Assert.DoesNotContain(DrawnValues(cut), v => v.StartsWith("Tromsøundersøkelsen", StringComparison.Ordinal));
    }

    [Fact]
    public void Arrival_WithADelkildeChosenTwoLevelsDown_ThenEveryBranchAboveItIsOpen()
    {
        var cut = RenderWith(new FilteringClient(OnePage(), Facets()),
            b => b.Add(c => c.Filter, new VariableFilter { DelkildeIds = [Tromso4Visit] }));

        cut.WaitForAssertion(() => Assert.Contains(DrawnValues(cut), v => v.StartsWith("Første besøk", StringComparison.Ordinal)));
    }

    [Fact]
    public void Arrival_WhenTheReaderShutsTheOpenedBranch_ThenTheNextAnswerLeavesItShut()
    {
        var cut = RenderWith(new FilteringClient(OnePage(), Facets()),
            b => b.Add(c => c.Filter, new VariableFilter { KildeIds = [Dodsarsak] }));
        cut.WaitForAssertion(() => Assert.Contains(DrawnValues(cut), v => v.StartsWith("Dødsårsaksregisteret", StringComparison.Ordinal)));

        cut.FindAll(".munin-explorer-filters button[aria-expanded=true]")
            .Single(b => b.GetAttribute("aria-controls")!.Contains("sentraltHelseregister", StringComparison.Ordinal)).Click();
        cut.FindAll(".munin-explorer-filters li > label")
            .First(l => l.TextContent.StartsWith("Tekst", StringComparison.Ordinal))
            .QuerySelector("input[type=checkbox]")!.Change(true);

        cut.WaitForAssertion(() => Assert.DoesNotContain(DrawnValues(cut), v => v.StartsWith("Dødsårsaksregisteret", StringComparison.Ordinal)));
    }

    // A parent filter with its sub-filters as a level of their own, shut at rest as the other facet trees; a filter or a
    // variabelgruppe chosen on the address opens the branch above it, as a kilde does. (Fhi.Metadata-l9l2n.159)
    private static readonly Guid FilterParent = new("dddddddd-0000-0000-0000-000000000159");
    private static readonly Guid FilterChild = new("dddddddd-0000-0000-0000-000000000160");

    private static FilterOptions WithFilterTree() => Facets() with
    {
        Filters =
        [
            new() { Id = FilterParent, Name = "NPR_TJENESTEOMRADE", Count = 9 },
            new() { Id = FilterChild, Name = "Somatikk", ParentId = FilterParent, Count = 4 },
        ],
        Variabelgrupper =
        [
            new() { Id = Bakgrunn, Name = "Bakgrunn", Count = 7 },
            new() { Id = Levekaar, Name = "Levekår", ParentId = Bakgrunn, Count = 4 },
        ],
    };

    [Fact]
    public void Render_WhenTheFilterAndVariabelgruppeTreesHaveParents_ThenTheParentsStartShut()
    {
        var cut = RenderWith(new FilteringClient(OnePage(), WithFilterTree()));

        cut.WaitForAssertion(() => Assert.Contains(DrawnValues(cut), v => v.StartsWith("NPR_TJENESTEOMRADE", StringComparison.Ordinal)));
        Assert.DoesNotContain(DrawnValues(cut), v => v.StartsWith("Somatikk", StringComparison.Ordinal));
        Assert.Contains(DrawnValues(cut), v => v.StartsWith("Bakgrunn", StringComparison.Ordinal));
        Assert.DoesNotContain(DrawnValues(cut), v => v.StartsWith("Levekår", StringComparison.Ordinal));
    }

    [Fact]
    public void Arrival_WhenASubFilterIsChosen_ThenItsBranchIsOpen()
    {
        var cut = RenderWith(new FilteringClient(OnePage(), WithFilterTree()),
            b => b.Add(c => c.Filter, new VariableFilter { FilterIds = [FilterChild] }));

        cut.WaitForAssertion(() => Assert.Contains(DrawnValues(cut), v => v.StartsWith("Somatikk", StringComparison.Ordinal)));
        Assert.DoesNotContain(DrawnValues(cut), v => v.StartsWith("Levekår", StringComparison.Ordinal));
    }

    [Fact]
    public void Arrival_WhenTheReaderShutsTheOpenedFilterBranch_ThenTheParentSaysAValueBeneathIsChosen()
    {
        var cut = RenderWith(new FilteringClient(OnePage(), WithFilterTree()),
            b => b.Add(c => c.Filter, new VariableFilter { FilterIds = [FilterChild] }));
        cut.WaitForAssertion(() => Assert.Contains(DrawnValues(cut), v => v.StartsWith("Somatikk", StringComparison.Ordinal)));

        cut.FindAll(".munin-explorer-filters button[aria-expanded=true]")
            .Single(b => b.GetAttribute("aria-controls")!.Contains(FilterParent.ToString(), StringComparison.Ordinal)).Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain(DrawnValues(cut), v => v.StartsWith("Somatikk", StringComparison.Ordinal)));
        Assert.Contains(DrawnValues(cut), v => v.StartsWith("NPR_TJENESTEOMRADE", StringComparison.Ordinal) && v.Contains("(1 valgt under)", StringComparison.Ordinal));
    }

    [Fact]
    public void Arrival_WhenAVariabelgruppeUnderAParentIsChosen_ThenItsBranchIsOpen()
    {
        var cut = RenderWith(new FilteringClient(OnePage(), WithFilterTree()),
            b => b.Add(c => c.Filter, new VariableFilter { VariabelgruppeIds = [Levekaar] }));

        cut.WaitForAssertion(() => Assert.Contains(DrawnValues(cut), v => v.StartsWith("Levekår", StringComparison.Ordinal)));
        Assert.DoesNotContain(DrawnValues(cut), v => v.StartsWith("Somatikk", StringComparison.Ordinal));
    }

    /// <summary>The facet values drawn right now, without opening anything first.</summary>
    private static IReadOnlyList<string> DrawnValues(IRenderedComponent<VariableSearch> cut) =>
        [.. cut.FindAll(".munin-explorer-filters li > label").Select(l => l.TextContent.Trim())];

    [Fact]
    public void Filter_WhenTheReaderArrivesOnALinkThatMatchesNothing_ThenTheControlsAreStillDrawn()
    {
        // Found in the browser, not by the tests above: they narrow into the empty state, so a
        // populated answer is already on screen to keep. A reader arriving on a shared link has no
        // such answer, and retention alone leaves them exactly as stranded. (Fhi.Metadata-v2bgr)
        var client = new ColdEmptyClient(OnePage());
        var cut = RenderWith(client,
            b => b.Add(c => c.Filter, new VariableFilter { KildeIds = [Dodsarsak] }));

        Assert.Equal(1, client.UnfilteredAsks);

        Assert.True(FacetChosen(cut, "Dødsårsaksregisteret"));
        Assert.DoesNotContain("(", Facet(cut, "Dødsårsaksregisteret").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Filter_WhenTheFallbackAskFails_ThenTheReaderIsToldAndOfferedTheRetry()
    {
        // Swallowing it would report a failed request as a panel with nothing to offer, and cost
        // the reader the retry — the one thing that can bring the controls back. (Fhi.Metadata-v2bgr)
        var client = new FailingFallbackClient(OnePage());
        var cut = RenderWith(client,
            b => b.Add(c => c.Filter, new VariableFilter { KildeIds = [Dodsarsak] }));

        Assert.NotEmpty(cut.FindAll(".infobox"));
        Assert.NotNull(cut.FindAll("button").SingleOrDefault(b => b.TextContent.Contains("filtre", StringComparison.OrdinalIgnoreCase)
                                                                 && b.TextContent.Contains("Prøv", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Answers nothing for the reader's filter, and throws when asked without one.</summary>
    private sealed class FailingFallbackClient(Page<VariableSummary> answer) : EmptyMuninExplorerClient
    {
        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(answer);

        public override Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default) =>
            filter is null || filter.IsEmpty
                ? Task.FromException<FilterOptions>(new HttpRequestException("nede"))
                : Task.FromResult(NothingLeft());
    }

    [Fact]
    public void Filter_WhenNothingIsChosenAndTheApiOffersNothing_ThenNoFacetIsDrawn()
    {
        // THE SECOND TRAP: do not simply always keep the panel. With no selection there is nothing
        // to undo, so an answer with nothing in it must still drop the value facets rather than
        // leaving ten disclosures behind.
        var client = new EmptyingClient(OnePage(Variable("1. Tale", "KODE"))) { Exhausted = true };
        var cut = RenderWith(client);

        // Two survive for reasons of their own and always did: variabelgruppe says its emptiness
        // out loud, and «Andre valg» holds the historical toggle rather than API values.
        Assert.Equal(["Variabelgruppe", "Andre valg"], FacetHeadings(cut));
    }

    [Fact]
    public void Filter_WhenTheCatalogueHasSavedFilters_ThenTheirGroupIsHeadedFerdigeUtvalg()
    {
        // "Filter" headed the panel, this group and one ticked choice at once (Fhi.Metadata-9huq2.68).
        var facets = Facets() with { Filters = [new FilterFacet { Id = Guid.NewGuid(), Name = "Røyking", Count = 4 }] };
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")), facets));

        Assert.Contains("Ferdige utvalg", FacetHeadings(cut));
        Assert.DoesNotContain("Filter", FacetHeadings(cut));
    }

    [Fact]
    public void Filter_AtFirstPaint_ThenExactlyOneFacetIsOpenAndItIsKilde()
    {
        // The COUNT, and not merely that Kilde is open: the panel used to open with every facet
        // expanded, which is what pushed the results off the screen — and "all open" satisfies
        // "Kilde is open" while being the whole defect. (Fhi.Metadata-l9l2n.67)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var open = OpenDisclosures(cut);

        Assert.Single(open);
        Assert.Equal("Kilde", open[0].FirstElementChild!.TextContent.Trim());

        // The others are drawn, closed, rather than gone: a panel with one facet in it would also
        // pass the assertion above.
        Assert.True(Disclosures(cut).Count > 1, $"expected the other facets, got {Disclosures(cut).Count}");
    }

    [Fact]
    public void Filter_AtFirstPaint_ThenTheKildeFacetIsOpenAndItsSearchFieldIsTheFirstThingInIt()
    {
        // THE TRAP: collapsing Kilde with the rest reads as tidier and removes precisely what was
        // asked for. The search has to be reachable without a press, so nothing focusable may come
        // between the facet's own summary and the box. (Fhi.Metadata-l9l2n.67)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var kilde = KildeFacet(cut);

        Assert.True(kilde.HasAttribute("open"));

        // The facet's own summary is the disclosure control rather than something inside it; every
        // other summary here belongs to a kildetype group and is deliberately still counted.
        var focusable = kilde
            .QuerySelectorAll("summary, input, button, select, textarea, a[href]")
            .Where(e => !(ReferenceEquals(e.ParentElement, kilde)
                          && string.Equals(e.TagName, "SUMMARY", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.NotEmpty(focusable);
        Assert.Equal("search", focusable[0].GetAttribute("type"));

        // Spelled as Fhi.Metadata-l9l2n.66 settled it, and on an <input>: Stiler's rule leads with
        // the element, so the name on anything else loses its font-size to the global search list.
        Assert.Equal("munin-explorer-filters__search", focusable[0].ClassName);
        Assert.Equal("INPUT", focusable[0].TagName.ToUpperInvariant());

        // A real label rather than the placeholder beside it, which names nothing.
        Assert.Equal("Søk i Kilde", AccessibleName.Of(focusable[0]));
    }

    [Fact]
    public void Filter_AtFirstPaint_ThenEachKildetypeGroupIsAShutDisclosureBesideItsHeading()
    {
        // The panel opens on the group rows and nothing under them (Fhi.Metadata-l9l2n.67), and the
        // control that opens one is a button rather than a <summary> round the row: the rows below
        // carry checkboxes, and the two presses have to be separable. (Fhi.Metadata-adog5)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var groups = KildeTypeGroups(cut);

        Assert.Equal(["Sentralt helseregister", "Biobank"], groups.Select(GroupHeadingWords));
        Assert.All(groups, g => Assert.Contains("munin-explorer-filters__branch", g.ClassName!));

        // Shut, and saying so where a screen reader reads it: a <details> carries the state in an
        // attribute no ARIA consumer is asked for.
        Assert.All(groups, g => Assert.Equal("false", BranchDisclosure(g).GetAttribute("aria-expanded")));

        // Nothing at all under a shut branch, rather than something hidden: a host stylesheet that
        // beats `[hidden]` cannot put a tab stop back that was never rendered.
        Assert.All(groups, g => Assert.Empty(g.QuerySelectorAll("ul")));
        Assert.Empty(KildeFacet(cut).QuerySelectorAll("li ul"));

        // Named after the branch it opens, in the reader's own language, and pointing at nothing
        // while there is nothing drawn for it to point at.
        Assert.Equal("Vis nivåene under Sentralt helseregister",
                     AccessibleName.Of(BranchDisclosure(groups[0])));
        Assert.All(groups, g => Assert.False(BranchDisclosure(g).HasAttribute("aria-controls")));

        // The disclosure is never the checkbox, and never wraps one.
        Assert.All(groups, g => Assert.Empty(BranchDisclosure(g).QuerySelectorAll("input")));
    }

    [Fact]
    public void Filter_AtFirstPaint_ThenAKildetypeGroupsCountWearsGroupcountRatherThanChosen()
    {
        // A group count is the group's SIZE and is drawn with nothing ticked, so `__chosen` — which
        // the kildeutforsker's facet summaries wear, and which means how many values the reader
        // chose — told the next reader something false. (Fhi.Metadata-l9l2n.104)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var count = KildeTypeGroups(cut)[0].QuerySelector("span.munin-explorer-filters__groupcount")!;

        Assert.Equal("munin-explorer-filters__groupcount", count.ClassName);
        Assert.Equal("1", count.TextContent);

        // And nowhere in this panel: the variabelutforsker draws no "N valgt" summary of its own,
        // so a `__chosen` here is a group count that was missed by the rename.
        Assert.Empty(cut.FindAll(".munin-explorer-filters__chosen"));

        // The space belongs to the row rather than to the span, or the heading and its size would
        // run together into "Sentralt helseregister1".
        Assert.Equal("Sentralt helseregister 1",
                     string.Concat(KildeTypeGroups(cut)[0].ChildNodes
                         .SkipWhile(node => node is IElement { TagName: "BUTTON" })
                         .Select(node => node.TextContent)));
    }


    [Fact]
    public void ExpandIcon_WhenASampleStandsInForStiler_ThenItSwapsImagesAndTurnsNothing()
    {
        // The sample drew the chevron twice and turned it: a `::before` glyph over the background
        // image, and `rotate(90deg)` on an open row, where `icon_up.svg` turned points right. The
        // Stiler comparison spells that selector the other way round, so it never saw either.
        var rules = HostClassNames.SampleDeclarationsFor("munin-explorer-dataitem-main__expand-icon");

        static string Squeezed(string css) => new([.. css.Where(c => !char.IsWhiteSpace(c))]);

        Assert.NotEmpty(rules);

        Assert.All(rules, r => Assert.False(
            r.Selector.Contains("::before", StringComparison.Ordinal)
            || r.Selector.Contains(":before", StringComparison.Ordinal),
            $"'{r.Selector}' draws a second chevron over the image the rules below it set."));

        Assert.All(rules, r => Assert.False(
            Squeezed(r.Declarations).Contains("transform:", StringComparison.OrdinalIgnoreCase),
            $"'{r.Selector}' turns the chevron, and a turned `icon_up.svg` points right."));

        // Collapsed writes `-down` and open writes `-up`, and since Stiler 0.1.110 the base icon
        // rules draw both at rest; the explorer's rules carry only the blue hover pair. An unscoped
        // `-down` mapped to `icon_up.svg` is the inverted override trfs0 removed (Fhi.Metadata-trfs0).
        Assert.DoesNotContain(rules, r => r.Selector.Contains("icon-keyboard-arrow-down", StringComparison.Ordinal)
                                          && Squeezed(r.Declarations).Contains("icon_up", StringComparison.Ordinal));

        Assert.Contains(HostClassNames.SampleDeclarationsFor("icon-keyboard-arrow-down"),
            r => r.Selector.Trim() == ".icon-keyboard-arrow-down"
                 && Squeezed(r.Declarations).Contains("icon_down.svg", StringComparison.Ordinal));

        Assert.Contains(HostClassNames.SampleDeclarationsFor("icon-keyboard-arrow-up"),
            r => r.Selector.Trim() == ".icon-keyboard-arrow-up"
                 && Squeezed(r.Declarations).Contains("icon_up.svg", StringComparison.Ordinal));

        Assert.Contains(rules, r => r.Selector.Contains(":hover", StringComparison.Ordinal)
                                    && r.Selector.Contains("icon-keyboard-arrow-up", StringComparison.Ordinal)
                                    && Squeezed(r.Declarations).Contains("icon_up--blue.svg", StringComparison.Ordinal));

        Assert.Contains(rules, r => r.Selector.Contains(":hover", StringComparison.Ordinal)
                                    && r.Selector.Contains("icon-keyboard-arrow-down", StringComparison.Ordinal)
                                    && Squeezed(r.Declarations).Contains("icon_down--blue.svg", StringComparison.Ordinal));
    }


    [Fact]
    public void SwitchThumb_WhenASampleStandsInForStiler_ThenItTravelsByTransformAlone()
    {
        // The sample kept an older `left: 14px` for the checked thumb beside the mirrored
        // `left: 2px`, and the mirrored `translateX(12px)` still applied on top: 26px along a 12px
        // travel, which put the thumb 9px outside its track (Fhi.Metadata-zqj5j).
        var rules = HostClassNames.SampleDeclarationsFor("munin-explorer-switch__thumb");

        static string Squeezed(string css) => new([.. css.Where(c => !char.IsWhiteSpace(c))]);

        Assert.NotEmpty(rules);

        Assert.All(rules, r => Assert.False(
            r.Selector.Contains("aria-checked", StringComparison.Ordinal)
            && Squeezed(r.Declarations).Contains("left:", StringComparison.Ordinal),
            $"'{r.Selector}' moves the thumb with `left`, which the travel below it adds to."));

        Assert.Contains(rules, r => r.Selector.Contains("aria-checked", StringComparison.Ordinal)
                                    && Squeezed(r.Declarations).Contains("translateX(12px)", StringComparison.Ordinal));
    }

    [Fact]
    public void GroupCount_WhenAHostStylesIt_ThenTheTabularFiguresComeWithTheName()
    {
        // `assert-sample-css-in-step.sh` asks only whether the name has a rule declaring SOMETHING.
        // The Stiler comparison skips the `__groupcount` key alone, absent from the pinned Stiler,
        // and reads these under `__chosen`'s key — nothing does once that job skips or they split.
        static string Squeezed(string css) => new([.. css.Where(c => !char.IsWhiteSpace(c))]);

        var rules = HostClassNames.SampleDeclarationsFor("munin-explorer-filters__groupcount")
            .Select(rule => (rule.Selector, Declarations: Squeezed(rule.Declarations)))
            .ToList();

        // The typography is `__chosen`'s, shared rather than copied, so the two cannot drift apart
        // (Fhi.Metadata-l9l2n.104). Stiler 0.1.79 places the count from a rule of its own, which is
        // placement: that one may exist, and may declare nothing the shared rule settles.
        var shared = rules.Where(r => r.Selector.Contains("munin-explorer-filters__chosen",
                                                          StringComparison.Ordinal)).ToList();

        // `NotEmpty` because `All` over nothing passes.
        Assert.NotEmpty(shared);

        Assert.All(shared, r => Assert.True(
            r.Declarations.Contains("font-variant-numeric:tabular-nums", StringComparison.Ordinal),
            "The group counts draw at proportional widths, so 45 above 13 shifts sideways and the "
            + "column shivers as the facet is narrowed — the whole reason this name has a rule."));

        Assert.All(shared, r => Assert.True(
            r.Declarations.Contains("color:var(--grey60)", StringComparison.Ordinal),
            "Nothing dims the group count, so a size reads as loudly as the kildetype beside it."));

        // A second block setting any of it is the drift the shared rule exists to prevent. `font`,
        // `font-family` and `font-feature-settings` are named because each can defeat the tabular
        // figures, and the match is anchored so `background-color` is not read as `color`.
        var typography = new System.Text.RegularExpressions.Regex(
            @"(^|;)(color|font|font-family|font-size|font-variant|font-variant-numeric|font-feature-settings):",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        Assert.All(rules.Except(shared), r => Assert.False(
            typography.IsMatch(r.Declarations),
            $"'{r.Selector}' sets the group count's typography outside the rule it shares with "
            + "`__chosen`, which is where that belongs."));
    }

    [Fact]
    public void Filter_WhenTheKildeSearchIsUsed_ThenItNarrowsThePanelAndNeverTheFilter()
    {
        // A kilde ticked and then typed out of sight is still narrowing the list, so unticking it
        // here would drop a choice the reader never released. (Fhi.Metadata-l9l2n.67)
        VariableFilter? reported = null;
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                             b => b.Add(c => c.FilterChanged, f => reported = f));

        ClickFacet(cut, "Dødsårsaksregisteret");

        KildeSearchField(cut).Change("tromsø");

        Assert.DoesNotContain("Dødsårsaksregisteret", KildeFacet(cut).TextContent, StringComparison.Ordinal);
        Assert.Contains("Tromsøundersøkelsen", KildeFacet(cut).TextContent, StringComparison.Ordinal);
        Assert.Equal([Dodsarsak], reported!.KildeIds);

        // And it comes back with its tick on when the box is emptied.
        KildeSearchField(cut).Change("");

        Assert.True(FacetChosen(cut, "Dødsårsaksregisteret"));
    }

    [Fact]
    public void Filter_WhenTheKildeSearchHidesAChosenKilde_ThenTheHeadingStillCountsIt()
    {
        // The summary is counted over the answer rather than over the values the box left, or the
        // facet would say nothing while it is still narrowing — the defect ChosenCount exists for.
        // (Fhi.Metadata-uidue)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.Equal("Kilde (1)", KildeHeading(cut));

        KildeSearchField(cut).Change("tromsø");

        Assert.Equal("Kilde (1)", KildeHeading(cut));
    }

    [Fact]
    public void Filter_WhenTheKildeSearchNarrowsTheFacet_ThenFocusIsPutBackOnTheBox()
    {
        // onchange fires because focus has left the box, so a reader who commits a narrowing term
        // with Tab is standing on a summary or a checkbox this render removes, and focus falls to
        // <body>. (Fhi.Metadata-6we8a)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        KildeSearchField(cut).Change("tromsø");

        JSInterop.VerifyInvoke("Blazor._internal.domWrapper.focus");
    }

    [Fact]
    public void Filter_WhenTheKildeSearchWaitsForFocus_ThenTheTextIsAlreadyStored()
    {
        // The render during the wait writes what is stored into the field, over letters typed since (Fhi.Metadata-l9l2n.255).
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true);

        KildeSearchField(cut).Change("tromsø");

        Assert.Equal("tromsø", KildeSearchField(cut).GetAttribute("value"));
    }

    [Fact]
    public void Filter_WhenTheKildeSearchRemovesNothing_ThenFocusIsLeftWhereTheReaderPutIt()
    {
        // The other half of the bargain: a commit that widens the facet, or that leaves every drawn
        // kilde standing, took nothing away, and the reader who clicked into something else is
        // already there.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        KildeSearchField(cut).Change("");

        Assert.Empty(JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);
    }

    [Fact]
    public void Filter_WhenTheKildeSearchNamesADelkilde_ThenItsKildeIsKept()
    {
        // Matched over the delkilder too, or a reader typing a name they can see in the tree in
        // front of them would empty the facet.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        KildeSearchField(cut).Change("Første besøk");

        Assert.Contains("Tromsøundersøkelsen", KildeFacet(cut).TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Dødsårsaksregisteret", KildeFacet(cut).TextContent, StringComparison.Ordinal);

        // And the name itself is on the page. Every branch starts shut, so a kilde kept for a match
        // nobody can see would be a row that answers a term it never shows. (Fhi.Metadata-adog5)
        Assert.Contains("Første besøk", KildeFacet(cut).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Filter_WhenTheKildeSearchNamesADatasamling_ThenItsKildeIsKept()
    {
        // Same rule one level down, and it is the level most kilder actually have: a term matched
        // over the delkilder alone would empty the facet on a name the reader can see.
        // (Fhi.Metadata-mgp03)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")),
                                                 FacetsWithDatasamlinger()));

        KildeSearchField(cut).Change("Andre runde");

        Assert.Contains("Tromsøundersøkelsen", KildeFacet(cut).TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Dødsårsaksregisteret", KildeFacet(cut).TextContent, StringComparison.Ordinal);
        Assert.Contains("Andre runde", KildeFacet(cut).TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("nb", "Søk etter navn, kode, beskrivelse eller datakilde")]
    [InlineData("en", "Search by name, code, description or data source")]
    public void Search_WhenTheBoxIsDrawn_ThenItsPlaceholderNamesWhatTheSearchMatches(string language, string expected)
    {
        // The API matches a variable's description (Fhi.Metadata-aw0rn) and its datakilde's name and
        // kortnavn (Fhi.Metadata-3c9q7); a placeholder promising name and code understates the search.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                             b => b.Add(c => c.Language, language));

        Assert.Equal(expected, cut.Find(SearchField).GetAttribute("placeholder"));
    }

    [Fact]
    public void Filter_WhenTheKildeSearchIsDrawn_ThenItsPlaceholderNamesDatasamlingToo()
    {
        // The box has always matched datasamlinger — the test above is that behaviour — and the
        // generic "Søk i verdiene" it wore never said so, which left the only route to one
        // undiscoverable to a reader who knows the datasamling and not its kilde.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")),
                                                 FacetsWithDatasamlinger()));

        Assert.Equal("Søk etter kilde eller datasamling",
                     KildeSearchField(cut).GetAttribute("placeholder"));
    }

    [Fact]
    public void Filter_WhenTheKildeSearchIsDrawnInEnglish_ThenItsPlaceholderNamesTheDataCollection()
    {
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")),
                                                 FacetsWithDatasamlinger()),
                             b => b.Add(c => c.Language, "en"));

        Assert.Equal("Search for a source or data collection",
                     KildeSearchField(cut).GetAttribute("placeholder"));
    }

    [Fact]
    public void Filter_WhenTheKildeSearchMatchesDeepInTheTree_ThenThePathDownToItIsOpened()
    {
        // Three branches stand between the kilde the search kept and the datasamling that kept it,
        // and every one of them starts shut: the match is what the reader typed, so it is the one
        // thing the facet has to be showing them afterwards. (Fhi.Metadata-adog5)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")),
                                                 FacetsWithDatasamlinger()));

        KildeSearchField(cut).Change("Andre runde");

        // The kildetype heading is lifted away once a term leaves one group standing, so the kilde
        // is the top of the path here.
        Assert.Equal("true", Branch(cut, "Tromsøundersøkelsen").GetAttribute("aria-expanded"));
        Assert.Equal("true", Branch(cut, "Tromsø 4").GetAttribute("aria-expanded"));
        Assert.Equal("true", Branch(cut, "Første besøk").GetAttribute("aria-expanded"));
        Assert.Contains("Andre runde", FilterPanel(cut).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Filter_WhenTheKildeSearchNamesTheKildeItself_ThenItsOwnBranchIsLeftShut()
    {
        // The other half of the same rule. A row the reader can already see matched on its own
        // name, so unfolding it would answer a term with levels nobody asked about.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")),
                                                 FacetsWithDatasamlinger()));

        KildeSearchField(cut).Change("Tromsøundersøkelsen");

        Assert.Equal("false", Branch(cut, "Tromsøundersøkelsen").GetAttribute("aria-expanded"));
        Assert.DoesNotContain("Tromsø 4", FilterPanel(cut).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Filter_WhenOnlyADatasamlingMatches_ThenTheBoxSurvivesTheKilderItRemoves()
    {
        // RemovesDrawnKilder runs KildeMatches a second time, over the kilder already drawn, to
        // decide whether the box the term was typed into is about to lose rows out from under it.
        // A term matching nothing but a datasamling is the case that reaches the level's arm in
        // that caller rather than in VisibleKilder. (Fhi.Metadata-mgp03)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")),
                                                 FacetsWithDatasamlinger()));

        KildeSearchField(cut).Change("Andre runde");

        // Find throws when the box has gone, which is the failure this test is about.
        Assert.Equal("Andre runde", KildeSearchField(cut).GetAttribute("value"));
        Assert.DoesNotContain("Dødsårsaksregisteret", KildeFacet(cut).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Filter_WhenTheKildeSearchHidesAChosenDatasamling_ThenItKeepsItsChip()
    {
        // The datasamling level went in after the chip row, so it is the one level whose selection
        // could have been left out of what the facet reports as chosen. (Fhi.Metadata-mgp03)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")),
                                                 FacetsWithDatasamlinger()));

        ClickFacet(cut, "Tromsø 1");
        KildeSearchField(cut).Change("Dødsårsak");

        Assert.Equal(["Tromsø 1"], Chips(cut));
    }

    [Fact]
    public void Filter_WhenTheKildeSearchMatchesNothing_ThenTheFacetAndItsBoxAreStillDrawn()
    {
        // A facet dropped as empty would take the box the term has to be widened in with it, which
        // is a dead end reachable by typing.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        KildeSearchField(cut).Change("zzz");

        Assert.Contains("Ingen verdier passer søket", KildeFacet(cut).TextContent, StringComparison.Ordinal);
        Assert.Empty(KildeTypeGroups(cut));

        // Find throws when the box has gone, which is the failure this test is about; the value is
        // asserted so the term the reader has to widen is still in front of them.
        Assert.Equal("zzz", KildeSearchField(cut).GetAttribute("value"));
    }

    [Fact]
    public void Render_Always_ThenTheKildeSearchFieldsRuleLeadsWithTheElement()
    {
        // The stand-in has to be shaped like Stiler's, and this is the part of that shape a reader
        // cannot see: their global `input[type=search]` list is (0,1,1), so a class-only rule loses
        // its font-size to it and the field draws at 18px where 14px was measured. (Fhi.Metadata-l9l2n.66)
        var rules = HostClassNames.SampleDeclarationsFor("munin-explorer-filters__search");

        Assert.NotEmpty(rules);
        Assert.All(rules, rule => Assert.StartsWith("input.", rule.Selector, StringComparison.Ordinal));
    }

    [Fact]
    public void Filter_WhenExpandAllIsPressed_ThenEveryFacetIsOpen()
    {
        // The one thing a native <details> cannot do for itself, and the reason the open attribute
        // stopped being a constant. Only kilde starts open. (Fhi.Metadata-wcbxi)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        Assert.NotEqual(Disclosures(cut).Count, OpenDisclosures(cut).Count);

        ClickToolbar(cut, "Utvid alle");

        Assert.Equal(Disclosures(cut).Count, OpenDisclosures(cut).Count);

        // The tree's branches too. Disclosures() counts direct children of the panel alone, so
        // without this the press could leave every branch shut and the suite would stay green.
        Assert.NotEmpty(KildeTypeGroups(cut));
        Assert.All(KildeTypeGroups(cut),
                   group => Assert.Equal("true", BranchDisclosure(group).GetAttribute("aria-expanded")));
        Assert.NotEmpty(KildeFacet(cut).QuerySelectorAll("li ul"));
    }

    [Fact]
    public void Filter_WhenCollapseAllIsPressed_ThenNoFacetIsOpen()
    {
        // Both directions, because a press that only ever opens is half a control: the panel is
        // hundreds of buttons expanded, which is what there has to be a way back from.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        ClickToolbar(cut, "Utvid alle");
        ClickToolbar(cut, "Skjul alle");

        Assert.Empty(OpenDisclosures(cut));

        // Skjul alle reaches the tree's branches as well — the panel is unfolded to hundreds of
        // rows without them, which is the state there has to be a way back from.
        Assert.NotEmpty(KildeTypeGroups(cut));
        Assert.All(KildeTypeGroups(cut),
                   group => Assert.Equal("false", BranchDisclosure(group).GetAttribute("aria-expanded")));
        Assert.Empty(KildeFacet(cut).QuerySelectorAll("li ul"));
    }

    [Fact]
    public void Filter_WhenAFacetIsFoldedOrUnfolded_ThenTheChangeIsAnnounced()
    {
        // A press rewrites every disclosure and moves no focus, so without this a screen-reader
        // reader gets no sign it did anything. Empty before the first press. (Fhi.Metadata-wcbxi)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));
        var region = cut.Find(".munin-explorer-filters p[aria-live='polite']");

        Assert.Equal("", region.TextContent);

        ClickToolbar(cut, "Utvid alle");

        Assert.Equal("Alle gruppene er utvidet.", region.TextContent);

        ClickToolbar(cut, "Skjul alle");

        Assert.Equal("Alle gruppene er skjult.", region.TextContent);
    }

    [Fact]
    public void Filter_WhenAValueIsChosenAfterCollapseAll_ThenTheFacetsStayFolded()
    {
        // The fold is the reader's and a refresh is not allowed to undo it — the same invariant that
        // has always kept a filter change from collapsing a facet the reader opened.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        ClickToolbar(cut, "Skjul alle");
        ClickFacet(cut, "Vis historiske");

        Assert.Empty(OpenDisclosures(cut));
    }

    [Fact]
    public void Filter_Always_ThenTheFourToolbarButtonsShareOneContainerAndCarryNoMarginsOfTheirOwn()
    {
        // The container is what the host's `gap` hangs on. In inline flow each button carried a
        // `margin-right` and the last one's trailing 16px counted against the line, so the row
        // needed 369.05px of the 369.00 an expanded panel leaves. (Fhi.Metadata-l9l2n.37)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var toolbar = cut.Find(".munin-explorer-filters__toolbar");
        var buttons = toolbar.Children;

        // The order is the row's, and Ikoner is last: the two fold buttons are the only members
        // the host's `min-width: 0` half may select, so neither switch may come between them.
        Assert.Equal(
            ["Utvid alle", "Skjul alle", "Nivålinjer", "Ikoner"],
            buttons.Select(b => b.TextContent.Trim()));
        Assert.All(buttons, b => Assert.DoesNotContain("margin-", b.ClassName!));
    }

    [Fact]
    public void Filter_Always_ThenNivalinjerIsANativeSwitchWearingItsOwnNameAlone()
    {
        // Three things at once, because all three are the contract Stiler's _switch.scss was
        // written against and any one of them broken draws or announces the wrong thing.
        //
        // A native <button>, so Tab reaches it and Space activates it without a key handler of
        // ours. Its own name and nothing else: `hd-button-square` beside it drops the control into
        // the toolbar's `min-width: 0` rule, which collapses it to one character wide. And the track
        // and thumb aria-hidden, or the accessible name becomes the switch plus two empty spans.
        // (Fhi.Metadata-l9l2n.87)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var switchControl = LevelLinesSwitch(cut);

        Assert.Equal("BUTTON", switchControl.TagName);
        Assert.Equal("button", switchControl.GetAttribute("type"));
        Assert.Equal("munin-explorer-switch", switchControl.ClassName);
        Assert.Equal("Nivålinjer", AccessibleName.Of(switchControl));

        var track = switchControl.QuerySelector(".munin-explorer-switch__track")!;

        Assert.Equal("true", track.GetAttribute("aria-hidden"));
        Assert.NotNull(track.QuerySelector(".munin-explorer-switch__thumb"));

        // aria-pressed and aria-checked on one element announce as two different states of the
        // same control, and the Stiler rules key on the second.
        Assert.False(switchControl.HasAttribute("aria-pressed"));
    }

    [Fact]
    public void Filter_WhenNothingIsPressed_ThenTheLevelLinesAreAlreadyOn()
    {
        // A reader who never finds the button still has to see the tree as a hierarchy, which is
        // what Runa's own tree does — its toggle loads pressed too. (Fhi.Metadata-dfygj)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        Assert.Equal("true", FilterPanel(cut).GetAttribute("data-level-lines"));
        Assert.Equal("true", LevelLinesSwitch(cut).GetAttribute("aria-checked"));
    }

    [Fact]
    public void Filter_WhenLevelLinesArePressed_ThenThePanelMarksThemAndTheHostIsTold()
    {
        // The package draws no lines and remembers no preference: it emits the marker a host styles
        // and raises the change, which is the whole storage mechanism it offers. (Fhi.Metadata-wcbxi)
        List<bool> reported = [];
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                             b => b.Add(c => c.LevelLinesChanged, reported.Add));

        Assert.Equal("true", FilterPanel(cut).GetAttribute("data-level-lines"));

        LevelLinesSwitch(cut).Click();

        // Off is the absence of the attribute rather than "false", so a host styles one selector.
        // aria-checked is the opposite and is always spelled out: a stuck "true" would go on
        // announcing the lines as on after they went off.
        Assert.Null(FilterPanel(cut).GetAttribute("data-level-lines"));
        Assert.Equal("false", LevelLinesSwitch(cut).GetAttribute("aria-checked"));

        LevelLinesSwitch(cut).Click();

        Assert.Equal("true", FilterPanel(cut).GetAttribute("data-level-lines"));
        Assert.Equal("true", LevelLinesSwitch(cut).GetAttribute("aria-checked"));
        Assert.Equal([false, true], reported);
    }

    [Fact]
    public void Filter_WhenTheHostSetsLevelLines_ThenTheyStartOn()
    {
        // The other half of the mechanism: a host that stored what the press raised passes it back.
        // Without this the parameter is write-only and remembering it is impossible.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                             b => b.Add(c => c.LevelLines, true));

        Assert.Equal("true", FilterPanel(cut).GetAttribute("data-level-lines"));
        Assert.Equal("true", LevelLinesSwitch(cut).GetAttribute("aria-checked"));
    }

    [Fact]
    public void Filter_WhenTheHostClearsLevelLines_ThenTheyStartOff()
    {
        // The half the flipped default made reachable only through the parameter: a host that
        // stored the reader pressing the lines off has to be able to hand that back.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                             b => b.Add(c => c.LevelLines, false));

        Assert.Null(FilterPanel(cut).GetAttribute("data-level-lines"));
        Assert.Equal("false", LevelLinesSwitch(cut).GetAttribute("aria-checked"));
    }

    // ---- the toolbar's Ikoner switch (Fhi.Metadata-kd9ts) ----

    [Fact]
    public void Filter_Always_ThenIkonerIsANativeSwitchWearingItsOwnNameAlone()
    {
        // The contract Nivålinjer is held to, asked of the second switch: a native <button> Tab
        // reaches and Space activates, its own name and nothing else — `hd-button-square` beside it
        // drops it into the toolbar's `min-width: 0` rule — and the track and thumb out of the name.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var switchControl = NodeIconsSwitch(cut);

        Assert.Equal("BUTTON", switchControl.TagName);
        Assert.Equal("button", switchControl.GetAttribute("type"));
        Assert.Equal("munin-explorer-switch", switchControl.ClassName);
        Assert.Equal("Ikoner", AccessibleName.Of(switchControl));

        var track = switchControl.QuerySelector(".munin-explorer-switch__track")!;

        Assert.Equal("true", track.GetAttribute("aria-hidden"));
        Assert.NotNull(track.QuerySelector(".munin-explorer-switch__thumb"));

        // aria-pressed and aria-checked on one element announce as two states of one control, and
        // the Stiler rules key on the second.
        Assert.False(switchControl.HasAttribute("aria-pressed"));
    }

    [Fact]
    public void Filter_WhenNothingIsPressed_ThenTheNodeIconsAreAlreadyDrawn()
    {
        // On at first render, which is what KildeHierarchyView's own parameter defaults to: a
        // reader who never finds the switch sees the tree Kelda draws, glyphs and all.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()));

        Assert.Equal("true", NodeIconsSwitch(cut).GetAttribute("aria-checked"));
        Assert.Equal(["kilde"], RowGlyphs(cut, "Tromsøundersøkelsen"));
    }

    [Fact]
    public void Filter_WhenTheNodeIconsArePressed_ThenTheTreeDropsThemAndTheHostIsTold()
    {
        // The package remembers no preference: it draws the choice and raises the change, which is
        // the whole storage mechanism it offers — the same bargain LevelLines makes.
        List<bool> reported = [];
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()),
                             b => b.Add(c => c.ShowNodeIconsChanged, reported.Add));

        NodeIconsSwitch(cut).Click();

        // The whole slot rather than an empty one: a span with no glyphs in it would still take the
        // gap the stylesheet puts between the icons and the name.
        Assert.Equal("false", NodeIconsSwitch(cut).GetAttribute("aria-checked"));
        Assert.Empty(RowGlyphs(cut, "Tromsøundersøkelsen"));
        Assert.Empty(Facet(cut, "Tromsøundersøkelsen").QuerySelectorAll(".munin-explorer-filters__icons"));

        NodeIconsSwitch(cut).Click();

        Assert.Equal("true", NodeIconsSwitch(cut).GetAttribute("aria-checked"));
        Assert.Equal(["kilde"], RowGlyphs(cut, "Tromsøundersøkelsen"));
        Assert.Equal([false, true], reported);
    }

    [Fact]
    public void Filter_WhenTheNodeIconsAreOff_ThenNothingButDecorationGoesWithThem()
    {
        // The whole of what this switch is allowed to touch. A ticked value, the count beside it,
        // the kildetype badge and the level lines are facts rather than decoration, and the badge
        // in particular is outside the icon slot so that turning the slot off cannot take it.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()));

        ClickFacet(cut, "Tromsøundersøkelsen");

        var count = FacetCount(cut, "Tromsøundersøkelsen");

        NodeIconsSwitch(cut).Click();

        Assert.True(FacetChosen(cut, "Tromsøundersøkelsen"));
        Assert.Equal(count, FacetCount(cut, "Tromsøundersøkelsen"));
        Assert.Equal("Biobank", RowBadge(cut, "Tromsøundersøkelsen"));
        Assert.Equal("true", FilterPanel(cut).GetAttribute("data-level-lines"));
        Assert.Equal("true", LevelLinesSwitch(cut).GetAttribute("aria-checked"));
    }

    [Fact]
    public void Filter_WhenTheNodeIconsAreOff_ThenTheSpokenCategoriesGoWithThem()
    {
        // The words stand in for the glyphs and say nothing a row drawing neither was saying, so
        // the two leave together — which is what KildeHierarchyView does with the same choice. What
        // the checkbox is left announcing is the name and the count. (Fhi.Metadata-evoil)
        var cut = RenderWith(new FilteringClient(
            OnePage(), FacetsWithCategories(["PHDR", "EINS"], [])));

        NodeIconsSwitch(cut).Click();

        Assert.Equal("Tromsø 1 (5)", AccessibleName.Of(FacetBox(cut, "Tromsø 1")));
        Assert.Empty(Facet(cut, "Tromsø 1").QuerySelectorAll(".screenreader-only"));
    }

    [Fact]
    public void Filter_WhenTheHostSetsShowNodeIcons_ThenTheTreeStartsWithThem()
    {
        // A host that stored the reader turning them back on passes it back, and the switch has to
        // agree with the tree from the first render rather than from the first press.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()),
                             b => b.Add(c => c.ShowNodeIcons, true));

        Assert.Equal("true", NodeIconsSwitch(cut).GetAttribute("aria-checked"));
        Assert.Equal(["kilde"], RowGlyphs(cut, "Tromsøundersøkelsen"));
    }

    [Fact]
    public void Filter_WhenTheHostClearsShowNodeIcons_ThenTheTreeStartsWithoutThem()
    {
        // The other half of the mechanism: without it the parameter is write-only and a host that
        // stored the press has nowhere to put it back. The badge is drawn either way.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()),
                             b => b.Add(c => c.ShowNodeIcons, false));

        Assert.Equal("false", NodeIconsSwitch(cut).GetAttribute("aria-checked"));
        Assert.Empty(RowGlyphs(cut, "Tromsøundersøkelsen"));
        Assert.Equal("Biobank", RowBadge(cut, "Tromsøundersøkelsen"));
    }

    [Fact]
    public void Filter_WhenTheHostSetsShowNodeIconsAfterMount_ThenTheReadersOwnChoiceStands()
    {
        // Read once at mount and owned by the component afterwards, exactly as LevelLines is: a
        // host holding the stored value in a field would otherwise write it back over the reader on
        // its next render, and the press would look like it had done nothing.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()));

        NodeIconsSwitch(cut).Click();
        cut.Render(b => b.Add(c => c.ShowNodeIcons, true));

        Assert.Equal("false", NodeIconsSwitch(cut).GetAttribute("aria-checked"));
        Assert.Empty(RowGlyphs(cut, "Tromsøundersøkelsen"));
    }

    // «Vis hele variabelen» and the drill-ins replace the list, the pressed button with it, so focus fell to <body>;
    // Back removes itself the same way (Fhi.Metadata-l9l2n.143, the variable explorer's half of l9l2n.140).
    [Fact]
    public void Focus_WhenTheWholeVariableOpensAndCloses_ThenItMovesInAndBackToTheButton()
    {
        var cut = RenderWith(TwoRows());
        Toggles(cut)[0].Click();
        cut.WaitForAssertion(() => WholeVariableToggle(cut));

        WholeVariableToggle(cut).Click();
        cut.WaitForAssertion(() => Assert.Equal(RefOf(cut.Find(".munin-explorer-drilldown")), LastFocused()));

        cut.Find(".munin-explorer-drilldown > button").Click();
        cut.WaitForAssertion(() => Assert.Equal(RefOf(WholeVariableToggle(cut)), LastFocused()));
    }

    [Fact]
    public void Focus_WhenADatakildeOpensAndCloses_ThenItMovesInAndBackToTheButton()
    {
        var cut = RenderWith(TwoRows());
        Toggles(cut)[0].Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(SourceToggles(cut)));

        SourceToggles(cut)[0].Click();
        cut.WaitForAssertion(() => Assert.Equal(RefOf(cut.Find(".munin-explorer-drilldown")), LastFocused()));

        cut.Find(".munin-explorer-drilldown > button").Click();
        cut.WaitForAssertion(() => Assert.Equal(RefOf(SourceToggles(cut)[0]), LastFocused()));
    }

    [Fact]
    public void Focus_WhenADatasamlingWentOnToItsKilde_ThenBackReturnsToVisDatasamling()
    {
        // The view turned into the kilde, but the reader pressed «Vis datasamling» (Copilot on #643).
        var parent = Guid.NewGuid();
        var client = TwoRows().Knows(Datasamling() with { ParentKildeId = parent }).Knows(Kilde() with { Id = parent });
        var cut = RenderWith(client);
        Toggles(cut)[0].Click();
        SourceToggles(cut)[1].Click();
        cut.FindAll(".munin-explorer-datasamling > .munin-explorer-page__actions button")
            .Single(button => AccessibleName.Of(button) == "Vis datakilden").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".munin-explorer-kilde")));

        cut.Find(".munin-explorer-drilldown > button").Click();

        cut.WaitForAssertion(() => Assert.Equal(RefOf(SourceToggles(cut)[1]), LastFocused()));
    }

    private static readonly Guid WaveId = new("eeeeeeee-0000-0000-0000-000000000003");

    private static DelkildeDetail Wave() => new() { Id = WaveId, Code = "K_ALS.W1", PreferredTerm = "Wave 1", ParentKildeId = AlsId };

    // A served delkilde, a 404 and none at all: only the first offers the page (Fhi.Metadata-9huq2.74).
    private IRenderedComponent<VariableSearch> OpenWithDelkilde(
        DetailClient client, bool? flag, bool onTheVariable = true, string language = "nb",
        Action<ComponentParameterCollectionBuilder<VariableSearch>>? more = null)
    {
        Services.AddScoped<DelkildePageProbe>();
        if (flag is { } on)
        {
            Services.AddSingleton(new DelkildePageSwitch(on));
        }

        client.Knows(Detail(TaleId) with { DelkildeId = onTheVariable ? WaveId : null, DelkildeName = "Wave 1" });
        var cut = RenderWith(client, b =>
        {
            b.Add(c => c.Language, language);
            more?.Invoke(b);
        });
        Toggles(cut)[0].Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(SourceToggles(cut)));

        return cut;
    }

    private static List<string> OwnerButtons(IRenderedComponent<VariableSearch> cut) =>
        [.. SourceToggles(cut).Select(button => button.TextContent.Trim())
                              .Where(text => !text.Contains("variab", StringComparison.OrdinalIgnoreCase))];

    [Theory]
    [InlineData("nb", "Vis datakilde", "Vis delkilde", "Vis datasamling")]
    [InlineData("en", "Show data source", "Show sub-source", "Show data collection")]
    public void Delkilde_WhenTheFlagIsOnAndMuninServesIt_ThenItsButtonStandsBetweenKildeAndDatasamling(
        string language, string kilde, string delkilde, string datasamling)
    {
        var cut = OpenWithDelkilde(TwoRows().Knows(Wave()), true, language: language);

        cut.WaitForAssertion(() => Assert.Equal([kilde, delkilde, datasamling], OwnerButtons(cut)));
    }

    [Fact]
    public void Delkilde_WhenItsButtonIsPressed_ThenItsPageOpensNarrowsToItAndBackReturnsToTheButton()
    {
        var client = TwoRows().Knows(Wave());
        var cut = OpenWithDelkilde(client, true);
        var delkilde = () => SourceToggles(cut).Single(button => button.TextContent.Trim() == "Vis delkilde");
        cut.WaitForAssertion(() => delkilde());

        delkilde().Click();
        cut.WaitForAssertion(() =>
        {
            Assert.Contains(cut.FindAll(".munin-explorer-drilldown h2, .munin-explorer-drilldown h3"),
                            heading => heading.TextContent.Trim() == "Wave 1");
            Assert.Equal(RefOf(cut.Find(".munin-explorer-drilldown")), LastFocused());
        });

        cut.Find(".munin-explorer-drilldown > button").Click();
        cut.WaitForAssertion(() => Assert.Equal(RefOf(delkilde()), LastFocused()));

        delkilde().Click();
        cut.WaitForAssertion(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == "Vis bare variabler fra denne delkilden"));
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Vis bare variabler fra denne delkilden").Click();
        cut.WaitForAssertion(() => Assert.Equal([WaveId], client.LastFilter!.DelkildeIds));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public void Delkilde_WhenTheFlagIsOff_ThenThereIsNoButtonAndNoRequest(bool? flag)
    {
        var client = TwoRows().Knows(Wave());
        var cut = OpenWithDelkilde(client, flag);

        Assert.Equal(["Vis datakilde", "Vis datasamling"], OwnerButtons(cut));
        Assert.Empty(client.DelkilderAskedFor);
    }

    [Fact]
    public void Delkilde_WhenTheVariableNamesNone_ThenThereIsNoButtonAndNoRequest()
    {
        var client = TwoRows().Knows(Wave());
        var cut = OpenWithDelkilde(client, true, onTheVariable: false);

        Assert.Equal(["Vis datakilde", "Vis datasamling"], OwnerButtons(cut));
        Assert.Empty(client.DelkilderAskedFor);
    }

    [Fact]
    public void Delkilde_WhenMuninAnswers404_ThenThereIsNoButton()
    {
        var client = TwoRows();
        var cut = OpenWithDelkilde(client, true);

        cut.WaitForAssertion(() => Assert.Equal([WaveId], client.DelkilderAskedFor));
        cut.Render();
        Assert.Equal(["Vis datakilde", "Vis datasamling"], OwnerButtons(cut));
    }

    // Per delkilde, not per kilde: an unpublished one beside a served one in the same kilde.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Delkilde_WhenTwoVariablesOfOneKildeNameDifferentDelkilder_ThenEachAnswerIsItsOwn(bool servedFirst)
    {
        var other = Guid.NewGuid();
        var client = TwoRows().Knows(Wave());
        Services.AddScoped<DelkildePageProbe>();
        Services.AddSingleton(new DelkildePageSwitch(true));
        client.Knows(Detail(TaleId) with { DelkildeId = servedFirst ? WaveId : other })
              .Knows(Detail(SpyttId, "2. Spyttsekresjon") with { DelkildeId = servedFirst ? other : WaveId });
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        cut.WaitForAssertion(() => Assert.Equal(servedFirst ? 3 : 2, OwnerButtons(cut).Count));
        Toggles(cut)[1].Click();
        cut.WaitForAssertion(() => Assert.Equal(servedFirst ? 2 : 3, OwnerButtons(cut).Count));
        Assert.Equal(2, client.DelkilderAskedFor.Count);
    }

    [Fact]
    public void Delkilde_WhenAServedRowIsReopened_ThenItIsNotAskedAgain()
    {
        var client = TwoRows().Knows(Wave());
        var cut = OpenWithDelkilde(client, true);
        cut.WaitForAssertion(() => Assert.Contains("Vis delkilde", OwnerButtons(cut)));

        Toggles(cut)[0].Click();
        Toggles(cut)[0].Click();

        cut.WaitForAssertion(() => Assert.Contains("Vis delkilde", OwnerButtons(cut)));
        Assert.Single(client.DelkilderAskedFor);
    }

    // A yes here is the yes the kilde page's tree waits for, so it asks nothing in that circuit.
    [Fact]
    public async Task Delkilde_WhenAVariablesDelkildeIsServed_ThenTheTreesCheckAsksNothing()
    {
        var client = TwoRows().Knows(Wave());
        var cut = OpenWithDelkilde(client, true);
        cut.WaitForAssertion(() => Assert.Contains("Vis delkilde", OwnerButtons(cut)));
        var asked = client.DelkilderAskedFor.Count;

        var served = await Services.GetRequiredService<DelkildePageProbe>()
            .ServedAsync(client, Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.True(served);
        Assert.Equal(asked, client.DelkilderAskedFor.Count);
    }

    [Fact]
    public void Delkilde_WhenTheAskFails_ThenThereIsNoButtonAndTheNextOpeningAsksAgain()
    {
        var client = TwoRows().Knows(Wave());
        client.FailDelkilde = true;
        var cut = OpenWithDelkilde(client, true);
        cut.WaitForAssertion(() => Assert.Single(client.DelkilderAskedFor));
        Assert.Equal(["Vis datakilde", "Vis datasamling"], OwnerButtons(cut));

        client.FailDelkilde = false;
        Toggles(cut)[0].Click();
        Toggles(cut)[0].Click();

        cut.WaitForAssertion(() => Assert.Equal(["Vis datakilde", "Vis delkilde", "Vis datasamling"], OwnerButtons(cut)));
        Assert.Equal(2, client.DelkilderAskedFor.Count);
    }

    [Theory]
    [InlineData(false, "Fant ingen detaljer for denne delkilden.")]
    [InlineData(true, "Kunne ikke hente delkilden nå.")]
    public void Delkilde_WhenItsPageCannotBeRead_ThenThePanelSaysWhy(bool fails, string text)
    {
        var client = TwoRows().Knows(Wave());
        var cut = OpenWithDelkilde(client, true);
        cut.WaitForAssertion(() => Assert.Contains("Vis delkilde", OwnerButtons(cut)));
        client.DelkildeGone = !fails;
        client.FailDelkilde = fails;

        SourceToggles(cut).Single(button => button.TextContent.Trim() == "Vis delkilde").Click();

        cut.WaitForAssertion(() => Assert.Contains(text, SourcePanel(cut).TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Delkilde_WhenAFailedRetreatRestoresItsPage_ThenItIsDrawnAgainWithoutAskingAndStillNarrows()
    {
        VariableFilter? reported = null;
        var client = new DetailClient(new Page<VariableSummary>
        {
            Items = [Row(TaleId, "1. Tale")],
            TotalCount = 30,
            PageNumber = 1,
            Size = 25,
            TotalPages = 2
        }).Knows(Wave());
        var cut = OpenWithDelkilde(client, true, more: b => b.Add(c => c.FilterChanged, f => reported = f));
        cut.WaitForAssertion(() => Assert.Contains("Vis delkilde", OwnerButtons(cut)));
        SourceToggles(cut).Single(button => button.TextContent.Trim() == "Vis delkilde").Click();
        cut.WaitForAssertion(() => Assert.Contains("Wave 1", SourcePanel(cut).TextContent, StringComparison.Ordinal));
        var asked = client.DelkilderAskedFor.Count;

        client.Then(new Page<VariableSummary>()).Then(null);
        var retreat = Task.CompletedTask;
        await cut.InvokeAsync(() =>
        {
            retreat = (Task)typeof(VariableSearch).GetMethod("GoToPageAsync",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(cut.Instance, [2])!;
        });
        await cut.InvokeAsync(() => retreat);
        cut.Render();

        Assert.Contains("Wave 1", SourcePanel(cut).TextContent, StringComparison.Ordinal);
        Assert.Equal(asked, client.DelkilderAskedFor.Count);
        NarrowButton(cut).Click();
        Assert.Equal([WaveId], reported!.DelkildeIds);
    }

    private static string? RefOf(AngleSharp.Dom.IElement element) => element.GetAttribute("blazor:elementreference");

    private string? LastFocused() => JSInterop.Invocations["Blazor._internal.domWrapper.focus"]
        .Select(i => i.Arguments[0] is ElementReference r ? r.Id : null).LastOrDefault();

    [Fact]
    public void Source_WhenTheNodeIconsAreOff_ThenTheKildeDrilledIntoDrawsNoneEither()
    {
        // One choice, both surfaces. The drill-in draws the same hierarchy the facet panel does, so
        // a reader who turned the pictures off must not meet them again one press later — and the
        // panel is not on screen in there to press a second time.
        var cut = RenderWith(TwoRows(), b => b.Add(c => c.ShowNodeIcons, false));

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();

        Assert.False(cut.FindComponent<KildeView>().Instance.ShowNodeIcons);
    }

    [Fact]
    public void Source_WhenTheNodeIconsArePressedOff_ThenTheKildeDrilledIntoDrawsNoneEither()
    {
        // The PRESS reaching the drill-in, which the test above cannot ask: the mount-time copy
        // makes the parameter and the field the switch writes agree until someone presses it, so a
        // drill-in bound to the parameter passes every other pin here while ignoring the switch.
        var cut = RenderWith(TwoRows());

        NodeIconsSwitch(cut).Click();
        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();

        Assert.False(cut.FindComponent<KildeView>().Instance.ShowNodeIcons);
    }

    [Fact]
    public void Source_WhenTheNodeIconsArePressedBackOn_ThenTheKildeDrilledIntoDrawsThem()
    {
        // The same claim from the other side, so neither constant can stand in for the field: the
        // host stored them off, the reader asked for them back, and it is the reader's press the
        // drill-in reads.
        var cut = RenderWith(TwoRows(), b => b.Add(c => c.ShowNodeIcons, false));

        NodeIconsSwitch(cut).Click();
        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();

        Assert.True(cut.FindComponent<KildeView>().Instance.ShowNodeIcons);
    }

    [Fact]
    public void Filter_WhenTheSelectionYieldsRowsAgain_ThenTheCountsComeBack()
    {
        // The retained answer is for the stranded state only. Once the API has something to say,
        // it says it — otherwise the panel would keep showing countless values for good.
        var client = new EmptyingClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickFacet(cut, "Dødsårsaksregisteret");
        client.Exhausted = true;
        ClickFacet(cut, "Vis historiske");

        Assert.DoesNotContain("(", Facet(cut, "Dødsårsaksregisteret").TextContent, StringComparison.Ordinal);

        client.Exhausted = false;
        ClickFacet(cut, "Vis historiske");

        Assert.Equal("Dødsårsaksregisteret (30)", Facet(cut, "Dødsårsaksregisteret").TextContent);
    }

    [Fact]
    public void Filter_WhenTheApiOffersDatakategorier_ThenTheyAreDrawnInTheCataloguesOwnWords()
    {
        // The words are the catalogue's, resolved through the same vocabulary Kelda reads. A table
        // of EHDS tokens transcribed into Texts is the other way to get words here, and it is the
        // one the note above Texts.FacetCategory forbids.
        var cut = RenderWith(new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")), FacetsWith(TwoCategories), vocabulary: CategoryWords()));

        Assert.Equal("Befolkningsundersøkelser (12)", Facet(cut, "Befolkningsundersøkelser").TextContent);

        // The token the vocabulary does not name is shown as itself rather than hidden. Ugly and
        // honest beats a facet quietly offering fewer choices than the catalogue has.
        Assert.Equal("ehds-cat:biobanks (3)", Facet(cut, "ehds-cat:biobanks").TextContent);
    }

    [Fact]
    public void Filter_WhenTheApiOffersDatakategorier_ThenEachRowLeadsWithTheLegendsGlyph()
    {
        // Inge's #6842 (Fhi.Metadata-6kfea): the glyph the legend explains, as the kilde tree draws it,
        // with the retired slugs resolved to their successors exactly as the tree resolves them.
        var cut = RenderWith(new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")), FacetsWith(TwoCategories), vocabulary: CategoryWords()));

        Assert.Equal(["RPDG"], RowGlyphs(cut, "Befolkningsundersøkelser"));
        Assert.Equal(["EINS"], RowGlyphs(cut, "ehds-cat:biobanks"));
    }

    [Fact]
    public void Filter_WhenADatakategoriTokenIsUnknown_ThenItsRowTakesTheCatchAllGlyphAsKeldaDoes()
    {
        // Kelda's datakategoriIcon draws its fallback for a token it cannot resolve; the two explorers agree.
        var cut = RenderWith(new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")), FacetsWith([new() { Value = "ehds-cat:not-a-category", Count = 1 }])));

        Assert.Equal([DataCategoryIcons.Other], RowGlyphs(cut, "ehds-cat:not-a-category"));
    }

    [Fact]
    public void Filter_WhenIkonerIsOff_ThenTheDatakategoriRowsDropTheirGlyphs()
    {
        var cut = RenderWith(new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")), FacetsWith(TwoCategories), vocabulary: CategoryWords()));

        NodeIconsSwitch(cut).Click();

        Assert.Empty(RowGlyphs(cut, "Befolkningsundersøkelser"));
        Assert.Empty(Facet(cut, "Befolkningsundersøkelser").QuerySelectorAll(".munin-explorer-filters__icons"));

        NodeIconsSwitch(cut).Click();

        Assert.Equal(["RPDG"], RowGlyphs(cut, "Befolkningsundersøkelser"));
    }

    [Fact]
    public void Filter_WhenADatakategoriRowHasItsGlyph_ThenItsNameIsSaidOnce()
    {
        // The tree's rows say their categories after the name because the name is a kilde's; here the
        // name is the category, and saying it twice would be noise for a screen reader.
        var cut = RenderWith(new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")), FacetsWith(TwoCategories), vocabulary: CategoryWords()));

        Assert.Equal("Befolkningsundersøkelser (12)", AccessibleName.Of(FacetBox(cut, "Befolkningsundersøkelser")));
        Assert.Empty(Facet(cut, "Befolkningsundersøkelser").QuerySelectorAll(".screenreader-only"));
    }

    [Fact]
    public void Filter_WhenTheVocabularyCannotBeFetched_ThenTheFacetStillFiltersOnTokens()
    {
        // The vocabulary is a label lookup, not the facet. Losing it costs the choices their words
        // and nothing else — and it must not report a second failure beside the facet error, which
        // would have the panel announce a broken filter that is not broken.
        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")), FacetsWith(TwoCategories), vocabulary: CategoryWords())
        { FailVocabulary = true };
        var cut = RenderWith(client);

        Assert.Equal("ehds-cat:biobanks (3)", Facet(cut, "ehds-cat:biobanks").TextContent);
        Assert.Empty(cut.FindAll(".infobox"));
    }

    [Fact]
    public void Filter_WhenADatakategoriIsTicked_ThenTheFilterCarriesItsToken()
    {
        VariableFilter? reported = null;
        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")), FacetsWith(TwoCategories), vocabulary: CategoryWords());
        var cut = RenderWith(client, b => b.Add(c => c.FilterChanged, f => reported = f));

        ClickFacet(cut, "Befolkningsundersøkelser");

        // The token, not the word: the word is a label for a reader and the API filters on neither
        // it nor a prefix-stripped form of the code.
        Assert.Equal(["ehds-cat:population-health-surveys"], reported!.Categories);
        Assert.Equal(reported, client.SearchFilter);
    }

    [Fact]
    public void Filter_WhenTheFiltersCasingDiffersFromTheApis_ThenTickingStillInvertsTheFacet()
    {
        // How a facet marks itself chosen and how ToggleAsync removes have to be the SAME
        // comparison, and the case that shows it is a token whose casing differs from the API's —
        // which a shared link can carry, since VariableFilter.Parse takes the query string as
        // written. Marked case-insensitively over a case-sensitive removal, such a token draws as
        // chosen, and ticking it appends the canonical spelling instead of removing anything: the
        // box stays ticked and the filter has grown.
        //
        // The invariant asserted is the one that holds whichever comparison is chosen, as long as
        // both ends agree: ticking a facet inverts what it says about itself.
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")),
                                FacetsWith(TwoCategories), vocabulary: CategoryWords()),
            b => b.Add(c => c.Filter, new VariableFilter { Categories = ["EHDS-CAT:BIOBANKS"] }));

        var before = FacetChosen(cut, "ehds-cat:biobanks");

        ClickFacet(cut, "ehds-cat:biobanks");

        Assert.NotEqual(before, FacetChosen(cut, "ehds-cat:biobanks"));
    }

    [Fact]
    public void Filter_WhenAnExactlyMatchingDatakategoriIsPressedAgain_ThenItComesOffTheFilter()
    {
        // The ordinary path the invariant above protects: a token spelled as the API spells it
        // goes on and comes back off, leaving nothing behind.
        VariableFilter? reported = null;
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")),
                                FacetsWith(TwoCategories), vocabulary: CategoryWords()),
            b => b
                .Add(c => c.Filter, new VariableFilter { Categories = ["ehds-cat:biobanks"] })
                .Add(c => c.FilterChanged, f => reported = f));

        Assert.True(FacetChosen(cut, "ehds-cat:biobanks"));

        ClickFacet(cut, "ehds-cat:biobanks");

        Assert.Empty(reported!.Categories);
        Assert.False(FacetChosen(cut, "ehds-cat:biobanks"));
    }

    [Fact]
    public void Filter_WhenTheFacetsRefresh_ThenTheCategoryWordsAreFetchedOnceAndOnlyWhenNeeded()
    {
        // The vocabulary is a second request against a rate limit this component already shares
        // with the search beside it, so it is asked for lazily and at most once. Both halves are
        // easy to lose: a fetch on mount costs a call an API predating the facet can never use,
        // and a fetch per refresh costs one on every keystroke.
        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")), FacetsWith(TwoCategories), vocabulary: CategoryWords());
        var cut = RenderWith(client);

        Assert.Equal(1, client.VocabularyCalls);

        // Two more facet refreshes, which is what narrowing does.
        ClickFacet(cut, "Dødsårsaksregisteret");
        ClickFacet(cut, "Befolkningsundersøkelser");

        Assert.True(client.FacetCalls > 1, "the facets should have refreshed");
        Assert.Equal(1, client.VocabularyCalls);
    }

    [Fact]
    public void Filter_WhenThereAreNoDatakategorier_ThenTheCategoryWordsAreNotFetchedAtAll()
    {
        // The lazy half on its own: an API that predates the facet returns none, and a request
        // whose answer nothing on screen could use is one the panel should not make.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith());

        RenderWith(client);

        Assert.Equal(0, client.VocabularyCalls);
    }

    [Fact]
    public void Filter_WhenTheApiOffersNoDatakategorier_ThenTheFacetIsLeftOutRatherThanDrawnEmpty()
    {
        // THE TRAP, first direction. An API that predates the facet returns none at all, and the
        // line under the group list says such a facet is left out rather than drawn as an empty
        // disclosure. A fixture with only rich data passes against an implementation that always
        // draws the heading — the Kelda defect in Fhi.Metadata-2fomm.3.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith()));

        Assert.DoesNotContain("Datakategori", FacetHeadings(cut));
    }

    [Fact]
    public void Filter_WhenTheApiReportsADateRange_ThenBothFieldsAllowDatesOutsideIt()
    {
        var range = new DateInterval
        {
            Min = new DateTimeOffset(1991, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Max = new DateTimeOffset(2026, 10, 14, 0, 0, 0, TimeSpan.Zero)
        };
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: range));
        var cut = RenderWith(client);

        ChangeDate(cut, 0, "1940-01-01");
        ChangeDate(cut, 1, "2030-12-31");

        Assert.Equal(new DateOnly(1940, 1, 1), client.SearchFilter!.DataFrom);
        Assert.Equal(new DateOnly(2030, 12, 31), client.SearchFilter.DataTo);
        Assert.All(DateInputs(cut), input => Assert.Null(input.GetAttribute("aria-invalid")));
        Assert.Null(DateInputs(cut)[0].GetAttribute("min"));
        Assert.Null(DateInputs(cut)[1].GetAttribute("max"));
        Assert.Equal("2030-12-31", DateInputs(cut)[0].GetAttribute("max"));
        Assert.Equal("1940-01-01", DateInputs(cut)[1].GetAttribute("min"));
    }

    [Fact]
    public void Filter_WhenDatesAreSet_ThenTheFoldedDataperiodeSaysItIsNarrowing()
    {
        // Every other facet counts its chosen values into the summary, so a reader who folds one
        // can still see it is doing something. The dataperiode holds no values to count, so it has
        // to report the number itself — otherwise a folded facet over an active date filter reads
        // as inert, which is the one state the summary exists to rule out.
        var range = new DateInterval
        {
            Min = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Max = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
        };
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: range)),
            b => b.Add(c => c.Filter, new VariableFilter { DataFrom = new DateOnly(2015, 3, 4) }));

        Assert.Contains("Dataperiode (1)", FacetHeadings(cut));

        // Both ends set counts as two, the same way two ticked values in any other facet do.
        ChangeDate(cut, 1, "2020-12-31");

        Assert.Contains("Dataperiode (2)", FacetHeadings(cut));
    }

    [Fact]
    public void Filter_WhenABoundIsSetAndTheLinkIsFollowedBack_ThenTheUrlCarriesIsoAndTheFieldIsRestored()
    {
        // The guard on the site the reader's date format must NOT reach. The field writes the day
        // for the reader, but the URL and the API take yyyy-MM-dd — a day written for a reader
        // there drops the filter, with nothing thrown. (Fhi.Metadata-ufmop, Fhi.Metadata-f8x7g)
        var range = new DateInterval
        {
            Min = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Max = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
        };
        VariableFilter? reported = null;

        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: range)),
            b => b.Add(c => c.FilterChanged, filter => reported = filter));

        ChangeDate(cut, 0, "2015-03-04");

        var query = new ExplorerUrlState { Filter = reported! }.ToQueryString();

        Assert.Contains("dataFrom=2015-03-04", query, StringComparison.Ordinal);

        // And back: the link is parsed and the field opens on the day it was left on. A second
        // context, because this one has already resolved a client.
        using var reopened = new ExplorerTestContext();
        IMuninExplorerClient client =
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: range));

        reopened.Services.AddSingleton(client);

        var restored = reopened.Render<VariableSearch>(
            b => b.Add(c => c.Filter, ExplorerUrlState.Parse(query).Filter));

        Assert.Equal(
            "2015-03-04",
            restored.FindAll(".munin-explorer-filters input[id^=munin-explorer-date-]")[0].GetAttribute("value"));
    }

    [Fact]
    public void Filter_WhenNoDatesAreSet_ThenTheDataperiodeSummaryCarriesNoCount()
    {
        // The other direction: a count of zero must not draw "(0)", which would report a filter
        // nobody has set.
        var range = new DateInterval
        {
            Min = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Max = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
        };
        var cut = RenderWith(new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: range)));

        Assert.Contains("Dataperiode", FacetHeadings(cut));
        Assert.DoesNotContain("Dataperiode (", string.Join("|", FacetHeadings(cut)), StringComparison.Ordinal);
    }

    [Fact]
    public void Filter_WhenTheApiReportsNoDateRange_ThenNoDataperiodeFacetIsDrawn()
    {
        // THE TRAP, second direction, and the one the third FacetGroup shape could most easily
        // break: a Body that is never null would draw an unbounded pair of fields over a selection
        // whose date span the API could not report.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith()));

        Assert.Empty(DateInputs(cut));
        Assert.DoesNotContain("Dataperiode", FacetHeadings(cut));
    }

    [Fact]
    public void Filter_WhenTheSelectedPeriodIsWidenedBeyondTheResults_ThenTheWiderPeriodIsApplied()
    {
        var range = new DateInterval { Min = new DateTimeOffset(1991, 1, 1, 0, 0, 0, TimeSpan.Zero) };
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: range));
        var cut = RenderWith(client, b => b.Add(c => c.Filter, new VariableFilter
        {
            DataFrom = new DateOnly(1991, 1, 1),
            DataTo = new DateOnly(2026, 10, 14)
        }));

        ChangeDate(cut, 0, "1940-01-01");

        Assert.Equal(new DateOnly(1940, 1, 1), client.SearchFilter!.DataFrom);
        Assert.Equal(new DateOnly(2026, 10, 14), client.SearchFilter.DataTo);
        Assert.Contains("dataFrom=1940-01-01", client.SearchFilter.ToQueryString(), StringComparison.Ordinal);
        Assert.Null(DateInputs(cut)[0].GetAttribute("aria-invalid"));
    }

    [Fact]
    public void Filter_WhenTheFromDateIsSet_ThenItReachesTheFilterAndTheApi()
    {
        var range = new DateInterval
        {
            Min = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Max = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
        };
        VariableFilter? reported = null;
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: range));
        var cut = RenderWith(client, b => b.Add(c => c.FilterChanged, f => reported = f));

        ChangeDate(cut, 0, "2015-03-04");

        Assert.Equal(new DateOnly(2015, 3, 4), reported!.DataFrom);
        Assert.Equal(new DateOnly(2015, 3, 4), client.SearchFilter!.DataFrom);
    }

    [Theory]
    [InlineData("0002-01-01")]
    [InlineData("2010-06-01")]
    public void Filter_WhenATypedDateFallsOutsideTheFieldsOwnBounds_ThenItIsNotApplied(string typed)
    {
        // Any four digits make a year, so 0002-01-01 parses. Applied, it empties the list and
        // reaches the host's URL. The to-field's lower bound is the from-date. (Fhi.Metadata-uidue)
        var range = new DateInterval
        {
            Min = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Max = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
        };
        VariableFilter? reported = null;
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: range)),
            b => b
                .Add(c => c.Filter, new VariableFilter { DataFrom = new DateOnly(2015, 1, 1) })
                .Add(c => c.FilterChanged, f => reported = f));

        ChangeDate(cut, 1, typed);

        Assert.Null(reported);
    }

    [Fact]
    public void Filter_WhenADateFilterEmptiesTheResults_ThenTheFacetStaysSoItCanBeUndone()
    {
        // THE TRAP. A date filter matching nothing is exactly when the API stops reporting a
        // range, and the facet was dropped on that — taking away the only control that could undo
        // it and leaving the address bar as the way out. (Fhi.Metadata-yxhv1)
        var cut = RenderWith(
            new FilteringClient(OnePage(), FacetsWith()),
            b => b.Add(c => c.Filter, new VariableFilter { DataTo = new DateOnly(2017, 1, 1) }));

        // The inputs themselves, not the heading: a heading passes over an empty accordion.
        var inputs = DateInputs(cut);

        Assert.Equal(2, inputs.Count);
        Assert.Equal("2017-01-01", inputs[1].GetAttribute("value"));
        Assert.Contains("Dataperiode (1)", FacetHeadings(cut));
    }

    private static DateInterval DateRange2010To2025 => new()
    {
        Min = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
        Max = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
    };

    [Fact]
    public void DateField_WhenNorwegianReaderChoosesADay_ThenItIsAppliedAndWrittenBackAsIso()
    {
        // The browser displays its own locale but always exchanges ISO values with the component.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var cut = RenderWith(client);

        Assert.All(DateInputs(cut), input => Assert.Equal("date", input.GetAttribute("type")));

        ChangeDate(cut, 0, "2020-03-05");

        Assert.Equal(new DateOnly(2020, 3, 5), client.SearchFilter!.DataFrom);
        Assert.Equal("2020-03-05", DateInputs(cut)[0].GetAttribute("value"));
    }

    [Fact]
    public void DateField_WhenEnglishReaderTypesAnIsoDay_ThenItIsAppliedAndWrittenBackAsIso()
    {
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var cut = RenderWith(client, b => b.Add(c => c.Language, "en"));

        ChangeDate(cut, 0, "2020-03-05");

        Assert.Equal(new DateOnly(2020, 3, 5), client.SearchFilter!.DataFrom);
        Assert.Equal("2020-03-05", DateInputs(cut)[0].GetAttribute("value"));
    }

    [Theory]
    [InlineData("no", "2020-03-05")]
    [InlineData("en", "2020-03-05")]
    public void DateField_WhenADateIsRestored_ThenTheNativeValueIsIsoInEitherLanguage(string language, string shown)
    {
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025)),
            b => b
                .Add(c => c.Language, language)
                .Add(c => c.Filter, new VariableFilter { DataFrom = new DateOnly(2020, 3, 5) }));

        Assert.Equal(shown, DateInputs(cut)[0].GetAttribute("value"));
    }

    [Theory]
    [InlineData("31.02.2020")]
    [InlineData("2020")]
    [InlineData("abc")]
    public void DateField_WhenTheChangePayloadIsNotADay_ThenNothingIsSearchedAndTheFieldSaysWhy(string typed)
    {
        // Malformed event payloads are a defensive check; state-assertions.mjs covers native badInput.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var cut = RenderWith(client);
        var searches = client.SearchCalls;

        ChangeDate(cut, 0, typed);

        var field = DateInputs(cut)[0];

        Assert.Equal(searches, client.SearchCalls);
        Assert.Equal("true", field.GetAttribute("aria-invalid"));
        Assert.Equal(typed, field.GetAttribute("value"));

        var describedBy = field.GetAttribute("aria-describedby")!.Split(' ');
        var sentence = describedBy.Select(id => cut.Find($"#{id}").TextContent).Last();

        Assert.Contains("Velg en gyldig dato", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("dd.mm.åååå", sentence, StringComparison.Ordinal);
        Assert.Equal("Velg en gyldig dato.", sentence);

        // And corrected, it is applied and stops claiming to be wrong.
        ChangeDate(cut, 0, "05.03.2020");

        Assert.Null(DateInputs(cut)[0].GetAttribute("aria-invalid"));
        Assert.Equal(new DateOnly(2020, 3, 5), client.SearchFilter!.DataFrom);
        Assert.Equal("", DateError(cut, 0).TextContent);
    }

    [Fact]
    public void DateField_WhenARefusalIsDrawn_ThenItIsAnAlertThatWasAlreadyThere()
    {
        // Change fires as focus leaves, so the reader is on the next control when the sentence
        // arrives; an alert inserted and filled in one update is announced unreliably (WCAG 4.1.3).
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025)));
        var region = DateError(cut, 0);

        Assert.Equal("alert", region.GetAttribute("role"));
        Assert.Equal("assertive", region.GetAttribute("aria-live"));
        Assert.Equal("", region.TextContent);
        Assert.Null(DateInputs(cut)[0].GetAttribute("aria-describedby"));

        ChangeDate(cut, 0, "abc");

        var refusal = DateError(cut, 0).QuerySelector("p")!;

        Assert.Equal(["infobox", "infobox--bg-yellow"], refusal.ClassList);
        Assert.Contains(region.Id, DateInputs(cut)[0].GetAttribute("aria-describedby")!.Split(' '));
    }

    [Fact]
    public void DateField_WhenAnAppliedDateIsEmptied_ThenTheBoundIsRemoved()
    {
        StubDateInput(new("", false));
        // Emptying the field is how a reader drops a bound without going to its chip.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var cut = RenderWith(client);

        ChangeDate(cut, 0, "05.03.2020");
        ChangeDate(cut, 0, "");

        Assert.Null(client.SearchFilter!.DataFrom);
        Assert.Equal("", DateInputs(cut)[0].GetAttribute("value"));
    }

    [Fact]
    public void DateField_WhenARefusedEntryIsEmptied_ThenTheRefusalClears()
    {
        StubDateInput(new("", false));
        // No bound was ever applied, so set(null) changes no filter and ApplyFilterAsync returns
        // early; the refusal has to go before it is asked.
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025)));

        ChangeDate(cut, 0, "abc");
        ChangeDate(cut, 0, "  ");

        Assert.Null(DateInputs(cut)[0].GetAttribute("aria-invalid"));
        Assert.Equal("", DateInputs(cut)[0].GetAttribute("value"));
        Assert.Equal("", DateError(cut, 0).TextContent);
    }

    [Fact]
    public void DateField_WhenAnotherFilterIsAppliedOverARefusal_ThenTheRefusedFieldShowsWhatIsApplied()
    {
        // The refused text would otherwise stand in the field beside results it does not narrow.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var cut = RenderWith(client);

        ChangeDate(cut, 0, "abc");
        ChangeDate(cut, 1, "31.12.2020");

        Assert.Equal(new DateOnly(2020, 12, 31), client.SearchFilter!.DataTo);
        Assert.Null(DateInputs(cut)[0].GetAttribute("aria-invalid"));
        Assert.Equal("", DateInputs(cut)[0].GetAttribute("value"));
        Assert.Equal("", DateError(cut, 0).TextContent);
    }

    [Theory]
    [InlineData("no", "Velg en gyldig dato fra og med 01.01.2015.")]
    [InlineData("en", "Choose a valid date on or after 2015-01-01.")]
    public void DateField_WhenAnEntryIsRefused_ThenTheSentenceWritesTheBoundsInTheReadersFormat(
        string language, string sentence)
    {
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025)),
            b => b.Add(c => c.Language, language)
                  .Add(c => c.Filter, new VariableFilter { DataFrom = new DateOnly(2015, 1, 1) }));

        ChangeDate(cut, 1, "abc");

        Assert.Equal(sentence, DateError(cut, 1).TextContent);
    }

    [Theory]
    [InlineData("no", "Velg en gyldig dato til og med 01.06.2025.")]
    [InlineData("en", "Choose a valid date on or before 2025-06-01.")]
    public void DateField_WhenToIsSet_ThenTheFromErrorNamesTheSelectedUpperBound(
        string language, string sentence)
    {
        var range = new DateInterval { Max = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero) };
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: range)),
            b => b.Add(c => c.Language, language)
                  .Add(c => c.Filter, new VariableFilter { DataTo = new DateOnly(2025, 6, 1) }));

        ChangeDate(cut, 0, "abc");

        Assert.Equal(sentence, DateError(cut, 0).TextContent);
    }

    [Theory]
    [InlineData("no", "Velg en gyldig dato.")]
    [InlineData("en", "Choose a valid date.")]
    public void DateField_WhenTheRangeHasNoEndsAtAll_ThenTheSentenceAsksForAValidDate(
        string language, string sentence)
    {
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: new DateInterval())),
            b => b
                .Add(c => c.Language, language)
                .Add(c => c.Filter, new VariableFilter { DataFrom = new DateOnly(2020, 3, 5) }));

        ChangeDate(cut, 0, "abc");

        Assert.Equal(sentence, DateError(cut, 0).TextContent);
    }

    [Fact]
    public void DateField_WhenARefusedEntryIsCorrectedToTheDateAlreadyApplied_ThenTheRefusalClears()
    {
        // The filter does not change, so ApplyFilterAsync returns early; the refusal has to be
        // cleared before it is asked, or the field keeps saying the valid day is wrong.
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025)),
            b => b.Add(c => c.Filter, new VariableFilter { DataFrom = new DateOnly(2015, 1, 1) }));

        ChangeDate(cut, 0, "abc");
        ChangeDate(cut, 0, "1.1.2015");

        Assert.Null(DateInputs(cut)[0].GetAttribute("aria-invalid"));
        Assert.Equal("2015-01-01", DateInputs(cut)[0].GetAttribute("value"));
    }

    [Theory]
    [InlineData("no", "Fra og med", "Til og med")]
    [InlineData("en", "From", "To")]
    public void DateField_Always_ThenNativeInputsHaveLabelsWithoutCatalogueBoundsOrAFormatHint(
        string language, string fromLabel, string toLabel)
    {
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025)),
            b => b.Add(c => c.Language, language));

        for (var i = 0; i < 2; i++)
        {
            var field = DateInputs(cut)[i];

            Assert.Equal("date", field.GetAttribute("type"));
            Assert.Null(field.GetAttribute("min"));
            Assert.Null(field.GetAttribute("max"));
            Assert.Null(field.GetAttribute("placeholder"));
            Assert.Null(field.GetAttribute("aria-describedby"));
            Assert.Empty(cut.FindAll($"#{field.Id}-hint"));
            Assert.Equal(i == 0 ? fromLabel : toLabel, AccessibleName.Of(field));
            Assert.Contains("form-element__label", cut.Find($"label[for='{field.Id}']").ClassList);
        }
    }

    [Theory]
    [InlineData(0, "2027-01-01")]
    [InlineData(1, "1939-12-31")]
    public void DateField_WhenAnEditReversesTheInterval_ThenTheAppliedFilterIsUnchanged(int field, string typed)
    {
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var filter = new VariableFilter { DataFrom = new DateOnly(1940, 1, 1), DataTo = new DateOnly(2026, 10, 14) };
        var cut = RenderWith(client, b => b.Add(c => c.Filter, filter));
        var searches = client.SearchCalls;

        ChangeDate(cut, field, typed);

        Assert.Equal(searches, client.SearchCalls);
        Assert.Equal(filter, client.SearchFilter);
        Assert.Equal("true", DateInputs(cut)[field].GetAttribute("aria-invalid"));
        Assert.NotEmpty(DateError(cut, field).TextContent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void DateField_WhenBothEndsAreTheSameDay_ThenTheIntervalIsApplied(int field)
    {
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var day = new DateOnly(1940, 1, 1);
        var filter = field == 0 ? new VariableFilter { DataTo = day } : new VariableFilter { DataFrom = day };
        var cut = RenderWith(client, b => b.Add(c => c.Filter, filter));

        ChangeDate(cut, field, "1940-01-01");

        Assert.Equal(day, client.SearchFilter!.DataFrom);
        Assert.Equal(day, client.SearchFilter.DataTo);
        Assert.Null(DateInputs(cut)[field].GetAttribute("aria-invalid"));
    }

    [Fact]
    public void DateField_WhenBothEndsAreCleared_ThenTheFilterAndNativeConstraintsAreRemoved()
    {
        StubDateInput(new("", false));
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var cut = RenderWith(client, b => b.Add(c => c.Filter, new VariableFilter
        {
            DataFrom = new DateOnly(1940, 1, 1),
            DataTo = new DateOnly(2026, 10, 14)
        }));

        ChangeDate(cut, 0, "");
        Assert.Null(DateInputs(cut)[1].GetAttribute("min"));
        ChangeDate(cut, 1, "");

        Assert.Null(client.SearchFilter!.DataFrom);
        Assert.Null(client.SearchFilter.DataTo);
        Assert.All(DateInputs(cut), input =>
        {
            Assert.Equal("", input.GetAttribute("value"));
            Assert.Null(input.GetAttribute("min"));
            Assert.Null(input.GetAttribute("max"));
        });
    }

    [Fact]
    public void DateField_WhenAYearIsTypedDigitByDigit_ThenOnlyTheCompletedDateIsSearchedOnBlur()
    {
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var cut = RenderWith(client);
        var searches = client.SearchCalls;

        foreach (var year in new[] { "0001", "0019", "0194", "1940" })
        {
            DateInputs(cut)[0].Change($"{year}-01-02");
            Assert.Equal(searches, client.SearchCalls);
        }

        DateInputs(cut)[0].Blur();

        Assert.Equal(searches + 1, client.SearchCalls);
        Assert.Equal(new DateOnly(1940, 1, 2), client.SearchFilter!.DataFrom);
        Assert.Equal("1940-01-02", DateInputs(cut)[0].GetAttribute("value"));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void DateField_WhenTheBrowserReportsBadInput_ThenBlurPreservesTheAppliedFilter(int field, bool changed)
    {
        StubDateInput(new("", true));
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var filter = new VariableFilter { DataFrom = new DateOnly(1940, 1, 1), DataTo = new DateOnly(2026, 10, 14) };
        var cut = RenderWith(client, b => b.Add(c => c.Filter, filter));
        var searches = client.SearchCalls;

        if (changed)
        {
            DateInputs(cut)[field].Change("");
        }

        DateInputs(cut)[field].Blur();

        Assert.Equal(searches, client.SearchCalls);
        Assert.Equal(filter, client.SearchFilter);
        Assert.Equal("true", DateInputs(cut)[field].GetAttribute("aria-invalid"));
        Assert.NotEmpty(DateError(cut, field).TextContent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1950-01-01")]
    public void DateField_WhenTheBrowserCannotConfirmAnEmptyControl_ThenTheBoundIsPreserved(string? current)
    {
        if (current is not null)
        {
            StubDateInput(new(current, false));
        }

        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var filter = new VariableFilter { DataFrom = new DateOnly(1940, 1, 1) };
        var cut = RenderWith(client, b => b.Add(c => c.Filter, filter));
        var searches = client.SearchCalls;

        ChangeDate(cut, 0, "");

        Assert.Equal(searches, client.SearchCalls);
        Assert.Equal(filter, client.SearchFilter);
        Assert.Equal("true", DateInputs(cut)[0].GetAttribute("aria-invalid"));
    }

    [Fact]
    public void DateField_WhenAnIncompleteEntryIsClearedWithoutAChangeEvent_ThenTheBoundIsRemovedOnBlur()
    {
        var read = StubDateInput(new("", true));
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: DateRange2010To2025));
        var cut = RenderWith(client, b => b.Add(c => c.Filter, new VariableFilter { DataFrom = new DateOnly(1940, 1, 1) }));
        ChangeDate(cut, 0, "");
        read.SetResult(new("", false));

        DateInputs(cut)[0].Blur();

        Assert.Null(client.SearchFilter!.DataFrom);
        Assert.Null(DateInputs(cut)[0].GetAttribute("aria-invalid"));
        Assert.Empty(DateError(cut, 0).TextContent);
    }

    private JSRuntimeInvocationHandler<DateInputState> StubDateInput(DateInputState state)
    {
        var read = PlanExplorerModule()
            .Setup<DateInputState>("readDateInput", _ => true);
        read.SetResult(state);
        return read;
    }

    private static void ChangeDate(IRenderedComponent<VariableSearch> cut, int field, string typed)
    {
        DateInputs(cut)[field].Change(typed);
        DateInputs(cut)[field].Blur();
    }

    private static AngleSharp.Dom.IElement DateError(IRenderedComponent<VariableSearch> cut, int field) =>
        cut.Find($"#{DateInputs(cut)[field].Id}-error");

    [Fact]
    public void Filter_WhenATypedDateIsInsideTheBounds_ThenItIsApplied()
    {
        // The guard must reject only what the field already says is out of range.
        var range = new DateInterval
        {
            Min = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Max = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
        };
        VariableFilter? reported = null;
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(range: range)),
            b => b
                .Add(c => c.Filter, new VariableFilter { DataFrom = new DateOnly(2015, 1, 1) })
                .Add(c => c.FilterChanged, f => reported = f));

        ChangeDate(cut, 1, "2017-01-01");

        Assert.Equal(new DateOnly(2017, 1, 1), reported!.DataTo);
    }

    [Fact]
    public void Filter_WhenBothNewFiltersAreShared_ThenTheyComeBackSetAndShownInTheControls()
    {
        // Not here to find a parsing bug — VariableFilterTest already covers the round trip. It is
        // here to catch controls drawn but bound to local state instead of to _filter, which looks
        // correct on screen and is lost on every shared link.
        var range = new DateInterval
        {
            Min = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Max = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
        };
        var set = new VariableFilter
        {
            Categories = ["ehds-cat:population-health-surveys"],
            DataFrom = new DateOnly(2015, 3, 4),
            DataTo = new DateOnly(2020, 12, 31)
        };

        var parsed = VariableFilter.Parse(set.ToQueryString());

        Assert.Equal(set, parsed);

        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")),
                                FacetsWith(TwoCategories, range), vocabulary: CategoryWords()),
            b => b.Add(c => c.Filter, parsed));

        var inputs = DateInputs(cut);

        Assert.Equal("2015-03-04", inputs[0].GetAttribute("value"));
        Assert.Equal("2020-12-31", inputs[1].GetAttribute("value"));
        Assert.Equal("2020-12-31", inputs[0].GetAttribute("max"));
        Assert.Equal("2015-03-04", inputs[1].GetAttribute("min"));
        Assert.True(FacetChosen(cut, "Befolkningsundersøkelser"));
    }

    [Fact]
    public void Filter_WhenBothNewFacetsAreDrawn_ThenEveryClassNameTheyEmitIsStyled()
    {
        // The sample hosts style these names themselves, so opening one in a browser looks correct
        // whatever the name is. This guard is the only thing that sees an unstyled name on a
        // Stiler-only host such as helsedata.no.
        var range = new DateInterval
        {
            Min = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Max = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
        };
        var cut = RenderWith(new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            FacetsWith(TwoCategories, range), vocabulary: CategoryWords()));

        Assert.Equal(2, DateInputs(cut).Count);
        Assert.Equal([], HostClassNames.Orphans(HostClassNames.Of(cut.FindAll("[class]"))));
    }

    [Fact]
    public void Filter_WhenBothNewFacetsAreDrawn_ThenTheySitWhereTheOrderingCommentSaysTheyDo()
    {
        // Placement is a decision here, not an accident of where the list was appended to.
        var range = new DateInterval
        {
            Min = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Max = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero)
        };
        var facets = FacetsWith(TwoCategories, range) with
        {
            // Present only so the slot AFTER dataperiode exists to be measured against.
            HelsefagligKodeverk = [new() { ShortName = "ICD-10", FullName = "ICD-10", Count = 5 }]
        };
        var cut = RenderWith(new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")), facets, vocabulary: CategoryWords()));

        // The facet summaries alone: a kildetype group inside the kilde facet is a disclosure of
        // its own since Fhi.Metadata-l9l2n.67, and only a facet's summary wears the label span.
        var headings = cut.FindAll(".munin-explorer-filters details > summary > .form-element__label")
            .Select(label => label.TextContent).ToList();

        // Datakategori third: the two above it are in helsedata's own order and were not moved.
        Assert.Equal(2, headings.FindIndex(h => h.StartsWith("Datakategori", StringComparison.Ordinal)));

        // Dataperiode in Runa's slot — after Datatype, before Helsefaglig kodeverk.
        var period = headings.FindIndex(h => h.StartsWith("Dataperiode", StringComparison.Ordinal));

        Assert.True(period > headings.FindIndex(h => h.StartsWith("Datatype", StringComparison.Ordinal)));
        Assert.True(period < headings.FindIndex(h => h.StartsWith("Helsefaglig", StringComparison.Ordinal)));
    }

    [Fact]
    public void Render_WhenTheApiOffersFacets_ThenEachValueIsDrawnWithTheCountItWouldLeave()
    {
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        // The count is inside the button's own text rather than beside it, so it is part of the
        // accessible name — a number in a sibling element is read as a stray one or skipped.
        Assert.Equal("Dødsårsaksregisteret (30)", Facet(cut, "Dødsårsaksregisteret").TextContent);
        Assert.Equal("Sentralt helseregister (30)", Facet(cut, "Sentralt helseregister").TextContent);
    }

    [Fact]
    public void Render_WhenAKildeFacetHasNoKildetype_ThenTheHeadingOverItSaysSoRatherThanStandingBlank()
    {
        // The Datakilde group heads its kilder by kildetype, so a null is an unnamed line above a
        // register the reader is meant to recognise — and it is the grouping key as well as the
        // label, which is the shape that throws rather than renders badly. (Fhi.Metadata-l9l2n.61)
        var cut = RenderWith(new FilteringClient(OnePage(), new FilterOptions
        {
            KildeTyper = [new() { Value = "biobank", DisplayName = "Biobank", Count = 12 }],
            Kilder =
            [
                new() { Id = Tromso, Name = "Tromsøundersøkelsen", KildeType = "biobank", Count = 12 },
                new() { Id = Dodsarsak, Name = "Dødsårsaksregisteret", KildeType = null, Count = 30 }
            ],
            TotalCount = 42
        }));

        // A heading names a level and does not filter, so it is a span rather than a label — and a
        // branch of its own since Fhi.Metadata-l9l2n.67, which has to be opened before the kilde
        // under it is drawn at all.
        var unnamed = UnfoldedKildeTypeGroups(cut).Single(row => GroupHeadingWords(row) == "Ikke oppgitt");

        Assert.Equal(["Dødsårsaksregisteret (30)"],
                     unnamed.QuerySelectorAll("ul > li > label").Select(label => label.TextContent));

        // The missing kildetype costs the kilde its heading's name, not its place in the panel.
        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.True(FacetChosen(cut, "Dødsårsaksregisteret"));
    }

    [Fact]
    public void Render_WhenAKildetypeArrivesWithAnUnresolvedDisplayName_ThenTheButtonSaysItInProse()
    {
        // The fixture keeps the unresolved name on purpose: resolved prose there would read the
        // same whether the lookup by value worked or the fallback simply echoed it. Asserted
        // rather than assumed, so refreshing Facets() goes red instead of vacuous. (Fhi.Metadata-iv9xp)
        Assert.Equal("SentraltHelseregister",
                     Facets().KildeTyper.Single(type => type.Value == "sentraltHelseregister").DisplayName);

        var cut = RenderWith(new FilteringClient(OnePage()));

        Assert.NotNull(Facet(cut, "Sentralt helseregister"));
        Assert.DoesNotContain("SentraltHelseregister", cut.Find(".munin-explorer-filters").TextContent);
    }

    [Fact]
    public void Render_WhenAKildetypeIsOutsideTheShippedTable_ThenTheFacetAndTheHeadingUnderItBothSayTheApisWords()
    {
        // A member Munin adds to the enum reaches no table here, and the heading used to fall back
        // to the raw token while the facet a line above it read the API's prose — "Ny kildetype"
        // over "nyKildetype", in one panel. (Fhi.Metadata-1b0ag)
        var cut = RenderWith(new FilteringClient(OnePage(), new FilterOptions
        {
            KildeTyper =
            [
                new() { Value = "nyKildetype", DisplayName = "Ny kildetype", Count = 4 },
                new() { Value = "biobank", DisplayName = "Biobank", Count = 12 }
            ],
            Kilder =
            [
                new() { Id = Dodsarsak, Name = "Dødsårsaksregisteret", KildeType = "nyKildetype", Count = 4 },
                new() { Id = Tromso, Name = "Tromsøundersøkelsen", KildeType = "biobank", Count = 12 }
            ],
            TotalCount = 16
        }));

        Assert.Equal("Ny kildetype (4)", Facet(cut, "Ny kildetype").TextContent);

        // Picked by the kilde inside it rather than by position: the headings follow the order
        // KildeTyper arrived in, and this test is about their words rather than that order.
        var group = UnfoldedKildeTypeGroups(cut)
            .Single(g => g.TextContent.Contains("Dødsårsaksregisteret", StringComparison.Ordinal));

        Assert.Equal("Ny kildetype", GroupHeadingWords(group));
        Assert.DoesNotContain("nyKildetype", FilterPanel(cut).TextContent, StringComparison.Ordinal);
    }

    /// <summary>Facets whose kildetype words are the API's rather than the shipped table's.</summary>
    /// <remarks>
    /// <c>sentraltHelseregister</c> is in <c>Texts.KildeTypeNames</c>, which is the point: a value
    /// the table also knows is the one case where reading the table looks right and is stale.
    /// </remarks>
    private static FilterOptions RewordedKildetyper(string reworded) => new()
    {
        KildeTyper =
        [
            new() { Value = "sentraltHelseregister", DisplayName = reworded, Count = 30 },
            new() { Value = "biobank", DisplayName = "Biobank", Count = 12 }
        ],
        Kilder =
        [
            new() { Id = Dodsarsak, Name = "Dødsårsaksregisteret", KildeType = "sentraltHelseregister", Count = 30 },
            new() { Id = Tromso, Name = "Tromsøundersøkelsen", KildeType = "biobank", Count = 12 }
        ],
        TotalCount = 42
    };

    [Fact]
    public void Render_WhenTheApiHasRewordedAKildetype_ThenTheFacetAndTheHeadingUnderItBothFollowIt()
    {
        // The kildetype vocabulary is editable master data on Munin's side, so an edit there has to
        // reach the page — and has to reach both sites, or one panel names one kildetype two ways.
        // (Fhi.Metadata-3n6e1)
        var cut = RenderWith(new FilteringClient(OnePage(), RewordedKildetyper("Sentralt helseregister (nytt)")));

        var heading = GroupHeadingWords(UnfoldedKildeTypeGroups(cut)
            .Single(g => g.TextContent.Contains("Dødsårsaksregisteret", StringComparison.Ordinal)));

        Assert.Equal("Sentralt helseregister (nytt) (30)", Facet(cut, "Sentralt helseregister (nytt)").TextContent);
        Assert.Equal("Sentralt helseregister (nytt)", heading);

        // The table's own word for that value, which is what a table-first read of either site
        // would have drawn — so the assertions above cannot pass on the stale word by accident.
        Assert.DoesNotContain("Sentralt helseregister (30)", FilterPanel(cut).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_WhenAKildetypeArrivesWithNoDisplayNameAtAll_ThenBothSitesFallBackToTheShippedTable()
    {
        // An API predating displayName sends nothing at all, which is the shape the test above
        // does not cover — that one is the enum name echoed back. Both reach the shipped table, in
        // the reader's own language, which is why deleting it is a different bead. (Fhi.Metadata-3n6e1)
        var cut = RenderWith(new FilteringClient(OnePage(), RewordedKildetyper("")));

        var heading = GroupHeadingWords(UnfoldedKildeTypeGroups(cut)
            .Single(g => g.TextContent.Contains("Dødsårsaksregisteret", StringComparison.Ordinal)));

        Assert.Equal("Sentralt helseregister (30)", Facet(cut, "Sentralt helseregister").TextContent);
        Assert.Equal("Sentralt helseregister", heading);
    }

    [Fact]
    public void Render_WhenNothingHasAWordForAKildetype_ThenTheFacetAndItsHeadingBothSayTheToken()
    {
        // A kildetype Munin adds before either the master data or the shipped table names it. The
        // token is poor prose and it is still what the reader is filtering by, so both sites say it
        // rather than either falling back to "Ikke oppgitt". (Fhi.Metadata-3n6e1)
        var cut = RenderWith(new FilteringClient(OnePage(), new FilterOptions
        {
            KildeTyper =
            [
                new() { Value = "nyKildetype", Count = 4 },
                new() { Value = "biobank", DisplayName = "Biobank", Count = 12 }
            ],
            Kilder =
            [
                new() { Id = Dodsarsak, Name = "Dødsårsaksregisteret", KildeType = "nyKildetype", Count = 4 },
                new() { Id = Tromso, Name = "Tromsøundersøkelsen", KildeType = "biobank", Count = 12 }
            ],
            TotalCount = 16
        }));

        var heading = GroupHeadingWords(UnfoldedKildeTypeGroups(cut)
            .Single(g => g.TextContent.Contains("Dødsårsaksregisteret", StringComparison.Ordinal)));

        Assert.Equal("nyKildetype (4)", Facet(cut, "nyKildetype").TextContent);
        Assert.Equal("nyKildetype", heading);
    }

    [Fact]
    public void Render_WhenTheApiEchoesTheEnumNameAsItsDisplayName_ThenBothSitesReadTheShippedTable()
    {
        // An API predating Fhi.Metadata-0mjhi answers displayName with the value again, bar its
        // casing. That is not a word anyone chose, so it is the one displayName the shipped table
        // is allowed to beat — and dropping the case-insensitive test here goes unnoticed without it.
        var cut = RenderWith(new FilteringClient(OnePage(), RewordedKildetyper("SentraltHelseregister")));

        var heading = GroupHeadingWords(UnfoldedKildeTypeGroups(cut)
            .Single(g => g.TextContent.Contains("Dødsårsaksregisteret", StringComparison.Ordinal)));

        Assert.Equal("Sentralt helseregister (30)", Facet(cut, "Sentralt helseregister").TextContent);
        Assert.Equal("Sentralt helseregister", heading);
        Assert.DoesNotContain("SentraltHelseregister", FilterPanel(cut).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_WhenAKildeCarriesNoKildetypeAtAll_ThenItsHeadingSaysSoRatherThanShowingAnEmptyWord()
    {
        // The one case that is NOT the token: there is no token. The heading groups those kilder
        // under the empty key, and "Ikke oppgitt" is the whole of what can honestly be said over
        // them — which is what Texts.KildeTypeNameFromApi's remarks carve out. (Fhi.Metadata-3n6e1)
        var cut = RenderWith(new FilteringClient(OnePage(), new FilterOptions
        {
            KildeTyper = [new() { Value = "biobank", DisplayName = "Biobank", Count = 12 }],
            Kilder =
            [
                new() { Id = Dodsarsak, Name = "Dødsårsaksregisteret", Count = 4 },
                new() { Id = Tromso, Name = "Tromsøundersøkelsen", KildeType = "biobank", Count = 12 }
            ],
            TotalCount = 16
        }));

        var heading = GroupHeadingWords(UnfoldedKildeTypeGroups(cut)
            .Single(g => g.TextContent.Contains("Dødsårsaksregisteret", StringComparison.Ordinal)));

        Assert.Equal("Ikke oppgitt", heading);
    }

    [Theory]
    [InlineData("no", "nb", "Sentralt helseregister, som master data sier det")]
    [InlineData("en", "en", "Central health registry, as the master data has it")]
    public void Render_WhenTheApiAnswersInTheRequestLanguage_ThenTheFacetSaysWhatItAnswered(
        string language, string asked, string expected)
    {
        // THE TRAP: a language-sensitive value read out of a hardcoded table renders and loses the
        // request language with it. Neither word below is in Texts.KildeTypeNames in either
        // language, so a table-first read goes red instead of reading plausibly, and the two arms
        // differ — which is the part that says the label moved with the call. (Fhi.Metadata-3n6e1)
        var client = new LanguageFacetClient(OnePage());

        var cut = RenderWith(client, b => b.Add(c => c.Language, language));

        Assert.Equal(asked, client.FacetLanguage);
        Assert.Equal($"{expected} (30)", Facet(cut, expected).TextContent);
    }

    /// <summary>Answers the kildetype facet the way the API does: resolved, in the language asked for.</summary>
    /// <remarks>
    /// Checked against runa on 2026-09-10, <c>sentraltHelseregister</c> comes back as "Sentralt
    /// helseregister" under <c>nb</c> and "Central health registry" under <c>en</c>. The clause on
    /// the end of each is the test's own, so no shipped table can produce either word.
    /// </remarks>
    private sealed class LanguageFacetClient(Page<VariableSummary> answer) : EmptyMuninExplorerClient
    {
        public string? FacetLanguage { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(answer);

        public override Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default)
        {
            FacetLanguage = language;

            var resolved = language == ReaderLanguage.English
                ? "Central health registry, as the master data has it"
                : "Sentralt helseregister, som master data sier det";

            return Task.FromResult(new FilterOptions
            {
                KildeTyper = [new() { Value = "sentraltHelseregister", DisplayName = resolved, Count = 30 }],
                TotalCount = 30
            });
        }
    }

    [Fact]
    public void Render_WhenADatatypeFacetCarriesTheApisName_ThenTheButtonSaysIt()
    {
        // The facet's displayName is the whole of the button's word: the API resolves it from
        // the DataType vocabulary in the reader's language. (Fhi.Metadata-0mohg)
        var cut = RenderWith(new FilteringClient(OnePage()));

        Assert.Equal("Tekst (9)", Facet(cut, "Tekst").TextContent);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("String")]
    [InlineData("tekst")]
    public void Render_WhenTheApiNamesADatatype_ThenTheRowSaysItTheWayTheFacetDoes(string stored)
    {
        // A stored legacy spelling has to be resolved to its code before the facets are searched,
        // or the row falls back to a bare value beside a facet that names it. (Fhi.Metadata-l9l2n.49)
        var row = Variable("1. Tale", "V_ALS.F1.ALSFRSR1TALE") with { DataType = stored };

        var cut = RenderWith(new FilteringClient(OnePage(row)));

        Assert.Equal("Tekst", CellText(cut, "dataType"));
        Assert.Equal("Tekst (9)", Facet(cut, "Tekst").TextContent);
    }

    [Fact]
    public void Render_WhenADatatypeFacetIsNamedAsTheSpecificationTerm_ThenTheButtonIsNotRewritten()
    {
        // The package used to rewrite "String" into its own "Tekst". The API owns the word now, so
        // whatever it sends is what shows. (Fhi.Metadata-0mohg)
        var facets = Facets() with
        {
            DataTypes = [new() { Value = "1", DisplayName = "String", Count = 9 }]
        };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        Assert.Equal("String (9)", Facet(cut, "String").TextContent);
    }

    [Fact]
    public void Render_WhenADatatypeFacetIsNamedSomethingNew_ThenItSaysIt()
    {
        // A datatype added on the API's side reaches the button unaltered. (Fhi.Metadata-l9l2n.49)
        var facets = Facets() with
        {
            DataTypes = [new() { Value = "11", DisplayName = "Kvasistreng", Count = 2 }]
        };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        Assert.Equal("Kvasistreng (2)", Facet(cut, "Kvasistreng").TextContent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Render_WhenADatatypeFacetArrivesWithABlankName_ThenTheButtonAndTheRowSayTheCode(string? name)
    {
        // The IsNullOrWhiteSpace guard is the only thing between a facet named "" and a button with
        // an empty accessible name. The row falls back to the same code, so the two never disagree.
        // (Fhi.Metadata-l9l2n.49)
        var facets = Facets() with
        {
            DataTypes = [new() { Value = "1", DisplayName = name, Count = 9 }]
        };
        var row = Variable("1. Tale", "V_ALS.F1.ALSFRSR1TALE") with { DataType = "1" };

        var cut = RenderWith(new FilteringClient(OnePage(row), facets));

        Assert.Equal("1", CellText(cut, "dataType"));
        Assert.Equal("1 (9)", Facet(cut, "1").TextContent);
        Assert.DoesNotContain(FacetControls(cut),
                              c => c.TextContent.TrimStart().StartsWith('('));
    }

    [Fact]
    public void Render_WhenANamelessDatatypeFacetCarriesALegacySpelling_ThenTheButtonSaysTheCode()
    {
        // The same canonical-code fallback as the rows, so a legacy value cannot put "String" on a
        // button beside a row reading "1". (Fhi.Metadata-0mohg)
        var facets = Facets() with { DataTypes = [new() { Value = "String", DisplayName = null, Count = 9 }] };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        Assert.Equal("1 (9)", Facet(cut, "1").TextContent);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("String")]
    [InlineData("tekst")]
    public void Render_WhenTheApiRenamesACode_ThenTheRowStillSaysWhatTheFacetDoes(
        string stored)
    {
        // The row and the facet agree whatever the API calls a code, including the day somebody
        // edits the name in the master data. (Fhi.Metadata-l9l2n.49)
        var facets = Facets() with
        {
            DataTypes = [new() { Value = "1", DisplayName = "Tekststreng", Count = 9 }]
        };
        var row = Variable("1. Tale", "V_ALS.F1.ALSFRSR1TALE") with { DataType = stored };

        var cut = RenderWith(new FilteringClient(OnePage(row), facets));

        Assert.Equal("Tekststreng", CellText(cut, "dataType"));
        Assert.Equal("Tekststreng (9)", Facet(cut, "Tekststreng").TextContent);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("String")]
    [InlineData("tekst")]
    public void Render_WhenADatatypeIsShownOnEverySurface_ThenAllThreeSayTheSameWord(string stored)
    {
        // The row resolves through the facets, the facet through its own displayName, and the panel
        // through the DataType vocabulary's options. Three sources, one vocabulary, so one word.
        // (Fhi.Metadata-l9l2n.49, Fhi.Metadata-0mohg)
        var row = Variable("1. Tale", "V_ALS.F1.ALSFRSR1TALE") with { DataType = stored };

        var cut = RenderWith(new FilteringClient(OnePage(row)));
        var panel = Render<VariableView>(b => b.Add(c => c.Variable, WholeVariable(stored)));

        var word = CellText(cut, "dataType");

        Assert.Equal("Tekst", word);
        Assert.Equal($"{word} (9)", Facet(cut, word).TextContent);
        Assert.Equal(word, PanelDataType(panel));
    }

    /// <summary>The same variable as a whole, which is what the detail view is handed.</summary>
    private static VariableDetail WholeVariable(string dataType) => new()
    {
        Id = Guid.NewGuid(),
        Code = "V_ALS.F1.ALSFRSR1TALE",
        PreferredTerm = "1. Tale",
        KildeName = "Als registeret",
        DataType = dataType,
        PropertyMetadata =
        [
            new PropertyMetadataEntry
            {
                Key = "DataType",
                Type = "SingleSelect",
                OptionsJson = """[{"value":"1","label":"String","labelEn":"String","displayLabel":"Tekst","displayLabelEn":"Text"}]"""
            }
        ],
    };

    /// <summary>The word under the panel's Datatype heading, which is a sibling rather than a
    /// child of it — a block is a flat run of a heading and what follows it.</summary>
    private static string PanelDataType(IRenderedComponent<VariableView> cut) =>
        cut.Find($"#{DetailSectionIds.DataType} .headline-s").NextElementSibling!.TextContent;

    [Fact]
    public void Render_WhenTheApiNamesADatatypeWeHaveNoAliasFor_ThenTheRowAndTheFacetShowIt()
    {
        // The facet is asserted beside the row because it was the surface still keyed by the code,
        // drawing "11" against the row's "Kvasistreng" until l9l2n.49. (Fhi.Metadata-l9l2n.49)
        var facets = Facets() with
        {
            DataTypes = [new() { Value = "11", DisplayName = "Kvasistreng", Count = 2 }]
        };
        var row = Variable("1. Tale", "V_ALS.F1.ALSFRSR1TALE") with { DataType = "11" };

        var cut = RenderWith(new FilteringClient(OnePage(row), facets));

        Assert.Equal("Kvasistreng", CellText(cut, "dataType"));
        Assert.Equal("Kvasistreng (2)", Facet(cut, "Kvasistreng").TextContent);
    }

    [Theory]
    [InlineData("String", "1")]
    [InlineData("tekst", "1")]
    [InlineData("2", "2")]
    [InlineData("11", "11")]
    public void Render_WhenTheFacetsCannotBeFetched_ThenTheRowsShowTheCanonicalCode(
        string stored, string expected)
    {
        // A first-load facets failure leaves _facets null while the rows render anyway. The package
        // has no names of its own any more, so the row shows the code: a legacy spelling as the
        // code it means, an unknown code as itself. (Fhi.Metadata-0mohg)
        var row = Variable("1. Tale", "V_ALS.F1.ALSFRSR1TALE") with { DataType = stored };
        var client = new FilteringClient(OnePage(row)) { FailFacets = true };

        var cut = RenderWith(client);

        Assert.Equal(expected, CellText(cut, "dataType"));
    }

    [Fact]
    public void Render_WhenNoFacetMatchesTheRowsDatatype_ThenTheRowShowsItsCode()
    {
        // Facets that landed but name only the codes the current search matched. A row outside
        // that set has no name the reader's language can vouch for. (Fhi.Metadata-0mohg)
        var row = Variable("1. Tale", "V_ALS.F1.ALSFRSR1TALE") with { DataType = "2" };

        var cut = RenderWith(new FilteringClient(OnePage(row)));

        Assert.Equal("2", CellText(cut, "dataType"));
    }

    [Fact]
    public void Render_WhenAKildeHasDelkilder_ThenTheyAreNestedUnderIt()
    {
        // The whole tree comes out of the facet payload — DelkildeFacet carries both its kilde and
        // its parent delkilde precisely so no second request is needed to draw it.
        var cut = RenderWith(new FilteringClient(OnePage()));

        var kilde = Facet(cut, "Tromsøundersøkelsen").ParentElement!;
        var delkilde = Facet(cut, "Tromsø 4").ParentElement!;
        var nested = Facet(cut, "Første besøk").ParentElement!;

        Assert.Contains(delkilde, kilde.QuerySelectorAll("li"));
        Assert.Contains(nested, delkilde.QuerySelectorAll("li"));
    }

    private static readonly Guid Tromso1 = new("dddddddd-0000-0000-0000-000000000001");
    private static readonly Guid Tromso4Round = new("dddddddd-0000-0000-0000-000000000002");
    private static readonly Guid Tromso4VisitRound = new("dddddddd-0000-0000-0000-000000000003");

    /// <summary>The same facets, plus a datasamling at each of the three depths one can sit at.</summary>
    private static FilterOptions FacetsWithDatasamlinger() => Facets() with
    {
        Datasamlinger =
        [
            new() { Id = Tromso1, Name = "Tromsø 1", KildeId = Tromso, Count = 5 },
            new() { Id = Tromso4Round, Name = "Fjerde runde", KildeId = Tromso, DelkildeId = Tromso4, Count = 4 },
            new()
            {
                Id = Tromso4VisitRound, Name = "Andre runde", KildeId = Tromso,
                DelkildeId = Tromso4Visit, Count = 2
            }
        ]
    };

    [Fact]
    public void Render_WhenAKildeHasDatasamlinger_ThenEachHangsUnderTheLevelThatOwnsIt()
    {
        // 41 of the 44 kilder have no delkilde at all, so a tree stopping at delkilde skips the
        // only level most sources have. DatasamlingFacet names both parents, so no second request
        // is needed to place one. (Fhi.Metadata-mgp03)
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithDatasamlinger()));

        var kilde = Facet(cut, "Tromsøundersøkelsen").ParentElement!;
        var delkilde = Facet(cut, "Tromsø 4").ParentElement!;
        var nested = Facet(cut, "Første besøk").ParentElement!;

        Assert.Contains(Facet(cut, "Tromsø 1").ParentElement!, kilde.QuerySelectorAll("li"));
        Assert.Contains(Facet(cut, "Fjerde runde").ParentElement!, delkilde.QuerySelectorAll("li"));
        Assert.Contains(Facet(cut, "Andre runde").ParentElement!, nested.QuerySelectorAll("li"));
    }

    [Fact]
    public void Render_WhenADatasamlingsDelkildeIsNotInTheFacets_ThenItHangsUnderItsKilde()
    {
        // The facets are cross-filtered, so a parent with no matches of its own is genuinely absent
        // from a payload its children are in. Dropping the child would be a filter the reader can
        // neither see nor clear — the rule Tree already applies to an orphaned delkilde.
        var facets = Facets() with
        {
            Delkilder = [],
            Datasamlinger =
            [
                new() { Id = Tromso4Round, Name = "Fjerde runde", KildeId = Tromso, DelkildeId = Tromso4, Count = 4 }
            ]
        };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        Assert.Contains(Facet(cut, "Fjerde runde").ParentElement!,
                        Facet(cut, "Tromsøundersøkelsen").ParentElement!.QuerySelectorAll("li"));
    }

    [Fact]
    public void Render_WhenADatasamlingsDelkildeBelongsToAnotherKilde_ThenItHangsUnderItsOwnKilde()
    {
        // Testing the parent against every delkilde in the payload rather than against this kilde's
        // would draw the datasamling under the other kilde and lose it from its own, which is a row
        // the reader cannot reach from the kilde it belongs to. (Fhi.Metadata-mgp03)
        var facets = Facets() with
        {
            Datasamlinger =
            [
                new() { Id = Tromso1, Name = "Tromsø 1", KildeId = Dodsarsak, DelkildeId = Tromso4, Count = 5 }
            ]
        };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        Assert.Contains(Facet(cut, "Tromsø 1").ParentElement!,
                        Facet(cut, "Dødsårsaksregisteret").ParentElement!.QuerySelectorAll("li"));
        Assert.DoesNotContain(Facet(cut, "Tromsø 1").ParentElement!,
                              Facet(cut, "Tromsø 4").ParentElement!.QuerySelectorAll("li"));
    }

    [Fact]
    public void Render_WhenTheFacetsRepeatADelkildeId_ThenItsDatasamlingerAreStillDrawn()
    {
        // A repeated id is a malformed payload, but KildeLevels runs on the render path and inside
        // the kilde box's onchange, so throwing there tears the circuit down over what should be at
        // worst one oddly drawn row. (Fhi.Metadata-mgp03)
        var facets = Facets() with
        {
            Delkilder =
            [
                new() { Id = Tromso4, Name = "Tromsø 4", KildeId = Tromso, Count = 8 },
                new() { Id = Tromso4, Name = "Tromsø 4 igjen", KildeId = Tromso, Count = 8 }
            ],
            Datasamlinger =
            [
                new() { Id = Tromso4Round, Name = "Fjerde runde", KildeId = Tromso, DelkildeId = Tromso4, Count = 4 }
            ]
        };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        Assert.Contains(Facet(cut, "Fjerde runde").ParentElement!,
                        Facet(cut, "Tromsøundersøkelsen").ParentElement!.QuerySelectorAll("li"));
    }

    [Fact]
    public void Render_WhenAKildeIdEqualsADelkildeId_ThenNeitherLevelTakesTheOthersDatasamlinger()
    {
        // The two id spaces are independent Guids off the wire. Keyed into one lookup, a collision
        // draws a kilde's own datasamling under the delkilde as well, which is the same row twice
        // and a count the reader cannot account for. (Fhi.Metadata-mgp03)
        var facets = Facets() with
        {
            Delkilder = [new() { Id = Tromso, Name = "Navnebror", KildeId = Tromso, Count = 8 }],
            Datasamlinger =
            [
                new() { Id = Tromso1, Name = "Tromsø 1", KildeId = Tromso, Count = 5 }
            ]
        };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        Assert.DoesNotContain(Facet(cut, "Tromsø 1").ParentElement!,
                              Facet(cut, "Navnebror").ParentElement!.QuerySelectorAll("li"));
    }

    [Fact]
    public void Render_WhenTheApiSendsNoDatasamlingFacet_ThenTheKildeTreeStopsAtDelkilde()
    {
        // The facet defaults to the empty list, so an API predating it leaves the panel as it was.
        // Facets() carries none, which is what makes every other test here that same evidence.
        var cut = RenderWith(new FilteringClient(OnePage()));

        Assert.Equal(2, Facet(cut, "Tromsøundersøkelsen").ParentElement!.QuerySelectorAll("li").Length);
    }

    // ---- datakategori glyphs on the datasamling rows (Fhi.Metadata-evoil) ----

    /// <summary>Two datasamlinger, one under its kilde and one under a delkilde, with the categories named.</summary>
    private static FilterOptions FacetsWithCategories(
        IReadOnlyList<string> underKilde, IReadOnlyList<string> underDelkilde) => Facets() with
        {
            Datasamlinger =
            [
                new()
                {
                    Id = Tromso1, Name = "Tromsø 1", KildeId = Tromso, Count = 5,
                    Categories = underKilde
                },
                new()
                {
                    Id = Tromso4Round, Name = "Fjerde runde", KildeId = Tromso, DelkildeId = Tromso4,
                    Count = 4, Categories = underDelkilde
                }
            ]
        };

    /// <summary>The glyphs one facet row draws, in the order it draws them.</summary>
    /// <remarks>
    /// Not "the datakategori glyphs": the kilde levels wear the grouping folder, which is
    /// deliberately no datakategori at all — <see cref="NodeIcons.SpokenCategories"/> withholds it.
    /// </remarks>
    private static IReadOnlyList<string> RowGlyphs(IRenderedComponent<VariableSearch> cut, string label) =>
        [.. Facet(cut, label)
            .QuerySelectorAll(".munin-explorer-filters__icons .munin-explorer-filters__icon")
            .Select(glyph => glyph.GetAttribute("data-node-icon")!)];

    [Fact]
    public void Render_WhenADatasamlingCarriesCategories_ThenOneGlyphPerCategoryIsDrawnInTheSharedOrder()
    {
        // The payload's order is incidental and the render order is DataCategoryIcons.Order, so one
        // set of categories looks the same here as it does in the kildeutforsker's own tree.
        var cut = RenderWith(new FilteringClient(
            OnePage(), FacetsWithCategories(["EINS", "PHDR"], ["PHDR"])));

        Assert.Equal(["PHDR", "EINS"], RowGlyphs(cut, "Tromsø 1"));
        Assert.Equal(["PHDR"], RowGlyphs(cut, "Fjerde runde"));
    }

    [Fact]
    public void Render_WhenADatasamlingCarriesNoCategories_ThenNoSlotIsDrawnAtAll()
    {
        // Absence is not the catch-all: an empty slot would still take the gap the stylesheet puts
        // between the glyphs and the name, so the whole span is left out.
        var facets = FacetsWithCategories([], []);
        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        // Every datasamling the fixture holds rather than two by name, so one added to it cannot
        // quietly fall out of this test's reach.
        Assert.All(facets.Datasamlinger,
                   datasamling => Assert.Empty(
                       Facet(cut, datasamling.Name).QuerySelectorAll(".munin-explorer-filters__icons")));

        // And the branches above are what says the panel drew glyphs at all: an assertion over the
        // whole panel read as evidence here until the kilde levels grew folders of their own.
        Assert.Equal(["kilde"], RowGlyphs(cut, "Tromsøundersøkelsen"));
    }

    [Fact]
    public void Render_WhenADatasamlingCarriesAnUnknownCategory_ThenItFallsBackToTheCatchAllGlyph()
    {
        // The icon helper's own rule, and this panel adds nothing to it: a categorised datasamling
        // must never read as an uncategorised one, so a token nothing recognises draws `other`.
        var cut = RenderWith(new FilteringClient(
            OnePage(), FacetsWithCategories(["snomed:other", "PHDR"], [])));

        Assert.Equal(["PHDR", "other"], RowGlyphs(cut, "Tromsø 1"));
    }

    [Fact]
    public void Render_WhenADatasamlingHangsStraightOffItsKilde_ThenItDrawsWhatOneUnderADelkildeDraws()
    {
        // DelkildeId decides where the row hangs and nothing about the glyphs — and it is null on
        // the majority of datasamlinger, which is the case the tree reached last. (Fhi.Metadata-mgp03)
        var cut = RenderWith(new FilteringClient(
            OnePage(), FacetsWithCategories(["EINS"], ["EINS"])));

        Assert.Equal(["EINS"], RowGlyphs(cut, "Tromsø 1"));
        Assert.Equal(RowGlyphs(cut, "Fjerde runde"), RowGlyphs(cut, "Tromsø 1"));
    }

    [Fact]
    public void Render_WhenADatasamlingCarriesCategories_ThenTheCheckboxNamesThemInWords()
    {
        // The glyphs are aria-hidden, so these words are the only place a reader who cannot see
        // them learns which categories THIS row carries: the datakategori facet above lists the
        // vocabulary and says nothing about which datasamling is in which. (Fhi.Metadata-evoil)
        using var other = new ExplorerTestContext();
        var bare = RenderApart(other, new FilteringClient(OnePage(), FacetsWithCategories([], [])));
        var drawn = RenderWith(new FilteringClient(
            OnePage(), FacetsWithCategories(["PHDR", "EINS"], [])));

        // After the name and before the count, in the render order the glyphs are drawn in.
        Assert.Equal(
            "Tromsø 1 Datakategori: Befolkningsbaserte helseregistre, Biobanker og prøvesamlinger. (5)",
            AccessibleName.Of(FacetBox(drawn, "Tromsø 1")));

        // A row with no glyphs says nothing extra: absence is not a category to announce.
        Assert.Equal("Tromsø 1 (5)", AccessibleName.Of(FacetBox(bare, "Tromsø 1")));
    }

    [Fact]
    public void Render_WhenAnEnglishReaderMeetsACategorisedDatasamling_ThenOnlyTheNameIsMarkedNorwegian()
    {
        // The name is the catalogue's Norwegian and carries the marking; these words are this
        // package's own English beside it, and a lang over both would have an English voice
        // pronounce "Data category" with Norwegian phonetics (WCAG 3.1.2). (Fhi.Metadata-evoil)
        var cut = RenderWith(
            new FilteringClient(OnePage(), FacetsWithCategories(["PHDR", "EINS"], [])),
            b => b.Add(c => c.Language, "en"));

        var row = Facet(cut, "Tromsø 1");
        var spoken = row.QuerySelector(".screenreader-only")!;

        Assert.Equal("no", FacetLang(cut, "Tromsø 1"));
        Assert.Equal(
            "Data category: Population health data registries, Health data from biobanks.",
            spoken.TextContent.Trim());
        Assert.Null(MarkedLanguage(spoken, row));
    }

    /// <summary>The <c>lang</c> a screen reader would read <paramref name="element"/> in.</summary>
    /// <remarks>
    /// The nearest marking at or above it, stopping at <paramref name="row"/>: nothing between a
    /// row and the panel is marked, so a marking found further up would be one this package put on
    /// the page for another reason entirely.
    /// </remarks>
    private static string? MarkedLanguage(IElement element, IElement row)
    {
        for (var node = element; node is not null; node = node.ParentElement)
        {
            if (node.GetAttribute("lang") is { } lang)
            {
                return lang;
            }

            if (node == row)
            {
                break;
            }
        }

        return null;
    }

    [Fact]
    public void Render_WhenADatasamlingCarriesCategories_ThenTheGlyphsThemselvesStayDecoration()
    {
        // The words above are what a reader hears; the slot must not also reach the tree, and the
        // checkbox stays the row's first child so a glyph never leads it. (Fhi.Metadata-evoil)
        var cut = RenderWith(new FilteringClient(
            OnePage(), FacetsWithCategories(["PHDR", "EINS"], [])));

        var row = Facet(cut, "Tromsø 1");
        var slot = row.QuerySelector(".munin-explorer-filters__icons")!;

        Assert.Equal("true", slot.GetAttribute("aria-hidden"));
        Assert.Equal("currentColor", slot.QuerySelector("svg")!.GetAttribute("stroke"));
        Assert.Equal("INPUT", row.FirstElementChild!.TagName);
        Assert.Equal("INPUT", slot.PreviousElementSibling!.TagName);
        Assert.Equal("Tromsø 1", slot.NextElementSibling!.TextContent);
    }

    // ---- the Ikonforklaring legend under the facets (Fhi.Metadata-zllxt) ----

    /// <summary>The legend's own disclosure, or null where the panel drew none.</summary>
    private static IElement? LegendDisclosure(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll(".munin-explorer-filters > details")
            .SingleOrDefault(facet => facet.QuerySelector(".munin-explorer-filters__legend") is not null);

    /// <summary>One entry per row: the datakategori its glyph names, and the words beside it.</summary>
    private static IReadOnlyList<(string Key, string Words)> LegendEntries(
        IRenderedComponent<VariableSearch> cut) =>
        [.. cut.FindAll(".munin-explorer-filters__legend > .munin-explorer-filters__legend-item")
            .Select(row => (
                row.QuerySelector("svg")!.GetAttribute("data-node-icon")!,
                row.TextContent.Trim()))];

    [Fact]
    public void Filter_WhenThePanelIsDrawn_ThenTheLegendNamesEveryGlyphInTheTreesOwnOrder()
    {
        // Read off DataCategoryIcons rather than typed out here: a legend built from the rows on
        // screen would shrink as the facets narrowed, and one in an order of its own would pair a
        // picture with the wrong word on a row drawing several.
        var cut = RenderWith(new FilteringClient(
            OnePage(), FacetsWithCategories(["PHDR"], [])));

        var texts = Texts.For("no");
        var expected = DataCategoryIcons.Order
            .Select(key => (Key: key, Words: texts.DataCategoryNames[key]))
            .ToList();

        Assert.Equal(expected, LegendEntries(cut));
        Assert.DoesNotContain(DataCategoryIcons.Grouping, LegendEntries(cut).Select(entry => entry.Key));
    }

    [Fact]
    public void Filter_WhenAnEnglishReaderMeetsTheLegend_ThenEveryEntryIsInEnglish()
    {
        // Half a translated vocabulary renders as the other language in place, with nothing thrown:
        // the legend is eighteen strings and the only surface that shows all of them at once.
        var cut = RenderWith(
            new FilteringClient(OnePage(), FacetsWithCategories(["PHDR"], [])),
            b => b.Add(c => c.Language, "en"));

        var texts = Texts.For("en");
        var expected = DataCategoryIcons.Order
            .Select(key => (Key: key, Words: texts.DataCategoryNames[key]))
            .ToList();

        Assert.Equal(expected, LegendEntries(cut));
        Assert.Equal("Icon legend", LegendDisclosure(cut)!.QuerySelector("summary")!.TextContent.Trim());
    }

    [Fact]
    public void Filter_WhenTheLegendIsDrawn_ThenItsGlyphsStayDecorationAndItsWordsAreText()
    {
        // The point of the legend: the meaning is readable text for every reader alike. A `title`
        // or an `alt` on the glyph would be the same words for some of them and for nobody else,
        // and a glyph that reached the accessibility tree would have the row announced twice.
        var cut = RenderWith(new FilteringClient(
            OnePage(), FacetsWithCategories(["PHDR"], [])));

        var rows = cut.FindAll(".munin-explorer-filters__legend-item");

        Assert.NotEmpty(rows);
        Assert.All(rows, row =>
        {
            var glyph = row.QuerySelector("svg")!;

            Assert.Equal("true", glyph.GetAttribute("aria-hidden"));
            Assert.Equal("false", glyph.GetAttribute("focusable"));
            Assert.False(glyph.HasAttribute("title"));
            Assert.False(glyph.HasAttribute("alt"));

            // No per-category colour: the glyphs take the text colour here exactly as they do on
            // the rows, so nothing in the legend is told apart by hue alone (WCAG 1.4.1).
            Assert.Equal("currentColor", glyph.GetAttribute("stroke"));

            // The word is a box of its own beside the glyph, which is what a rule can give room to
            // wrap rather than truncate — and the row is text and nothing pressable.
            Assert.NotEmpty(row.QuerySelector("span")!.TextContent.Trim());
            Assert.Empty(row.QuerySelectorAll("button, input, a"));
        });

        // One glyph per row, with no slot around it: Stiler's rule selects the glyph as a direct
        // child of the row, and a slot between them is what that rule could not reach past.
        Assert.All(rows, row => Assert.Equal(
            "svg", row.FirstElementChild!.TagName, ignoreCase: true));
    }

    [Fact]
    public void Filter_WhenTheLegendIsDrawn_ThenItIsANamedDisclosureThatRestsShut()
    {
        // A <details>, so the control carries its own name and expanded state. Shut at rest: it is
        // eighteen rows of reference under the facets, and a panel that opened with them all would
        // push the results off the screen. (Fhi.Metadata-l9l2n.67)
        var cut = RenderWith(new FilteringClient(
            OnePage(), FacetsWithCategories(["PHDR"], [])));

        var legend = LegendDisclosure(cut)!;

        Assert.Equal("Ikonforklaring", AccessibleName.Of(legend.QuerySelector("summary")!));
        Assert.False(legend.HasAttribute("open"));

        // And it folds with the facets rather than apart from them: one disclosure still open under
        // a pressed Skjul alle reads as the press not having worked.
        ClickToolbar(cut, "Utvid alle");

        Assert.True(LegendDisclosure(cut)!.HasAttribute("open"));

        ClickToolbar(cut, "Skjul alle");

        Assert.False(LegendDisclosure(cut)!.HasAttribute("open"));
    }

    [Fact]
    public void Filter_WhenTheNodeIconsAreOff_ThenTheLegendGoesWithThem()
    {
        // It explains the pictures, so with the pictures gone it explains nothing — the same
        // bargain the spoken categories make with that switch, one press covering both.
        var cut = RenderWith(new FilteringClient(
            OnePage(), FacetsWithCategories(["PHDR"], [])));

        Assert.NotNull(LegendDisclosure(cut));

        NodeIconsSwitch(cut).Click();

        Assert.Null(LegendDisclosure(cut));
        Assert.Empty(cut.FindAll(".munin-explorer-filters__legend"));

        NodeIconsSwitch(cut).Click();

        Assert.NotNull(LegendDisclosure(cut));
    }

    // ---- folder glyphs and kildetype badges on the kilde levels (Fhi.Metadata-aw203) ----

    private static readonly Guid Kreftregisteret = new("aaaaaaaa-0000-0000-0000-000000000004");

    /// <summary>The kilde the badge table answers for, and one for each way it refuses.</summary>
    /// <remarks>
    /// Every kildetype here is one the API's own vocabulary holds, badged or not: a fixture minting
    /// its own cannot go red when a badge key matches no payload, which is how provesamling got in.
    /// The unbadged pair has to look alike — a kildetype no table names, and none at all.
    /// </remarks>
    private static FilterOptions FacetsWithBadges() => Facets() with
    {
        KildeTyper =
        [
            new() { Value = "biobank", DisplayName = "Biobank", Count = 12 },
            new() { Value = "forskningsprosjekt", DisplayName = "Forskningsprosjekt", Count = 4 }
        ],
        Kilder =
        [
            new() { Id = Tromso, Name = "Tromsøundersøkelsen", KildeType = "biobank", Count = 12 },
            new() { Id = Kreftregisteret, Name = "Kreftregisteret", KildeType = "forskningsprosjekt", Count = 4 },
            new() { Id = Dodsarsak, Name = "Dødsårsaksregisteret", KildeType = null, Count = 30 }
        ]
    };

    /// <summary>The badge one facet row wears, or null where it wears none.</summary>
    private static string? RowBadge(IRenderedComponent<VariableSearch> cut, string label) =>
        Facet(cut, label).QuerySelector(".munin-explorer-filters__badge")?.TextContent;

    [Fact]
    public void Render_WhenTheKildeTreeIsDrawn_ThenKilderAndDelkilderWearTheSameFolder()
    {
        // One glyph for both levels, as in Runa: a delkilde is a kilde's own grouping, so a reader
        // must not be invited to tell the two apart by picture. (Fhi.Metadata-aw203)
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()));

        Assert.Equal(["kilde"], RowGlyphs(cut, "Tromsøundersøkelsen"));
        Assert.Equal(["kilde"], RowGlyphs(cut, "Tromsø 4"));
        Assert.Equal(RowGlyphs(cut, "Tromsøundersøkelsen"), RowGlyphs(cut, "Første besøk"));
    }

    [Fact]
    public void Render_WhenAKildeIsOneOfTheBadgedKildetyper_ThenTheCheckboxIsNamedWithTheBadge()
    {
        // Real text in the label rather than a picture or a rule, so what the badge says about the
        // kilde reaches every reader and not only the one who can see the capsule.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()));

        Assert.Equal("Biobank", RowBadge(cut, "Tromsøundersøkelsen"));
        Assert.Equal("Tromsøundersøkelsen Biobank (12)",
                     AccessibleName.Of(FacetBox(cut, "Tromsøundersøkelsen")));
    }

    [Theory]
    [InlineData("Kreftregisteret", "Kreftregisteret (4)")]
    [InlineData("Dødsårsaksregisteret", "Dødsårsaksregisteret (30)")]
    public void Render_WhenAKildetypeIsUnbadgedOrAbsent_ThenTheRowWearsNoBadgeAtAll(
        string kilde, string name)
    {
        // The two answer alike on purpose: forskningsprosjekt is a kildetype the API sends and the
        // badge table does not name, so it is not one of the kinds the badge marks, and an empty
        // capsule would say it was.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()));

        Assert.Null(RowBadge(cut, kilde));
        Assert.Equal(name, AccessibleName.Of(FacetBox(cut, kilde)));
    }

    [Fact]
    public void Render_WhenARowIsAHeadingRatherThanAChoice_ThenItDrawsNoDecorativeSlotAtAll()
    {
        // A heading is neither a kilde nor a delkilde and cannot be chosen, so a folder on it would
        // say it was one. What keeps that true whatever a FacetValue carries is that the slot is
        // written inside the label a checkbox opens, and this goes red if it moves out of there.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()));

        ExpandBranches(cut);

        var headings = FilterPanel(cut)
            .QuerySelectorAll("li")
            .Where(row => !row.Children.Any(child => child.TagName == "LABEL"))
            .ToList();

        // Or the sweep below passes over an empty panel: the fixture's three kildetyper are three
        // headings, and the rows beside them are drawing folders in the same render.
        Assert.NotEmpty(headings);
        Assert.Equal(["kilde"], RowGlyphs(cut, "Tromsøundersøkelsen"));
        Assert.All(headings,
                   heading => Assert.DoesNotContain(
                       heading.Children,
                       child => child.ClassList.Contains("munin-explorer-filters__icons")));
    }

    [Theory]
    [InlineData("biobank")]
    [InlineData("Biobank")]
    [InlineData("BIOBANK")]
    public void Render_WhenThePayloadSpellsABadgedKildetypeItsOwnWay_ThenTheBadgeIsStillDrawn(
        string spelling)
    {
        // Every kildetype table in this package is OrdinalIgnoreCase, because the value arrives as
        // the API's enum spelling or as a legacy stored one echoed back — so a badge lookup turned
        // ordinal by a refactor of the table would take the word off a payload that still sends it.
        var facets = FacetsWithBadges();
        var cut = RenderWith(new FilteringClient(OnePage(), facets with
        {
            Kilder = [.. facets.Kilder.Select(
                kilde => kilde.Id == Tromso ? kilde with { KildeType = spelling } : kilde)]
        }));

        Assert.Equal("Biobank", RowBadge(cut, "Tromsøundersøkelsen"));
    }

    [Fact]
    public void Render_WhenALevelUnderABadgedKildeIsDrawn_ThenItCarriesNoBadgeOfItsOwn()
    {
        // The badge is the kilde's own kildetype and a delkilde has none; repeating it down the
        // tree would read as a fact about the level it is drawn on.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()));

        Assert.Null(RowBadge(cut, "Tromsø 4"));
        Assert.Null(RowBadge(cut, "Første besøk"));
    }

    [Fact]
    public void Render_WhenABadgedKildeAlsoWearsAFolder_ThenTheBadgeSitsOutsideTheDecorativeSlot()
    {
        // Wherever a ShowNodeIcons toggle reaches this panel it removes the aria-hidden slot whole.
        // The badge is a fact rather than decoration, so it must not be inside the slot to go with
        // it — and it reads after the name and before the count. (Fhi.Metadata-aw203)
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()));

        var row = Facet(cut, "Tromsøundersøkelsen");
        var slot = row.QuerySelector(".munin-explorer-filters__icons")!;
        var badge = row.QuerySelector(".munin-explorer-filters__badge")!;

        Assert.Equal("true", slot.GetAttribute("aria-hidden"));
        Assert.Empty(slot.QuerySelectorAll(".munin-explorer-filters__badge"));
        Assert.Equal("INPUT", slot.PreviousElementSibling!.TagName);
        Assert.Equal("Tromsøundersøkelsen", badge.PreviousElementSibling!.TextContent);
        Assert.Equal("munin-explorer-filters__count", badge.NextElementSibling!.ClassName);
    }

    [Fact]
    public void Render_WhenAnEnglishReaderMeetsABadgedKilde_ThenOnlyTheNameIsMarkedNorwegian()
    {
        // The badge is this package's own prose in the reader's language beside a name that is the
        // catalogue's Norwegian, so the marking stays on the name alone. Biobank is spelled alike in
        // both tables, so what this pins is the marking rather than the word. (WCAG 3.1.2)
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()),
                             b => b.Add(c => c.Language, "en"));

        var row = Facet(cut, "Tromsøundersøkelsen");
        var badge = row.QuerySelector(".munin-explorer-filters__badge")!;

        Assert.Equal("Biobank", badge.TextContent);
        Assert.Equal("no", FacetLang(cut, "Tromsøundersøkelsen"));
        Assert.Null(MarkedLanguage(badge, row));
    }

    [Fact]
    public void Render_WhenGlyphsAndBadgesAreDrawn_ThenEveryRowStillOpensOnItsOwnControl()
    {
        // Indentation is where the checkbox and the disclosure sit, so neither a glyph nor a badge
        // may get in front of either — with a name long enough to wrap, and a leaf beside a branch.
        var facets = FacetsWithBadges() with
        {
            Kilder =
            [
                new()
                {
                    Id = Tromso,
                    Name = "Den sjuende Tromsøundersøkelsen med delkilder og datasamlinger under seg",
                    KildeType = "biobank",
                    Count = 12
                }
            ],
            Datasamlinger = [new() { Id = Tromso1, Name = "Tromsø 1", KildeId = Tromso, Count = 5 }]
        };
        var cut = RenderWith(new FilteringClient(OnePage(), facets));
        ExpandBranches(cut);

        // The facet values' rows alone: a legend row holds a glyph and a word rather than a
        // control, so it has neither a checkbox nor a disclosure to lead it. (Fhi.Metadata-zllxt)
        var rows = FilterPanel(cut).QuerySelectorAll("li:not(.munin-explorer-filters__legend-item)");

        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.Equal(
            row.ClassList.Contains("munin-explorer-filters__branch") ? "BUTTON" : "LABEL",
            row.FirstElementChild!.TagName));
        Assert.All(FilterPanel(cut).QuerySelectorAll("li > label"),
                   label => Assert.Equal("INPUT", label.FirstElementChild!.TagName));
    }

    [Fact]
    public void Chips_WhenABadgedKildeIsChosen_ThenTheChipCarriesTheNameAlone()
    {
        // A chip says which filter is on, and the badge is a property of the kilde rather than part
        // of what was chosen — the row and its chip still name one kilde one way.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithBadges()));

        ClickFacet(cut, "Tromsøundersøkelsen");

        Assert.Equal(["Tromsøundersøkelsen"], Chips(cut));
    }

    // ---- the tree folds, branch by branch (Fhi.Metadata-adog5) ----

    /// <summary>A Guid built out of two numbers, so a fixture can mint as many as it needs.</summary>
    private static Guid Numbered(int space, int index) =>
        new($"{space:x8}-0000-0000-0000-{index:x12}");

    /// <summary>A payload the size the live catalogue reaches: many kilder, each with a long list.</summary>
    /// <remarks>
    /// Built rather than pinned to a measured total. The figures in this bead's own notes moved 40%
    /// in a day while it was open, so what is asserted against this is the shape — one crowded
    /// kilde among many — and never a number the catalogue owns. (Fhi.Metadata-adog5)
    /// </remarks>
    private static FilterOptions ManyDatasamlinger(int kilder = 44, int each = 7)
    {
        List<KildeFacet> sources = [];
        List<DatasamlingFacet> collections = [];

        for (var k = 0; k < kilder; k++)
        {
            var kildeId = Numbered(1, k);

            sources.Add(new()
            {
                Id = kildeId,
                Name = $"Kilde {k}",
                KildeType = "sentraltHelseregister",
                Count = each,
            });

            for (var d = 0; d < each; d++)
            {
                collections.Add(new()
                {
                    Id = Numbered(2, (k * each) + d),
                    Name = $"Datasamling {k}-{d}",
                    KildeId = kildeId,
                    Count = 1,
                });
            }
        }

        return new FilterOptions
        {
            KildeTyper =
            [
                new() { Value = "sentraltHelseregister", DisplayName = "Sentralt helseregister", Count = kilder }
            ],
            Kilder = sources,
            Datasamlinger = collections,
            TotalCount = kilder * each,
        };
    }

    /// <summary>Every row drawn anywhere in the filter panel.</summary>
    private static int RowsInThePanel(IRenderedComponent<VariableSearch> cut) =>
        FilterPanel(cut).QuerySelectorAll("li").Length;

    [Fact]
    public void Branches_AtFirstPaint_ThenNothingUnderTheTopLevelIsDrawnAtAll()
    {
        // Shut is the resting state of every branch, and shut means absent rather than hidden: a
        // host stylesheet that beats `[hidden]` — which is how two tab panels came to be drawn at
        // once on 2026-09-03 — cannot put back a tab stop that was never rendered.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithDatasamlinger()));

        var panel = FilterPanel(cut).TextContent;

        Assert.DoesNotContain("Tromsøundersøkelsen", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("Tromsø 4", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("Fjerde runde", panel, StringComparison.Ordinal);
        Assert.Empty(FilterPanel(cut).QuerySelectorAll("li ul"));

        // And the kildetype rows themselves ARE drawn, or the assertions above would hold over an
        // empty panel and say nothing.
        Assert.Equal(["Sentralt helseregister", "Biobank"], KildeTypeGroups(cut).Select(GroupHeadingWords));
    }

    [Fact]
    public void Branches_WhenEachLevelIsOpenedInTurn_ThenItRevealsItsOwnChildrenAndNoDeeperOnes()
    {
        // Four levels, opened one at a time: kildetype, kilde, delkilde, and the datasamlinger that
        // hang off each. Opening one must not open the ones below it, or "collapsed by default"
        // holds for the first press alone.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithDatasamlinger()));

        BranchDisclosure(KildeTypeGroups(cut)[1]).Click();

        Assert.Contains("Tromsøundersøkelsen", FilterPanel(cut).TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Tromsø 4", FilterPanel(cut).TextContent, StringComparison.Ordinal);

        Branch(cut, "Tromsøundersøkelsen").Click();

        // Both of the kilde's own children: the delkilde, and the datasamling whose DelkildeId is
        // null — the majority case in the catalogue, and the one an inner join would lose.
        Assert.Contains("Tromsø 4", FilterPanel(cut).TextContent, StringComparison.Ordinal);
        Assert.Contains("Tromsø 1", FilterPanel(cut).TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Fjerde runde", FilterPanel(cut).TextContent, StringComparison.Ordinal);

        Branch(cut, "Tromsø 4").Click();

        Assert.Contains("Fjerde runde", FilterPanel(cut).TextContent, StringComparison.Ordinal);
        Assert.Contains("Første besøk", FilterPanel(cut).TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Andre runde", FilterPanel(cut).TextContent, StringComparison.Ordinal);

        Branch(cut, "Første besøk").Click();

        Assert.Contains("Andre runde", FilterPanel(cut).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Branches_WhenOneIsClosedAgain_ThenTheLevelsAboveItStayOpen()
    {
        // Independently, which is the half a single "expand all" flag would fail: shutting the
        // delkilde must not take the kilde down with it.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithDatasamlinger()));

        ExpandBranches(cut);

        Branch(cut, "Tromsø 4").Click();

        Assert.Equal("false", Branch(cut, "Tromsø 4").GetAttribute("aria-expanded"));
        Assert.Equal("true", Branch(cut, "Tromsøundersøkelsen").GetAttribute("aria-expanded"));
        Assert.Contains("Tromsø 1", FilterPanel(cut).TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Fjerde runde", FilterPanel(cut).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Branches_WhenOneIsShutAfterExpandAll_ThenItStaysShutThroughTheNextAnswer()
    {
        // Utvid alle is walked off the facets rather than remembered as a flag, and this is the
        // difference: a sticky flag consulted while drawing would reopen the branch on the next
        // render and leave it impossible to collapse at all. (Fhi.Metadata-adog5)
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithDatasamlinger()));

        ClickToolbar(cut, "Utvid alle");
        Branch(cut, "Tromsø 4").Click();

        Assert.Equal("false", Branch(cut, "Tromsø 4").GetAttribute("aria-expanded"));

        // A tick refetches both endpoints and rebuilds the tree, which is the render a flag would
        // have reopened it in.
        TickWhereItStands(cut, "Dødsårsaksregisteret");

        Assert.Equal("false", Branch(cut, "Tromsø 4").GetAttribute("aria-expanded"));
        Assert.Equal("true", Branch(cut, "Tromsøundersøkelsen").GetAttribute("aria-expanded"));
        Assert.DoesNotContain("Fjerde runde", FilterPanel(cut).TextContent, StringComparison.Ordinal);
    }

    /// <summary>Tick a facet value where it stands, unfolding nothing to reach it.</summary>
    /// <remarks>
    /// <see cref="ClickFacet"/> goes through <see cref="Facet"/>, which opens every branch first —
    /// right for a value nested in a shut tree, and fatal to a test about a branch the reader shut.
    /// </remarks>
    private static void TickWhereItStands(IRenderedComponent<VariableSearch> cut, string label)
    {
        var box = FilterPanel(cut).QuerySelectorAll("li")
            .Single(row => RowWords(row).StartsWith(label, StringComparison.Ordinal))
            .QuerySelector("input[type=checkbox]")!;

        box.Change(!box.HasAttribute("checked"));
    }

    [Fact]
    public void Branches_WhenTheDisclosureIsActivatedFromTheKeyboard_ThenItStillOpens()
    {
        // Enter and Space on a <button> synthesise a click reporting no count at all, and the guard
        // on the handler refuses the two selection gestures that do report one — so a press with no
        // count has to go through, or the tree is mouse-only. (Fhi.Metadata-zel47)
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithDatasamlinger()));

        BranchDisclosure(KildeTypeGroups(cut)[1]).Click(new MouseEventArgs());

        Assert.Equal("true", BranchDisclosure(KildeTypeGroups(cut)[1]).GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Branches_WhenAValueHasNothingUnderIt_ThenItOffersNoDisclosureAtAll()
    {
        // A control that discloses nothing is a control a reader presses to no effect, and a tab
        // stop on every leaf of a tree that is mostly leaves.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithDatasamlinger()));

        ExpandBranches(cut);

        var datasamling = Facet(cut, "Tromsø 1").ParentElement!;
        var kilde = Facet(cut, "Dødsårsaksregisteret").ParentElement!;

        Assert.Empty(datasamling.QuerySelectorAll(".munin-explorer-filters__disclosure"));
        Assert.DoesNotContain("munin-explorer-filters__branch", datasamling.ClassName ?? "", StringComparison.Ordinal);

        // The kilde with nothing under it goes the same way, so the rule is "has children" rather
        // than "is at the leaf level".
        Assert.Empty(kilde.QuerySelectorAll(".munin-explorer-filters__disclosure"));
    }

    // ---- variabelgrupper in the kilde tree (Fhi.Metadata-g51gg) ----

    private static readonly Guid Nutrition = new("cccccccc-1111-0000-0000-000000000001");
    private static readonly Guid Meals = new("cccccccc-1111-0000-0000-000000000002");
    private static readonly Guid Environment = new("cccccccc-1111-0000-0000-000000000003");
    private static readonly Guid TestResults = new("cccccccc-1111-0000-0000-000000000004");
    private static readonly Guid Serum = new("cccccccc-1111-0000-0000-000000000005");

    /// <summary>One placement, named the way the payload names it: a kilde, and how far down it reaches.</summary>
    private static VariabelgruppeOwner Under(Guid kilde, Guid? delkilde = null, Guid? datasamling = null) =>
        new() { KildeId = kilde, DelkildeId = delkilde, DatasamlingId = datasamling };

    private static VariabelgruppeFacet Variabelgruppe(
        Guid id,
        string name,
        IReadOnlyList<VariabelgruppeOwner> owners,
        Guid? parent = null,
        string? filter = null,
        int count = 0) =>
        new() { Id = id, Name = name, ParentId = parent, Filter = filter, Count = count, Owners = owners };

    /// <summary>The same facets again, with a variabelgruppe at each depth one can hang at.</summary>
    /// <remarks>
    /// Every name is its own, sharing no prefix with another and none with the standalone facet's
    /// "Bakgrunn", so a lookup by label says which row — and which surface — it found.
    /// </remarks>
    private static FilterOptions FacetsWithVariabelgrupper() => FacetsWithDatasamlinger() with
    {
        HierarchyVariabelgrupper =
        [
            Variabelgruppe(Nutrition, "Kosthold", [Under(Tromso, datasamling: Tromso1)], count: 5),
            Variabelgruppe(Meals, "Måltider", [Under(Tromso, datasamling: Tromso1)], parent: Nutrition, count: 3),
            Variabelgruppe(Environment, "Miljø", [Under(Tromso, delkilde: Tromso4)], count: 2)
        ]
    };

    /// <summary>Every branch row whose own words start with <paramref name="label"/>, in drawn order.</summary>
    /// <remarks>
    /// <see cref="Branch"/> reads one, which is right everywhere but here: a group hangs under every
    /// datasamling its variables are in, so one name can be several rows.
    /// </remarks>
    private static IReadOnlyList<IElement> BranchRows(IRenderedComponent<VariableSearch> cut, string label) =>
        [.. cut.FindAll(".munin-explorer-filters__branch")
            .Where(li => RowWords(li).StartsWith(label, StringComparison.Ordinal))];

    /// <summary>Every row of the panel whose own words start with <paramref name="label"/>.</summary>
    /// <remarks>
    /// Rows rather than controls, because <see cref="Facet"/> reads a single one: a group hangs
    /// under every datasamling its variables are in, and the standalone facet may offer it too.
    /// </remarks>
    private static IReadOnlyList<IElement> FilterPanelRows(IRenderedComponent<VariableSearch> cut, string label) =>
        [.. FilterPanel(cut).QuerySelectorAll("li")
            .Where(li => RowWords(li).StartsWith(label, StringComparison.Ordinal))];

    [Fact]
    public void Variabelgrupper_AtFirstPaint_ThenNotOneOfThemIsDrawnInTheKildeTree()
    {
        // Shut is where every branch of this tree starts, the groups included, and shut means
        // absent: a reader who never opens a datasamling pays nothing for the groups inside it.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithVariabelgrupper()));

        var panel = FilterPanel(cut).TextContent;

        Assert.DoesNotContain("Kosthold", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("Måltider", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("Miljø", panel, StringComparison.Ordinal);
    }

    [Fact]
    public void Variabelgrupper_WhenEachLevelIsOpenedInTurn_ThenTheGroupsAppearWhereTheirOwnerIs()
    {
        // The three shapes the payload places at once: groups under a datasamling, a group under a
        // delkilde that is in no datasamling of it, and a group nested under another group. Each
        // has to wait for its own press, or "collapsed by default" stops at the level above.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithVariabelgrupper()));

        BranchDisclosure(KildeTypeGroups(cut)[1]).Click();
        Branch(cut, "Tromsøundersøkelsen").Click();

        Assert.DoesNotContain("Kosthold", FilterPanel(cut).TextContent, StringComparison.Ordinal);

        Branch(cut, "Tromsø 1").Click();

        Assert.Contains("Kosthold", FilterPanel(cut).TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Måltider", FilterPanel(cut).TextContent, StringComparison.Ordinal);

        Branch(cut, "Kosthold").Click();

        Assert.Contains("Måltider", FilterPanel(cut).TextContent, StringComparison.Ordinal);

        // The delkilde-level group, beside the datasamling under the same delkilde rather than
        // inside it: folding it into one would say the variables are in a datasamling they are not.
        Branch(cut, "Tromsø 4").Click();

        var delkilde = Assert.Single(FilterPanelRows(cut, "Tromsø 4"));

        Assert.Contains(Assert.Single(FilterPanelRows(cut, "Miljø")), delkilde.QuerySelectorAll("li"));
        Assert.Empty(Assert.Single(FilterPanelRows(cut, "Fjerde runde")).QuerySelectorAll("li"));
    }

    [Fact]
    public void Variabelgrupper_WhenOneIsOptedOutOfTheStandaloneFacet_ThenTheKildeTreeStillDrawsIt()
    {
        // The opt-out is the standalone facet's rule and nothing else's, so a tree reading it would
        // hide a group the reader can see in Munin's own explorer. (Fhi.Metadata-fbe3w)
        var facets = FacetsWithDatasamlinger() with
        {
            HierarchyVariabelgrupper =
            [
                Variabelgruppe(Nutrition, "Kosthold", [Under(Tromso, datasamling: Tromso1)],
                       filter: "1", count: 5),
                Variabelgruppe(Meals, "Måltider", [Under(Tromso, datasamling: Tromso1)],
                       filter: VariabelgruppeFacet.StandaloneFacetOptOut, count: 3),
                Variabelgruppe(Environment, "Miljø", [Under(Tromso, datasamling: Tromso1)], count: 2)
            ]
        };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        ExpandBranches(cut);

        // Each with the count the answer gave it: the opt-out decides the standalone facet's
        // membership and nothing about the row this tree draws.
        Assert.Equal(["Kosthold (5)", "Måltider (3)", "Miljø (2)"],
                     Assert.Single(FilterPanelRows(cut, "Tromsø 1")).QuerySelectorAll("li").Select(RowWords));
    }

    [Fact]
    public void Variabelgrupper_WhenOneHasGroupsUnderIt_ThenItIsABranchAndTheLeafBelowItIsNot()
    {
        // A leaf group gets no disclosure at all: a control that discloses nothing is a tab stop
        // the reader presses to no effect, and most of this tree is leaves.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithVariabelgrupper()));

        ExpandBranches(cut);

        var branch = Assert.Single(FilterPanelRows(cut, "Kosthold"));
        var leaf = Assert.Single(FilterPanelRows(cut, "Måltider"));

        Assert.Contains("munin-explorer-filters__branch", branch.ClassName!, StringComparison.Ordinal);
        Assert.NotNull(branch.QuerySelector(".munin-explorer-filters__disclosure"));

        Assert.DoesNotContain("munin-explorer-filters__branch", leaf.ClassName ?? "", StringComparison.Ordinal);
        Assert.Empty(leaf.QuerySelectorAll(".munin-explorer-filters__disclosure"));

        // The datasamling holding them is a branch now, where with no groups in it it was a leaf.
        Assert.NotNull(Assert.Single(FilterPanelRows(cut, "Tromsø 1"))
                           .QuerySelector(".munin-explorer-filters__disclosure"));
    }

    [Fact]
    public void Variabelgrupper_WhenTheDatasamlingHoldingThemIsCategorised_ThenItStillDrawsItsGlyphs()
    {
        // The glyphs are the datasamling's own and the tree is built from the facet payload, so a
        // node model dropping the categories would take them off a row the reader had them on —
        // and off the words the checkbox is named by with them. (Fhi.Metadata-evoil)
        var facets = FacetsWithVariabelgrupper() with
        {
            Datasamlinger =
            [
                new()
                {
                    Id = Tromso1, Name = "Tromsø 1", KildeId = Tromso, Count = 5,
                    Categories = ["EINS", "PHDR"]
                }
            ]
        };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        ExpandBranches(cut);

        Assert.Equal(["PHDR", "EINS"], RowGlyphs(cut, "Tromsø 1"));

        // And the groups it now holds draw no slot of their own. A count over the whole panel read
        // as evidence of that until the kilde levels above grew folders. (Fhi.Metadata-aw203)
        var groups = FilterPanelRows(cut, "Kosthold");

        Assert.NotEmpty(groups);
        Assert.All(groups, row => Assert.Empty(
            row.QuerySelectorAll(".munin-explorer-filters__icons")));
    }

    [Fact]
    public void Variabelgrupper_WhenABranchIsOpened_ThenItsControlIsNamedByTheGroupAndSaysWhichWayItIs()
    {
        // The disclosure Fhi.Metadata-adog5 delivered, reached by a group rather than reimplemented
        // for one: a real <button>, so Enter and Space work with no keydown handler of its own.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithVariabelgrupper()));

        ExpandBranches(cut);
        Branch(cut, "Kosthold").Click();

        var shut = Branch(cut, "Kosthold");

        Assert.Equal("BUTTON", shut.TagName.ToUpperInvariant());
        Assert.Equal("false", shut.GetAttribute("aria-expanded"));
        Assert.Equal("Vis nivåene under Kosthold", AccessibleName.Of(shut));
        Assert.False(shut.HasAttribute("aria-controls"));

        // A click carrying no count at all is what Enter and Space synthesise, and the gesture
        // guard has to let it through. (Fhi.Metadata-zel47)
        Branch(cut, "Kosthold").Click(new MouseEventArgs());

        var open = Branch(cut, "Kosthold");

        Assert.Equal("true", open.GetAttribute("aria-expanded"));
        Assert.Equal("Skjul nivåene under Kosthold", AccessibleName.Of(open));
        Assert.Equal(Assert.Single(FilterPanelRows(cut, "Kosthold")).QuerySelector("ul")!.Id,
                     open.GetAttribute("aria-controls"));
    }

    [Fact]
    public void Variabelgrupper_WhenEveryBranchIsOpened_ThenNoFilterMovedAndNothingWasFetched()
    {
        // Expansion is the panel's own state and touches neither the filter nor the API: a reader
        // browsing the tree must not have to narrow by a kilde to see what is under it.
        var client = new FilteringClient(OnePage(), FacetsWithVariabelgrupper());
        VariableFilter? reported = null;
        var cut = RenderWith(client, b => b.Add(c => c.FilterChanged, f => reported = f));

        var searches = client.SearchCalls;
        var facetCalls = client.FacetCalls;

        ExpandBranches(cut);

        Assert.Contains("Måltider", FilterPanel(cut).TextContent, StringComparison.Ordinal);
        Assert.Equal(searches, client.SearchCalls);
        Assert.Equal(facetCalls, client.FacetCalls);
        Assert.Null(reported);

        // The groups are offered as filters, and opening a branch ticks none of them: the checkbox
        // is drawn by the same press that drew the row, so a disclosure writing a filter would
        // narrow the results for a reader who only looked. (Fhi.Metadata-km3zb)
        var box = Assert.Single(Assert.Single(FilterPanelRows(cut, "Måltider")).QuerySelectorAll("input"));

        Assert.False(box.HasAttribute("checked"));
    }

    [Fact]
    public void Variabelgrupper_WhenOneHangsUnderTwoDatasamlinger_ThenEachPlacementOpensOnItsOwn()
    {
        // A group is drawn once per placement and ticked by one id, so the row cannot be keyed by
        // that id: both placements would open together and hand their two lists one `id`.
        var facets = FacetsWithDatasamlinger() with
        {
            HierarchyVariabelgrupper =
            [
                Variabelgruppe(TestResults, "Prøvesvar",
                       [Under(Tromso, datasamling: Tromso1), Under(Tromso, Tromso4, Tromso4Round)]),
                Variabelgruppe(Serum, "Serum",
                       [Under(Tromso, datasamling: Tromso1), Under(Tromso, Tromso4, Tromso4Round)],
                       parent: TestResults)
            ]
        };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        BranchDisclosure(KildeTypeGroups(cut)[1]).Click();
        Branch(cut, "Tromsøundersøkelsen").Click();
        Branch(cut, "Tromsø 1").Click();
        Branch(cut, "Tromsø 4").Click();
        Branch(cut, "Fjerde runde").Click();

        var placements = BranchRows(cut, "Prøvesvar");

        Assert.Equal(2, placements.Count);

        BranchDisclosure(placements[0]).Click();

        var opened = BranchRows(cut, "Prøvesvar");

        Assert.Equal("true", BranchDisclosure(opened[0]).GetAttribute("aria-expanded"));
        Assert.Equal("false", BranchDisclosure(opened[1]).GetAttribute("aria-expanded"));
        Assert.Single(FilterPanelRows(cut, "Serum"));

        BranchDisclosure(BranchRows(cut, "Prøvesvar")[1]).Click();

        var both = BranchRows(cut, "Prøvesvar");

        Assert.Equal(2, FilterPanelRows(cut, "Serum").Count);
        Assert.NotEqual(BranchDisclosure(both[0]).GetAttribute("aria-controls"),
                        BranchDisclosure(both[1]).GetAttribute("aria-controls"));
    }

    [Fact]
    public void Variabelgrupper_WhenTheFacetSearchNamesOne_ThenItsKildeSurvivesAndOpensToIt()
    {
        // The name of anything below a kilde counts as the kilde's own, and the groups are names
        // the reader can see: a term typed out of the tree must not empty the facet it was read in.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithVariabelgrupper()));

        KildeSearchField(cut).Change("Måltider");

        Assert.DoesNotContain("Dødsårsaksregisteret", KildeFacet(cut).TextContent, StringComparison.Ordinal);
        Assert.Contains("Måltider", KildeFacet(cut).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Variabelgrupper_WhenOneIsAlreadyChosen_ThenItsRowInTheKildeTreeIsATickedCheckbox()
    {
        // FacetList draws a count and a marking inside the checkbox alone, so a row that had none
        // showed a chosen group as unchosen — and the count beside it says what the tick leaves.
        var cut = RenderFiltered(new FilteringClient(OnePage(), FacetsWithVariabelgrupper()),
                                 new VariableFilter { VariabelgruppeIds = [Nutrition] });

        ExpandBranches(cut);

        var row = Assert.Single(KildeFacet(cut).QuerySelectorAll("li"),
                                li => RowWords(li).StartsWith("Kosthold", StringComparison.Ordinal));

        Assert.Equal("Kosthold (5)", RowWords(row));
        Assert.True(row.QuerySelector("input[type=checkbox]")!.HasAttribute("checked"));
        Assert.Equal("Kosthold (5)", AccessibleName.Of(row.QuerySelector("input[type=checkbox]")!));

        // A group's own count and never a group SIZE: `__groupcount` is the kildetype headings'.
        // Read off the label naming this row, since Måltider hangs open inside it with a count of
        // its own and a descendant search would count that one too.
        var naming = row.Children.Single(child => child.TagName is "LABEL");

        Assert.Single(naming.QuerySelectorAll(".munin-explorer-filters__count"));
        Assert.Empty(naming.QuerySelectorAll(".munin-explorer-filters__groupcount"));
    }

    /// <summary>Two filters answers, so a tree held against the first cannot be drawn from twice.</summary>
    private sealed class RefreshingFacetsClient(FilterOptions first, FilterOptions next)
        : EmptyMuninExplorerClient
    {
        /// <summary>Answer this refresh, and every one after it, with the second payload.</summary>
        public bool Refreshed { get; set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(OnePage(Variable("1. Tale", "KODE")));

        public override Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Refreshed ? next : first);
    }

    [Fact]
    public void Variabelgrupper_WhenASecondFiltersAnswerArrives_ThenTheTreeIsBuiltFromThatOne()
    {
        // The tree is held against the answer it was built from rather than walked once per caller,
        // so what releases it is another answer arriving — hold it any longer and the panel draws a
        // catalogue the reader has already narrowed away from, counts and all.
        var client = new RefreshingFacetsClient(FacetsWithDatasamlinger(), FacetsWithVariabelgrupper());
        var cut = RenderWith(client);

        ExpandBranches(cut);

        Assert.Empty(FilterPanelRows(cut, "Kosthold"));

        client.Refreshed = true;
        ClickFacet(cut, "Vis historiske");

        ExpandBranches(cut);

        Assert.Single(FilterPanelRows(cut, "Kosthold"));
    }

    // ---- sibling order in the kilde tree (Fhi.Metadata-vc789) ----

    /// <summary>K_KK after a curator moved Cancer to the top, every child straight off the kilde.</summary>
    /// <remarks><paramref name="countOffset"/> moves every count, so a second answer is told apart
    /// from the first by the numbers beside the rows.</remarks>
    private static FilterOptions RankedKildeKk(int countOffset = 0)
    {
        var scope = SiblingOrderFixtures.ManualCancerFirst();
        var kilde = SiblingOrderFixtures.KildeKkId;
        var count = countOffset;

        return new FilterOptions
        {
            KildeTyper = [new() { Value = "biobank", DisplayName = "Biobank", Count = 1 }],
            Kilder = [new() { Id = kilde, Name = "K_KK", KildeType = "biobank", Count = 20 + countOffset }],
            Delkilder =
            [
                .. scope.Delkilder.Select(wave => new DelkildeFacet
                {
                    Id = wave.Id, Name = wave.Name, KildeId = kilde, Count = ++count,
                    DisplayOrder = wave.DisplayOrder
                })
            ],
            Datasamlinger =
            [
                .. scope.Datasamlinger.Select(datasamling => new DatasamlingFacet
                {
                    Id = datasamling.Id, Name = datasamling.Name, KildeId = kilde, Count = ++count,
                    DisplayOrder = datasamling.DisplayOrder
                })
            ]
        };
    }

    /// <summary>The names of the rows drawn under the kilde reading <paramref name="kilde"/>, in drawn order.</summary>
    private static IReadOnlyList<string> KildeChildNames(IRenderedComponent<VariableSearch> cut, string kilde)
    {
        ExpandBranches(cut);

        return [.. Assert.Single(FilterPanelRows(cut, kilde)).QuerySelectorAll("li")
            .Select(row => FacetName(row.QuerySelector("label")!).TextContent)];
    }

    [Fact]
    public void KildeTree_WhenFiltersRankADatasamlingAheadOfTheWaves_ThenK_KKIsDrawnInTheResolvedOrder()
    {
        // Builder order proves nothing about the page if the panel regroups by kind on the way out;
        // Cancer ranks ahead of every wave, so a kind-first regroup fails here.
        var cut = RenderWith(new FilteringClient(OnePage(), RankedKildeKk()));

        Assert.Equal(SiblingOrderFixtures.ManualCancerFirst().Expected, KildeChildNames(cut, "K_KK"));
    }

    [Fact]
    public void KildeTree_WhenAFilterIsAppliedAndANewAnswerArrives_ThenOrderSelectionAndCountsHold()
    {
        // Ordering only rearranges nodes the builder already placed, so a tick — which rebuilds the
        // tree from the cross-filtered answer — keeps the row ticked, under its kilde and in rank,
        // with the new answer's own count beside it.
        var client = new RefreshingFacetsClient(RankedKildeKk(), RankedKildeKk(countOffset: 100));
        var cut = RenderWith(client);

        Assert.Contains("2", FacetCount(cut, "Wave 2"), StringComparison.Ordinal);

        client.Refreshed = true;
        ClickFacet(cut, "Wave 2");

        Assert.Equal(SiblingOrderFixtures.ManualCancerFirst().Expected, KildeChildNames(cut, "K_KK"));
        Assert.True(FacetChosen(cut, "Wave 2"));
        Assert.Equal(["Wave 2"], Chips(cut));
        Assert.Contains("102", FacetCount(cut, "Wave 2"), StringComparison.Ordinal);
        Assert.Contains("107", FacetCount(cut, "Death"), StringComparison.Ordinal);
    }

    // ---- one selection across both surfaces (Fhi.Metadata-km3zb) ----

    /// <summary>The standalone facet, told apart from the kilde tree it shares its ids with.</summary>
    /// <remarks>
    /// Both surfaces draw a row per chosen group, so every assertion below says which one it read.
    /// A <c>&lt;details&gt;</c> renders its contents whether or not it is open, so this needs no press.
    /// </remarks>
    private static IElement StandaloneFacet(IRenderedComponent<VariableSearch> cut) =>
        Disclosures(cut)
            .Single(facet => facet.FirstElementChild!.TextContent.Trim()
                                  .StartsWith("Variabelgruppe", StringComparison.Ordinal));

    /// <summary>The checkbox on the one row of <paramref name="surface"/> naming <paramref name="label"/>.</summary>
    private static IElement SurfaceBox(IElement surface, string label) =>
        Assert.Single(
                surface.QuerySelectorAll("li"),
                row => RowWords(row).StartsWith(label, StringComparison.Ordinal))
            .QuerySelector("input[type=checkbox]")!;

    /// <summary>Tick or untick a checkbox, the way the browser reports a press on one.</summary>
    private static void Press(IElement box) => box.Change(!box.HasAttribute("checked"));

    /// <summary>One group on both surfaces and one the standalone facet opts out of.</summary>
    private static FilterOptions FacetsWithBothSurfaces() => FacetsWithDatasamlinger() with
    {
        Variabelgrupper = [Variabelgruppe(Nutrition, "Kosthold", [], count: 5)],
        HierarchyVariabelgrupper =
        [
            Variabelgruppe(Nutrition, "Kosthold", [Under(Tromso, datasamling: Tromso1)], count: 5),
            Variabelgruppe(Meals, "Måltider", [Under(Tromso, datasamling: Tromso1)],
                   filter: VariabelgruppeFacet.StandaloneFacetOptOut, count: 3)
        ]
    };

    [Fact]
    public void Variabelgrupper_WhenOneIsTickedInTheKildeTree_ThenItsDatasamlingAndKildeAreHalfTickedAndSaySo()
    {
        // Robin's choice for ADO 121689 (Fhi.Metadata-cjezd), as helsedata.no draws it: the levels above a
        // scoped tick are marked for the half-tick and say it in words, while neither is chosen itself.
        var client = new FilteringClient(OnePage(), FacetsWithBothSurfaces());
        var cut = RenderWith(client);
        ExpandBranches(cut);

        Press(SurfaceBox(KildeFacet(cut), "Kosthold"));

        Assert.Equal([new VariabelgruppeScope(Nutrition, Tromso1)], client.SearchFilter!.VariabelgruppeScopes);
        foreach (var level in new[] { "Tromsøundersøkelsen", "Tromsø 1" })
        {
            var box = SurfaceBox(KildeFacet(cut), level);
            Assert.Equal("true", box.GetAttribute("data-mixed"));
            Assert.False(box.HasAttribute("checked"));
            Assert.Contains("(1 valgt under)", box.ParentElement!.TextContent, StringComparison.Ordinal);
        }

        Assert.Null(SurfaceBox(KildeFacet(cut), "Kosthold").GetAttribute("data-mixed"));
        Assert.Contains(JSInterop.Invocations, call => call.Identifier == "markMixed");

        // Unticked again, nothing is half-ticked.
        Press(SurfaceBox(KildeFacet(cut), "Kosthold"));

        Assert.Empty(client.SearchFilter!.VariabelgruppeScopes);
        Assert.Empty(KildeFacet(cut).QuerySelectorAll("input[data-mixed]"));
        Assert.DoesNotContain("valgt under", KildeFacet(cut).TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void KildeTree_WhenADatasamlingAndAGroupUnderAnotherAreTicked_ThenTheListAndTheCountsAskForTreeTicksOr()
    {
        // «Alt som er krysset av»: ticks in different branches are OR'ed (Fhi.Metadata-emsc0.1.1).
        var client = new FilteringClient(OnePage(), FacetsWithBothSurfaces());
        var cut = RenderWith(client);
        ExpandBranches(cut);

        Press(SurfaceBox(KildeFacet(cut), "Fjerde runde"));

        // One tick reads the same either way, so nothing extra is sent.
        Assert.DoesNotContain("treeTicks", client.SearchFilter!.ToQueryString(), StringComparison.Ordinal);

        Press(SurfaceBox(KildeFacet(cut), "Kosthold"));

        Assert.Equal([Tromso4Round], client.SearchFilter!.DatasamlingIds);
        Assert.Equal([new VariabelgruppeScope(Nutrition, Tromso1)], client.SearchFilter.VariabelgruppeScopes);
        Assert.Contains("treeTicks=or", client.SearchFilter.ToQueryString(), StringComparison.Ordinal);
        Assert.Contains("treeTicks=or", client.FacetFilter!.ToQueryString(), StringComparison.Ordinal);
    }

    [Fact]
    public void KildeTree_WhenAKildeRowIsTicked_ThenTheFilterOrsTheTree()
    {
        var client = new FilteringClient(OnePage(), FacetsWithBothSurfaces());
        var cut = RenderWith(client, p => p.Add(x => x.Filter, new VariableFilter { DatasamlingIds = [Tromso1] }));

        Press(SurfaceBox(KildeFacet(cut), "Tromsøundersøkelsen"));

        Assert.True(client.SearchFilter!.OrTreeTicks);
    }

    [Fact]
    public void KildeTree_WhenAChipIsRemovedOrTheStandaloneGroupFacetIsTicked_ThenAnAndedTreeStaysAnded()
    {
        // Neither is a tick in the tree, so a hand-over's ANDed ticks must not turn into an OR (Fhi.Metadata-emsc0.1.1).
        var anded = new VariableFilter { KildeIds = [Tromso], DatasamlingIds = [Tromso1, Tromso4Round] };
        var client = new FilteringClient(OnePage(), FacetsWithBothSurfaces());
        var cut = RenderWith(client, p => p.Add(x => x.Filter, anded));
        ExpandBranches(cut);

        RemoveChip(cut, "Fjerde runde");
        Assert.False(client.SearchFilter!.OrTreeTicks);
        Assert.Equal([Tromso1], client.SearchFilter.DatasamlingIds);

        Press(SurfaceBox(StandaloneFacet(cut), "Kosthold"));
        Assert.False(client.SearchFilter!.OrTreeTicks);
        Assert.Equal([Nutrition], client.SearchFilter.VariabelgruppeIds);

        // The kilde chip shares its value with the tree's row, whose toggle alone ticks.
        RemoveChip(cut, "Tromsøundersøkelsen");
        Assert.False(client.SearchFilter!.OrTreeTicks);
        Assert.Empty(client.SearchFilter.KildeIds);
    }

    [Fact]
    public void Variabelgrupper_WhenAScopedTickWouldPassTheCap_ThenItIsRefusedWithAMessageThatTheNextFilterChangeClears()
    {
        // The API refuses the whole search past MaxVariabelgruppeScopes, so the 51st tick is not sent;
        // without a word the box just stayed unticked. Runa's scopeLimitReached hint. (Fhi.Metadata-9s75x)
        var full = VariableFilter.None with
        {
            VariabelgruppeScopes =
                [.. Enumerable.Range(0, VariableFilter.MaxVariabelgruppeScopes).Select(_ => new VariabelgruppeScope(Guid.NewGuid(), Tromso1))]
        };
        var client = new FilteringClient(OnePage(), FacetsWithBothSurfaces());
        var cut = RenderWith(client, p => p.Add(x => x.Filter, full));
        ExpandBranches(cut);
        Assert.Null(KildeFacet(cut).QuerySelector("p.infobox"));

        Press(SurfaceBox(KildeFacet(cut), "Kosthold"));

        Assert.Equal(full.VariabelgruppeScopes, client.SearchFilter!.VariabelgruppeScopes);
        var message = Assert.Single(KildeFacet(cut).QuerySelectorAll("p.infobox"));
        Assert.Equal("status", message.GetAttribute("role"));
        Assert.Contains($"opptil {VariableFilter.MaxVariabelgruppeScopes} variabelgrupper", message.TextContent);

        // An accepted change, here the group chosen everywhere from the standalone facet, retires it.
        Press(SurfaceBox(StandaloneFacet(cut), "Kosthold"));

        Assert.Equal([Nutrition], client.SearchFilter!.VariabelgruppeIds);
        Assert.Null(KildeFacet(cut).QuerySelector("p.infobox"));
    }

    [Fact]
    public void Variabelgrupper_WhenOneIsTickedInTheKildeTree_ThenItIsScopedAndTheStandaloneFacetStaysGlobal()
    {
        // The tree tick means "this group, here"; the standalone facet means "this group, anywhere",
        // so it stays unticked. One chip all the same, since a chip names the group. (Fhi.Metadata-59dh0)
        var client = new FilteringClient(OnePage(), FacetsWithBothSurfaces());
        var cut = RenderWith(client);

        ExpandBranches(cut);
        Press(SurfaceBox(KildeFacet(cut), "Kosthold"));

        Assert.Empty(client.SearchFilter!.VariabelgruppeIds);
        Assert.Equal([new VariabelgruppeScope(Nutrition, Tromso1)], client.SearchFilter!.VariabelgruppeScopes);
        Assert.Equal(client.SearchFilter, client.FacetFilter);
        Assert.False(SurfaceBox(StandaloneFacet(cut), "Kosthold").HasAttribute("checked"));
        Assert.Equal(["Kosthold"], Chips(cut));
        Assert.Contains("Variabelgruppe (1)", FacetHeadings(cut));

        // Ticking the standalone facet chooses the group everywhere, which supersedes the placement.
        Press(SurfaceBox(StandaloneFacet(cut), "Kosthold"));

        Assert.Equal([Nutrition], client.SearchFilter!.VariabelgruppeIds);
        Assert.Empty(client.SearchFilter!.VariabelgruppeScopes);
        Assert.Equal(["Kosthold"], Chips(cut));

        Press(SurfaceBox(StandaloneFacet(cut), "Kosthold"));

        Assert.Empty(client.SearchFilter!.VariabelgruppeIds);
        Assert.Empty(Chips(cut));
    }

    [Fact]
    public void Variabelgrupper_WhenOneIsTickedInTheStandaloneFacet_ThenTheKildeTreeTicksWithIt()
    {
        // The same claim from the other side, because either surface alone passes against the
        // other's failure: one writing a selection the other cannot read is still two selections.
        var client = new FilteringClient(OnePage(), FacetsWithBothSurfaces());
        var cut = RenderWith(client);

        ExpandBranches(cut);
        Press(SurfaceBox(StandaloneFacet(cut), "Kosthold"));

        Assert.Equal([Nutrition], client.SearchFilter!.VariabelgruppeIds);
        Assert.True(SurfaceBox(KildeFacet(cut), "Kosthold").HasAttribute("checked"));
        Assert.Equal(["Kosthold"], Chips(cut));

        Press(SurfaceBox(KildeFacet(cut), "Kosthold"));

        Assert.Empty(client.SearchFilter!.VariabelgruppeIds);
        Assert.False(SurfaceBox(StandaloneFacet(cut), "Kosthold").HasAttribute("checked"));
        Assert.Empty(Chips(cut));
    }

    [Fact]
    public void Variabelgrupper_WhenAnOptedOutGroupIsTickedInTheTree_ThenItNeverReachesTheOtherFacet()
    {
        // The opt-out is the standalone facet's rule, and selecting a group is not a way round it:
        // a ticked id appearing there would offer the reader a filter the API says they may not
        // have. The tree is the one control over it, and stays one. (Fhi.Metadata-fbe3w)
        var client = new FilteringClient(OnePage(), FacetsWithBothSurfaces());
        var cut = RenderWith(client);

        ExpandBranches(cut);
        Press(SurfaceBox(KildeFacet(cut), "Måltider"));

        Assert.Equal([new VariabelgruppeScope(Meals, Tromso1)], client.SearchFilter!.VariabelgruppeScopes);
        Assert.DoesNotContain("Måltider", StandaloneFacet(cut).TextContent, StringComparison.Ordinal);
        Assert.Equal(["Måltider"], Chips(cut));

        Press(SurfaceBox(KildeFacet(cut), "Måltider"));

        Assert.Empty(client.SearchFilter!.VariabelgruppeScopes);
        Assert.Empty(Chips(cut));
    }

    /// <summary>The opt-out's real shape: the standalone facet lists the group only to carry an
    /// offered one under it, while the kilde tree offers the group itself.</summary>
    private static FilterOptions FacetsWithAnOptedOutContainer() => FacetsWithDatasamlinger() with
    {
        Variabelgrupper =
        [
            Variabelgruppe(Meals, "Måltider", [],
                   filter: VariabelgruppeFacet.StandaloneFacetOptOut, count: 3),
            Variabelgruppe(Serum, "Serum", [], parent: Meals, count: 1)
        ],
        HierarchyVariabelgrupper =
        [
            Variabelgruppe(Meals, "Måltider", [Under(Tromso, datasamling: Tromso1)],
                   filter: VariabelgruppeFacet.StandaloneFacetOptOut, count: 3)
        ]
    };

    [Fact]
    public void Variabelgrupper_WhenATickedOptedOutGroupIsAContainerInTheFacet_ThenItGetsNoCheckboxThere()
    {
        // The shape the payload really takes, and the one the two surfaces can visibly disagree in:
        // the facet has to keep naming the group to nest the offered one under it, and ticking it in
        // the tree must still not grow it a checkbox the API says the reader may not have.
        var client = new FilteringClient(OnePage(), FacetsWithAnOptedOutContainer());
        var cut = RenderWith(client);

        ExpandBranches(cut);
        Press(SurfaceBox(KildeFacet(cut), "Måltider"));

        Assert.Equal([new VariabelgruppeScope(Meals, Tromso1)], client.SearchFilter!.VariabelgruppeScopes);

        var container = Assert.Single(
            StandaloneFacet(cut).QuerySelectorAll("li"),
            row => RowWords(row).StartsWith("Måltider", StringComparison.Ordinal));

        // A <label> is what a checkbox hangs in, so its absence is the row having no control at all
        // — and the child below it is still offered, which is why the row is drawn.
        Assert.DoesNotContain(container.Children, child => child.TagName == "LABEL");
        Assert.NotNull(SurfaceBox(StandaloneFacet(cut), "Serum"));

        // The tree's own box, the chip and the folded facet's count are the three that must agree.
        Assert.True(SurfaceBox(KildeFacet(cut), "Måltider").HasAttribute("checked"));
        Assert.Equal(["Måltider"], Chips(cut));
        Assert.Contains("Variabelgruppe (1)", FacetHeadings(cut));
    }

    [Fact]
    public void Variabelgrupper_WhenTheTwoCollectionsNameOneIdDifferently_ThenTheFacetsCopyNamesTheChipAndTheTrail()
    {
        // Copies of one id differ in name as well as in parent (Fhi.Metadata-l9l2n.82). The chip,
        // the trail step and the standalone facet's checkbox are three controls over one filter, so
        // they read one list; the tree draws its rows from its own collection and keeps its name.
        var facets = FacetsWithDatasamlinger() with
        {
            Variabelgrupper = [Variabelgruppe(Nutrition, "Kosthold", [], count: 5)],
            HierarchyVariabelgrupper =
            [
                Variabelgruppe(Environment, "Miljø", [Under(Tromso, datasamling: Tromso1)], count: 2),
                Variabelgruppe(Nutrition, "Måltidsvaner", [Under(Tromso, datasamling: Tromso1)],
                       parent: Environment, count: 5)
            ]
        };

        var client = new FilteringClient(OnePage(), facets);
        var cut = RenderWith(client);

        ExpandBranches(cut);
        Press(SurfaceBox(KildeFacet(cut), "Måltidsvaner"));

        Assert.Equal([new VariabelgruppeScope(Nutrition, Tromso1)], client.SearchFilter!.VariabelgruppeScopes);
        Assert.Equal(["Kosthold"], Chips(cut));
        Assert.Equal("Kosthold", Crumbs(cut)[^1].TextContent);
    }

    [Fact]
    public void Variabelgrupper_WhenTheFacetItselfHoldsTwoCopiesOfOneId_ThenTheChipAndTheTrailReadTheSameCopy()
    {
        // The shape the order turns on: OnePerId prefers the parented copy, so a trail step reading
        // the collection raw would take the first listed and spell one filter the other way from
        // the chip and the checkbox beside it. (Fhi.Metadata-l9l2n.82)
        var facets = FacetsWithDatasamlinger() with
        {
            Variabelgrupper =
            [
                Variabelgruppe(Nutrition, "Kosthold", [], count: 5),
                Variabelgruppe(Environment, "Miljø", [], count: 2),
                Variabelgruppe(Nutrition, "Måltidsvaner", [], parent: Environment, count: 5)
            ]
        };

        var client = new FilteringClient(OnePage(), facets);
        var cut = RenderWith(client);

        ExpandBranches(cut);
        Press(SurfaceBox(StandaloneFacet(cut), "Måltidsvaner"));

        Assert.Equal([Nutrition], client.SearchFilter!.VariabelgruppeIds);
        Assert.Equal(["Måltidsvaner"], Chips(cut));
        Assert.Equal("Måltidsvaner", Crumbs(cut)[^1].TextContent);
    }

    [Fact]
    public void Variabelgrupper_WhenADeepLinkNamesAnOptedOutGroup_ThenTheTreeTicksItAndTheFacetOmitsIt()
    {
        // A shared link carries ids and knows nothing of the opt-out, so restoring one has to reach
        // the surface that offers it — and the trail has to name it out of the tree's own
        // collection, the facet list it is absent from having been the only lookup.
        var client = new FilteringClient(OnePage(), FacetsWithBothSurfaces());
        var cut = RenderFiltered(client, new VariableFilter { VariabelgruppeIds = [Meals] });

        Assert.Equal([Meals], client.SearchFilter!.VariabelgruppeIds);

        ExpandBranches(cut);

        Assert.True(SurfaceBox(KildeFacet(cut), "Måltider").HasAttribute("checked"));
        Assert.DoesNotContain("Måltider", StandaloneFacet(cut).TextContent, StringComparison.Ordinal);
        Assert.Equal(["Måltider"], Chips(cut));
        Assert.Contains("Variabelgruppe (1)", FacetHeadings(cut));
        Assert.Equal("Måltider", Crumbs(cut)[^1].TextContent);
    }

    [Fact]
    public void Variabelgrupper_WhenAnOptedOutGroupsChipIsRemoved_ThenTheKildeTreeCheckboxClears()
    {
        // The chip and the tree's checkbox are two controls over one id, so a removal that left the
        // box ticked would show a filter still in force that nothing was narrowing by.
        var client = new FilteringClient(OnePage(), FacetsWithBothSurfaces());
        var cut = RenderFiltered(client, new VariableFilter { VariabelgruppeIds = [Meals] });

        ExpandBranches(cut);
        RemoveChip(cut, "Måltider");

        Assert.Empty(client.SearchFilter!.VariabelgruppeIds);
        Assert.Empty(Chips(cut));
        Assert.False(SurfaceBox(KildeFacet(cut), "Måltider").HasAttribute("checked"));
    }

    [Fact]
    public void Variabelgrupper_WhenABranchIsShutAndReopened_ThenTheSelectionAndItsOneChipStand()
    {
        // Expansion is the panel's own state and selection is the filter's: a fold that dropped a
        // tick would take a filter off with no control having said so, and the reader's only sign
        // of it would be the result count moving.
        var client = new FilteringClient(OnePage(), FacetsWithBothSurfaces());
        var cut = RenderWith(client);

        ExpandBranches(cut);
        Press(SurfaceBox(KildeFacet(cut), "Kosthold"));

        Branch(cut, "Tromsø 1").Click();

        Assert.DoesNotContain("Kosthold", KildeFacet(cut).TextContent, StringComparison.Ordinal);
        Assert.Equal(["Kosthold"], Chips(cut));
        Assert.Equal([new VariabelgruppeScope(Nutrition, Tromso1)], client.SearchFilter!.VariabelgruppeScopes);

        Branch(cut, "Tromsø 1").Click();

        Assert.True(SurfaceBox(KildeFacet(cut), "Kosthold").HasAttribute("checked"));
        Assert.Equal(["Kosthold"], Chips(cut));
    }

    /// <summary>One group drawn under two datasamlinger of one kilde.</summary>
    private static FilterOptions FacetsWithOneGroupAtTwoPlacements() => FacetsWithDatasamlinger() with
    {
        Variabelgrupper = [],
        HierarchyVariabelgrupper =
        [
            Variabelgruppe(TestResults, "Prøvesvar",
                   [Under(Tromso, datasamling: Tromso1), Under(Tromso, Tromso4, Tromso4Round)], count: 6)
        ]
    };

    /// <summary>Row 0 is the Tromsø 4 placement, drawn under its delkilde before Tromsø 1.</summary>
    private static IElement PlacementBox(IRenderedComponent<VariableSearch> cut, int placement) =>
        FilterPanelRows(cut, "Prøvesvar")[placement].QuerySelector("input[type=checkbox]")!;

    [Fact]
    public void Variabelgrupper_WhenOneIsDrawnAtTwoPlacements_ThenEachTicksOnItsOwnAndOneChipStands()
    {
        // The #6191 shape: a group ticked under one datasamling filtered it in every datasamling of
        // the kilde. Each placement is its own scoped selection now, as in Runa, while the chip
        // names the group once. (Fhi.Metadata-59dh0)
        var client = new FilteringClient(OnePage(), FacetsWithOneGroupAtTwoPlacements());
        var cut = RenderWith(client);

        ExpandBranches(cut);

        Assert.Equal(2, FilterPanelRows(cut, "Prøvesvar").Count);

        Press(PlacementBox(cut, 0));

        Assert.Empty(client.SearchFilter!.VariabelgruppeIds);
        Assert.Equal([new VariabelgruppeScope(TestResults, Tromso4Round)], client.SearchFilter!.VariabelgruppeScopes);
        Assert.Equal(client.SearchFilter, client.FacetFilter);
        Assert.True(PlacementBox(cut, 0).HasAttribute("checked"));
        Assert.False(PlacementBox(cut, 1).HasAttribute("checked"));
        Assert.Equal(["Prøvesvar"], Chips(cut));

        Press(PlacementBox(cut, 1));

        Assert.Equal(
            [new VariabelgruppeScope(TestResults, Tromso4Round), new VariabelgruppeScope(TestResults, Tromso1)],
            client.SearchFilter!.VariabelgruppeScopes);
        Assert.Equal(["Prøvesvar"], Chips(cut));

        // The chip stands for the group, so it takes both placements off.
        RemoveChip(cut, "Prøvesvar");

        Assert.Empty(client.SearchFilter!.VariabelgruppeScopes);
        Assert.False(PlacementBox(cut, 0).HasAttribute("checked"));
        Assert.False(PlacementBox(cut, 1).HasAttribute("checked"));
    }

    [Fact]
    public void Variabelgrupper_WhenALinkCarriesAScope_ThenOnlyThatPlacementIsTicked()
    {
        // A shared link reproduces the scoped result, not the global one. (Fhi.Metadata-59dh0)
        var client = new FilteringClient(OnePage(), FacetsWithOneGroupAtTwoPlacements());
        var cut = RenderFiltered(client, new VariableFilter
        {
            VariabelgruppeScopes = [new VariabelgruppeScope(TestResults, Tromso4Round)]
        });

        ExpandBranches(cut);

        Assert.Equal([new VariabelgruppeScope(TestResults, Tromso4Round)], client.SearchFilter!.VariabelgruppeScopes);
        Assert.True(PlacementBox(cut, 0).HasAttribute("checked"));
        Assert.False(PlacementBox(cut, 1).HasAttribute("checked"));
        Assert.Equal(["Prøvesvar"], Chips(cut));
        Assert.Equal("Prøvesvar", Crumbs(cut)[^1].TextContent);
    }

    [Fact]
    public void Variabelgrupper_WhenAnOlderLinkCarriesABareId_ThenItStillMeansEveryPlacement()
    {
        // Links made before scopes existed keep their meaning: every placement ticked, and unticking
        // any of them takes the one global filter off.
        var client = new FilteringClient(OnePage(), FacetsWithOneGroupAtTwoPlacements());
        var cut = RenderFiltered(client, new VariableFilter { VariabelgruppeIds = [TestResults] });

        ExpandBranches(cut);

        Assert.True(PlacementBox(cut, 0).HasAttribute("checked"));
        Assert.True(PlacementBox(cut, 1).HasAttribute("checked"));

        Press(PlacementBox(cut, 1));

        Assert.Empty(client.SearchFilter!.VariabelgruppeIds);
        Assert.Empty(client.SearchFilter!.VariabelgruppeScopes);
    }

    [Fact]
    public void Variabelgrupper_WhenTheTrailNarrowsAboveAScopedTick_ThenTheScopeGoesWithIt()
    {
        // A step above the variabelgruppe level clears what is under it, scoped ticks included, or a
        // filter would stay in force with no step and no chip naming it.
        var client = new FilteringClient(OnePage(), FacetsWithOneGroupAtTwoPlacements());
        var cut = RenderFiltered(client, new VariableFilter
        {
            KildeIds = [Tromso],
            VariabelgruppeScopes = [new VariabelgruppeScope(TestResults, Tromso1)]
        });

        Crumbs(cut)[0].Click();

        Assert.Equal([Tromso], client.SearchFilter!.KildeIds);
        Assert.Empty(client.SearchFilter!.VariabelgruppeScopes);
    }

    [Fact]
    public void Branches_WhenOneIsOpened_ThenItSaysSoWhereAScreenReaderReadsIt()
    {
        // aria-expanded on a real <button>, which is what makes it keyboard-operable with no keydown
        // handler of its own — and aria-controls only while there is a list to point at, a
        // reference to an absent id being an ARIA error rather than a relationship.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithDatasamlinger()));

        var shut = BranchDisclosure(KildeTypeGroups(cut)[1]);

        Assert.Equal("BUTTON", shut.TagName.ToUpperInvariant());
        Assert.Equal("button", shut.GetAttribute("type"));
        Assert.Equal("Vis nivåene under Biobank", AccessibleName.Of(shut));
        Assert.False(shut.HasAttribute("aria-controls"));

        shut.Click();

        var open = BranchDisclosure(KildeTypeGroups(cut)[1]);

        Assert.Equal("true", open.GetAttribute("aria-expanded"));
        Assert.Equal("Skjul nivåene under Biobank", AccessibleName.Of(open));

        var controls = open.GetAttribute("aria-controls");

        Assert.False(string.IsNullOrEmpty(controls));
        Assert.Equal("UL", cut.Find($"#{controls}").TagName.ToUpperInvariant());
    }

    [Fact]
    public void Branches_WhenAKildetypeSpellsItselfWithCharactersAnIdCannotHold_ThenAriaControlsStillResolves()
    {
        // A kildetype group's key ends in whatever the API spells that kildetype with. A space in
        // an id makes aria-controls name two ids and find neither, which is a relationship lost
        // with nothing on screen or in a log to say so. (Fhi.Metadata-adog5)
        var facets = Facets() with
        {
            KildeTyper =
            [
                new() { Value = "kilde register", DisplayName = "Med mellomrom", Count = 1 },
                new() { Value = "kilde-register", DisplayName = "Med bindestrek", Count = 1 }
            ],
            Kilder =
            [
                new() { Id = Dodsarsak, Name = "Dødsårsaksregisteret", KildeType = "kilde register", Count = 1 },
                new() { Id = Tromso, Name = "Tromsøundersøkelsen", KildeType = "kilde-register", Count = 1 }
            ]
        };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        List<string> ids = [];

        for (var group = 0; group < KildeTypeGroups(cut).Count; group++)
        {
            BranchDisclosure(KildeTypeGroups(cut)[group]).Click();
            ids.Add(BranchDisclosure(KildeTypeGroups(cut)[group]).GetAttribute("aria-controls")!);
        }

        Assert.Equal(2, ids.Count);
        Assert.All(ids, id => Assert.DoesNotContain(" ", id, StringComparison.Ordinal));
        Assert.All(ids, id => Assert.Equal("UL", cut.Find($"#{id}").TagName.ToUpperInvariant()));

        // And two kildetyper differing only in punctuation are two ids: folding them onto one would
        // point both disclosures at the same list and duplicate the id in the page.
        Assert.Equal(2, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Branches_WhenTheReaderIsEnglish_ThenTheDisclosureIsNamedInEnglish()
    {
        // The name is prose this package writes, so it follows Language rather than the catalogue —
        // the node's own name inside it is the catalogue's and is left alone.
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithDatasamlinger()),
                             b => b.Add(c => c.Language, "en"));

        Assert.Equal("Show the levels under Biobank", AccessibleName.Of(Branch(cut, "Biobank")));
    }

    [Theory]
    [InlineData("en", "en", "Show the levels under", "Hide the levels under")]
    [InlineData("nb-NO", "no", "Vis nivåene under", "Skjul nivåene under")]
    public void Branches_WhenACatalogueNameLabelsTheDisclosure_ThenEachPartKeepsItsLanguage(
        string language, string uiLanguage, string expand, string collapse)
    {
        var cut = RenderWith(new FilteringClient(OnePage(), FacetsWithDatasamlinger()),
                             b => b.Add(c => c.Language, language));
        ExpandBranches(cut);
        var button = Branch(cut, "Tromsøundersøkelsen");
        var ids = button.GetAttribute("aria-labelledby")!.Split(' ');

        Assert.False(button.HasAttribute("aria-label"));
        Assert.Equal(2, ids.Length);
        Assert.Equal(uiLanguage, cut.Find($"#{ids[0]}").GetAttribute("lang"));
        Assert.Equal("no", cut.Find($"#{ids[1]}").GetAttribute("lang"));
        Assert.Equal("Tromsøundersøkelsen", cut.Find($"#{ids[1]}").TextContent);
        Assert.Equal($"{collapse} Tromsøundersøkelsen", AccessibleName.Of(button));

        button.Click();

        button = Branch(cut, "Tromsøundersøkelsen");
        Assert.Equal($"{expand} Tromsøundersøkelsen", AccessibleName.Of(button));
        Assert.Equal(ids, button.GetAttribute("aria-labelledby")!.Split(' '));
        var allIds = cut.FindAll("[id]").Select(element => element.Id).ToList();
        Assert.Equal(allIds.Count, allIds.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Branches_WhenOneIsToggled_ThenNothingIsFetchedAndNoFilterMoves()
    {
        // The whole promise of the control: a reader can look inside a kilde without filtering on
        // it, and the tree is drawn from the filters answer the panel already had — so opening a
        // branch asks the API for nothing, a hierarchy call included.
        var client = new FilteringClient(OnePage(), FacetsWithDatasamlinger());
        var cut = RenderWith(client);

        var searches = client.SearchCalls;
        var facets = client.FacetCalls;

        ExpandBranches(cut);
        Branch(cut, "Tromsøundersøkelsen").Click();

        Assert.Equal(searches, client.SearchCalls);
        Assert.Equal(facets, client.FacetCalls);
        Assert.Equal(0, client.HierarchyCalls);
        Assert.Equal(0, client.SearchFilter?.ActiveCount ?? 0);
        Assert.Empty(Chips(cut));
        Assert.Empty(cut.FindAll(".munin-explorer-filters input[type=checkbox][checked]"));
    }

    [Fact]
    public void Branches_WhenAChosenValuesBranchIsShutAndReopened_ThenItIsStillChosen()
    {
        // Selection lives in the filter and expansion in the panel, and the two must not be
        // coupled: a reader tidying the tree away would otherwise drop the filter with it.
        var client = new FilteringClient(OnePage(), FacetsWithDatasamlinger());
        var cut = RenderWith(client);

        ClickFacet(cut, "Fjerde runde");

        Assert.Equal(["Fjerde runde"], Chips(cut));

        Branch(cut, "Tromsøundersøkelsen").Click();

        // Out of sight and still narrowing: the chip over the results and the facet's own count are
        // both read off the payload rather than off what is drawn. (Fhi.Metadata-uidue)
        Assert.DoesNotContain("Fjerde runde", FilterPanel(cut).TextContent, StringComparison.Ordinal);
        Assert.Equal(["Fjerde runde"], Chips(cut));
        Assert.Equal("Kilde (1)", KildeHeading(cut));

        Branch(cut, "Tromsøundersøkelsen").Click();
        ExpandBranches(cut);

        Assert.True(FacetChosen(cut, "Fjerde runde"));
        Assert.Equal([Tromso4Round], client.SearchFilter?.DatasamlingIds);
    }

    [Fact]
    public void Branches_WhenTheCatalogueIsLarge_ThenAShutPanelDrawsTheCappedKilderAndAnOpenKildeOnlyItsOwn()
    {
        // The crowding argument this bead was held over, measured on a payload of its own rather
        // than on a catalogue total that moves: with one kildetype its heading is lifted away, so
        // the reader lands on the kilder — and opening one costs that kilde's list and no other's.
        var facets = ManyDatasamlinger();
        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        var kilder = facets.Kilder.Count;
        var each = facets.Datasamlinger.Count / kilder;

        Assert.Equal(FacetLimits.FacetSearchThreshold, KildeTypeGroups(cut).Count);
        Assert.True(kilder > FacetLimits.FacetSearchThreshold, "the payload has to outrun the cap");
        Assert.DoesNotContain("Datasamling ", FilterPanel(cut).TextContent, StringComparison.Ordinal);

        var shut = RowsInThePanel(cut);

        Branch(cut, "Kilde 7").Click();

        Assert.Equal(shut + each, RowsInThePanel(cut));
        Assert.Contains("Datasamling 7-0", FilterPanel(cut).TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("Datasamling 8-0", FilterPanel(cut).TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Branches_WhateverTheFirstShutOneIs_ThenEverythingFocusableInItsRowIsItsOwnTwoControls(
        bool oneKildetype)
    {
        // The shape scripts/state-assertions.mjs counts, pinned on both payloads it can meet: with
        // one kildetype the heading is lifted away and the first shut branch is a kilde row with a
        // checkbox of its own, so a count that subtracts a fixed one for the disclosure is wrong.
        var cut = RenderWith(new FilteringClient(
            OnePage(), oneKildetype ? ManyDatasamlinger() : FacetsWithDatasamlinger()));

        var row = KildeTypeGroups(cut)[0];

        Assert.Equal(0, DisclosedControls(row));

        BranchDisclosure(row).Click();

        Assert.True(DisclosedControls(KildeTypeGroups(cut)[0]) > 0);
    }

    /// <summary>What one branch row holds that is the reader's to reach, and not the row's own.</summary>
    /// <remarks>
    /// The C# half of the browser assertion's own filter: everything deeper sits in a row of its
    /// own, so the row's disclosure and its checkbox are the two elements whose nearest
    /// <c>&lt;li&gt;</c> is this one. (Fhi.Metadata-adog5)
    /// </remarks>
    private static int DisclosedControls(AngleSharp.Dom.IElement row) =>
        row.QuerySelectorAll("a[href], button, input, select, textarea, [tabindex]:not([tabindex='-1'])")
            .Count(control => control.Closest("li") != row);

    [Fact]
    public void Branches_WhenTheCatalogueIsLargeAndEverythingIsOpened_ThenEveryDatasamlingIsReachable()
    {
        // The other end of the same fixture: Utvid alle has to reach the branches, or the control
        // that used to unfold the whole panel now unfolds the facets and stops at the tree.
        var facets = ManyDatasamlinger();
        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        ClickToolbar(cut, "Utvid alle");

        var drawn = FilterPanel(cut).QuerySelectorAll("li > label")
            .Count(label => label.TextContent.StartsWith("Datasamling ", StringComparison.Ordinal));

        Assert.Equal(facets.Datasamlinger.Count, drawn);
    }

    [Fact]
    public void Filter_WhenADatasamlingIsChosen_ThenBothEndpointsAreAskedWithIt()
    {
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWithDatasamlinger());
        var cut = RenderWith(client);

        ClickFacet(cut, "Tromsø 1");

        Assert.Equal([Tromso1], client.SearchFilter?.DatasamlingIds);
        Assert.Equal(client.SearchFilter, client.FacetFilter);
        Assert.True(FacetChosen(cut, "Tromsø 1"));
    }

    [Fact]
    public void Filter_WhenAFacetValueIsChosen_ThenTheSearchIsFetchedWithIt()
    {
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.Equal([Dodsarsak], client.SearchFilter?.KildeIds);
    }

    [Fact]
    public void Filter_WhenAFacetValueIsChosen_ThenTheCountsAreRefetchedWithTheSameNarrowing()
    {
        // The counts are cross-filtered. Asking the two endpoints with different narrowing is the
        // one way to put a list and a set of numbers on screen that describe different selections.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.Equal(client.SearchFilter, client.FacetFilter);
        Assert.Equal(2, client.FacetCalls); // the initial load, then the refresh
    }

    [Fact]
    public void Filter_WhenAChosenValueIsChosenAgain_ThenItIsRemovedRatherThanAddedTwice()
    {
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickFacet(cut, "Dødsårsaksregisteret");
        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.Empty(client.SearchFilter!.KildeIds);
        Assert.True(client.SearchFilter.IsEmpty);
    }

    [Fact]
    public void Filter_WhenAValueIsChosen_ThenItsCheckboxIsTicked()
    {
        // The checkbox's own `checked` is the whole state, which is why aria-pressed went with the
        // buttons: two mechanisms saying the same thing can disagree. (Fhi.Metadata-j0a2h)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        Assert.False(FacetChosen(cut, "Dødsårsaksregisteret"));

        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.True(FacetChosen(cut, "Dødsårsaksregisteret"));
    }

    [Fact]
    public void Filter_WhenASecondKildetypeIsChosen_ThenItReplacesTheFirstRatherThanJoiningIt()
    {
        // The API takes one kildetype, not a list. Two ticked boxes would promise a filter it
        // cannot express.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickFacet(cut, "Sentralt helseregister");
        ClickFacet(cut, "Biobank");

        Assert.Equal("biobank", client.SearchFilter?.KildeType);
        Assert.False(FacetChosen(cut, "Sentralt helseregister"));
    }

    [Fact]
    public void Filter_WhenTheChosenKildetypeIsChosenAgain_ThenItIsCleared()
    {
        // There is no "any kildetype" value to go back to, so unticking the chosen one has to be
        // the way out — which is also what its own checkbox promises.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickFacet(cut, "Biobank");
        ClickFacet(cut, "Biobank");

        Assert.Null(client.SearchFilter?.KildeType);
    }

    [Fact]
    public void Filter_WhenAValueIsChosenFromAPageOtherThanTheFirst_ThenItGoesBackToPageOne()
    {
        // Narrowing renumbers every page, so page 7 of the old result is not the same rows.
        var client = new FilteringClient(new Page<VariableSummary>
        {
            Items = [Variable("1. Tale", "KODE")],
            TotalCount = 312,
            PageNumber = 1,
            Size = 25,
            TotalPages = 13
        });
        var cut = RenderWith(client);

        cut.FindAll("div.munin-explorer-pagination button")[1].Click(); // Neste
        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.Equal(1, client.LastPage);
    }

    [Fact]
    public void Filter_WhenTheFetchFails_ThenTheSelectionIsRolledBackToWhatTheRowsCameFrom()
    {
        // Same invariant the sort rollback protects: the rows on screen are still the old ones, so
        // the boxes have to keep saying so rather than claiming a filter that never arrived.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        client.FailSearch = true;
        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.False(FacetChosen(cut, "Dødsårsaksregisteret"));
        Assert.Equal(1, client.FacetCalls); // not refreshed: the counts still describe what is shown
    }

    [Fact]
    public void Filter_WhenTheHostSuppliesOne_ThenTheFirstFetchIsAlreadyNarrowedByIt()
    {
        // The deep-link half of the round trip: a shared URL has to land on the filtered result,
        // not on the whole catalogue with the filters merely drawn as chosen.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var filter = new VariableFilter { KildeIds = [Dodsarsak] };

        var cut = RenderWith(client, b => b.Add(c => c.Filter, filter));

        Assert.Equal(filter, client.SearchFilter);
        Assert.Equal(filter, client.FacetFilter);
        Assert.True(FacetChosen(cut, "Dødsårsaksregisteret"));
    }

    [Fact]
    public void Filter_WhenTheReaderChangesIt_ThenTheHostIsToldWhatIsNowInForce()
    {
        // The other half: the host writes this into its own URL, so a filtered search can be
        // linked to at all.
        VariableFilter? reported = null;
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                             b => b.Add(c => c.FilterChanged, f => reported = f));

        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.Equal(new VariableFilter { KildeIds = [Dodsarsak] }, reported);
    }

    [Fact]
    public void Filter_WhenTheFetchFails_ThenTheHostIsToldTheFilterTheRowsActuallyCameFrom()
    {
        // A host that wrote the attempted filter to its URL would hand out a link that reloads
        // into a different selection than the page is showing.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        VariableFilter? reported = null;
        var cut = RenderWith(client, b => b.Add(c => c.FilterChanged, f => reported = f));

        client.FailSearch = true;
        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.Equal(VariableFilter.None, reported);
    }

    [Fact]
    public void Filter_WhenNothingHasChangedYet_ThenTheHostIsNotToldOnTheInitialLoad()
    {
        // Nothing has moved, and the value would be the one the host just passed in.
        var reported = 0;

        RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                   b => b.Add(c => c.FilterChanged, _ => reported++));

        Assert.Equal(0, reported);
    }

    [Fact]
    public void Filter_WhenClearIsPressed_ThenEveryFacetIsDropped()
    {
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickFacet(cut, "Dødsårsaksregisteret");
        ClickFacet(cut, "Tekst");
        ClearAll(cut).Click();

        Assert.True(client.SearchFilter?.IsEmpty);
    }

    [Fact]
    public void Render_WhenThereIsNothingToClear_ThenThereIsNoClearControlAtAll()
    {
        // It stood at the foot of the panel and was made inert rather than removed, because taking
        // the control the reader just pressed out of the document drops focus to <body>. It is in
        // the chip row now, which is drawn only while something is chosen — so inert has become
        // absent, and the focus it used to protect is handed to the search field ahead of the press
        // instead. (Fhi.Metadata-l9l2n.68)
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        Assert.Empty(cut.FindAll(".munin-explorer-filters__active"));
        Assert.DoesNotContain("Fjern alle filtre", cut.Markup, StringComparison.Ordinal);
        Assert.Equal(1, client.SearchCalls);

        ClickFacet(cut, "Dødsårsaksregisteret");

        // And there it is, in the chip row and nowhere else on the page.
        Assert.NotNull(ClearAll(cut).Closest(".munin-explorer-filters__active"));
    }

    // ---------------------------------------------------------------------------------
    // The fold over the filter panel on a narrow screen. Whether a host's stylesheet honours it
    // is measured in a browser, not here. (Fhi.Metadata-l9l2n.102)
    // ---------------------------------------------------------------------------------

    private static IElement FiltersToggle(IRenderedComponent<VariableSearch> cut) =>
        cut.Find(".munin-explorer-filters__toggle");

    /// <summary>The element the toggle says it folds, found through aria-controls rather than by class.</summary>
    private static IElement FoldedByToggle(IRenderedComponent<VariableSearch> cut) =>
        cut.Find($"#{FiltersToggle(cut).GetAttribute("aria-controls")}");

    private static void PressFiltersToggle(IRenderedComponent<VariableSearch> cut, long clicks = 1) =>
        FiltersToggle(cut).Click(new MouseEventArgs { Detail = clicks });

    [Fact]
    public void FilterFold_WhenThisBrowserKeptTheFold_ThenTheFieldsetOpensFoldedAndAPressUnfoldsIt()
    {
        // The wide screen's own fold, read from this browser and written back (Fhi.Metadata-amp8c).
        var module = PlanExplorerModule();
        module.Setup<string?>("readPreference", FilterFoldPreference.Key).SetResult("1");
        module.SetupVoid("writePreference", _ => true).SetVoidResult();

        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        cut.WaitForAssertion(() => Assert.Contains("munin-explorer-filters--collapsed", FoldedByToggle(cut).ClassList));
        var fold = cut.Find(".munin-explorer-filters__collapse");
        Assert.Equal("Vis avgrensning", AccessibleName.Of(fold));
        Assert.Equal(FoldedByToggle(cut).Id, fold.GetAttribute("aria-controls"));

        fold.Click();

        Assert.DoesNotContain("munin-explorer-filters--collapsed", FoldedByToggle(cut).ClassList);
        Assert.Equal("true", cut.Find(".munin-explorer-filters__collapse").GetAttribute("aria-expanded"));
        cut.WaitForAssertion(() => Assert.Contains(module.Invocations["writePreference"],
            call => Equals(call.Arguments[0], FilterFoldPreference.Key) && call.Arguments[1] is null));
    }

    [Fact]
    public void FiltersToggle_WhenTheSearchFirstRenders_ThenTheWholeFieldsetIsFoldedBehindANativeButton()
    {
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var toggle = FiltersToggle(cut);

        Assert.Equal("BUTTON", toggle.TagName);
        Assert.Equal("button", toggle.GetAttribute("type"));
        Assert.Equal("Vis avgrensning", AccessibleName.Of(toggle));
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));

        // The fieldset is what folds, legend and all, so the group keeps its name once it is open.
        var folded = FoldedByToggle(cut);

        Assert.Equal("FIELDSET", folded.TagName);
        Assert.True(folded.HasAttribute("hidden"));
        Assert.Equal("LEGEND", folded.FirstElementChild!.TagName);
        Assert.Equal("Avgrens treffene", folded.FirstElementChild.TextContent.Trim());
    }

    [Fact]
    public void FiltersToggle_WhenThePanelIsFolded_ThenItsToolbarAndFacetsAreFoldedWithIt()
    {
        // Utvid alle, Skjul alle and the two switches only operate the facets, so a fold leaving
        // them on screen would offer controls over groups the reader cannot see.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var folded = FoldedByToggle(cut);

        // And the toggle itself stays outside, or a folded panel would take its only way back open.
        Assert.False(folded.Contains(FiltersToggle(cut)));
        Assert.Equal(4, folded.QuerySelectorAll(".munin-explorer-filters__toolbar button").Length);
        Assert.NotEmpty(Disclosures(cut));
        Assert.All(Disclosures(cut), facet => Assert.Equal(folded.Id, facet.ParentElement!.Id));
    }

    [Fact]
    public void FiltersToggle_WhenPressedTwice_ThenItUnfoldsThePanelAndFoldsItAgain()
    {
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        PressFiltersToggle(cut);

        Assert.Equal("Skjul avgrensning", AccessibleName.Of(FiltersToggle(cut)));
        Assert.Equal("true", FiltersToggle(cut).GetAttribute("aria-expanded"));
        Assert.False(FoldedByToggle(cut).HasAttribute("hidden"));

        PressFiltersToggle(cut);

        Assert.Equal("Vis avgrensning", AccessibleName.Of(FiltersToggle(cut)));
        Assert.Equal("false", FiltersToggle(cut).GetAttribute("aria-expanded"));
        Assert.True(FoldedByToggle(cut).HasAttribute("hidden"));
    }

    [Fact]
    public void FiltersToggle_WhenItIsActivatedFromTheKeyboard_ThenEachActivationToggles()
    {
        // Enter and Space arrive as a click counting zero. DisclosureGestureGuardTest sweeps the
        // double-click and the shift-click; a guard catching this one would lock a keyboard reader out.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        PressFiltersToggle(cut, clicks: 0);

        Assert.False(FoldedByToggle(cut).HasAttribute("hidden"));

        PressFiltersToggle(cut, clicks: 0);

        Assert.True(FoldedByToggle(cut).HasAttribute("hidden"));
    }

    [Fact]
    public void FiltersToggle_WhenAChosenFilterIsFoldedAway_ThenNothingIsFetchedAndItsChipStillRemovesIt()
    {
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        PressFiltersToggle(cut);
        ClickFacet(cut, "Dødsårsaksregisteret");

        var searches = client.SearchCalls;
        var facetCalls = client.FacetCalls;

        PressFiltersToggle(cut);
        PressFiltersToggle(cut);
        PressFiltersToggle(cut);

        // Folding is the panel's own state: nothing asks the API again and nothing is unticked.
        Assert.True(FoldedByToggle(cut).HasAttribute("hidden"));
        Assert.Equal(searches, client.SearchCalls);
        Assert.Equal(facetCalls, client.FacetCalls);
        Assert.Equal([Dodsarsak], client.SearchFilter!.KildeIds);
        Assert.Equal(["Dødsårsaksregisteret"], Chips(cut));
        Assert.True(Facet(cut, "Dødsårsaksregisteret").QuerySelector("input[type=checkbox]")!.HasAttribute("checked"));

        cut.Find(".munin-explorer-filters__chip-remove").Click();

        Assert.Empty(Chips(cut));
        Assert.True(client.SearchFilter?.IsEmpty);
        Assert.True(FoldedByToggle(cut).HasAttribute("hidden"));
    }

    [Fact]
    public void FiltersToggle_WhenTheReaderIsReadingEnglish_ThenBothWordingsAreEnglish()
    {
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                             b => b.Add(c => c.Language, "en"));

        Assert.Equal("Show narrowing", AccessibleName.Of(FiltersToggle(cut)));

        PressFiltersToggle(cut);

        Assert.Equal("Hide narrowing", AccessibleName.Of(FiltersToggle(cut)));
    }

    [Fact]
    public void FiltersToggle_WhenTwoSearchesAreMountedOnOnePage_ThenEachControlsItsOwnPanel()
    {
        Services.AddSingleton<IMuninExplorerClient>(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var first = Render<VariableSearch>();
        var second = Render<VariableSearch>();

        Assert.NotEqual(FiltersToggle(first).GetAttribute("aria-controls"),
                        FiltersToggle(second).GetAttribute("aria-controls"));
        Assert.Equal("FIELDSET", FoldedByToggle(first).TagName);
        Assert.Equal("FIELDSET", FoldedByToggle(second).TagName);

        PressFiltersToggle(first);
        PressFiltersToggle(second);

        // Both pressed once: a fold shared between the two would have folded the second back shut.
        Assert.False(FoldedByToggle(first).HasAttribute("hidden"));
        Assert.False(FoldedByToggle(second).HasAttribute("hidden"));
    }

    // ---------------------------------------------------------------------------------
    // The row of active-filter chips over the results, and the row the count shares with
    // the column picker. (Fhi.Metadata-l9l2n.68)
    // ---------------------------------------------------------------------------------

    /// <summary>The visible text of every chip, without its close control's glyph.</summary>
    /// <remarks>
    /// The first child is the value's own element and the button follows it, so reading the whole
    /// capsule would append the × to every assertion here.
    /// </remarks>
    private static IReadOnlyList<string> Chips(IRenderedComponent<VariableSearch> cut) =>
        [.. cut.FindAll(".munin-explorer-filters__chip").Select(chip => chip.FirstChild!.TextContent.Trim())];

    /// <summary>The <c>lang</c> the chip naming <paramref name="value"/> puts on those words.</summary>
    /// <remarks>
    /// Read off the value's own element, and the two elements around it are asserted bare: the
    /// capsule holds the remove control as well, whose accessible name is this package's prose,
    /// and <c>lang</c> inherits.
    /// </remarks>
    private static string? ChipLang(IRenderedComponent<VariableSearch> cut, string value)
    {
        var chip = cut.FindAll(".munin-explorer-filters__chip")
            .First(c => c.FirstChild!.TextContent.Trim() == value);

        Assert.False(chip.HasAttribute("lang"));
        Assert.False(chip.QuerySelector(".munin-explorer-filters__chip-remove")!.HasAttribute("lang"));

        return chip.FirstElementChild!.GetAttribute("lang");
    }

    /// <summary>Press the close control on the chip naming <paramref name="value"/>.</summary>
    private static void RemoveChip(IRenderedComponent<VariableSearch> cut, string value) =>
        cut.FindAll(".munin-explorer-filters__chip")
            .First(chip => chip.FirstChild!.TextContent.Trim() == value)
            .QuerySelector(".munin-explorer-filters__chip-remove")!
            .Click();

    /// <summary>The one control on the page that offers to clear every filter.</summary>
    /// <remarks>
    /// <c>Single</c> is the assertion, not a convenience: the panel's own clear-all was moved into
    /// the chip row rather than copied, and a second one would give the page two controls over one
    /// selection. Every test below that clears goes through here.
    /// </remarks>
    private static IElement ClearAll(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Fjern alle filtre");

    /// <summary>Facets covering every kind the panel draws, so chips can be counted against them.</summary>
    /// <remarks>
    /// Datatype, instrument and the two kodeverk are here because the kildeutforsker has none of
    /// them: a chip builder written as a switch over the facets that explorer knows passes a test
    /// shaped like its panel and fails this one.
    /// </remarks>
    private static FilterOptions EveryFacet() => FacetsWithDatasamlinger() with
    {
        DataCategories = TwoCategories,
        HelsefagligKodeverk = [new() { ShortName = "ICD-10", FullName = "Klassifikasjon av sykdommer", Count = 5 }],
        AdministrativtKodeverk = [new() { Oid = "3402", Name = "Kommunenummer", Count = 4 }],
        Instruments = [new() { Id = Rand36, Code = "RAND-36", Name = "RAND-36 spørreskjema", Count = 6 }]
    };

    private static readonly Guid Rand36 = new("dddddddd-0000-0000-0000-000000000001");

    /// <summary>One value in every facet the panel offers, in the order the panel draws them.</summary>
    private static readonly string[] OneValuePerFacet =
    [
        "Sentralt helseregister",                 // kildetype
        "Dødsårsaksregisteret",                   // kilde
        "Tromsø 4",                               // delkilde, nested under its own kilde
        "Tromsø 1",                               // datasamling, hanging straight off its kilde
        "Fjerde runde",                           // datasamling, hanging under a delkilde
        "ehds-cat:population-health-surveys",     // datakategori
        "Bakgrunn",                               // variabelgruppe
        "Tekst",                                  // datatype
        "ICD-10",                                 // helsefaglig kodeverk
        "Kommunenummer",                          // administrativt kodeverk
        "RAND-36 spørreskjema",                   // instrument
        "Har kildekodeverk"                       // the catch-all
    ];

    [Fact]
    public void ActiveFilters_WhenEveryFacetHasAValueChosen_ThenEveryOneOfThemIsAChip()
    {
        // THE TEST THAT CATCHES THE WRONG SHAPE. A row covering four facets out of ten reads as
        // covering all ten, which is worse than no row at all — so the count is asserted against
        // the filter's own count of active values rather than against a list written out here.
        // Datatype and instrument are facets the kildeutforsker does not have, so a builder copied
        // from it by naming facets rather than by walking them fails on exactly those two.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), EveryFacet());
        var cut = RenderWith(client);

        foreach (var value in OneValuePerFacet)
        {
            ClickFacet(cut, value);
        }

        Assert.Equal(OneValuePerFacet.Length, client.SearchFilter!.ActiveCount);
        Assert.Equal(OneValuePerFacet.Length, Chips(cut).Count);
    }

    [Fact]
    public void ActiveFilters_WhenEachValueIsTickedInTurn_ThenTheChipCountEqualsTheActiveValueCount()
    {
        // Asserted after every single press rather than once at the end: a row that is right about
        // ten values and wrong about one is right at the end of the loop above. Against the
        // filter's own ActiveCount, not a number written out here. (Fhi.Metadata-l9l2n.82)
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), EveryFacet());
        var cut = RenderWith(client);

        var chosen = 0;

        foreach (var value in OneValuePerFacet)
        {
            ClickFacet(cut, value);
            chosen++;

            Assert.Equal(chosen, client.SearchFilter!.ActiveCount);
            Assert.Equal(chosen, Chips(cut).Count);
            Assert.Single(cut.FindAll(".munin-explorer-filters__active"));
        }
    }

    [Fact]
    public void ActiveFilters_WhenTheFacetIsOneTheKildeutforskerDoesNotHave_ThenTheChipCountIsStillExact()
    {
        // Datatype and instrument exist in this panel and in no other, so a row built by naming the
        // facets the kildeutforsker has — rather than by walking this panel's own — draws nothing
        // here while passing every test shaped like that one. (Fhi.Metadata-l9l2n.82)
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), EveryFacet());
        var cut = RenderWith(client);

        ClickFacet(cut, "Tekst");

        Assert.Equal(1, client.SearchFilter!.ActiveCount);
        Assert.Equal(["Tekst"], Chips(cut));

        ClickFacet(cut, "RAND-36 spørreskjema");

        Assert.Equal(2, client.SearchFilter!.ActiveCount);
        Assert.Equal(["Tekst", "RAND-36 spørreskjema"], Chips(cut));

        // And the way back: clearing the instrument leaves the datatype and nothing else.
        RemoveChip(cut, "RAND-36 spørreskjema");

        Assert.Equal(1, client.SearchFilter!.ActiveCount);
        Assert.Equal(["Tekst"], Chips(cut));
    }

    /// <summary>The datatype facet as the API names it for an English reader.</summary>
    private static FilterOptions InEnglish(FilterOptions facets) =>
        facets with { DataTypes = [new() { Value = "1", DisplayName = "Text", Count = 9 }] };

    [Fact]
    public void ActiveFilters_WhenAChipNamesACatalogueValue_ThenThoseWordsAloneAreMarkedNorwegian()
    {
        // A Norwegian name inside an English page is read out with English phonetics otherwise,
        // which is WCAG 3.1.2. The kildeutforsker's chips have carried the marking from the start;
        // these are the same capsule and were the only ones passing no language at all.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), InEnglish(EveryFacet()));
        var cut = RenderWith(client, b => b.Add(c => c.Language, "en"));

        ClickFacet(cut, "Tromsøundersøkelsen");
        ClickFacet(cut, "ICD-10");
        ClickFacet(cut, "Text");

        // The catalogue's own name for the kilde, which is the whole point of the marking.
        Assert.Equal("no", ChipLang(cut, "Tromsøundersøkelsen"));

        // The API names the datatype in the reader's own language, so marking it Norwegian would
        // be the same defect the other way round — an English word in a Norwegian voice.
        Assert.Null(ChipLang(cut, "Text"));

        // A V-HK short name is the catalogue's key rather than its prose, and the set holds
        // ICD-10 and NCMP-NCSP-NCRP beside DÅR — nothing here can say which a given key is.
        Assert.Null(ChipLang(cut, "ICD-10"));

        // And the datakategori token, which is a CURIE belonging to no language at all.
        ClickFacet(cut, "ehds-cat:population-health-surveys");

        Assert.Null(ChipLang(cut, "ehds-cat:population-health-surveys"));
    }

    [Fact]
    public void ActiveFilters_WhenAChipNamesAValueDrawnThroughTheHierarchyTree_ThenItIsMarkedToo()
    {
        // Every level below the kilde reaches the row through TreeNode.Language and the Node helper
        // rather than through KildeValue. Marking the kilde alone leaves most of the hierarchy
        // unmarked, which is this defect for all but one facet.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), EveryFacet());
        var cut = RenderWith(client, b => b.Add(c => c.Language, "en"));

        foreach (var value in new[]
                 {
                     "Tromsø 4", "Første besøk", "Tromsø 1", "Fjerde runde", "Bakgrunn",
                     "Kommunenummer", "RAND-36 spørreskjema"
                 })
        {
            ClickFacet(cut, value);

            Assert.Equal("no", ChipLang(cut, value));
        }
    }

    [Fact]
    public void ActiveFilters_WhenTheCatalogueNamedNothingAndOnlyACodeIsLeft_ThenTheChipIsNotMarkedNorwegian()
    {
        // The half of CatalogueName the named values never reach. An OID is a number and a code is
        // an identifier; a lang="no" over either hands a screen reader something to pronounce as
        // Norwegian that is not Norwegian at all — lang applied backwards (WCAG 3.1.2).
        var facets = EveryFacet() with
        {
            AdministrativtKodeverk = [new() { Oid = "3402", Name = null, Count = 4 }],
            Instruments = [new() { Id = Rand36, Code = "RAND-36", Name = "", Count = 6 }]
        };

        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")), facets),
                             b => b.Add(c => c.Language, "en"));

        ClickFacet(cut, "3402");
        ClickFacet(cut, "RAND-36");

        Assert.Null(ChipLang(cut, "3402"));
        Assert.Null(ChipLang(cut, "RAND-36"));
    }

    [Fact]
    public void ActiveFilters_WhenTheVocabularyCuratedNoEnglishForACategory_ThenItsChipIsMarkedNorwegian()
    {
        // The one path by which a datakategori chip is ever marked: an option the catalogue wrote
        // in Norwegian and nobody translated. Options reports the language it fell back to, and
        // the panel marks that rather than the reader's.
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(TwoCategories),
                                vocabulary: CategoryWordsWithoutEnglish()),
            b => b.Add(c => c.Language, "en"));

        ClickFacet(cut, "Befolkningsundersøkelser");

        Assert.Equal("no", ChipLang(cut, "Befolkningsundersøkelser"));
    }

    [Fact]
    public void ActiveFilters_WhenTheVocabularyListsACategoryWithNoLabelAtAll_ThenItsChipIsNotMarked()
    {
        // The other half. Options hands the code back as the label of an option whose own label is
        // blank, and still reports the Norwegian it fell back to — so a marking read off that
        // language alone calls a bare CURIE Norwegian, which is what Curated exists to stop.
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWith(TwoCategories),
                                vocabulary: CategoryWordsWithoutEnglish()),
            b => b.Add(c => c.Language, "en"));

        ClickFacet(cut, "ehds-cat:biobanks");

        Assert.Null(ChipLang(cut, "ehds-cat:biobanks"));
    }

    [Fact]
    public void ActiveFilters_WhenTheCuratedLabelIsSpelledLikeItsCode_ThenItIsMarkedNorwegianAllTheSame()
    {
        // The only case where Curated and the label-vs-value comparison it replaced disagree, and
        // the comparison had it backwards: a vocabulary that curates "Prøvesamling" as the label of
        // the code "Prøvesamling" has said those words are the catalogue's Norwegian, and the
        // comparison read them back as a bare token and left an English reader to hear them in
        // English phonetics (WCAG 3.1.2). Pinned in both places the panel says it.
        var cut = RenderWith(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")),
                                FacetsWith([new() { Value = "Prøvesamling", Count = 4 }]),
                                vocabulary: CategoryWordSpelledLikeItsCode()),
            b => b.Add(c => c.Language, "en"));

        Assert.Equal("no", FacetLang(cut, "Prøvesamling"));

        ClickFacet(cut, "Prøvesamling");

        Assert.Equal("no", ChipLang(cut, "Prøvesamling"));
    }

    [Fact]
    public void Render_WhenAFacetValueIsTheCataloguesOwnWords_ThenItsCheckboxIsMarkedLikeItsChip()
    {
        // One kilde named two ways on one page otherwise: Norwegian in the chip over the results
        // and unmarked in the panel the chip was ticked from. The kildeutforsker's own facet
        // labels carry the marking, and both explorers ship from this package.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), InEnglish(EveryFacet()));
        var cut = RenderWith(client, b => b.Add(c => c.Language, "en"));

        Assert.Equal("no", FacetLang(cut, "Tromsøundersøkelsen"));
        Assert.Equal("no", FacetLang(cut, "Tromsø 4"));
        Assert.Null(FacetLang(cut, "Text"));
        Assert.Null(FacetLang(cut, "ICD-10"));

        ClickFacet(cut, "Tromsøundersøkelsen");

        Assert.Equal(ChipLang(cut, "Tromsøundersøkelsen"),
                     FacetLang(cut, "Tromsøundersøkelsen"));
    }

    [Fact]
    public void ActiveFilters_WhenTheReaderReadsNorwegian_ThenNothingInTheRowIsMarkedAtAll()
    {
        // A lang saying what the page already says is noise, so the marking is against the reader's
        // language rather than a literal "no" written at the call site.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), EveryFacet());
        var cut = RenderWith(client);

        ClickFacet(cut, "Tromsøundersøkelsen");
        ClickFacet(cut, "ICD-10");

        Assert.Null(ChipLang(cut, "Tromsøundersøkelsen"));
        Assert.Null(ChipLang(cut, "ICD-10"));
    }

    [Fact]
    public void ActiveFilters_WhenTwoKilderReachTheRowThroughDifferentSweeps_ThenBothAreMarkedAlike()
    {
        // Why this is a rule about the whole row and not about one call site: a chosen value the
        // cross-filtered facets do not name is drawn by UnfacetedHierarchyChips instead, and a
        // reader must not hear one kilde in Norwegian and the next in English by that accident.
        var rows = OnePage(
            Variable("1. Tale", "KODE") with { KildeId = Tromso, KildeName = "Tromsøundersøkelsen" },
            Variable("2. Spyttsekresjon", "KODE2") with { KildeId = UnknownKilde, KildeName = "Als registeret" });

        var cut = RenderWith(new FilteringClient(rows, Facets()),
                             b => b.Add(c => c.Filter, new VariableFilter { KildeIds = [Tromso, UnknownKilde] })
                                    .Add(c => c.Language, "en"));

        // The facet payload names the first and not the second, so the two chips come from the two
        // sweeps — the order says so: the fallback follows the facet's own values.
        Assert.Equal(["Tromsøundersøkelsen", "Als registeret"], Chips(cut));
        Assert.Equal("no", ChipLang(cut, "Tromsøundersøkelsen"));
        Assert.Equal("no", ChipLang(cut, "Als registeret"));
    }

    [Fact]
    public void ActiveFilters_WhenNothingOnScreenKnowsAValuesName_ThenItsChipIsNotMarkedNorwegian()
    {
        // The level's own word is this package's prose and follows the reader's language, exactly
        // as the trail's step does — the fact the trail records as HierarchyCrumb.Norwegian.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                             b => b.Add(c => c.Filter, new VariableFilter { DatasamlingIds = [Inklusjon2] })
                                    .Add(c => c.Language, "en"));

        Assert.Equal(["Data collection"], Chips(cut));
        Assert.Null(ChipLang(cut, "Data collection"));
    }

    [Fact]
    public void ActiveFilters_WhenTheFacetPayloadListsOneIdTwice_ThenItIsOneChoiceAndOneChip()
    {
        // A value listed both under a parent that is in the payload and as an orphan was built
        // twice, so one press ticked both drawn copies. Every facet drawn as a tree passes through
        // the same builder, delkilder included. (Fhi.Metadata-l9l2n.82)
        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            Facets() with
            {
                Variabelgrupper =
                [
                    new() { Id = Bakgrunn, Name = "Bakgrunn", Count = 7 },
                    new() { Id = Levekaar, Name = "Levekår", ParentId = Bakgrunn, Count = 4 },
                    new() { Id = Levekaar, Name = "Levekår", ParentId = NotInThePayload, Count = 4 }
                ]
            });

        var cut = RenderWith(client);

        // The panel first, because a row that agreed with a panel drawing the value twice would be
        // wrong in the same way and this test would pass on it.
        Assert.Single(Named(cut, "Levekår"));

        ClickFacet(cut, "Levekår");

        Assert.Equal(1, client.SearchFilter!.ActiveCount);
        Assert.Equal(["Levekår"], Chips(cut));
    }

    [Fact]
    public void ActiveFilters_WhenTheKildeFacetListsOneDelkildeTwice_ThenItIsOneChoiceAndOneChip()
    {
        // The kilde facet is the one that supplies its own Chosen list, read off the payload rather
        // than off the tree the panel drew, so the builder's de-duplication never reaches it and
        // the chips can carry a repeat the checkboxes do not. (Fhi.Metadata-l9l2n.82)
        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            Facets() with
            {
                Delkilder =
                [
                    new() { Id = Tromso4, Name = "Tromsø 4", KildeId = Tromso, Count = 8 },
                    new()
                    {
                        Id = Tromso4Visit, Name = "Første besøk", KildeId = Tromso,
                        ParentDelkildeId = Tromso4, Count = 3
                    },
                    new()
                    {
                        Id = Tromso4Visit, Name = "Første besøk", KildeId = Tromso,
                        ParentDelkildeId = NotInThePayload, Count = 3
                    }
                ]
            });

        var cut = RenderWith(client);

        Assert.Single(Named(cut, "Første besøk"));

        ClickFacet(cut, "Første besøk");

        Assert.Equal(1, client.SearchFilter!.ActiveCount);
        Assert.Equal(["Første besøk"], Chips(cut));
    }

    [Fact]
    public void ActiveFilters_WhenTheKildeFacetListsOneDatasamlingTwice_ThenItIsOneChoiceAndOneChip()
    {
        // The same Chosen list, over the level whose two copies can name different delkilder: the
        // tree draws the first copy alone while a chip row reading the payload straight carries one
        // per copy, so the press that ticked one row is offered back twice. (Fhi.Metadata-l9l2n.82)
        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            Facets() with
            {
                Datasamlinger =
                [
                    new() { Id = Tromso1, Name = "Tromsø 1", KildeId = Tromso, Count = 5 },
                    new() { Id = Tromso1, Name = "Tromsø 1", KildeId = Tromso, DelkildeId = Tromso4, Count = 5 }
                ]
            });

        var cut = RenderWith(client);

        Assert.Single(Named(cut, "Tromsø 1"));

        ClickFacet(cut, "Tromsø 1");

        Assert.Equal(1, client.SearchFilter!.ActiveCount);
        Assert.Equal(["Tromsø 1"], Chips(cut));
    }

    [Fact]
    public void ActiveFilters_WhenTheKildeFacetListsOneKildeTwice_ThenItIsOneBoxOneChoiceAndOneChip()
    {
        // A kilde is drawn by neither the tree builder nor off a list of ticks, so a repeat reached
        // the markup as two <li> siblings under the one key — which the renderer throws on at the
        // first diff after a press rather than drawing wrongly. (Fhi.Metadata-l9l2n.82)
        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            Facets() with
            {
                Kilder =
                [
                    new() { Id = Dodsarsak, Name = "Dødsårsaksregisteret", KildeType = "sentraltHelseregister", Count = 30 },
                    new() { Id = Tromso, Name = "Tromsøundersøkelsen", KildeType = "biobank", Count = 12 },
                    new() { Id = Tromso, Name = "Tromsøundersøkelsen", KildeType = "biobank", Count = 12 }
                ]
            });

        var cut = RenderWith(client);

        Assert.Single(Named(cut, "Tromsøundersøkelsen"));

        ClickFacet(cut, "Tromsøundersøkelsen");

        Assert.Equal(1, client.SearchFilter!.ActiveCount);
        Assert.Equal(["Tromsøundersøkelsen"], Chips(cut));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActiveFilters_WhenTheTwoCopiesOfADelkildeAreNamedApart_ThenTheChipReadsAsItsCheckboxDoes(
        bool orphanFirst)
    {
        // Two entries with one id are two payload rows and their names can differ, so a chip row
        // keeping whichever was listed first labels one filter two ways — while the tree beside it
        // keeps the parented copy. Both sides collapse on the one rule. (Fhi.Metadata-l9l2n.82)
        DelkildeFacet parent = new() { Id = Tromso4, Name = "Tromsø 4", KildeId = Tromso, Count = 8 };

        DelkildeFacet parented = new()
        {
            Id = Tromso4Visit,
            Name = "Første besøk",
            KildeId = Tromso,
            ParentDelkildeId = Tromso4,
            Count = 3
        };

        DelkildeFacet orphan = new()
        {
            Id = Tromso4Visit,
            Name = "Løsrevet besøk",
            KildeId = Tromso,
            ParentDelkildeId = NotInThePayload,
            Count = 3
        };

        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            Facets() with { Delkilder = orphanFirst ? [orphan, parent, parented] : [parent, parented, orphan] });

        var cut = RenderWith(client);

        Assert.Single(Named(cut, "Første besøk"));
        Assert.Empty(Named(cut, "Løsrevet besøk"));

        ClickFacet(cut, "Første besøk");

        Assert.Equal(1, client.SearchFilter!.ActiveCount);
        Assert.Equal(["Første besøk"], Chips(cut));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Render_WhenTheFacetPayloadListsOneIdTwice_ThenTheCopyUnderItsParentIsTheOneKept(bool orphanFirst)
    {
        // Where the value is drawn has to be the payload's meaning rather than its order: an orphan
        // copy listed ahead of the parent is built as a root, the parented copy is then swallowed,
        // and the value leaves its group with nothing drawn twice. (Fhi.Metadata-l9l2n.82)
        VariabelgruppeFacet group = new() { Id = Bakgrunn, Name = "Bakgrunn", Count = 7 };
        VariabelgruppeFacet parented = new() { Id = Levekaar, Name = "Levekår", ParentId = Bakgrunn, Count = 4 };
        VariabelgruppeFacet orphan = new() { Id = Levekaar, Name = "Levekår", ParentId = NotInThePayload, Count = 4 };

        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            Facets() with
            {
                Variabelgrupper = orphanFirst ? [orphan, group, parented] : [group, parented, orphan]
            });

        var cut = RenderWith(client);

        var drawn = Assert.Single(Named(cut, "Levekår"));

        Assert.Contains(drawn.ParentElement!, Facet(cut, "Bakgrunn").ParentElement!.QuerySelectorAll("li"));
    }

    [Fact]
    public void Render_WhenOneIdIsNamedBothOptedOutAndOffered_ThenTheKeptCopyDecidesTheWholeRow()
    {
        // Reading offered-ness off the payload while the label comes from the copy OnePerId keeps
        // leaves one row taking its checkbox from one rule and its name from another.
        VariabelgruppeFacet group = new() { Id = Bakgrunn, Name = "Bakgrunn", Count = 7 };
        VariabelgruppeFacet optedOut = new()
        {
            Id = Levekaar,
            Name = "Levekår",
            ParentId = NotInThePayload,
            Count = 4,
            Filter = VariabelgruppeFacet.StandaloneFacetOptOut
        };
        VariabelgruppeFacet offered = new() { Id = Levekaar, Name = "Levekår", ParentId = Bakgrunn, Count = 4 };

        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            Facets() with { Variabelgrupper = [optedOut, group, offered] });

        var cut = RenderWith(client);

        Assert.Single(Named(cut, "Levekår"));

        ClickFacet(cut, "Levekår");

        Assert.Equal([Levekaar], client.SearchFilter?.VariabelgruppeIds);
    }

    [Fact]
    public void Render_WhenAGroupIsOptedOutOfTheStandaloneFacet_ThenItNestsWhatIsOfferedWithoutOfferingItself()
    {
        // The API returns such a row only to carry the offered group under it. A checkbox there
        // offers a filter the API withholds and lets it be submitted; dropping the row strands the
        // child. Both halves asserted, because either alone passes against the other's failure.
        var trunk = OptedOutTrunk();
        VariabelgruppeFacet offered = new() { Id = Levekaar, Name = "Levekår", ParentId = Bakgrunn, Count = 4 };

        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            Facets() with { Variabelgrupper = [trunk, offered] });

        var cut = RenderWith(client);

        Assert.Empty(Named(cut, "Bakgrunn"));

        ExpandBranches(cut);

        // By the row's own words rather than by its text, which now opens with the arrow the
        // branch's disclosure draws.
        var container = cut.FindAll(".munin-explorer-filters li")
            .Single(li => RowWords(li).StartsWith("Bakgrunn", StringComparison.Ordinal));
        var child = Assert.Single(Named(cut, "Levekår"));

        Assert.Contains(child.ParentElement!, container.QuerySelectorAll("li"));

        ClickFacet(cut, "Levekår");

        Assert.Equal([Levekaar], client.SearchFilter?.VariabelgruppeIds);
    }

    [Fact]
    public void Render_WhenAnOptedOutGroupIsAlreadyChosen_ThenItsChipIsStillTheWayOffIt()
    {
        // The container has no checkbox to untick, so without a chip the only control left over a
        // filter narrowing the rows is "Fjern alle filtre", which drops every other filter with it.
        var trunk = OptedOutTrunk();

        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            Facets() with { Variabelgrupper = [trunk] });

        var cut = RenderFiltered(client, new VariableFilter { VariabelgruppeIds = [Bakgrunn] });

        Assert.Equal(["Bakgrunn"], Chips(cut));

        // The folded facet counts what the chip row shows, or the panel says nothing is chosen in
        // the facet over the very filter a chip beside it offers to take off.
        Assert.Contains("Variabelgruppe (1)", FacetHeadings(cut));

        RemoveChip(cut, "Bakgrunn");

        Assert.Empty(client.SearchFilter!.VariabelgruppeIds);
    }

    [Fact]
    public void Render_WhenAnOptedOutGroupIsDrawnForAnEnglishReader_ThenItsRowIsMarkedLikeItsChip()
    {
        // A container has no <label> to hang lang on, and the catalogue's Norwegian left unmarked
        // there while the chip for the same group carries it names one group two ways on one page —
        // an English voice pronouncing "Bakgrunn" as English (WCAG 3.1.2).
        var client = new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            Facets() with { Variabelgrupper = [OptedOutTrunk()] });

        var cut = RenderWith(client, b =>
        {
            b.Add(c => c.Filter, new VariableFilter { VariabelgruppeIds = [Bakgrunn] });
            b.Add(c => c.Language, "en");
        });

        Assert.Equal("no", ContainerRow(cut, "Bakgrunn").GetAttribute("lang"));
        Assert.Equal(ChipLang(cut, "Bakgrunn"), ContainerRow(cut, "Bakgrunn").GetAttribute("lang"));
    }

    /// <summary>A variabelgruppe the payload returns to nest others under without offering it.</summary>
    private static VariabelgruppeFacet OptedOutTrunk() => new()
    {
        Id = Bakgrunn,
        Name = "Bakgrunn",
        Count = 0,
        Filter = VariabelgruppeFacet.StandaloneFacetOptOut
    };

    /// <summary>The words of a facet row that carries no checkbox, on the element holding them.</summary>
    private static AngleSharp.Dom.IElement ContainerRow(
        IRenderedComponent<VariableSearch> cut, string label) =>
        cut.FindAll(".munin-explorer-filters li > span")
            .Single(words => words.TextContent == label);

    [Fact]
    public void ActiveFilters_WhenOneChipIsCleared_ThenOnlyThatValueGoesAndTheCountFollows()
    {
        // Panel, chips and request in one assertion apiece, because each alone passes against a
        // clear that half-lands: a chip removed from a row no longer projecting the filter, or a
        // request that widened by more than the one value. (Fhi.Metadata-l9l2n.82)
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), EveryFacet());
        var cut = RenderWith(client);

        ClickFacet(cut, "Tekst");
        ClickFacet(cut, "Dødsårsaksregisteret");
        ClickFacet(cut, "ICD-10");

        Assert.Equal(3, Chips(cut).Count);

        RemoveChip(cut, "Dødsårsaksregisteret");

        Assert.Equal(2, client.SearchFilter!.ActiveCount);
        Assert.Equal(["Tekst", "ICD-10"], Chips(cut));
        Assert.False(FacetChosen(cut, "Dødsårsaksregisteret"));
        Assert.True(FacetChosen(cut, "Tekst"));
        Assert.True(FacetChosen(cut, "ICD-10"));
    }

    /// <summary>Every control in the panel <paramref name="label"/> names, rather than the one of them.</summary>
    /// <remarks>
    /// <see cref="Facet"/> asks for exactly one and throws on two, which is the right shape almost
    /// everywhere and the wrong one where how many there are is the question. (Fhi.Metadata-l9l2n.82)
    /// </remarks>
    private static IReadOnlyList<AngleSharp.Dom.IElement> Named(
        IRenderedComponent<VariableSearch> cut, string label)
    {
        ExpandBranches(cut);

        return [.. FacetControls(cut).Where(control => control.TextContent.StartsWith(label, StringComparison.Ordinal))];
    }

    /// <summary>A parent id no facet payload in this file carries, so the node naming it is an orphan.</summary>
    private static readonly Guid NotInThePayload = new("ffffffff-0000-0000-0000-000000000001");

    [Fact]
    public void ActiveFilters_WhenTheChosenValueIsFromTheCatchAll_ThenItsChipNamesTheFacetAndTheOthersDoNot()
    {
        // "Har kildekodeverk" over the results says nothing about being a filter; every other
        // facet's values are their own word. Decided 2026-09-09: the facet name, a colon, the
        // value. Both languages live in Texts, so neither is written into the markup.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")), EveryFacet()));

        ClickFacet(cut, "Tekst");
        ClickFacet(cut, "Har kildekodeverk");

        Assert.Equal(["Tekst", "Andre valg: Har kildekodeverk"], Chips(cut));
    }

    [Fact]
    public void ActiveFilters_WhenADateBoundIsSet_ThenItIsAChipNamingWhichEndItIs()
    {
        // The dataperiode holds no facet values at all — it is two date fields — so a row built by
        // walking the drawn values alone would leave a date filter uncounted and unremovable from
        // here. A bare date does not say which end it is, hence the field's own name in front of
        // it. The day itself is written in the reader's culture, so only the year is asserted.
        var cut = RenderWith(new FilteringClient(
            OnePage(Variable("1. Tale", "KODE")),
            FacetsWith(range: new DateInterval
            {
                Min = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero),
                Max = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero)
            })));

        ChangeDate(cut, 0, "2020-01-01");

        var chip = Assert.Single(Chips(cut));

        Assert.StartsWith("Fra og med: ", chip, StringComparison.Ordinal);
        Assert.Contains("2020", chip, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "Fra og med")]
    [InlineData("en", "From")]
    public void ActiveFilters_WhenADateBoundIsSet_ThenTheChipWritesTheDayTheHouseWay(
        string? language, string field)
    {
        // ADO 121131 (Anne): one date shape on the page, dd.mm.yyyy. The reader's own DateOnly bound
        // reaches the same helper as the catalogue's dates, so the chip and the results agree.
        var bound = new DateOnly(2020, 1, 1);
        var cut = RenderWith(
            new FilteringClient(
                OnePage(Variable("1. Tale", "KODE")),
                FacetsWith(range: new DateInterval
                {
                    Min = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    Max = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero)
                })),
            b => b.Add(c => c.Language, language));

        ChangeDate(cut, 0, bound.ToString("yyyy-MM-dd"));

        var chip = Assert.Single(Chips(cut));

        // Exact, so a culture's short date (mm/dd/yyyy in English) cannot pass for it (Fhi.Metadata-49ahq).
        Assert.Equal($"{field}: {CatalogueDate.Day(bound, language)}", chip);
        Assert.Equal($"{field}: {(language == "en" ? "2020-01-01" : "01.01.2020")}", chip);
    }

    [Fact]
    public void ActiveFilters_WhenAChipIsDrawn_ThenItsCloseControlIsNamedAfterTheValueItRemoves()
    {
        // A row of controls all announcing "Fjern" is a row a screen reader cannot tell apart, and
        // the × is not a name at all. AccessibleName refuses title and placeholder, so this cannot
        // pass on an attribute that merely looks like one.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.Equal(
            "Fjern filteret Dødsårsaksregisteret",
            AccessibleName.Of(cut.Find(".munin-explorer-filters__chip-remove")));
    }

    [Fact]
    public void ActiveFilters_WhenAChipIsRemoved_ThenItsOwnCheckboxUnticksAndTheRequestWidensByThatValueAlone()
    {
        // THE TRAP. A chip that cleared its value down a path of its own would leave the panel's
        // checkbox ticked over a list that had stopped obeying it, and neither control would say
        // which one the rows came from. Both halves in one test, because either alone passes
        // against exactly that.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), EveryFacet());
        var cut = RenderWith(client);

        ClickFacet(cut, "Dødsårsaksregisteret");
        ClickFacet(cut, "Tekst");

        RemoveChip(cut, "Tekst");

        Assert.Equal(["Dødsårsaksregisteret"], Chips(cut));
        Assert.False(FacetChosen(cut, "Tekst"));
        Assert.True(FacetChosen(cut, "Dødsårsaksregisteret"));
        Assert.Empty(client.SearchFilter!.DataTypes);
        Assert.Single(client.SearchFilter!.KildeIds);
    }

    [Fact]
    public void ActiveFilters_WhenClearAllIsPressed_ThenPanelChipsAndRowsAgreeThatNothingIsInForce()
    {
        // Three surfaces describing one selection, so the test asserts all three rather than the
        // one it was written from: the checkboxes, the chip row, and what the rows were fetched
        // with. Any of them left behind is a page saying two different things about its own list.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), EveryFacet());
        var cut = RenderWith(client);

        ClickFacet(cut, "Dødsårsaksregisteret");
        ClickFacet(cut, "Tekst");
        ClickFacet(cut, "Har kildekodeverk");

        ClearAll(cut).Click();

        Assert.Empty(Chips(cut));
        Assert.Empty(cut.FindAll(".munin-explorer-filters__active"));
        Assert.False(FacetChosen(cut, "Dødsårsaksregisteret"));
        Assert.False(FacetChosen(cut, "Tekst"));
        Assert.False(FacetChosen(cut, "Har kildekodeverk"));
        Assert.True(client.SearchFilter!.IsEmpty);
    }

    [Fact]
    public void ResultsToolbar_WhenTheCountSharesTheRow_ThenOnePoliteRegionSaysItAndItStillNamesTheSort()
    {
        // THE TRAP THIS MOVE COULD HAVE SPRUNG: carry the count into the new row without its
        // aria-live and screen-reader users stop being told the result count changed when a facet
        // is ticked, with nothing visibly wrong. One region says the count, because a visible count
        // beside a region repeating the same sentence is announced twice.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        // The caption is seen only; one spoken region says the count and another «Henter …» during a slow read
        // (Fhi.Metadata-mhqx0.18), so the same sentence is never said twice.
        var regions = cut.FindAll(".munin-explorer-results__toolbar > [role='status']");
        Assert.Equal(2, regions.Count);
        Assert.All(regions, r => Assert.Contains("screenreader-only", r.ClassList));
        Assert.Equal("true", cut.Find(".munin-explorer-results__toolbar > p.caption").GetAttribute("aria-hidden"));
        Assert.Equal("", regions[1].TextContent.Trim());
        var count = regions[0];
        Assert.Equal("polite", count.GetAttribute("aria-live"));
        Assert.Equal("true", count.GetAttribute("aria-atomic"));
        Assert.Contains("1 variabel funnet", count.TextContent);
        Assert.Contains("sortert på Standard, stigende", count.TextContent);
    }

    [Fact]
    public void ResultsToolbar_WhenItIsDrawn_ThenItHoldsTheCountAndKolonnerAndNothingElse()
    {
        // Two controls, not four. A Sorter dropdown would be a second ordering control drifting out
        // of step with the column headings that already carry aria-sort, and Per side belongs at
        // the pager, where a reader is standing when they find out twenty was not enough.
        var cut = RenderWith(new PagedClient(312));

        var row = cut.Find(".munin-explorer-results__toolbar");

        Assert.Empty(row.QuerySelectorAll("select"));
        Assert.Equal(["Kolonner"], row.QuerySelectorAll("[id^='munin-explorer-columns-toggle-']").Select(s => s.TextContent.Trim()));
        Assert.NotNull(cut.Find(".munin-explorer-pagination-size select"));
        Assert.Empty(row.QuerySelectorAll(".munin-explorer-pagination-size"));
    }

    [Fact]
    public void ResultsToolbar_WhenTheMockupOmitsSomethingLiveHas_ThenItIsStillDrawn()
    {
        // The mockup draws no header row, no numbered pager and no skip link. None of the three is
        // a proposal to remove them — it simply does not draw them — and an implementer following
        // it closely takes all three out without noticing. Asserted here in one place so the
        // omissions are read as one decision rather than three coincidences.
        var cut = RenderWith(new PagedClient(312));

        Assert.NotNull(cut.Find("a.munin-explorer-skiplink-pagination"));
        Assert.Equal(["Navn", "Kilde", "Datasamling", "Variabelgruppe", "Datatype", "Dataperiode"],
                     SortButtons(cut).Select(b => b.TextContent));
        Assert.NotEmpty(cut.FindAll(".munin-explorer-pagination-pages button"));
    }

    [Fact]
    public void ResultsToolbar_WhenAColumnHeadingIsPressed_ThenItStillSortsAndStillMarksTheActiveColumn()
    {
        // The ordering stayed where it was, which is the reason the row holds no Sorter control.
        var client = new FakeClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickSort(cut, "Kilde");

        Assert.Equal(SortField.Kilde, client.LastSort);
        Assert.Equal("Kilde ↑", SortButtons(cut)[1].TextContent);
        Assert.Contains("sortert på Kilde, stigende", StatusLine(cut));
    }

    [Fact]
    public void Render_WhenTheFacetRefreshFails_ThenTheFiltersStayOnScreenAndSayTheCountsMayBeStale()
    {
        // The rows are the right rows; it is the numbers beside the filters that may now be wrong.
        // Emptying the panel would take the controls the reader is using off the page.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        client.FailFacets = true;
        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.NotNull(Facet(cut, "Dødsårsaksregisteret"));
        Assert.Contains("Tallene kan være utdaterte", cut.Find("[role='alert']").TextContent);
        Assert.Single(cut.FindAll("ul.munin-explorer-data-list > li"));
    }

    [Fact]
    public void Render_WhenTheFacetRefreshIsRateLimited_ThenThePanelSaysSoRatherThanThatTheCountsAreStale()
    {
        // The facet refresh goes out alongside every search, so a throttled reader meets this panel
        // and the result list in the same render. Left on the generic sentence, this region would
        // be advising the reader to try again while the alert above it says trying again is the
        // problem — two answers to one event, in one screenful.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        client.RateLimitFacets = true;
        ClickFacet(cut, "Dødsårsaksregisteret");

        var alert = cut.Find("[role='alert']");

        Assert.Contains("for mange forespørsler", alert.TextContent);
        Assert.DoesNotContain("Tallene kan være utdaterte", alert.TextContent);

        // The panel and the rows both stay, exactly as they do for the generic failure: it is the
        // numbers that may now be wrong, not the controls or the list.
        Assert.NotNull(Facet(cut, "Dødsårsaksregisteret"));
        Assert.Single(cut.FindAll("ul.munin-explorer-data-list > li"));
    }

    [Fact]
    public void Render_WhenTheFacetsHaveNeverArrived_ThenNoEmptyFilterPanelIsDrawn()
    {
        // The first search failed, so the facets were never asked for. A legend and a dead clear
        // button over nothing is furniture.
        var cut = RenderWith(new FailingClient());

        Assert.Empty(cut.FindAll(".munin-explorer-filters"));
    }

    [Fact]
    public void Render_WhenAFacetHasNoValues_ThenItIsLeftOutRatherThanDrawnEmpty()
    {
        // Except variabelgruppe, where the emptiness is the message: with no kilde chosen the API
        // answers with a curated shortlist, and an empty list would otherwise read as a broken one.
        var cut = RenderWith(new FilteringClient(OnePage(), new FilterOptions()));

        var panel = cut.Find(".munin-explorer-filters").TextContent;

        Assert.DoesNotContain("Instrument", panel, StringComparison.Ordinal);
        Assert.Contains("Velg en datakilde for å se variabelgrupper", panel, StringComparison.Ordinal);
    }

    [Fact]
    public void Filter_WhenValuesAreChosen_ThenTheStatusLineSaysTheListIsNarrowed()
    {
        // With the facets collapsed, this sentence is the only place that says the list is
        // narrowed at all — and it is the one a screen reader reads back after every change.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        ClickFacet(cut, "Dødsårsaksregisteret");
        Assert.Contains("avgrenset av 1 filter", cut.Find("p[role='status']").TextContent);

        ClickFacet(cut, "Tekst");
        Assert.Contains("avgrenset av 2 filtre", cut.Find("p[role='status']").TextContent);
    }

    [Fact]
    public void Filter_WhenValuesAreChosen_ThenTheLegendNamesThePanelAndLeavesTheNumberToTheOtherTwo()
    {
        // The legend counted the filters a third time, after the count line and the chips, and was
        // the only one of the three that said how many without saying which. Removing it from the
        // VISIBLE text is the ask; removing the group's accessible name would not be.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")), EveryFacet()));

        ClickFacet(cut, "Dødsårsaksregisteret");
        ClickFacet(cut, "Tekst");
        ClickFacet(cut, "ICD-10");

        var panel = cut.Find("fieldset.munin-explorer-filters");

        // Resolved as a screen reader would, rather than read off the markup: a legend that stopped
        // naming its fieldset would leave the panel announcing as an unnamed group and still pass a
        // string assertion on the element's own text.
        Assert.Equal("Avgrens treffene", AccessibleName.Of(panel));
        Assert.Equal("Avgrens treffene", panel.QuerySelector("legend")!.TextContent.Trim());

        // The two places the number does live, asserted here because this is the change that made
        // them the only ones. Their own tests cover what each says; these say they still say it.
        Assert.Contains("avgrenset av 3 filtre", cut.Find("p[role='status']").TextContent);
        Assert.Equal(["Dødsårsaksregisteret", "Tekst", "ICD-10"], Chips(cut));
    }

    [Fact]
    public void Filter_WhenNothingMatches_ThenTheEmptyStateNamesTheFiltersRatherThanBlamingTheCatalogue()
    {
        var client = new FilteringClient(OnePage());
        var cut = RenderWith(client, b => b.Add(c => c.Filter, new VariableFilter { KildeIds = [Dodsarsak] }));

        Assert.Contains("med filtrene som er valgt", cut.Find("p[role='status']").TextContent);
    }

    [Fact]
    public void Render_WhenNothingMatchesForAnEnglishReader_ThenTheEmptyStateIsEnglishToo()
    {
        // NoResults is a delegate, so the parity test cannot compare it without arguments — and
        // unlike the other two delegates nothing asserted it where it is rendered either, which
        // left the English empty state as the one user-facing string in the package with no
        // guard at all. A completely routine path: an English reader whose search matches nothing.
        var cut = RenderWith(new FakeClient(OnePage()), b => b.Add(c => c.Language, "en"));

        Assert.Equal(
            "No variables matched your search. Historical variables are not included – "
            + "turn on “Show historical” to see expired ones.",
            StatusLine(cut));
    }

    [Fact]
    public void Filter_WhenNothingMatchesForAnEnglishReader_ThenBothClausesAreEnglishToo()
    {
        // The search and filter clauses are built separately from the sentence around them, so
        // either could stay Norwegian on its own.
        var cut = RenderWith(
            new FilteringClient(OnePage()),
            b => b.Add(c => c.Language, "en")
                  .Add(c => c.Search, "svelging")
                  .Add(c => c.Filter, new VariableFilter { KildeIds = [Dodsarsak] }));

        Assert.Equal(
            "No variables matched your search for \u201csvelging\u201d with the filters you have chosen. "
            + "Historical variables are not included \u2013 turn on \u201cShow historical\u201d to see expired ones.",
            StatusLine(cut));
    }

    [Fact]
    public void Render_WhenNothingMatchesAndHistoricalVariablesAreHidden_ThenTheEmptyStateOffersTheToggle()
    {
        // The toggle is off by default and sits inside a collapsed facet group, so a reader whose
        // variable exists only historically is told "no hits" by a filter they never set and
        // cannot see. Without this sentence they conclude the catalogue does not have it.
        var cut = RenderWith(new FakeClient(OnePage()), b => b.Add(c => c.Search, "svelging"));

        Assert.Contains("Vis historiske", StatusLine(cut));
    }

    [Fact]
    public void Render_WhenNothingMatchesWhileHistoricalVariablesAreShown_ThenTheEmptyStateIsSilentAboutThem()
    {
        // The trap. An empty state that always names the toggle passes the test above and tells a
        // reader who already turned it on to turn it on \u2014 a hint that is not merely useless but
        // points at the one explanation that has been ruled out.
        var cut = RenderWith(
            new FakeClient(OnePage()),
            b => b.Add(c => c.Search, "svelging")
                  .Add(c => c.Filter, new VariableFilter { IncludeHistorical = true }));

        Assert.DoesNotContain("Vis historiske", StatusLine(cut));
    }

    [Fact]
    public void Render_WhenTheReaderTurnsHistoricalOnWithNothingMatching_ThenTheHintGoesAway()
    {
        // Through the control rather than the parameter: the sentence reads off _filter, which the
        // toggle rewrites, and a hint computed once at render would survive the click that answers it.
        var cut = RenderWith(new FakeClient(OnePage()), b => b.Add(c => c.Search, "svelging"));
        Assert.Contains("Vis historiske", StatusLine(cut));

        ClickFacet(cut, "Vis historiske");

        Assert.DoesNotContain("Vis historiske", StatusLine(cut));
    }

    [Fact]
    public void Render_WhenHistoricalVariablesAreShownForAnEnglishReader_ThenTheEmptyStateIsSilentAboutThem()
    {
        // Both halves of the fix exist in two languages, and the English one is the half that is
        // routinely left behind \u2014 the toggle-on case doubly so, since it asserts an absence.
        var cut = RenderWith(
            new FakeClient(OnePage()),
            b => b.Add(c => c.Language, "en")
                  .Add(c => c.Filter, new VariableFilter { IncludeHistorical = true }));

        Assert.Equal(
            "No variables matched your search with the filters you have chosen.", StatusLine(cut));
    }

    [Fact]
    public void Filter_WhenAPageIsTurned_ThenTheCountsAreNotRefetched()
    {
        // Paging does not change what the counts describe, and the facet endpoint is the expensive
        // one — it aggregates the whole read model once per facet.
        var client = new FilteringClient(new Page<VariableSummary>
        {
            Items = [Variable("1. Tale", "KODE")],
            TotalCount = 312,
            PageNumber = 1,
            Size = 25,
            TotalPages = 13
        });
        var cut = RenderWith(client);

        cut.FindAll("div.munin-explorer-pagination button")[1].Click(); // Neste
        ClickSort(cut, "Kilde");

        Assert.Equal(1, client.FacetCalls);
    }

    [Fact]
    public void Search_WhenANewSearchRuns_ThenTheCountsAreRefetchedForIt()
    {
        // The counts are cross-filtered against the search as well as the facets, so a new search
        // moves every number in the panel.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        Assert.Equal(2, client.FacetCalls);
        Assert.Equal("svelging", client.FacetSearch);
    }

    [Fact]
    public void Render_WhenOnlyOneKildetypeIsLeft_ThenItsHeadingIsNotRepeatedOverTheKilder()
    {
        // One heading over the whole list says nothing the kildetype facet above does not — and
        // there is exactly one whenever a kildetype has been chosen, which is when the panel is
        // most crowded.
        var facets = Facets() with
        {
            KildeTyper = [new() { Value = "biobank", DisplayName = "Biobank", Count = 12 }],
            Kilder = [new() { Id = Tromso, Name = "Tromsøundersøkelsen", KildeType = "biobank", Count = 12 }]
        };

        var cut = RenderWith(new FilteringClient(OnePage(), facets));

        // The kilde sits at the top of its facet's list rather than one level in, under a heading.
        var kilde = Facet(cut, "Tromsøundersøkelsen").ParentElement!;
        Assert.Null(kilde.ParentElement?.ParentElement?.Closest("li"));
    }

    [Fact]
    public void Filter_WhenHarKildekodeverkIsTickedTwice_ThenItStopsFilteringRatherThanAskingForNo()
    {
        // Two states, not three, and the difference is invisible on screen: the obvious-looking
        // negation ticks and unticks the box exactly the same way while sending
        // harKildekodeverk=false, which inverts the result set to the variables *without* one.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickFacet(cut, "Har kildekodeverk");

        Assert.True(client.SearchFilter?.HasKildekodeverk);
        Assert.True(FacetChosen(cut, "Har kildekodeverk"));

        ClickFacet(cut, "Har kildekodeverk");

        Assert.Null(client.SearchFilter?.HasKildekodeverk);
        Assert.DoesNotContain("harKildekodeverk", client.SearchFilter!.ToQueryString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Filter_WhenHistoricalIsChosen_ThenItGoesOnTheWireRatherThanOnlyOnTheBox()
    {
        // The one filter whose parameter is left out at its default, so a flip in the wrong
        // direction produces a URL that looks unfiltered rather than one that looks wrong.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickFacet(cut, "Vis historiske");

        Assert.True(client.SearchFilter?.IncludeHistorical);
        Assert.Contains("includeHistorical=true", client.SearchFilter!.ToQueryString(), StringComparison.Ordinal);
        Assert.True(FacetChosen(cut, "Vis historiske"));
    }

    [Fact]
    public void Render_WhenADelkildesParentIsMissingFromTheFacets_ThenItBecomesARootRatherThanDisappearing()
    {
        // Routine rather than defensive: the API cross-filters every facet, so a parent delkilde
        // with no matching variables of its own is genuinely absent from a payload its children are
        // in. Dropping the child would be a filter the reader can neither see nor clear — and
        // narrowing the root rule to "no parent at all" is a plausible simplification that nothing
        // else in the suite would catch.
        var absent = new Guid("dddddddd-0000-0000-0000-000000000009");
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), Facets() with
        {
            Delkilder =
            [
                new()
                {
                    Id = Tromso4Visit, Name = "Første besøk", KildeId = Tromso,
                    ParentDelkildeId = absent, Count = 3
                }
            ]
        });

        var cut = RenderWith(client);

        var orphan = Facet(cut, "Første besøk");
        Assert.Contains(orphan.ParentElement!, Facet(cut, "Tromsøundersøkelsen").ParentElement!.QuerySelectorAll("li"));

        // And still a filter, not just text: a root that cannot be ticked is the same loss.
        ClickFacet(cut, "Første besøk");
        Assert.Equal([Tromso4Visit], client.SearchFilter?.DelkildeIds);
    }

    [Fact]
    public void Render_WhenAParentChainLoopsBackOnItself_ThenTheNodesAreStillDrawn()
    {
        // A self-parented row is one bad record, and every member of a loop has its parent present
        // — so none of them is a root, and without a second pass over what the walk did not reach
        // the whole subtree leaves the panel with no error anywhere. Same loss as a dropped orphan.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), Facets() with
        {
            Variabelgrupper = [new() { Id = Bakgrunn, Name = "Selvforelder", ParentId = Bakgrunn, Count = 7 }]
        });

        var cut = RenderWith(client);

        Assert.NotNull(Facet(cut, "Selvforelder"));

        ClickFacet(cut, "Selvforelder");
        Assert.Equal([Bakgrunn], client.SearchFilter?.VariabelgruppeIds);
    }

    [Fact]
    public void Render_WhenTwoNodesNameEachOtherAsParent_ThenEachIsDrawnExactlyOnce()
    {
        // The case the second pass actually exists for, and the one the self-parented row above
        // cannot reach: a self-parent is placed whole by a single Build, whereas here building the
        // first node places the second, so the pass has to re-read what it has placed as it goes.
        // Get that wrong and the second node is drawn again as a root — two <li> siblings carrying
        // the same key, which the renderer throws on rather than drawing a stray row.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), Facets() with
        {
            Variabelgrupper =
            [
                new() { Id = Bakgrunn, Name = "GruppeA", ParentId = Levekaar, Count = 7 },
                new() { Id = Levekaar, Name = "GruppeB", ParentId = Bakgrunn, Count = 4 }
            ]
        });

        var cut = RenderWith(client);

        Assert.Equal(1, Drawn(cut, "GruppeA"));
        Assert.Equal(1, Drawn(cut, "GruppeB"));

        // And a filter rather than a label: the nested one is the one a duplicate would double.
        ClickFacet(cut, "GruppeB");
        Assert.Equal([Levekaar], client.SearchFilter?.VariabelgruppeIds);

        static int Drawn(IRenderedComponent<VariableSearch> cut, string label)
        {
            ExpandBranches(cut);

            return FacetControls(cut).Count(b => b.TextContent.StartsWith(label, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Filter_WhenAFetchIsAlreadyRunning_ThenTheClickIsHeldShownAndAppliedAfterIt()
    {
        // Innmeldt Munin#6830: the second press was dropped, its box ticked over rows that ignored it.
        // Held instead, never run alongside the first, so two rollback captures cannot interleave.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        client.StallSearch = true;
        ClickFacet(cut, "Dødsårsaksregisteret");
        ClickFacet(cut, "Tekst");

        Assert.Equal(2, client.SearchCalls); // the initial load and the first press; the second waits
        Assert.Empty(client.SearchFilter!.DataTypes);
        Assert.True(FacetChosen(cut, "Tekst"));

        client.StallSearch = false;
        cut.InvokeAsync(() => client.AnswerStalled(OnePage(Variable("1. Tale", "KODE"))));

        cut.WaitForAssertion(() => Assert.Equal(3, client.SearchCalls));
        Assert.Equal([Dodsarsak], client.SearchFilter?.KildeIds);
        Assert.Equal(["1"], client.SearchFilter!.DataTypes);
        Assert.True(FacetChosen(cut, "Dødsårsaksregisteret"));
        Assert.True(FacetChosen(cut, "Tekst"));
    }

    [Fact]
    public void Filter_WhileAPressesCountsAreRead_ThenTheStatusLineKeepsTheSummaryAndShowsTheyAreUpdating()
    {
        // The facets' half is the long one on a cold cache; said over the rows so the panel does not move.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);
        client.HoldFacets = true;

        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.Contains("variabel funnet", RowsStatus(cut).TextContent, StringComparison.Ordinal);
        Assert.Equal("true", RowsStatus(cut).QuerySelector("span")?.GetAttribute("aria-hidden"));
        Assert.Contains("Oppdaterer filtrene", RowsStatus(cut).QuerySelector("span")!.TextContent, StringComparison.Ordinal);
        // Blazor drops a whitespace-only text node, which ran the summary into the note («stigendeOppdaterer»).
        Assert.StartsWith(" ", RowsStatus(cut).QuerySelector("span")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Filter_WhenAChosenKildeIsUntickedWhileAFetchIsRunning_ThenItsChipGoesWithIt()
    {
        // The chips read the held filter as the boxes do, or a chip would stand for a kilde just let go.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);
        ClickFacet(cut, "Dødsårsaksregisteret");
        cut.WaitForAssertion(() => Assert.Contains(Chips(cut), chip => chip.Contains("Dødsårsaksregisteret", StringComparison.Ordinal)));

        client.StallSearch = true;
        ClickFacet(cut, "Tekst");
        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.False(FacetChosen(cut, "Dødsårsaksregisteret"));
        Assert.DoesNotContain(Chips(cut), chip => chip.Contains("Dødsårsaksregisteret", StringComparison.Ordinal));
    }

    [Fact]
    public void Filter_WhenAPressArrivesWhileTheHostIsStillBeingTold_ThenItWaitsForThatToEnd()
    {
        // _loading is down while FilterChanged runs; a press then must not start a second application beside the first.
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var calls = 0;
        var cut = RenderWith(client, b => b.Add(c => c.FilterChanged, async _ =>
        {
            if (++calls == 1)
            {
                await told.Task;
            }
        }));

        ClickFacet(cut, "Dødsårsaksregisteret");
        cut.WaitForAssertion(() => Assert.Equal(1, calls));
        ClickFacet(cut, "Tekst");

        Assert.Equal(2, client.SearchCalls);

        cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Equal(3, client.SearchCalls));
        Assert.Equal([Dodsarsak], client.SearchFilter?.KildeIds);
        Assert.Equal(["1"], client.SearchFilter!.DataTypes);
    }

    [Fact]
    public void Filter_WhenTheHeldPressesOwnFetchAnswersLater_ThenThePanelIsNoLongerBusy()
    {
        // Applied from OnAfterRenderAsync, whose completion renders nothing: the last render would be the busy one.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        client.StallSearch = true;
        ClickFacet(cut, "Dødsårsaksregisteret");
        ClickFacet(cut, "Tekst");
        cut.InvokeAsync(() => client.AnswerStalled(OnePage(Variable("1. Tale", "KODE"))));
        cut.WaitForAssertion(() => Assert.Equal(3, client.SearchCalls));

        client.StallSearch = false;
        cut.InvokeAsync(() => client.AnswerStalled(OnePage(Variable("1. Tale", "KODE"))));

        cut.WaitForAssertion(() =>
            Assert.Equal("false", cut.Find("fieldset.munin-explorer-filters").GetAttribute("aria-busy")));
        Assert.True(FacetChosen(cut, "Tekst"));
    }

    [Fact]
    public void Filter_WhenTwoPressesArriveWhileAFetchIsRunning_ThenBothAreApplied()
    {
        // They compose on the held filter, not on the one in force, so the second does not undo the first.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        client.StallSearch = true;
        ClickFacet(cut, "Dødsårsaksregisteret");
        ClickFacet(cut, "Tekst");
        ClickFacet(cut, "Biobank");

        client.StallSearch = false;
        cut.InvokeAsync(() => client.AnswerStalled(OnePage(Variable("1. Tale", "KODE"))));

        cut.WaitForAssertion(() => Assert.Equal(3, client.SearchCalls));
        Assert.Equal(["1"], client.SearchFilter!.DataTypes);
        Assert.Equal("biobank", client.SearchFilter.KildeType);
    }

    [Fact]
    public void Render_Always_ThenTheFilterPanelIsBuiltFromShapesRatherThanFromNewClassNames()
    {
        // Every shape here is one a host stylesheet already dresses, so none of them needs a class
        // name invented for it — and a name the host has never heard of renders as nothing.
        // (Fhi.Metadata-j0a2h)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var panel = cut.Find(".munin-explorer-filters");

        Assert.NotEmpty(panel.QuerySelectorAll("details > summary"));
        Assert.NotEmpty(panel.QuerySelectorAll("ul li > label > input[type=checkbox]"));
        Assert.All(panel.QuerySelectorAll("details"), d => Assert.False(d.HasAttribute("class")));

        // Every list but the icon legend's, whose two names are not invented here: Stiler carries
        // the rules and the samples stand in at them, so it is the one list in the panel a host is
        // told about rather than one more shape. (Fhi.Metadata-zllxt)
        Assert.All(panel.QuerySelectorAll("ul:not(.munin-explorer-filters__legend)"),
                   u => Assert.False(u.HasAttribute("class")));
        Assert.All(panel.QuerySelectorAll("li > label"), l => Assert.False(l.HasAttribute("class")));
        Assert.All(panel.QuerySelectorAll("li > label > input"), i => Assert.False(i.HasAttribute("class")));

        // The toolbar is still buttons, and still Stiler's own square one — except the two
        // switches, which wear munin-explorer-switch ALONE: the toolbar's rule selects
        // hd-button-square, and beside it a switch collapses to one character wide.
        // (Fhi.Metadata-l9l2n.87)
        var buttons = panel.QuerySelectorAll("button");
        Assert.All(
            buttons.Where(b => b.GetAttribute("role") != "switch" && !b.HasAttribute("aria-expanded")),
            b => Assert.Contains("hd-button-square", b.ClassName!));

        // The branch disclosures are the panel's one shape a host stylesheet does not already
        // dress, so they carry a name of their own — and nothing else does. (Fhi.Metadata-adog5)
        Assert.All(
            buttons.Where(b => b.HasAttribute("aria-expanded")),
            b => Assert.Equal("munin-explorer-filters__disclosure", b.ClassName));

        // Nivålinjer and Ikoner, and the count is asserted because the exemption above is written
        // per switch: a third one added without the bare name is what this would catch.
        var switches = buttons.Where(b => b.GetAttribute("role") == "switch").ToList();
        Assert.Equal(2, switches.Count);
        Assert.All(switches, b => Assert.Equal("munin-explorer-switch", b.ClassName));
    }

    [Fact]
    public void Render_Always_ThenNoFacetValueCarriesAriaPressed()
    {
        // A checkbox holds its state in `checked`, so an aria-pressed beside it would be a second
        // mechanism that can disagree with the first. (Fhi.Metadata-j0a2h)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        ClickFacet(cut, "Dødsårsaksregisteret");

        var panel = cut.Find(".munin-explorer-filters");

        Assert.Empty(panel.QuerySelectorAll("li [aria-pressed]"));
        Assert.NotEmpty(panel.QuerySelectorAll("li > label > input[type=checkbox][checked]"));
    }

    [Fact]
    public void Render_Always_ThenAFacetValuesAccessibleNameHoldsItsCountAndItsLabelNamesTheBox()
    {
        // The label wraps the input, so the count is inside the accessible name rather than beside
        // it — "Dødsårsaksregisteret (30)" is announced whole. The count has an element of its own
        // now, but INSIDE the label: a span after the label would be read as a stray number or
        // skipped, and an unwrapped input would have no name at all.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var label = Facet(cut, "Dødsårsaksregisteret");

        Assert.Equal("label", label.LocalName);
        Assert.Equal("Dødsårsaksregisteret (30)", label.TextContent);
        Assert.NotNull(label.QuerySelector("input[type=checkbox]"));

        // Computed rather than read off the text: the count now sits in an element of its own, and
        // the whole risk of that change is that it stops being announced. (Fhi.Metadata-cgk85)
        Assert.Equal(
            "Dødsårsaksregisteret (30)",
            AccessibleName.Of(label.QuerySelector("input[type=checkbox]")!));
    }

    [Fact]
    public void Render_Always_ThenAFacetValuesCountIsItsOwnElementInsideTheLabel()
    {
        // The same element the kilde explorer's facets use, under the same name, so the two panels
        // cannot drift apart on a detail a host writes one rule for. (Fhi.Metadata-cgk85)
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        var label = Facet(cut, "Dødsårsaksregisteret");
        var count = label.QuerySelector(".munin-explorer-filters__count")!;

        Assert.Equal("SPAN", count.TagName);
        Assert.True(label.Contains(count));

        // Untrimmed on purpose: the space is a text node of the label, so the count's own box holds
        // the number alone. Browsers keep either shape's space in the name (Fhi.Metadata-47lha), so
        // neither Trim() nor AccessibleName.Of can tell them apart. This one can.
        Assert.Equal("(30)", count.TextContent);
    }

    [Fact]
    public void Count_WhenAHostStylesIt_ThenTheDeclarationsItNeedsHoldItWhole()
    {
        // Same shape as the facet fold's guard: the general checks ask whether a name has a rule
        // that declares SOMETHING, and this one declared a colour and tabular-nums while the number
        // broke in half - 26 of 107 counts over two lines at 1280px. (Fhi.Metadata-z1895)
        static string Squeezed(string css) => new([.. css.Where(c => !char.IsWhiteSpace(c))]);

        var count = HostClassNames.SampleDeclarationsFor("munin-explorer-filters__count")
            .Select(rule => Squeezed(rule.Declarations))
            .ToList();

        Assert.True(
            count.Any(d => d.Contains("flex:none", StringComparison.Ordinal)
                        || d.Contains("flex-shrink:0", StringComparison.Ordinal)),
            "Nothing stops the count shrinking, so a long value squeezes it until it breaks.");

        Assert.True(
            count.Any(d => d.Contains("overflow-wrap:normal", StringComparison.Ordinal)
                        || d.Contains("white-space:nowrap", StringComparison.Ordinal)),
            "The count still inherits the label's overflow-wrap: anywhere, which breaks it anywhere.");

        // The other fix, and the tidier-looking one: take the wrapping off the LABEL. It ends the
        // breaking too, and lets the values it exists for - a databehandler of 200 characters - out
        // of the sidebar. So the count opts out of an inherited rule that has to stay.
        var label = HostClassNames.SampleDeclarationsFor("munin-explorer-filters")
            .Where(rule => rule.Selector.Contains("li > label", StringComparison.Ordinal))
            .Select(rule => Squeezed(rule.Declarations))
            .ToList();

        Assert.True(
            label.Any(d => d.Contains("overflow-wrap:anywhere", StringComparison.Ordinal)),
            "The facet label no longer wraps its longest values, so they leave the panel instead.");
    }

    [Fact]
    public void Count_WhenAHostStylesIt_ThenTheCountsStandInOneColumn()
    {
        // The stand-ins measure like Stiler or they are not stand-ins: Stiler pushes the count to
        // the label's right edge (ADO PR 39101, Fhi.Metadata-j0s3v) and the samples did not, so a
        // count sat where its own text ended — measured at 81 right edges over 107 values.
        static string Squeezed(string css) => new([.. css.Where(c => !char.IsWhiteSpace(c))]);

        var count = HostClassNames.SampleDeclarationsFor("munin-explorer-filters__count")
            .Select(rule => Squeezed(rule.Declarations))
            .ToList();

        Assert.True(
            count.Any(d => d.Contains("margin-left:auto", StringComparison.Ordinal)),
            "Nothing pushes the count to the labels edge, so tabular-nums lines up nothing.");
    }

    [Fact]
    public void Filter_WhenTheFacetsRefreshUnderIt_ThenTheTickedValueIsStillTicked()
    {
        // The counts move on every refresh, so the values reorder and the ticked one is redrawn
        // somewhere else in the list. The tick lives on the filter rather than in the DOM, and the
        // keys are what stop the renderer patching it onto whichever value took its place.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderWith(client);

        ClickFacet(cut, "Dødsårsaksregisteret");
        Assert.True(FacetChosen(cut, "Dødsårsaksregisteret"));

        // A second facet refresh, from a change that leaves the first choice alone.
        ClickFacet(cut, "Vis historiske");

        Assert.True(FacetChosen(cut, "Dødsårsaksregisteret"));
        Assert.Equal([Dodsarsak], client.SearchFilter?.KildeIds);
    }

    // ---------------------------------------------------------------------------------
    // The hierarchy trail over the results. What has to hold is what the panel alone cannot
    // do: say WHERE in kilde → delkilde → datasamling → variabelgruppe the selection stands,
    // and let a reader step back up it. The panel holds the same selection as pressed buttons
    // inside collapsed disclosures, so without the trail a kilde chosen three levels down is
    // visible only as the result count changing.
    // ---------------------------------------------------------------------------------

    private static readonly Guid Inklusjon2 = new("cccccccc-0000-0000-0000-000000000003");

    // Four ids no facet in Facets() names, one per level, so a chip drawn for one of them can only
    // have come from the fallback row for that level.
    private static readonly Guid UnknownKilde = new("ffffffff-0000-0000-0000-000000000001");
    private static readonly Guid UnknownDelkilde = new("ffffffff-0000-0000-0000-000000000002");
    private static readonly Guid UnknownDatasamling = new("ffffffff-0000-0000-0000-000000000003");
    private static readonly Guid UnknownGruppe = new("ffffffff-0000-0000-0000-000000000004");

    /// <summary>A shared link's filter, naming a value at every level that nothing on screen knows.</summary>
    private static VariableFilter UnknownAtEveryLevel() => new()
    {
        KildeIds = [UnknownKilde],
        DelkildeIds = [UnknownDelkilde],
        DatasamlingIds = [UnknownDatasamling],
        VariabelgruppeIds = [UnknownGruppe],
        DataTypes = ["1"]
    };

    private static IReadOnlyList<IElement> Crumbs(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll(".munin-explorer-breadcrumb ol li button");

    private static IElement Crumb(IRenderedComponent<VariableSearch> cut, string label) =>
        Crumbs(cut).Single(b => b.TextContent.StartsWith(label, StringComparison.Ordinal));

    /// <summary>
    /// The lang a step's text is announced in, or null where the step carries no marking at all.
    /// </summary>
    /// <remarks>
    /// It reads the span inside the button rather than the button itself, which is the whole point:
    /// the button owns the aria-label, and that label is this component's prose in the UI's
    /// language, so a lang on the button would announce an English name in a Norwegian voice.
    /// Anything langed above the text would be the bug, so the button is checked for one too.
    /// </remarks>
    private static string? CrumbLang(IElement step)
    {
        Assert.False(step.HasAttribute("lang"));
        return step.QuerySelector("[lang]")?.GetAttribute("lang");
    }

    /// <summary>The component rendered with a hierarchy already chosen, as a shared link would.</summary>
    private IRenderedComponent<VariableSearch> RenderFiltered(
        FilteringClient client, VariableFilter filter) =>
        RenderWith(client, b => b.Add(c => c.Filter, filter));

    [Fact]
    public void Render_WhenNothingInTheHierarchyIsChosen_ThenNoTrailIsDrawn()
    {
        // There is no trail to a selection nobody has made, and a permanent empty one would be the
        // same furniture as "Side 1 av 1" between two dead pager buttons.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))));

        Assert.Empty(cut.FindAll(".munin-explorer-breadcrumb"));
    }

    [Fact]
    public void Render_WhenOnlyADatatypeIsChosen_ThenStillNoTrailIsDrawn()
    {
        // The trail is the four hierarchy levels, not "any filter". A datatype is not a place in
        // the catalogue, so it has no step and cannot summon a trail on its own.
        var cut = RenderFiltered(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                                 new VariableFilter { DataTypes = ["1"] });

        Assert.Empty(cut.FindAll(".munin-explorer-breadcrumb"));
    }

    [Fact]
    public void Render_WhenTheHierarchyIsChosen_ThenThereIsAStepPerChosenLevelInOrder()
    {
        // Outermost first, and only the levels that have a selection: a kilde and a variabelgruppe
        // with no delkilde or datasamling between them is an ordinary thing to pick, and a step
        // saying nothing would be worse than a shorter path.
        var cut = RenderFiltered(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
            new VariableFilter
            {
                KildeIds = [Tromso],
                DelkildeIds = [Tromso4],
                VariabelgruppeIds = [Bakgrunn]
            });

        Assert.Equal(["Tromsøundersøkelsen", "Tromsø 4", "Bakgrunn"],
                     Crumbs(cut).Select(b => b.TextContent));
    }

    [Fact]
    public void Render_WhenALevelHasSeveralValues_ThenTheStepNamesTheFirstAndCountsTheRest()
    {
        // Runa's rule. The alternative is a step whose width grows with the selection; the number
        // is the part a reader needs, and the names are all still in the panel one press away.
        var cut = RenderFiltered(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                                 new VariableFilter { KildeIds = [Dodsarsak, Tromso] });

        Assert.Equal("Dødsårsaksregisteret (+1)", Crumbs(cut).Single().TextContent);
    }

    [Fact]
    public void Render_WhenADatasamlingIsChosen_ThenItsNameComesFromTheRowsItLeft()
    {
        // The rows as the second source, against facets that carry no datasamling level — an API
        // predating it, or a value cross-filtered out. Every row a datasamling filter leaves
        // belongs to it and names it.
        var row = Variable("1. Tale", "KODE") with { DatasamlingId = Inklusjon2, DatasamlingName = "Inklusjon" };

        var cut = RenderFiltered(new FilteringClient(OnePage(row)),
                                 new VariableFilter { DatasamlingIds = [Inklusjon2] });

        Assert.Equal("Inklusjon", Crumbs(cut).Single().TextContent);
    }

    [Fact]
    public void Render_WhenTheFacetsDoNotCarryTheChosenKilde_ThenItsNameComesFromTheRowsItLeft()
    {
        // The facets are the first source but they can miss: they are cross-filtered, so a value
        // the reader selected can be absent from the payload describing what that selection
        // leaves, and a failed refresh leaves them missing altogether while the rows stay on
        // screen. Every row a kilde filter leaves belongs to that kilde and names it.
        var row = Variable("1. Tale", "KODE") with { KildeId = Tromso, KildeName = "Tromsøundersøkelsen" };
        var client = new FilteringClient(OnePage(row)) { FailFacets = true };

        var cut = RenderFiltered(client, new VariableFilter { KildeIds = [Tromso] });

        var crumb = Crumbs(cut).Single();

        Assert.Equal("Tromsøundersøkelsen", crumb.TextContent);
        // A name out of the catalogue whichever source supplied it, so it is still Norwegian.
        Assert.Equal("no", CrumbLang(crumb));
    }

    [Fact]
    public void Render_WhenTheFacetsDoNotCarryTheChosenVariabelgruppe_ThenItsNameComesFromTheRows()
    {
        // The variabelgruppe falls back the same way the kilde does, and off its own pair of row
        // fields — a step reading "Variabelgruppe" where the rows knew the name would be the
        // trail's most prominent levels degrading with the suite still green.
        var row = Variable("1. Tale", "KODE") with
        {
            VariabelgruppeId = Bakgrunn,
            VariabelgruppeName = "Bakgrunn"
        };
        var client = new FilteringClient(OnePage(row)) { FailFacets = true };

        var cut = RenderFiltered(client, new VariableFilter { VariabelgruppeIds = [Bakgrunn] });

        var crumb = Crumbs(cut).Single();

        Assert.Equal("Bakgrunn", crumb.TextContent);
        Assert.Equal("no", CrumbLang(crumb));
    }

    [Fact]
    public void Render_WhenADatasamlingIsChosen_ThenItsNameComesFromTheFacetsFirst()
    {
        // The facets carry the level now, so the step is named even where no row on screen belongs
        // to it — the state a chosen value plus a search term reaches all the time.
        var cut = RenderFiltered(
            new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWithDatasamlinger()),
            new VariableFilter { DatasamlingIds = [Tromso1] });

        var crumb = Crumbs(cut).Single();

        Assert.Equal("Tromsø 1", crumb.TextContent);
        Assert.Equal("no", CrumbLang(crumb));
    }

    [Fact]
    public void Render_WhenNothingOnScreenKnowsAValuesName_ThenTheStepFallsBackToTheLevelsOwnWord()
    {
        // A guid in a trail is not information, and the step still has to be pressable to clear
        // what is under it — so an unknown value is drawn as its level rather than dropped.
        var cut = RenderFiltered(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                                 new VariableFilter { DatasamlingIds = [Inklusjon2] });

        var crumb = Crumbs(cut).Single();

        Assert.Equal("Datasamling", crumb.TextContent);
        // Our prose rather than a name out of the catalogue, so it must not be announced as
        // Norwegian — the same rule the variable panel's kildetype step follows. Nothing inside
        // the step is langed either: the marking lives on a span around catalogue words alone.
        Assert.Null(CrumbLang(crumb));
    }

    [Fact]
    public void ActiveFilters_WhenNothingOnScreenKnowsAValuesName_ThenItStillHasAChipOfItsOwn()
    {
        // The state above, from the removal side. The trail's × used to be the only control over a
        // hierarchy value the cross-filtered facets do not name, so without a chip of its own the
        // change that took the × away would leave "Fjern alle filtre". (Fhi.Metadata-oj286)
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderFiltered(client, new VariableFilter
        {
            DatasamlingIds = [Inklusjon2],
            DataTypes = ["1"]
        });

        // The level's own word, exactly as the trail's step reads it — the chip names what it takes
        // off, and a guid would name nothing. It stands where the kilde facet holding that level
        // stands, ahead of the datatype, rather than after every facet in the panel.
        Assert.Equal(["Datasamling", "Tekst"], Chips(cut));
        Assert.Equal("Fjern filteret Datasamling",
                     AccessibleName.Of(cut.FindAll(".munin-explorer-filters__chip")[0]
                                          .QuerySelector(".munin-explorer-filters__chip-remove")!));

        RemoveChip(cut, "Datasamling");

        // Only that one value: the datatype the reader also chose is what "Fjern alle filtre"
        // would have taken with it.
        Assert.Empty(client.SearchFilter!.DatasamlingIds);
        Assert.Equal(["1"], client.SearchFilter!.DataTypes);
    }

    [Theory]
    [InlineData("kilde", "Kilde")]
    [InlineData("delkilde", "Delkilde")]
    [InlineData("datasamling", "Datasamling")]
    [InlineData("variabelgruppe", "Variabelgruppe")]
    public void ActiveFilters_WhenAnUnnamedValueIsRemoved_ThenOnlyItsOwnLevelLosesIt(
        string level, string word)
    {
        // One case per row of the fallback table, because each row pairs a level's ids with the
        // list its chip writes back and a row wired to a neighbour's list is a chip that clears
        // another filter — or, when both are empty, one that does nothing at all — while every
        // other test here stays green. The variabelgruppe row is the one production reaches by
        // design: the API answers that facet with an empty shortlist until a kilde is chosen, so a
        // host mounting from a shared link gets its chip from here. (Fhi.Metadata-oj286)
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderFiltered(client, UnknownAtEveryLevel());

        Assert.Equal(["Kilde", "Delkilde", "Datasamling", "Variabelgruppe", "Tekst"], Chips(cut));

        RemoveChip(cut, word);

        var applied = client.SearchFilter!;

        Assert.Equal(Survivors("kilde", UnknownKilde), applied.KildeIds);
        Assert.Equal(Survivors("delkilde", UnknownDelkilde), applied.DelkildeIds);
        Assert.Equal(Survivors("datasamling", UnknownDatasamling), applied.DatasamlingIds);
        Assert.Equal(Survivors("variabelgruppe", UnknownGruppe), applied.VariabelgruppeIds);
        // And never the datatype, which is what "Fjern alle filtre" would have taken as well.
        Assert.Equal(["1"], applied.DataTypes);

        IReadOnlyList<Guid> Survivors(string of, Guid id) => level == of ? [] : [id];
    }

    [Fact]
    public void ActiveFilters_WhenTwoValuesOnOneLevelHaveNoName_ThenTheyAreOneChipAndNotTwoAlike()
    {
        // Two chips both reading "Datasamling" would be two controls a screen reader cannot tell
        // apart, announced with the same sentence — and pressing one would leave one named
        // identically behind, so the press would read as having done nothing. The trail collapses
        // several values on a level for the same reason. (Fhi.Metadata-oj286)
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderFiltered(client, new VariableFilter
        {
            DatasamlingIds = [Inklusjon2, UnknownDatasamling],
            DataTypes = ["1"]
        });

        Assert.Equal(["Datasamling (+1)", "Tekst"], Chips(cut));

        RemoveChip(cut, "Datasamling (+1)");

        // One press takes both, because neither could be told from the other to be pressed on its
        // own — and the datatype still survives it.
        Assert.Empty(client.SearchFilter!.DatasamlingIds);
        Assert.Equal(["1"], client.SearchFilter!.DataTypes);
    }

    [Fact]
    public void ActiveFilters_WhenOnlyTheRowsKnowAValuesName_ThenItsChipIsItsOwnAndNotTheCollapsedOne()
    {
        // A datasamling the facets left out but a result row names: the chip says the name, so it
        // is nothing like the value beside it that nothing can name, and removing it leaves that
        // one — and only that one — behind. (Fhi.Metadata-oj286)
        var row = Variable("1. Tale", "KODE") with { DatasamlingId = Inklusjon2, DatasamlingName = "Inklusjon" };
        var client = new FilteringClient(OnePage(row));
        var cut = RenderFiltered(client, new VariableFilter
        {
            DatasamlingIds = [Inklusjon2, UnknownDatasamling]
        });

        Assert.Equal(["Inklusjon", "Datasamling"], Chips(cut));

        RemoveChip(cut, "Inklusjon");

        Assert.Equal([UnknownDatasamling], client.SearchFilter!.DatasamlingIds);
    }

    [Fact]
    public void Breadcrumb_WhenAStepIsPressed_ThenEveryLevelUnderItIsCleared()
    {
        // The acceptance criterion: a step removes what is below it and keeps itself.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderFiltered(client, new VariableFilter
        {
            KildeIds = [Tromso],
            DelkildeIds = [Tromso4],
            DatasamlingIds = [Inklusjon2],
            VariabelgruppeIds = [Bakgrunn]
        });

        Crumb(cut, "Tromsø 4").Click();

        Assert.Equal([Tromso], client.SearchFilter?.KildeIds);
        Assert.Equal([Tromso4], client.SearchFilter?.DelkildeIds);
        Assert.Empty(client.SearchFilter!.DatasamlingIds);
        Assert.Empty(client.SearchFilter!.VariabelgruppeIds);

        // And the trail itself shortens to the step that was pressed, which is the re-render the
        // press exists to produce: two steps go from the end, and the step left last takes on
        // being current — which is what drops its aria-label, since pressing it now does nothing.
        // Not a guard on SetKey(crumb.Level), which nothing here can see: a press only ever drops
        // steps off the end, which positional patching lands on identically. What the key is for
        // is a level appearing in the middle, from the panel rather than from here.
        Assert.Equal(["Tromsøundersøkelsen", "Tromsø 4"], Crumbs(cut).Select(b => b.TextContent));
        Assert.Equal("true", Crumbs(cut)[^1].GetAttribute("aria-current"));
        Assert.False(Crumbs(cut)[^1].HasAttribute("aria-label"));
    }

    [Fact]
    public void Breadcrumb_WhenAStepIsPressed_ThenTheFiltersThatAreNotPartOfThePathSurvive()
    {
        // A datatype is not a place in the catalogue. Taking it out because the reader stepped
        // back up the hierarchy would be a filter disappearing with no control having said so.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderFiltered(client, new VariableFilter
        {
            KildeIds = [Tromso],
            VariabelgruppeIds = [Bakgrunn],
            DataTypes = ["1"],
            IncludeHistorical = true
        });

        Crumb(cut, "Tromsøundersøkelsen").Click();

        Assert.Empty(client.SearchFilter!.VariabelgruppeIds);
        Assert.Equal(["1"], client.SearchFilter?.DataTypes);
        Assert.True(client.SearchFilter?.IncludeHistorical);
    }

    [Fact]
    public void Render_WhenADelkildeIsTicked_ThenExactlyOneControlOffersToRemoveIt()
    {
        // The defect this trail was reshaped for: the chip and the crumb drew the same delkilde in
        // two adjacent rows, each with an × of its own, so one ticked value had two ways to be
        // undone. The chip is the one that removes, and it is the only one — deleting nothing but
        // the trail's own × is what settles it. (Fhi.Metadata-oj286)
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderFiltered(client, new VariableFilter
        {
            KildeIds = [Tromso],
            DelkildeIds = [Tromso4]
        });

        var removes = cut.FindAll("button")
            .Where(b => AccessibleName.Of(b).StartsWith("Fjern filteret Tromsø 4", StringComparison.Ordinal))
            .ToList();

        Assert.Single(removes);
        Assert.Equal("munin-explorer-filters__chip-remove", removes[0].ClassName);

        // And nothing inside the trail removes anything at all — not this value, not the hierarchy
        // wholesale. A crumb narrows; that is a different action from the chip beside it rather
        // than a second copy of it.
        Assert.All(cut.Find(".munin-explorer-breadcrumb").QuerySelectorAll("button"),
                   b => Assert.DoesNotContain("Fjern", AccessibleName.Of(b), StringComparison.Ordinal));
    }

    [Fact]
    public void Render_WhenTheHierarchyIsChosen_ThenThereIsStillOneChipPerChosenValueAcrossEveryFacet()
    {
        // Fhi.Metadata-l9l2n.82's AC2, asserted from here as well because this bead is the one that
        // could have broken it: dropping the hierarchy values from the chip row was the other way
        // to stop the trail and the chips reading as duplicates.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWithDatasamlinger());

        // Two datasamlinger, one the facets name and one they do not, because the second is the
        // value that had no chip at all while the trail's × was the control for it.
        var cut = RenderFiltered(client, new VariableFilter
        {
            KildeIds = [Tromso],
            DelkildeIds = [Tromso4],
            DatasamlingIds = [Tromso4Round, Inklusjon2],
            VariabelgruppeIds = [Bakgrunn],
            DataTypes = ["1"]
        });

        // Spelled out rather than summed back off the filter this renders from, which would assert
        // only that the chips are built from the filter and not that every chosen value reaches
        // the row. The unnamed datasamling sits with the rest of the kilde facet's values rather
        // than after the datatype: one level split across two ends of the row would read as two
        // different filters, on nothing but which values the payload happened to name.
        Assert.Equal(
            ["Tromsøundersøkelsen", "Tromsø 4", "Fjerde runde", "Datasamling", "Bakgrunn", "Tekst"],
            Chips(cut));
        Assert.Equal(6, cut.FindAll(".munin-explorer-filters__chip").Count);
    }

    [Fact]
    public void Breadcrumb_WhenAStepIsPressed_ThenTheChipsForTheClearedLevelsGoWithThem()
    {
        // The trail and the chip row read one filter, so a press that clears the levels below a
        // step has to take their chips with it in the same render — otherwise the row over the
        // results would offer to remove a value the trail says is no longer chosen.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")), FacetsWithDatasamlinger());
        var cut = RenderFiltered(client, new VariableFilter
        {
            KildeIds = [Tromso],
            DelkildeIds = [Tromso4],
            VariabelgruppeIds = [Bakgrunn],
            DataTypes = ["1"]
        });

        Crumb(cut, "Tromsøundersøkelsen").Click();

        Assert.Equal(["Tromsøundersøkelsen"], Crumbs(cut).Select(b => b.TextContent));

        var chips = cut.FindAll(".munin-explorer-filters__chip").Select(c => c.TextContent).ToList();

        Assert.DoesNotContain(chips, c => c.StartsWith("Tromsø 4", StringComparison.Ordinal));
        Assert.DoesNotContain(chips, c => c.StartsWith("Bakgrunn", StringComparison.Ordinal));
        // The kilde it narrowed to keeps its chip, and so does the datatype the trail does not own.
        Assert.Equal(2, chips.Count);
    }

    [Fact]
    public void Breadcrumb_WhenTheDeepestStepIsPressed_ThenNothingIsFetched()
    {
        // It has nothing under it to clear, so ApplyFilterAsync is handed the filter already in
        // force and returns without a request. That is what makes it safe for it to stay a button.
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));
        var cut = RenderFiltered(client, new VariableFilter { KildeIds = [Tromso], DelkildeIds = [Tromso4] });

        Crumb(cut, "Tromsø 4").Click();

        Assert.Equal(1, client.SearchCalls); // the initial load, and nothing since
    }

    [Fact]
    public void Render_WhenTheTrailIsDrawn_ThenEveryStepIsAButtonAndTheDeepestSaysItIsWhereYouAre()
    {
        // Every step is a button, including the last. Pressing a step makes it the last step, so a
        // last step drawn as plain text would take the control the reader just pressed out of the
        // document and drop focus to <body> — the failure the pager's aria-disabled and the
        // ever-present clear button both exist to avoid.
        var cut = RenderFiltered(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                                 new VariableFilter { KildeIds = [Tromso], DelkildeIds = [Tromso4] });

        var steps = Crumbs(cut);

        Assert.All(steps, b => Assert.Equal("button", b.GetAttribute("type")));
        Assert.False(steps[0].HasAttribute("aria-current"));
        Assert.Equal("true", steps[1].GetAttribute("aria-current"));

        // What pressing it does, which the name on its own does not say — and starting with the
        // visible text, so speech input can still reach it (WCAG 2.5.3). The step you are already
        // on has none, because pressing it does nothing.
        Assert.Equal("Tromsøundersøkelsen – avgrens til dette nivået", steps[0].GetAttribute("aria-label"));
        Assert.False(steps[1].HasAttribute("aria-label"));
    }

    [Fact]
    public void Render_WhenTheTrailIsDrawn_ThenItIsBuiltFromShapesRatherThanFromNewClassNames()
    {
        // The steps are filter buttons, not navigating links, so Stiler's .breadcrumbs (worn by
        // DetailTrail) does not apply: the trail is an <ol> of buttons whose two names are handles,
        // the steps reusing the panel's crumb name rather than minting a second one.
        var cut = RenderFiltered(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                                 new VariableFilter { KildeIds = [Tromso] });

        var trail = cut.Find(".munin-explorer-breadcrumb");

        // The span the Norwegian marking hangs on is invisible to a stylesheet too — it exists for
        // the synthesiser, not for a rule.
        Assert.All(trail.QuerySelectorAll("ol, li, span"), e => Assert.False(e.HasAttribute("class")));
        Assert.All(Crumbs(cut), b => Assert.Equal("hd-button-reset munin-explorer-crumb", b.ClassName));

        // A named role="navigation" on the region rather than a bare <nav>, exactly as the pager
        // does it: the landmark is worth having and it must not sit anonymously among the host
        // page's own. The name is there and not on the <ol>, which would otherwise be announced
        // with the same words one breath later. It is the trail's own words rather than this
        // instance's title, which is one constant and would part two mounted explorers no better —
        // see the codebehind.
        Assert.Equal("navigation", trail.GetAttribute("role"));
        Assert.Equal("Valgt hierarki", AccessibleName.Of(trail));
        Assert.False(trail.QuerySelector("ol")!.HasAttribute("aria-label"));
        Assert.Empty(cut.FindAll("nav"));

        // Every button in the trail is a step. The × that used to empty the hierarchy is gone with
        // its name: the chip row is the only place a filter is removed. (Fhi.Metadata-oj286)
        Assert.All(trail.QuerySelectorAll("button"),
                   b => Assert.Equal("hd-button-reset munin-explorer-crumb", b.ClassName));
    }

    [Fact]
    public void Render_WhenTheLanguageIsEn_ThenTheTrailIsEnglishAndTheCatalogueStaysNorwegian()
    {
        // The same split the panel's kilde trail makes: the names are Munin's whatever the UI is,
        // and only the prose around them follows Language.
        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE"))),
                             b => b.Add(c => c.Language, "en")
                                   .Add(c => c.Filter, new VariableFilter
                                   {
                                       KildeIds = [Tromso],
                                       DatasamlingIds = [Inklusjon2]
                                   }));

        var steps = Crumbs(cut);

        Assert.Equal("Tromsøundersøkelsen", steps[0].TextContent);
        // The lang wraps the catalogue's words only. It cannot go on the button, because the
        // button carries the aria-label below — English prose, which a Norwegian voice would
        // mangle, and which is exactly the mistake the period column's remarks name.
        Assert.Equal("no", CrumbLang(steps[0]));
        Assert.Equal("Tromsøundersøkelsen – narrow to this level", steps[0].GetAttribute("aria-label"));

        // The unknown datasamling falls back to the level's own word, which is ours and therefore
        // English here — and carries no lang for exactly that reason.
        Assert.Equal("Data collection", steps[1].TextContent);
        Assert.Null(CrumbLang(steps[1]));

        Assert.Equal("Selected hierarchy",
                     AccessibleName.Of(cut.Find(".munin-explorer-breadcrumb")));
    }

    [Fact]
    public void Breadcrumb_WhenAStepIsPressed_ThenTheHostIsToldWhatIsNowInForce()
    {
        // The trail changes the filter, so it owes the host the same callback every facet button
        // does — otherwise a shared link keeps a hierarchy the page has already stepped out of.
        VariableFilter? reported = null;
        var client = new FilteringClient(OnePage(Variable("1. Tale", "KODE")));

        var cut = RenderWith(client, b => b
            .Add(c => c.Filter, new VariableFilter { KildeIds = [Tromso], DelkildeIds = [Tromso4] })
            .Add(c => c.FilterChanged, f => reported = f));

        Crumb(cut, "Tromsøundersøkelsen").Click();

        Assert.Equal([Tromso], reported?.KildeIds);
        Assert.Empty(reported!.DelkildeIds);
    }

    // ---------------------------------------------------------------------------------
    // The detail panel. The one thing that has to hold is the acceptance criterion itself:
    // selecting a variable shows its detail without a page navigation. Everything else here
    // follows from the panel living inside the row — the selection can only ever be a row on
    // screen, and the host is told which one so a reader's place can be linked to.
    // ---------------------------------------------------------------------------------

    private static readonly Guid TaleId = new("dddddddd-0000-0000-0000-000000000001");
    private static readonly Guid SpyttId = new("dddddddd-0000-0000-0000-000000000002");

    // The two owners every detail below names, so a variable panel always has both buttons under
    // it and the fetches they start can be told apart by id.
    private static readonly Guid AlsId = new("eeeeeeee-0000-0000-0000-000000000001");
    private static readonly Guid InklusjonId = new("eeeeeeee-0000-0000-0000-000000000002");

    /// <summary>A row with an id a test can hand back to the component as a selection.</summary>
    private static VariableSummary Row(Guid id, string name, string? description = null) => new()
    {
        Id = id,
        Code = $"V_ALS.F1.{name}",
        PreferredTerm = name,
        KildeName = "Als registeret",
        DatasamlingName = "Inklusjon",
        Description = description
    };

    /// <summary>A detail payload shaped like the captured one, with every field the panel draws.</summary>
    private static VariableDetail Detail(Guid id, string name = "1. Tale") => new()
    {
        Id = id,
        Code = $"V_ALS.F1.{name}",
        PreferredTerm = name,
        Description = $"Angir pasientens grad av utfall på «{name}».",
        KildeId = AlsId,
        KildeName = "Als registeret",
        KildeShortName = "ALS",
        KildeType = "nasjonaltMedisinskKvalitetsregister",
        DatasamlingId = InklusjonId,
        DatasamlingName = "Inklusjon",
        VariabelgruppeName = "Funksjonsscore",
        DataFrom = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
        DataTo = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero),
        AllVariabelgrupper = [new() { Id = Bakgrunn, Name = "Funksjonsscore" }],
        KodeverkLinks =
        [
            new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2336", HasCodeValues = true },
            new()
            {
                KodeverkType = "AdministrativtKodeverk",
                KodeverkReference = "2.16.578.1.12.4.1.1.7110",
                DisplayName = "ICD-10"
            }
        ]
    };

    /// <summary>Answers the search from one page and the detail endpoint from what it was given.</summary>
    private sealed class DetailClient(Page<VariableSummary> answer) : EmptyMuninExplorerClient
    {
        private readonly Dictionary<Guid, VariableDetail> _details = [];

        // One source per stalled detail fetch, none of them completed on their own, so a test can
        // keep a detail in flight while it opens another row — and can fault the first of two while
        // the second is still hanging, which is the only way to reach the reopened-panel guard.
        private readonly List<TaskCompletionSource<VariableDetail?>> _stalls = [];

        // What the searches after the current Answer are answered with, in order: a page to hand
        // back, or null to throw. Empty means every search is answered from Answer.
        private readonly Queue<Page<VariableSummary>?> _nextAnswers = new();

        /// <summary>The rows the next search answers with — settable, so a search can replace them.</summary>
        public Page<VariableSummary> Answer { get; set; } = answer;

        public int SearchCalls { get; private set; }
        public string? LastSearch { get; private set; }
        public VariableFilter? LastFilter { get; private set; }

        /// <summary>How many detail fetches have been left hanging.</summary>
        public int Stalls => _stalls.Count;

        public int DetailCalls { get; private set; }
        public Guid LastDetailId { get; private set; }
        public bool LastIncludeHistorical { get; private set; }

        /// <summary>Fail every detail fetch from the next one on.</summary>
        public bool FailDetail { get; set; }

        /// <summary>Never answer a detail fetch from the next one on.</summary>
        public bool StallDetail { get; set; }

        /// <summary>Fail every filters call, so the panel never stores a payload to read from.</summary>
        public bool FailFilters { get; set; }

        public DetailClient Knows(VariableDetail detail)
        {
            _details[detail.Id] = detail;

            return this;
        }

        /// <summary>Answer one search after the current <see cref="Answer"/>; null fails it outright.</summary>
        public DetailClient Then(Page<VariableSummary>? next)
        {
            _nextAnswers.Enqueue(next);

            return this;
        }

        /// <summary>Answer the oldest detail fetch still hanging.</summary>
        public void AnswerStalled(VariableDetail detail) => Oldest().TrySetResult(detail);

        /// <summary>Fail the oldest detail fetch still hanging.</summary>
        public void FailStalled() => Oldest().TrySetException(new HttpRequestException("nede"));

        /// <summary>Refuse the oldest detail fetch still hanging with the API's 429.</summary>
        /// <remarks>
        /// The abandoned-fetch guard is written once per catch branch, so the 429 branch has its own
        /// copy of it — and a copy is exactly the thing that can be inverted or left out without any
        /// other test noticing.
        /// </remarks>
        public void RateLimitStalled() =>
            Oldest().TrySetException(new MuninExplorerRateLimitedException(TimeSpan.FromSeconds(30)));

        private TaskCompletionSource<VariableDetail?> Oldest() =>
            _stalls.First(stall => !stall.Task.IsCompleted);

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default,
            SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            SearchCalls++;
            LastSearch = search;
            LastFilter = filter;

            if (SearchGates.TryGetValue(SearchCalls, out var gate))
            {
                return Gated(gate);
            }

            if (_nextAnswers.Count == 0)
            {
                return Task.FromResult(Answer);
            }

            return _nextAnswers.Dequeue() is { } next
                ? Task.FromResult(next)
                : throw new HttpRequestException("nede");
        }

        /// <summary>Search calls, by their number, held until the test releases them.</summary>
        public Dictionary<int, TaskCompletionSource> SearchGates { get; } = [];

        private async Task<Page<VariableSummary>> Gated(TaskCompletionSource gate)
        {
            await gate.Task;

            if (_nextAnswers.Count == 0)
            {
                return Answer;
            }

            return _nextAnswers.Dequeue() ?? throw new HttpRequestException("nede");
        }

        /// <summary>What the filters endpoint answers with; null answers with no facets at all.</summary>
        public FilterOptions? Facets { get; set; }

        public override Task<FilterOptions> GetFiltersAsync(
            string? search = null, VariableFilter? filter = null, string? language = null,
            CancellationToken cancellationToken = default) =>
            FailFilters
                ? throw new HttpRequestException("nede")
                : Facets is { } facets
                    ? Task.FromResult(facets)
                    : base.GetFiltersAsync(search, filter, language, cancellationToken);

        /// <summary>Refuse every detail fetch from the next one on with the API's 429.</summary>
        /// <remarks>
        /// Its own switch beside <see cref="FailDetail"/> rather than a mode of it, for the reason
        /// the separate <c>RateLimitedClient</c> exists: the point of the tests using it is that the
        /// panel tells the two failures apart, and one flag could not show that.
        /// </remarks>
        public bool RateLimitDetail { get; set; }

        public override Task<VariableDetail?> GetVariableAsync(
            Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default)
        {
            DetailCalls++;
            LastDetailId = id;
            LastIncludeHistorical = includeHistorical;

            if (RateLimitDetail)
            {
                throw new MuninExplorerRateLimitedException(TimeSpan.FromSeconds(30));
            }

            if (FailDetail)
            {
                throw new HttpRequestException("nede");
            }

            if (StallDetail)
            {
                var stall = new TaskCompletionSource<VariableDetail?>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                _stalls.Add(stall);

                return stall.Task;
            }

            // Explicit, because Task.FromResult would infer a non-nullable result and the whole
            // point of the answer is that a variable the catalogue does not publish comes back null.
            return Task.FromResult<VariableDetail?>(_details.GetValueOrDefault(id));
        }

        // The two owner endpoints, kept on the same fake as the detail because that is how they are
        // reached: a kilde is only ever opened from a variable panel that is already on screen.
        private readonly Dictionary<Guid, KildeDetail> _kilder = [];
        private readonly Dictionary<Guid, DatasamlingDetail> _datasamlinger = [];

        // Only the kilde fetch can be stalled, and that is enough: the swap the generation guard
        // exists for needs one owner hanging and the other answering, which is exactly this.
        private readonly List<TaskCompletionSource<KildeDetail?>> _kildeStalls = [];

        public int KildeCalls { get; private set; }
        public int DatasamlingCalls { get; private set; }
        public Guid LastSourceId { get; private set; }

        /// <summary>Fail every owner fetch, of either kind, from the next one on.</summary>
        public bool FailSource { get; set; }

        /// <summary>Refuse every owner fetch, of either kind, with the API's 429.</summary>
        public bool RateLimitSource { get; set; }

        /// <summary>Never answer a kilde fetch from the next one on.</summary>
        public bool StallKilde { get; set; }

        public DetailClient Knows(KildeDetail kilde)
        {
            _kilder[kilde.Id] = kilde;

            return this;
        }

        public DetailClient Knows(DatasamlingDetail datasamling)
        {
            _datasamlinger[datasamling.Id] = datasamling;

            return this;
        }

        private readonly Dictionary<Guid, DelkildeDetail> _delkilder = [];

        public List<Guid> DelkilderAskedFor { get; } = [];

        public DetailClient Knows(DelkildeDetail delkilde)
        {
            _delkilder[delkilde.Id] = delkilde;

            return this;
        }

        /// <summary>Fail every delkilde fetch from the next one on.</summary>
        public bool FailDelkilde { get; set; }

        /// <summary>Answer every delkilde fetch with null from the next one on, as an unpublished one is.</summary>
        public bool DelkildeGone { get; set; }

        public override Task<DelkildeDetail?> GetDelkildeAsync(Guid id, CancellationToken cancellationToken = default)
        {
            DelkilderAskedFor.Add(id);

            if (FailDelkilde)
            {
                throw new HttpRequestException("nede");
            }

            return Task.FromResult(DelkildeGone ? null : _delkilder.GetValueOrDefault(id));
        }

        /// <summary>Answer the oldest kilde fetch still hanging.</summary>
        public void AnswerStalledKilde(KildeDetail kilde) =>
            _kildeStalls.First(stall => !stall.Task.IsCompleted).TrySetResult(kilde);

        public override Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default)
        {
            KildeCalls++;
            LastSourceId = id;

            if (RateLimitSource)
            {
                throw new MuninExplorerRateLimitedException(TimeSpan.FromSeconds(30));
            }

            if (FailSource)
            {
                throw new HttpRequestException("nede");
            }

            if (StallKilde)
            {
                var stall = new TaskCompletionSource<KildeDetail?>(TaskCreationOptions.RunContinuationsAsynchronously);
                _kildeStalls.Add(stall);

                return stall.Task;
            }

            // Explicit for the reason GetVariableAsync is: null is the answer for something the
            // catalogue does not publish, and it has to survive the inference.
            return Task.FromResult<KildeDetail?>(_kilder.GetValueOrDefault(id));
        }

        public override Task<DatasamlingDetail?> GetDatasamlingAsync(Guid id, CancellationToken cancellationToken = default)
        {
            DatasamlingCalls++;
            LastSourceId = id;

            if (RateLimitSource)
            {
                throw new MuninExplorerRateLimitedException(TimeSpan.FromSeconds(30));
            }

            if (FailSource)
            {
                throw new HttpRequestException("nede");
            }

            return Task.FromResult<DatasamlingDetail?>(_datasamlinger.GetValueOrDefault(id));
        }

        // The codes endpoint, on the same fake for the reason the owners are: a code list is only
        // ever reached from a variable panel that is already open.
        private readonly Dictionary<(string Type, string Reference), KodeverkCodes> _codeLists = [];

        /// <summary>Every codes fetch made, in order — which is how "not until asked" is tested.</summary>
        public List<(Guid VariableId, string Type, string Reference)> CodeRequests { get; } = [];

        /// <summary>The fetches made for one reference.</summary>
        /// <remarks>
        /// A nameless link is fetched with the variable, so a test about a control's own fetching
        /// can no longer count the whole list (Fhi.Metadata-l9l2n.38).
        /// </remarks>
        public IReadOnlyList<(Guid VariableId, string Type, string Reference)> RequestsFor(string reference) =>
            [.. CodeRequests.Where(request => request.Reference == reference)];

        /// <summary>Fail every codes fetch from the next one on.</summary>
        public bool FailCodes { get; set; }

        /// <summary>Refuse every codes fetch from the next one on with the API's 429.</summary>
        public bool RateLimitCodes { get; set; }

        /// <summary>Never answer a codes fetch from the next one on.</summary>
        /// <remarks>
        /// The counterpart to <see cref="StallKilde"/>, and there for the same reason: the loading
        /// line, the de-duplication of a request already in flight and the generation guard all
        /// only exist between the ask and the answer, and a fetch that completes synchronously
        /// never spends any time there.
        /// </remarks>
        public bool StallCodes { get; set; }

        private readonly List<TaskCompletionSource<KodeverkCodes?>> _codeStalls = [];

        public DetailClient Knows(KodeverkCodes codes)
        {
            _codeLists[(codes.KodeverkType, codes.KodeverkReference)] = codes;

            return this;
        }

        /// <summary>Answer the oldest codes fetch still hanging.</summary>
        /// <remarks>
        /// Call it from inside <c>cut.InvokeAsync</c>, which every caller does, and the component's
        /// continuation has run by the time this returns: the stall completes its continuations
        /// inline, and the awaiting continuation captured the renderer's synchronisation context —
        /// which is the current one there — so the task machinery runs it on the spot rather than
        /// posting it.
        /// <para>
        /// That is the whole reason for not asking for <c>RunContinuationsAsynchronously</c> here.
        /// An answer the generation guard is <em>supposed</em> to drop leaves nothing behind to
        /// wait for, so a test about one has nothing to poll and no choice but to know it has
        /// landed. Nudging the dispatcher one turn is not that: with the continuation queued
        /// asynchronously the answer can still be a thread-pool hop away, and the test then races
        /// the very thing it is checking.
        /// </para>
        /// </remarks>
        public void AnswerStalledCodes(KodeverkCodes codes) =>
            _codeStalls.First(stall => !stall.Task.IsCompleted).TrySetResult(codes);

        public override Task<KodeverkCodes?> GetKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference,
            CancellationToken cancellationToken = default)
        {
            CodeRequests.Add((variableId, kodeverkType, kodeverkReference));

            if (RateLimitCodes)
            {
                throw new MuninExplorerRateLimitedException(TimeSpan.FromSeconds(30));
            }

            if (FailCodes)
            {
                throw new HttpRequestException("nede");
            }

            if (StallCodes)
            {
                // Continuations inline deliberately - see AnswerStalledCodes.
                var stall = new TaskCompletionSource<KodeverkCodes?>();
                _codeStalls.Add(stall);

                return stall.Task;
            }

            // Explicit for the reason the other two are: a link the register does not know answers
            // null, and that has to survive the inference.
            return Task.FromResult<KodeverkCodes?>(
                _codeLists.GetValueOrDefault((kodeverkType, kodeverkReference)));
        }
    }

    private static IReadOnlyList<AngleSharp.Dom.IElement> Toggles(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("ul.munin-explorer-data-list button.munin-explorer-dataitem-main__name");
    // The row's name button is its disclosure, with the chevron inside it. (Fhi.Metadata-35w0p.78)

    private static AngleSharp.Dom.IElement Panel(IRenderedComponent<VariableSearch> cut) =>
        cut.Find(".munin-explorer-detail");

    /// <summary>The panel's values, in the order the definition list draws them.</summary>
    // ---------------------------------------------------------------------------------
    // The panel's tabs. Data first, then Detaljer trimmed to what a reader choosing a
    // variable needs (Fhi.Metadata-l9l2n.101). What has to hold is that the split is announced
    // correctly and reachable from a keyboard, because a tablist that costs one tab stop is
    // unusable without arrow keys.

    private static IReadOnlyList<AngleSharp.Dom.IElement> TabButtons(
        IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll(".munin-explorer-meta__tabs [role=tab]");

    private static AngleSharp.Dom.IElement TabButton(IRenderedComponent<VariableSearch> cut, string label) =>
        TabButtons(cut).Single(b => b.TextContent == label);

    // What Detaljer says, for a test that only needs to know the detail arrived.
    private static string AboutText(IRenderedComponent<VariableSearch> cut) => ShowAbout(cut).TextContent;

    // The Data tab opens first, so a test about Detaljer has to ask for it.
    private static AngleSharp.Dom.IElement ShowAbout(IRenderedComponent<VariableSearch> cut)
    {
        TabButton(cut, "Detaljer").Click();

        return cut.Find(".munin-explorer-detail [role=tabpanel]");
    }

    [Theory]
    [InlineData("no", "Detaljer")]
    [InlineData("en", "Details")]
    public void Panel_WhenOpened_ThenDataIsTheFirstTabAndSelected(string language, string about)
    {
        var cut = RenderWith(TwoRows(), b => b.Add(c => c.Language, language));

        Toggles(cut)[0].Click();

        // Label and order asked apart: a relabelled old pair passes the one and fails the other.
        Assert.Equal(new[] { "Data", about }.Order(StringComparer.Ordinal),
                     TabButtons(cut).Select(b => b.TextContent).Order(StringComparer.Ordinal));
        Assert.Equal("Data", TabButtons(cut)[0].TextContent);
        Assert.Equal(about, TabButtons(cut)[1].TextContent);

        Assert.Equal(["true", "false"], TabButtons(cut).Select(b => b.GetAttribute("aria-selected")));

        // Only the selected tab is in the tab order, which is what keeps the tablist at one stop
        // rather than one per tab.
        Assert.Equal(["0", "-1"], TabButtons(cut).Select(b => b.GetAttribute("tabindex")));

        var panel = cut.Find("[role=tabpanel]");

        Assert.Equal(TabButtons(cut)[0].Id, panel.GetAttribute("aria-labelledby"));
        Assert.Equal(panel.Id, TabButtons(cut)[0].GetAttribute("aria-controls"));
    }

    // Named after one of its own tabs, the tablist would announce "Detaljer" before a reader
    // reaches the Data tab that is selected.
    [Fact]
    public void Panel_WhenOpened_ThenTheTablistIsNamedAfterTheVariableAndNotATab()
    {
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();

        var tablist = cut.Find(".munin-explorer-detail [role=tablist]");

        Assert.False(tablist.HasAttribute("aria-label"));
        Assert.Equal(cut.Find(".munin-explorer-detail").GetAttribute("aria-labelledby"),
                     tablist.GetAttribute("aria-labelledby"));

        var name = cut.Find($"#{tablist.GetAttribute("aria-labelledby")}").TextContent.Trim();

        Assert.NotEmpty(name);
        Assert.DoesNotContain(name, TabButtons(cut).Select(b => b.TextContent));
    }

    [Fact]
    public void Panel_WhenOpened_ThenTheDataTabShowsTheKodeverkAndDetaljerTheDescription()
    {
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();

        // The kind of kodeverk is the heading, so it is the heading that says the tab arrived.
        var data = cut.Find(".munin-explorer-detail [role=tabpanel]");

        Assert.Contains("Kildekodeverk", data.TextContent);
        Assert.DoesNotContain(Detail(TaleId).Description, data.TextContent);

        var about = ShowAbout(cut);

        Assert.Equal(["false", "true"], TabButtons(cut).Select(b => b.GetAttribute("aria-selected")));
        Assert.Contains(Detail(TaleId).Description, about.TextContent);
        Assert.DoesNotContain("Kildekodeverk", about.TextContent);
    }

    [Fact]
    public void About_WhenTheDetailIsRich_ThenItShowsTheDescriptionCodeDatatypeDatasamlingerAndValuedFieldsAndNothingElse()
    {
        // THE TRAP: relabelling the old Details tab leaves the kilde trail, the instruments and the
        // period in, and passes every other test here (Fhi.Metadata-35w0p.85). Munin's valued fields
        // belong since ADO 121586, but bare, without the whole view's group headings.
        var id = Guid.NewGuid();
        var detail = Detail(id) with
        {
            DataType = "2",
            AllDatasamlinger =
            [
                new() { Id = InklusjonId, Name = "Inklusjon" },
                new() { Id = Guid.NewGuid(), Name = "Oppfølging" },
            ],
            Instruments = [new() { Id = Guid.NewGuid(), Code = "RAND-36", PreferredTerm = "RAND-36 spørreskjema" }],
            AdditionalProperties = new Dictionary<string, string?> { ["Opprinnelse"] = "Registrert i skjema" },
            PropertyMetadata =
            [
                new()
                {
                    Key = "Opprinnelse",
                    SortOrder = 10,
                    Type = "Text",
                    DisplayNameTranslations = new Dictionary<string, string> { ["no"] = "Opprinnelse" },
                    GroupTranslations = new Dictionary<string, string> { ["no"] = "Om variabelen" },
                },
            ],
        };

        var cut = RenderWith(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(detail));

        Toggles(cut)[0].Click();

        var about = ShowAbout(cut);

        // The description first, then the list.
        Assert.Equal(detail.Description, about.Children[0].TextContent);
        Assert.Equal("DL", about.Children[1].TagName);
        Assert.Equal(2, about.Children.Length);

        Assert.Equal(["Kode", "Datatype", "Datasamlinger", "Opprinnelse"], about.QuerySelectorAll("dt").Select(t => t.TextContent));
        Assert.Equal(detail.Code, about.QuerySelectorAll("dd")[0].TextContent);
        Assert.NotEqual("Ikke oppgitt", about.QuerySelectorAll("dd")[1].TextContent);
        Assert.Equal("Registrert i skjema", about.QuerySelectorAll("dd").Last().TextContent);

        foreach (var absent in new[]
                 {
                     "Als registeret", "Nasjonalt medisinsk kvalitetsregister",
                     "Funksjonsscore", "RAND-36", "2010", "2025",
                     "Kildesti", "Variabelgruppe", "Instrumenter", "Dataperiode",
                     "Identifikasjon", "Plassering", "Egenskaper",
                 })
        {
            Assert.DoesNotContain(absent, about.TextContent, StringComparison.Ordinal);
        }

        Assert.Empty(about.QuerySelectorAll("ol, .munin-explorer-crumb, [class*='munin-explorer-period']"));
        // The datasamlinger are the one list, since the row names only the primary. (Fhi.Metadata-35w0p.85)
        Assert.Equal(["Inklusjon", "Oppfølging"], about.QuerySelectorAll("ul li").Select(li => li.TextContent));
    }

    // The row's Datasamling cell names only the primary, so without this list a reader choosing
    // from the results cannot see that a variable is in four. (Fhi.Metadata-35w0p.85)
    private static IReadOnlyList<string> AboutDatasamlinger(IRenderedComponent<VariableSearch> cut)
    {
        var about = ShowAbout(cut);
        var label = about.QuerySelectorAll("dl > div > dt").SingleOrDefault(t => t.TextContent == "Datasamlinger");

        return label is null ? [] : [.. label.NextElementSibling!.QuerySelectorAll("ul > li").Select(li => li.TextContent)];
    }

    [Fact]
    public void About_WhenTheVariableIsInFourDatasamlinger_ThenAllFourAreListedInPayloadOrder()
    {
        var id = Guid.NewGuid();
        var detail = Detail(id) with
        {
            AllDatasamlinger =
            [
                new() { Id = Guid.NewGuid(), Name = "Oppfølging" },
                new() { Id = InklusjonId, Name = "Inklusjon" },
                new() { Id = Guid.NewGuid(), Name = "Årskontroll" },
                new() { Id = Guid.NewGuid(), Name = "Avslutning" },
            ],
        };
        var cut = RenderWith(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(detail));

        Toggles(cut)[0].Click();

        Assert.Equal(["Oppfølging", "Inklusjon", "Årskontroll", "Avslutning"], AboutDatasamlinger(cut));
        // The row keeps naming the primary alone; the drawer is where the whole list lives.
        Assert.Equal("Inklusjon", CellText(cut, "dataCollection"));
    }

    [Fact]
    public void About_WhenADatasamlingIsUnnamed_ThenItIsDroppedRatherThanDrawnAsAnEmptyItem()
    {
        var id = Guid.NewGuid();
        var detail = Detail(id) with
        {
            AllDatasamlinger =
            [
                new() { Id = InklusjonId, Name = "Inklusjon" },
                new() { Id = Guid.NewGuid(), Name = " " },
                new() { Id = Guid.NewGuid(), Name = "Oppfølging" },
            ],
        };
        var cut = RenderWith(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(detail));

        Toggles(cut)[0].Click();

        Assert.Equal(["Inklusjon", "Oppfølging"], AboutDatasamlinger(cut));
    }

    [Fact]
    public void About_WhenThePayloadNamesOnlyThePrimaryDatasamling_ThenItIsAOneItemList()
    {
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();

        Assert.Equal(["Inklusjon"], AboutDatasamlinger(cut));
    }

    [Fact]
    public void About_WhenMuninHasOtherFields_ThenDetaljerShowsTheValuedOnesOnly()
    {
        var id = Guid.NewGuid();
        var cut = RenderWith(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(ExtraFields.On(Detail(id))));

        Toggles(cut)[0].Click();

        var about = ShowAbout(cut);
        var labels = ExtraFields.Labels(about);
        Assert.Contains("Måleenhet", labels);
        Assert.Contains("kilo", about.TextContent);
        Assert.DoesNotContain("Presisjon", labels);
        Assert.DoesNotContain("Kommentar på engelsk", labels);
        Assert.Single(labels, l => l == "Datatype");
    }

    [Fact]
    public void About_WhenTheVariableIsInNoDatasamling_ThenNothingIsDrawnForThem()
    {
        var id = Guid.NewGuid();
        var detail = Detail(id) with { DatasamlingId = null, DatasamlingName = null };
        var cut = RenderWith(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(detail));

        Toggles(cut)[0].Click();

        var about = ShowAbout(cut);

        Assert.DoesNotContain("Datasamlinger", about.TextContent, StringComparison.Ordinal);
        Assert.Empty(about.QuerySelectorAll("ul"));
    }

    /// <summary>The detail as the API sends it: a datatype code and the DataType vocabulary.</summary>
    private static VariableDetail DetailWithDataType(Guid id, string dataType, bool withOptions) =>
        Detail(id) with
        {
            DataType = dataType,
            PropertyMetadata = withOptions
                ?
                [
                    new PropertyMetadataEntry
                    {
                        Key = "DataType",
                        Type = "SingleSelect",
                        OptionsJson = """[{"value":"1","label":"String","labelEn":"String","displayLabel":"Tekst","displayLabelEn":"Text"},"""
                            + """{"value":"4","label":"Boolean","displayLabel":"Ja/nei"}]"""
                    }
                ]
                : [],
        };

    /// <summary>The value under Detaljer's Datatype label.</summary>
    private static AngleSharp.Dom.IElement AboutDataType(IRenderedComponent<VariableSearch> cut, string language = "no")
    {
        var (tab, field) = language == "en" ? ("Details", "Data type") : ("Detaljer", "Datatype");
        TabButton(cut, tab).Click();
        var about = cut.Find(".munin-explorer-detail [role=tabpanel]");
        var label = about.QuerySelectorAll("dt").Single(t => t.TextContent == field);

        return label.NextElementSibling!;
    }

    [Theory]
    [InlineData("no", "1", "Tekst", null)]
    [InlineData("no", "String", "Tekst", null)]
    [InlineData("en", "1", "Text", null)]
    [InlineData("en", "4", "Ja/nei", "no")]
    public void About_WhenTheFacetsDoNotNameTheCode_ThenThePanelReadsTheDetailsOwnVocabulary(
        string language, string stored, string expected, string? lang)
    {
        // The facets are scoped to the search and can fail, while the detail always carries the
        // DataType options in both languages, so the panel must not fall back to a bare code while
        // it holds a word for it. (Fhi.Metadata-0mohg)
        var id = Guid.NewGuid();
        var client = new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(DetailWithDataType(id, stored, withOptions: true));

        var cut = RenderWith(client, b => b.Add(c => c.Language, language));
        Toggles(cut)[0].Click();

        var value = AboutDataType(cut, language);

        Assert.Equal(expected, value.TextContent);
        Assert.Equal(lang, value.GetAttribute("lang"));
    }

    [Fact]
    public void About_WhenTheDetailHasNoVocabulary_ThenThePanelFallsBackToTheFacetAndThenTheCode()
    {
        // The path the rows take, kept for a detail that carries no DataType options.
        var id = Guid.NewGuid();
        var detail = DetailWithDataType(id, "1", withOptions: false);

        var named = new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(detail);
        named.Facets = new FilterOptions { DataTypes = [new() { Value = "1", DisplayName = "Tekst", Count = 9 }] };
        var withFacet = RenderWith(named);
        Toggles(withFacet)[0].Click();

        using var other = new ExplorerTestContext();
        var bare = RenderApart(other, new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(detail));
        Toggles(bare)[0].Click();

        Assert.Equal("Tekst", AboutDataType(withFacet).TextContent);
        Assert.Equal("1", AboutDataType(bare).TextContent);
    }

    [Fact]
    public void About_WhenThereIsNoDescription_ThenItSaysSoWhereTheDescriptionGoes()
    {
        var id = Guid.NewGuid();
        var cut = RenderWith(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(Detail(id) with { Description = "" }));

        Toggles(cut)[0].Click();

        Assert.Equal("Ikke oppgitt", ShowAbout(cut).Children[0].TextContent);
    }

    [Fact]
    public void About_WhenBeskrivelseAndPreferredTermAreAmongTheFields_ThenNeitherIsDrawnAgain()
    {
        // The description and the name are drawn by the panel itself, so Munin's field list must not
        // bring a second copy of either (Fhi.Metadata-bct95, Fhi.Metadata-chx2i).
        var placed = Detail(TaleId) with
        {
            AdditionalProperties = new Dictionary<string, string?>
            {
                ["Beskrivelse"] = Detail(TaleId).Description,
                ["PreferredTerm"] = "1. Tale",
            },
            PropertyMetadata =
            [
                new()
                {
                    Key = "Beskrivelse",
                    SortOrder = 30,
                    Type = "Text",
                    DisplayNameTranslations = new Dictionary<string, string> { ["no"] = "Beskrivelse" },
                    GroupTranslations = new Dictionary<string, string> { ["no"] = "Om variabelen" },
                },
                new()
                {
                    Key = "PreferredTerm",
                    SortOrder = 40,
                    Type = "String",
                    DisplayNameTranslations = new Dictionary<string, string> { ["no"] = "Foretrukken term" },
                },
            ],
        };

        var cut = RenderWith(new DetailClient(OnePage(Row(TaleId, "1. Tale"))).Knows(placed));

        Toggles(cut)[0].Click();

        var text = ShowAbout(cut).TextContent;
        var description = Detail(TaleId).Description;

        Assert.Equal(text.IndexOf(description, StringComparison.Ordinal),
                     text.LastIndexOf(description, StringComparison.Ordinal));
        Assert.NotEqual(-1, text.IndexOf(description, StringComparison.Ordinal));
        Assert.DoesNotContain("Foretrukken term", text, StringComparison.Ordinal);
    }

    private static Statistic YearSet(string? year) => new()
    {
        AdditionalProperties = new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = year, ["MIN"] = "1" },
    };

    [Theory]
    [InlineData("no", "Siste årssett")]
    [InlineData("en", "Latest year set")]
    public void About_WhenSeveralStatisticsRowsHaveAYearSet_ThenTheLatestIsShown(string language, string label)
    {
        // Across every row, not the first: the payload does not promise an order.
        var id = Guid.NewGuid();
        var detail = Detail(id) with { Statistics = [YearSet("2019"), YearSet("2022"), YearSet(null)] };
        var cut = RenderWith(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(detail),
                             b => b.Add(c => c.Language, language));

        Toggles(cut)[0].Click();
        TabButtons(cut)[^1].Click();

        var about = cut.Find(".munin-explorer-detail [role=tabpanel]");
        var row = about.QuerySelectorAll("dl > div").Single(d => d.QuerySelector("dt")!.TextContent == label);

        Assert.Equal("2022", row.QuerySelector("dd")!.TextContent);
        Assert.Equal(4, about.QuerySelectorAll("dt").Length);
    }

    [Fact]
    public void About_WhenNoStatisticsRowHasAYearSet_ThenTheRowIsAbsentRatherThanNotSpecified()
    {
        // Robin's rule: hidden, not "Ikke oppgitt" - most variables carry no statistics at all.
        var id = Guid.NewGuid();
        var detail = Detail(id) with { Statistics = [YearSet(null), YearSet(" ")] };
        var cut = RenderWith(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(detail));

        Toggles(cut)[0].Click();

        var about = ShowAbout(cut);

        Assert.Equal(["Kode", "Datatype", "Datasamlinger"], about.QuerySelectorAll("dt").Select(t => t.TextContent));
        Assert.DoesNotContain("Siste årssett", about.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void About_WhenTheVariableHasNoStatisticsAtAll_ThenThereIsNoYearSetRow()
    {
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();

        Assert.Equal(["Kode", "Datatype", "Datasamlinger"], ShowAbout(cut).QuerySelectorAll("dt").Select(t => t.TextContent));
    }

    [Fact]
    public void Panel_WhenATabIsChosen_ThenTheLinksBelowTheTabsStay()
    {
        // The trimmed context is still one press away, from either tab.
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();

        string[] links = ["Vis datakilde", "Vis datasamling", "Vis hele variabelen"];

        Assert.All(links, link => Assert.Contains(link, Panel(cut).QuerySelectorAll("button").Select(b => b.TextContent)));

        ShowAbout(cut);

        Assert.All(links, link => Assert.Contains(link, Panel(cut).QuerySelectorAll("button").Select(b => b.TextContent)));
    }

    /// <summary>The captured detail, plus the statistics Runa shows in the same tab.</summary>
    private static VariableDetail DetailWithStatistics(Guid id) => Detail(id) with
    {
        DatasamlingStatisticsType = "yearly",
        Statistics =
        [
            new()
            {
                AdditionalProperties = new Dictionary<string, string?>
                {
                    ["SisteOppdaterteAarssett"] = "2022",
                    ["MIN"] = "1",
                    ["MAX"] = "4",
                    ["AVG"] = "2.5"
                }
            }
        ]
    };

    [Fact]
    public void Panel_WhenTheDataTabIsChosen_ThenTheStatisticsShowBesideTheKodeverk()
    {
        // Runa's Data tab shows kodeverk and statistics together. This panel showed kodeverk alone
        // and left the numbers one click further in, inside the whole-variable view — so a reader
        // who opened a row to see what its values look like was told nothing about them.
        var client = new DetailClient(OnePage(Row(TaleId, "1. Tale")))
            .Knows(DetailWithStatistics(TaleId));
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        TabButton(cut, "Data").Click();

        var panel = Panel(cut);

        Assert.Contains("Kildekodeverk", panel.TextContent);
        Assert.Contains("Statistikk (årsbasert)", panel.TextContent);

        // The numbers themselves, not just their heading. The drawer no longer draws the table;
        // the whole-variable view does (Fhi.Metadata-9mxmw).
        Assert.NotNull(panel.QuerySelector("dl.munin-explorer-figures"));
        Assert.Empty(panel.QuerySelectorAll("table.munin-explorer-statistics"));
    }

    [Fact]
    public void Panel_WhenTheVariableHasNoStatistics_ThenTheDataTabDrawsNeitherHeadingNorTable()
    {
        // THE TRAP this bead names. A test written only with rich data passes against an
        // implementation that draws a "Statistikk" heading over an empty table, which is exactly
        // the shape VariableView already avoided with its Count > 0 check. The captured Detail()
        // has no statistics, so this is the real payload for most variables rather than a
        // contrived one.
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();
        TabButton(cut, "Data").Click();

        var panel = Panel(cut);

        // The tab did arrive — otherwise this passes for the wrong reason.
        Assert.Contains("Kildekodeverk", panel.TextContent);

        Assert.DoesNotContain("Statistikk", panel.TextContent, StringComparison.Ordinal);
        Assert.Empty(panel.QuerySelectorAll(
            ".munin-explorer-coverage, .munin-explorer-distribution, .munin-explorer-figures, .munin-explorer-figures__note"));
    }

    [Fact]
    public void Panel_WhenTheHostMovesTheComponentDown_ThenTheStatisticsHeadingFollowsTheRow()
    {
        // The component takes HeadingLevel because the host decides where in its document this
        // sits. A hardcoded level would be right only for the default, and the heading would jump
        // out of the row's outline everywhere else — with the rest of the tab still following it.
        var client = new DetailClient(OnePage(Row(TaleId, "1. Tale")))
            .Knows(DetailWithStatistics(TaleId));
        var cut = RenderWith(client, b => b.Add(c => c.HeadingLevel, 3));

        Toggles(cut)[0].Click();
        TabButton(cut, "Data").Click();

        var panel = Panel(cut);
        var statistics = panel.QuerySelectorAll("h5")
            .Single(h => h.TextContent.StartsWith("Statistikk", StringComparison.Ordinal));

        // HeadingLevel 3 → title h3 → drawer heading h4 → h5, where the kodeverk kinds beside it
        // sit too. The two must land on the same level or the tab reads as two outlines.
        Assert.Equal("H4", panel.QuerySelector(".munin-explorer-meta__heading")!.TagName);
        Assert.Equal("H5", statistics.TagName);
        Assert.Contains(panel.QuerySelectorAll("h5"), h => h.TextContent.StartsWith("Kildekodeverk: ", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------------------------
    // The Data tab's round-5 statistics: a coverage line, a bar per code and the figures, with the
    // catalogue's own wording where Munin marks part of a statistic as withheld (Fhi.Metadata-9mxmw,
    // Fhi.Metadata-35w0p.36). The whole-variable view keeps the table; VariableViewTest pins that.

    private static Statistic DataTabStatistic(
        Dictionary<string, string?> properties,
        IReadOnlyList<CodeFrequency>? frequencies = null,
        string? disclosureControl = null) =>
        new()
        {
            AdditionalProperties = properties,
            CodeFrequencies = frequencies ?? [],
            DisclosureControl = disclosureControl,
        };

    private static CodeFrequency CodeCount(string localId, string term, string? count) =>
        new()
        {
            Code = $"2.16.578.1.12.4.1.1.449.{localId}",
            PreferredTerm = term,
            AdditionalProperties = new Dictionary<string, string?>
            {
                ["KodeverkLokalID"] = localId,
                ["GyldigeTilfeller"] = count,
            },
        };

    private static Dictionary<string, string?> Counts(string? valid, string? missing)
    {
        var properties = new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2026" };

        if (valid is not null)
        {
            properties["GyldigeTilfeller"] = valid;
        }

        if (missing is not null)
        {
            properties["ManglendeTilfeller"] = missing;
        }

        return properties;
    }

    private IElement DataTab(
        IReadOnlyList<Statistic> statistics,
        string? language = null,
        string statisticsType = "Accumulated",
        bool kodeverk = true)
    {
        var detail = Detail(TaleId) with
        {
            DatasamlingStatisticsType = statisticsType,
            Statistics = statistics,
            KodeverkLinks = kodeverk ? Detail(TaleId).KodeverkLinks : [],
        };
        var cut = OpenData(
            new DetailClient(OnePage(Row(TaleId, "1. Tale"))).Knows(detail),
            language is null ? null : p => p.Add(c => c.Language, language));

        return Panel(cut).QuerySelector("[role=tabpanel]")!;
    }

    private static string Formatted(long count, string language) =>
        count.ToString("N0", CatalogueProperties.Culture(language));

    [Theory]
    [InlineData("no", "gyldige", "mangler", "82 % dekning")]
    [InlineData("en", "valid", "missing", "82% coverage")]
    public void DataTab_WhenBothCountsArePresent_ThenTheCoverageLineStatesThemInTheReadersFormat(
        string language, string validWord, string missingWord, string share)
    {
        var tab = DataTab([DataTabStatistic(Counts("15578", "3461"))], language);
        var valid = Formatted(15578, language);
        var missing = Formatted(3461, language);

        var coverage = tab.QuerySelector("div.munin-explorer-coverage")!;
        var line = coverage.QuerySelector(".munin-explorer-coverage__line")!;

        // Only the number inside __valid: the mockup bolds the number and not the word after it.
        Assert.Equal(valid, line.QuerySelector(".munin-explorer-coverage__valid")!.TextContent);
        Assert.StartsWith($"{valid} {validWord}", line.TextContent, StringComparison.Ordinal);
        Assert.Equal($"{missing} {missingWord}", line.QuerySelector(".munin-explorer-coverage__missing")!.TextContent);
        Assert.Equal(share, line.QuerySelector(".munin-explorer-coverage__share")!.TextContent);

        var bar = coverage.QuerySelector(".munin-explorer-coverage__bar")!;
        var label = bar.GetAttribute("aria-label")!;

        Assert.Equal("img", bar.GetAttribute("role"));
        Assert.Contains(valid, label, StringComparison.Ordinal);
        Assert.Contains(missing, label, StringComparison.Ordinal);
        Assert.Contains("82", label, StringComparison.Ordinal);
        Assert.Equal("width:82%", bar.QuerySelector(".munin-explorer-coverage__bar-fill")!.GetAttribute("style"));
    }

    [Theory]
    [InlineData("1", "7", 13)]
    [InlineData("2", "1", 67)]
    [InlineData("5", "0", 100)]
    [InlineData("0", "5", 0)]
    public void DataTab_WhenCoverageIsWorkedOut_ThenItIsValidOverValidPlusMissingToAWholePercent(
        string valid, string missing, int expected)
    {
        // Over valid plus missing, never over the frequencies: those sum to the valid cases alone.
        var tab = DataTab([DataTabStatistic(Counts(valid, missing), [CodeCount("0", "Ja", "999")])]);

        Assert.Equal($"{expected} % dekning", tab.QuerySelector(".munin-explorer-coverage__share")!.TextContent);
        Assert.Equal($"width:{expected}%",
                     tab.QuerySelector(".munin-explorer-coverage__bar-fill")!.GetAttribute("style"));
    }

    [Theory]
    [InlineData("5470", null)]
    [InlineData(null, "18461")]
    [InlineData(null, null)]
    public void DataTab_WhenEitherCountIsMissing_ThenNoCoverageLineIsDrawnEvenWithFrequencies(
        string? valid, string? missing)
    {
        // Summing the frequencies would give the valid cases and never the total, so a guess from
        // them reads 100 % on every variable; with a count missing there is nothing to draw.
        var tab = DataTab([DataTabStatistic(
            Counts(valid, missing), [CodeCount("0", "Ja", "1769"), CodeCount("1", "Nei", "2651")])]);

        Assert.NotNull(tab.QuerySelector("ul.munin-explorer-distribution"));
        Assert.Empty(tab.QuerySelectorAll(".munin-explorer-coverage"));
        Assert.DoesNotContain("dekning", tab.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void DataTab_WhenFrequenciesArePresent_ThenEachCodeIsABarInTheApisOrderWithItsCountAsText()
    {
        // Out of count order on purpose: the order is Munin's display order, and a sort by size
        // here would be this package deciding it.
        var tab = DataTab([DataTabStatistic(
            Counts("5470", "18461"),
            [CodeCount("2", "Delvis", "920"), CodeCount("0", "Ja", "1769"), CodeCount("7", "", "2651")])]);

        var items = tab.QuerySelectorAll("ul.munin-explorer-distribution > li.munin-explorer-distribution__item");

        Assert.Equal(["Delvis", "Ja", "7"],
                     items.Select(item => item.QuerySelector(".munin-explorer-distribution__label")!.TextContent));
        Assert.Equal([Formatted(920, "no"), Formatted(1769, "no"), Formatted(2651, "no")],
                     items.Select(item => item.QuerySelector(".munin-explorer-distribution__count")!.TextContent));
        Assert.DoesNotContain("449", tab.QuerySelector("ul.munin-explorer-distribution")!.TextContent, StringComparison.Ordinal);

        // Decorative: the fill is 1.13:1 against the drawer, so the count text is the information.
        Assert.All(items, item => Assert.Equal(
            "true", item.QuerySelector(".munin-explorer-distribution__bar")!.GetAttribute("aria-hidden")));

        // Relative to the largest count, not to the valid cases: 2651 is the full bar.
        Assert.Equal(["width:34.7%", "width:66.7%", "width:100%"],
                     items.Select(item => item.QuerySelector(".munin-explorer-distribution__bar-fill")!.GetAttribute("style")));
    }

    [Theory]
    [InlineData("no", false, new[] { "Min", "Maks", "Snitt" }, new[] { "1", "9", "4.2" })]
    [InlineData("no", true, new[] { "Min", "Median", "Maks", "Snitt" }, new[] { "1", "3", "9", "4.2" })]
    [InlineData("en", true, new[] { "Min", "Median", "Max", "Mean" }, new[] { "1", "3", "9", "4.2" })]
    public void DataTab_WhenSomeFiguresArePresent_ThenOnlyThoseAreListedInOrder(
        string language, bool median, string[] terms, string[] values)
    {
        var properties = new Dictionary<string, string?> { ["MIN"] = "1", ["MAX"] = "9", ["AVG"] = "4.2", ["STD"] = "2" };

        if (median)
        {
            properties["MED"] = "3";
        }

        var figures = DataTab([DataTabStatistic(properties)], language).QuerySelector("dl.munin-explorer-figures")!;
        var items = figures.QuerySelectorAll("div.munin-explorer-figures__item");

        Assert.Equal(terms, items.Select(item => item.QuerySelector("dt.munin-explorer-figures__term")!.TextContent));
        Assert.Equal(values, items.Select(item => item.QuerySelector("dd.munin-explorer-figures__value")!.TextContent));
    }

    [Theory]
    [InlineData(Statistic.DescriptiveStatisticsNotGiven, "no",
                "Statistisk avsløringskontroll: deskriptiv statistikk ikke gitt")]
    [InlineData(Statistic.DescriptiveStatisticsNotGiven, "en",
                "Statistical disclosure control: descriptive statistics not given")]
    [InlineData(Statistic.CategoriesNotSummarised, "no",
                "Statistisk avsløringskontroll: kategorier ikke oppsummert")]
    [InlineData(Statistic.CategoriesNotSummarised, "en",
                "Statistical disclosure control: categories not summarised")]
    public void DataTab_WhenPartOfAStatisticIsWithheld_ThenThatPartIsTheCataloguesNoteUnderTheCoverageLine(
        string control, string language, string wording)
    {
        var properties = Counts("5470", "18461");
        properties["MIN"] = "1";
        var tab = DataTab(
            [DataTabStatistic(properties, [CodeCount("0", "Ja", "1769")], control)], language);

        var note = Assert.Single(tab.QuerySelectorAll("p.munin-explorer-figures__note"));

        Assert.Equal(wording, note.TextContent);
        Assert.Contains("munin-explorer-figures__note--suppressed", note.ClassList);

        // Only the part the marker names is replaced; the other is still drawn.
        var descriptive = control == Statistic.DescriptiveStatisticsNotGiven;

        Assert.Equal(descriptive, tab.QuerySelector("dl.munin-explorer-figures") is null);
        Assert.Equal(descriptive, tab.QuerySelector("ul.munin-explorer-distribution") is not null);

        // And the coverage line stays drawn, above the note.
        var inOrder = tab.QuerySelectorAll(".munin-explorer-coverage, .munin-explorer-figures__note");

        Assert.Equal(2, inOrder.Length);
        Assert.Contains("munin-explorer-coverage", inOrder[0].ClassList);
        Assert.Same(note, inOrder[1]);
    }

    [Fact]
    public void DataTab_WhenAStatisticHasNoValuesAndNoMarker_ThenItReadsAsAbsentAndNeverAsWithheld()
    {
        // THE FALSE CLAIM. "Withheld for disclosure control" over a statistic nobody computed says
        // FHI holds data it may not hold, on the page researchers use to decide what to ask for. A
        // bare year set is the shape: it used to draw a heading over dashes (Fhi.Metadata-35w0p.36).
        var id = Guid.NewGuid();
        var variable = Detail(id) with
        {
            KodeverkLinks = [],
            DatasamlingStatisticsType = "yearly",
            Statistics = [DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2022" })],
        };
        var cut = OpenData(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(variable));
        var tab = Panel(cut).QuerySelector("[role=tabpanel]")!;

        var absent = Assert.Single(tab.QuerySelectorAll($"p.caption.{DetailBlocks.Absent}"));

        Assert.Equal("Ingen kodeverk eller statistikk registrert", absent.TextContent);
        Assert.DoesNotContain("avsløringskontroll", tab.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Statistikk (", tab.TextContent, StringComparison.Ordinal);
        Assert.Empty(tab.QuerySelectorAll(".munin-explorer-figures__note--suppressed"));

        // One decision point, so the whole variable agrees that there is nothing to show.
        WholeVariableToggle(cut).Click();

        Assert.Empty(cut.FindAll($"#{DetailSectionIds.Statistics}"));
    }

    [Fact]
    public void DataTab_WhenAStatisticHasOnlyAMarker_ThenTheNoteIsDrawnRatherThanTheAbsentLine()
    {
        // The other side of the same decision: a recorded reason is something to say, so a marked
        // statistic with no numbers goes past the early return rather than reading as absent.
        var tab = DataTab(
            [DataTabStatistic([], disclosureControl: Statistic.DescriptiveStatisticsNotGiven)],
            kodeverk: false);

        Assert.Empty(tab.QuerySelectorAll($".{DetailBlocks.Absent}"));
        Assert.Contains("Statistikk (akkumulert)", tab.TextContent, StringComparison.Ordinal);
        Assert.Equal("Statistisk avsløringskontroll: deskriptiv statistikk ikke gitt",
                     tab.QuerySelector(".munin-explorer-figures__note--suppressed")!.TextContent);
    }

    [Fact]
    public void DataTab_WhenAYearlyVariableHasSeveralStatistics_ThenTheNewestWithNumbersIsDrawn()
    {
        // The drawer draws one statistic, the year its Detaljer tab names; the whole variable
        // keeps every year. A newer year with nothing in it is not drawn over an older one that has.
        Statistic Year(string year, string? minimum) => DataTabStatistic(minimum is null
            ? new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = year }
            : new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = year, ["MIN"] = minimum });

        var tab = DataTab([Year("2021", "1"), Year("2023", "5"), Year("2022", "3"), Year("2024", null)],
                          statisticsType: "yearly");

        var figures = Assert.Single(tab.QuerySelectorAll("dl.munin-explorer-figures"));

        Assert.Equal("5", figures.QuerySelector("dd")!.TextContent);
    }

    [Fact]
    public void DataTab_WhenAnAccumulatedVariablesNewestRowStandsFirst_ThenItIsTheOneDrawn()
    {
        // Munin sorts by presentation order and code, so the last row can be an older one (Fhi.Metadata-l9l2n.259).
        var tab = DataTab(
            [
                DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2026", ["MIN"] = "7" }),
                DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2024", ["MIN"] = "5" }),
            ]);

        Assert.Equal("7", tab.QuerySelector("dl.munin-explorer-figures dd")!.TextContent);
        Assert.DoesNotContain("årssett", tab.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("no", "Statistikken er fra årssett 2023, det siste som har statistikk registrert.")]
    [InlineData("en", "The statistics are from year set 2023, the latest with any recorded.")]
    public void DataTab_WhenTheNewestYearSetHasNoNumbers_ThenTheDrawerSaysWhichYearItsNumbersAreFrom(
        string language, string wording)
    {
        // Detaljer names 2024, which holds nothing; unlabelled, 2023's numbers read as 2024's.
        var tab = DataTab(
            [
                DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2023", ["MIN"] = "5" }),
                DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2024" }),
            ],
            language,
            statisticsType: "yearly");

        Assert.Contains(wording, tab.TextContent, StringComparison.Ordinal);
        Assert.Equal("5", tab.QuerySelector("dl.munin-explorer-figures dd")!.TextContent);
    }

    [Fact]
    public void DataTab_WhenTheYearDrawnHasItsFiguresWithheld_ThenTheYearNoteDoesNotClaimFigures()
    {
        var tab = DataTab(
            [
                DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2022", ["MIN"] = "5" }),
                DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2023" },
                                 disclosureControl: Statistic.DescriptiveStatisticsNotGiven),
                DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2024" }),
            ],
            statisticsType: "yearly");

        Assert.Contains("Statistikken er fra årssett 2023, det siste som har statistikk registrert.",
                        tab.QuerySelectorAll("p.caption").Select(caption => caption.TextContent));
        Assert.Empty(tab.QuerySelectorAll("dl.munin-explorer-figures"));
    }

    [Fact]
    public void DataTab_WhenTheNewestYearSetHasNumbers_ThenNoYearNoteIsDrawn()
    {
        var tab = DataTab(
            [
                DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2023", ["MIN"] = "5" }),
                DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2024", ["MIN"] = "7" }),
            ],
            statisticsType: "yearly");

        Assert.DoesNotContain("årssett", tab.TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "9", "2021", "1", "1")]
    [InlineData("2023", "5", null, "9", "5")]
    public void DataTab_WhenSomeStatisticsHaveNoYearSet_ThenOneWithAYearSetIsDrawn(
        string? firstYear, string firstMinimum, string? secondYear, string secondMinimum, string drawn)
    {
        // A row with no year set gives way to a later one that has one, and never displaces it.
        static Statistic YearRow(string? year, string minimum)
        {
            var properties = new Dictionary<string, string?> { ["MIN"] = minimum };

            if (year is not null)
            {
                properties["SisteOppdaterteAarssett"] = year;
            }

            return DataTabStatistic(properties);
        }

        var tab = DataTab([YearRow(firstYear, firstMinimum), YearRow(secondYear, secondMinimum)], statisticsType: "yearly");

        Assert.Equal(drawn, tab.QuerySelector("dl.munin-explorer-figures dd")!.TextContent);
    }

    [Fact]
    public void DataTab_WhenAStatisticHasOnlyAStandardDeviation_ThenTheWholeVariableStillDrawsItsTable()
    {
        // The drawer has no standard deviation to show, so it reads as absent there; the table has
        // the column, and dropping the row would report real data as missing.
        var id = Guid.NewGuid();
        var variable = Detail(id) with
        {
            KodeverkLinks = [],
            DatasamlingStatisticsType = "yearly",
            Statistics = [DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2022", ["STD"] = "2.5" })],
        };
        var cut = OpenData(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(variable));
        var tab = Panel(cut).QuerySelector("[role=tabpanel]")!;

        Assert.Equal("Ingen kodeverk eller statistikk registrert",
                     Assert.Single(tab.QuerySelectorAll($"p.caption.{DetailBlocks.Absent}")).TextContent);

        WholeVariableToggle(cut).Click();

        Assert.Single(cut.FindAll($"#{DetailSectionIds.Statistics}"));
        Assert.Contains("2.5", cut.Find("table.munin-explorer-statistics").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void DataTab_WhenACodesCountCannotBeRead_ThenItIsADashWithAnEmptyBarAndTheLargestIsTheReadableOnes()
    {
        // A dash, not a blank: "cannot be read" and "never occurs" are different facts. 2^63 is
        // one past long.MaxValue, and a double comparison would let it through to wrap negative.
        var tab = DataTab([DataTabStatistic(
            Counts("5470", "18461"),
            [
                CodeCount("0", "Ja", "1769"),
                CodeCount("1", "Nei", null),
                CodeCount("2", "Vet ikke", "-3"),
                CodeCount("3", "Delvis", "1.5"),
                CodeCount("4", "Annet", "9223372036854775808"),
            ])]);

        var items = tab.QuerySelectorAll("li.munin-explorer-distribution__item");

        Assert.Equal([Formatted(1769, "no"), "—", "—", "—", "—"],
                     items.Select(item => item.QuerySelector(".munin-explorer-distribution__count")!.TextContent));
        Assert.Equal(["width:100%", "width:0%", "width:0%", "width:0%", "width:0%"],
                     items.Select(item => item.QuerySelector(".munin-explorer-distribution__bar-fill")!.GetAttribute("style")));
    }

    [Fact]
    public void DataTab_WhenNoCodesCountCanBeRead_ThenEveryBarIsEmptyRatherThanNotANumber()
    {
        var tab = DataTab([DataTabStatistic(
            Counts("5470", "18461"), [CodeCount("0", "Ja", null), CodeCount("1", "Nei", "x")])]);

        Assert.All(tab.QuerySelectorAll(".munin-explorer-distribution__bar-fill"),
                   fill => Assert.Equal("width:0%", fill.GetAttribute("style")));
    }

    [Fact]
    public void DataTab_WhenBothCountsAreHuge_ThenCoverageIsWorkedOutWithoutOverflowing()
    {
        // Each fits a long and their sum does not.
        var tab = DataTab([DataTabStatistic(Counts("9000000000000000000", "9000000000000000000"))]);

        Assert.Equal("50 % dekning", tab.QuerySelector(".munin-explorer-coverage__share")!.TextContent);
    }

    [Fact]
    public void Panel_WhenAnArrowKeyIsPressed_ThenTheTabMovesInTheDrawnOrder()
    {
        // The APG tabs pattern. Without it a keyboard user reaches the tablist and cannot leave the
        // first tab: the others carry tabindex="-1", so Tab does not reach them. From Data, since
        // Tabs is read off the enum and reordering only the markup would send Home to Detaljer.
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();

        Assert.Equal("true", TabButton(cut, "Data").GetAttribute("aria-selected"));

        cut.Find(".munin-explorer-meta__tabs").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        Assert.Equal("true", TabButton(cut, "Detaljer").GetAttribute("aria-selected"));
        Assert.Equal("0", TabButton(cut, "Detaljer").GetAttribute("tabindex"));
        Assert.Equal("-1", TabButton(cut, "Data").GetAttribute("tabindex"));

        cut.Find(".munin-explorer-meta__tabs").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        // Wraps rather than stopping, so the movement has no dead end.
        Assert.Equal("true", TabButton(cut, "Data").GetAttribute("aria-selected"));

        cut.Find(".munin-explorer-meta__tabs").KeyDown(new KeyboardEventArgs { Key = "End" });

        Assert.Equal("true", TabButton(cut, "Detaljer").GetAttribute("aria-selected"));
        Assert.Equal("true", TabButtons(cut)[^1].GetAttribute("aria-selected"));

        cut.Find(".munin-explorer-meta__tabs").KeyDown(new KeyboardEventArgs { Key = "Home" });

        Assert.Equal("true", TabButton(cut, "Data").GetAttribute("aria-selected"));
        Assert.Equal("0", TabButton(cut, "Data").GetAttribute("tabindex"));
        Assert.Equal("-1", TabButton(cut, "Detaljer").GetAttribute("tabindex"));

        cut.Find(".munin-explorer-meta__tabs").KeyDown(new KeyboardEventArgs { Key = "ArrowLeft" });

        Assert.Equal("true", TabButton(cut, "Detaljer").GetAttribute("aria-selected"));
    }

    [Fact]
    public void Panel_WhenAnotherRowIsOpened_ThenItStartsOnDataAgain()
    {
        // A reader who was on Detaljer for one variable has not asked to be there for the next.
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();
        ShowAbout(cut);

        Assert.Equal("true", TabButton(cut, "Detaljer").GetAttribute("aria-selected"));

        Toggles(cut)[1].Click();

        Assert.Equal("true", TabButton(cut, "Data").GetAttribute("aria-selected"));
    }


    // ---------------------------------------------------------------------------------
    // The Data tab's kodeverk. What has to hold is the acceptance criterion: the links
    // are grouped by kind with the reference visible, and "Vis koder" fetches and shows
    // Verdi / Navn / Gyldig fra / Gyldig til for the one that was pressed. No bare
    // reference is left standing as the only text on a line — which is what the old flat
    // list did whenever the API resolved no name, and it did so for the very variable
    // this panel was measured against.
    // ---------------------------------------------------------------------------------

    /// <summary>
    /// A detail carrying one kodeverk link of every kind the API sends.
    /// </summary>
    /// <remarks>
    /// Shaped like the live catalogue rather than tidied: the kildekodeverk has no resolved name,
    /// which is the case the bead was written for, and the two kildekodeverk are not adjacent in
    /// the payload — grouping that only worked on a sorted list would pass on a tidier fixture.
    /// The helsefaglig link carries <c>HasCodeValues = false</c>, which is what every one of them
    /// carries: the API serves no codes for that kind at all.
    /// </remarks>
    private static VariableDetail WithKodeverk(Guid id) => Detail(id) with
    {
        KodeverkLinks =
        [
            new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2336", HasCodeValues = true },
            new()
            {
                KodeverkType = "AdministrativtKodeverk",
                KodeverkReference = "3402",
                DisplayName = "Kommunenummer",
                HasCodeValues = true
            },
            new()
            {
                KodeverkType = "Kildekodeverk",
                KodeverkReference = "2337",
                DisplayName = "Skjemastatus",
                HasCodeValues = true
            },
            new()
            {
                KodeverkType = "HelsefagligKodeverk",
                KodeverkReference = "ICD-10",
                DisplayName = "Den internasjonale statistiske klassifikasjonen av sykdommer",
                HasCodeValues = false
            }
        ]
    };

    /// <summary>The codes behind the nameless kildekodeverk, as the endpoint sends them.</summary>
    /// <summary>The day every 2336 code starts on.</summary>
    private static readonly DateTimeOffset ValidFrom2336 = new(2010, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The day 2336's second code stopped applying.</summary>
    private static readonly DateTimeOffset ValidTo2336 = new(2020, 3, 31, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The instant Halden stopped existing — a day with an import's clock still on it.</summary>
    private static readonly DateTimeOffset ValidTo3402 = new(2023, 9, 6, 13, 13, 41, TimeSpan.Zero);

    private static KodeverkCodes Codes2336() => new()
    {
        KodeverkType = "Kildekodeverk",
        KodeverkReference = "2336",
        Codes =
        [
            new()
            {
                Value = "0",
                Name = "Velg verdi",
                ValidFrom = ValidFrom2336
            },
            new()
            {
                Value = "1",
                Name = "0: Tap av produktiv tale",
                ValidFrom = ValidFrom2336,
                ValidTo = ValidTo2336
            }
        ]
    };

    /// <summary>Skjemastatus' codes: the same shape, behind a control because that link has a name.</summary>
    /// <remarks>
    /// Registered so the nameless link is not the only one in this fixture whose codes the fake
    /// knows. Since Fhi.Metadata-l9l2n.38 a nameless link's codes are drawn without a press, so a
    /// test about the control has to press a named link's.
    /// </remarks>
    private static KodeverkCodes Codes2337() => Codes2336() with { KodeverkReference = "2337" };

    /// <summary>Kommunenummer's shape: a kodeverk that records no start dates at all.</summary>
    private static KodeverkCodes Codes3402() => new()
    {
        KodeverkType = "AdministrativtKodeverk",
        KodeverkReference = "3402",
        Codes =
        [
            new()
            {
                Value = "0101",
                Name = "Halden",
                ValidTo = ValidTo3402
            }
        ]
    };

    private static DetailClient KodeverkRows() =>
        new DetailClient(OnePage(Row(TaleId, "1. Tale"), Row(SpyttId, "2. Spyttsekresjon")))
            .Knows(WithKodeverk(TaleId))
            .Knows(WithKodeverk(SpyttId))
            .Knows(Codes2336())
            .Knows(Codes2337())
            .Knows(Codes3402());

    [Fact]
    public void Kodeverk_WhenTheWholeVariableIsOpened_ThenTheListFollowsTheHeadingWithNoLead()
    {
        // No sentence per kind between the section's heading and the first link: the link's heading says its kind.
        var cut = OpenData(KodeverkRows());

        WholeVariableToggle(cut).Click();

        var section = cut.Find($"#{DetailSectionIds.CodeLists}");

        Assert.Equal("Kodeverk", section.Children[0].TextContent);
        Assert.Contains("munin-explorer-group", section.Children[1].ClassList);
        Assert.Equal("Kildekodeverk: 2336", section.Children[1].TextContent);
        Assert.Contains("munin-explorer-kodeverk", section.Children[2].ClassList);
        Assert.DoesNotContain("Kildekodeverket er", section.TextContent, StringComparison.Ordinal);
    }

    // The groups used to be drawn at the view's own title level, beside Kodeverk's parent rather
    // than under Kodeverk; the drawer was fixed apart from this view. (Fhi.Metadata-35w0p.81)
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Kodeverk_WhenTheWholeVariableIsOpened_ThenEachGroupAndStatistikkIsOneBelowItsSection(int headingLevel)
    {
        var id = Guid.NewGuid();
        var variable = Detail(id) with
        {
            KodeverkLinks =
            [
                new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2336", DisplayName = "Kjønn" },
                new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10" },
            ],
            DatasamlingStatisticsType = "yearly",
            Statistics = [DataTabStatistic(new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2022", ["STD"] = "2.5" })],
        };
        var cut = OpenData(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(variable),
                           p => p.Add(c => c.HeadingLevel, headingLevel));

        WholeVariableToggle(cut).Click();

        var region = cut.Find(".munin-explorer-drilldown[role=region]");
        var title = cut.Find($"#{region.GetAttribute("aria-labelledby")}");
        var kodeverk = cut.Find($"#{DetailSectionIds.CodeLists}");
        var statistics = cut.Find($"#{DetailSectionIds.Statistics}").QuerySelector("h1, h2, h3, h4, h5, h6")!;
        var groups = kodeverk.QuerySelectorAll(".munin-explorer-group");

        Assert.Equal($"H{headingLevel + 1}", title.TagName);
        Assert.Equal($"H{headingLevel + 2}", kodeverk.Children[0].TagName);
        Assert.Equal(["Kildekodeverk: 2336", "Helsefaglig kodeverk: ICD-10"], groups.Select(g => g.TextContent));
        Assert.All(groups, g => Assert.Equal($"H{headingLevel + 3}", g.TagName));
        Assert.StartsWith("Statistikk", statistics.TextContent, StringComparison.Ordinal);
        Assert.Equal($"H{headingLevel + 2}", statistics.TagName);
    }

    [Fact]
    public void Kodeverk_WhenHelsefagligComesFirstInThePayload_ThenItsHeadingComesFirst()
    {
        // Payload order, not an order of ours: this payload reverses the kinds' declared order.
        var id = Guid.NewGuid();
        var variable = Detail(id) with
        {
            KodeverkLinks =
            [
                new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10" },
                new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2336", DisplayName = "Kjønn" },
            ],
        };
        var cut = OpenData(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(variable));

        Assert.Equal(["Helsefaglig kodeverk: ICD-10", "Kildekodeverk: 2336"], KodeverkGroupHeadings(cut));
    }

    [Theory]
    [InlineData(null, "Kildekodeverk: 2336", "Kildekodeverk: 2337", "Administrativt kodeverk: 3402",
                "Helsefaglig kodeverk: ICD-10")]
    [InlineData("en", "Source code system: 2336", "Source code system: 2337", "Administrative code system: 3402",
                "Clinical code system: ICD-10")]
    public void Kodeverk_WhenTheDataTabIsOpen_ThenEachLinkIsHeadedByItsKindAndReference(
        string? language, params string[] headings)
    {
        // One heading per link, «kind: reference», so the two kildekodeverk (apart in the payload) get one
        // each, side by side; the tab opens on the first, and each heading stands right before its list.
        var cut = OpenData(KodeverkRows(), p => p.Add(c => c.Language, language));

        var tab = Panel(cut).QuerySelector("[role=tabpanel]")!;

        Assert.Equal(headings, KodeverkGroupHeadings(cut));
        Assert.Equal("H4", tab.Children[0].TagName);
        Assert.Equal(4, KodeverkLines(cut).Count);
        Assert.All(KodeverkLines(cut), line => Assert.Equal("H4", LineHeading(line).TagName));
    }

    [Fact]
    public void Kodeverk_WhenALinkHasNoReference_ThenItsHeadingIsTheKindAlone()
    {
        var id = Guid.NewGuid();
        var cut = OpenData(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(Detail(id) with
        {
            KodeverkLinks =
            [
                new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = " ", DisplayName = "ICD-10" },
                new() { KodeverkType = "AdministrativtKodeverk", KodeverkReference = "3402", DisplayName = "Kommunenummer" },
            ]
        }));

        Assert.Equal(["Helsefaglig kodeverk", "Administrativt kodeverk: 3402"], KodeverkGroupHeadings(cut));
    }

    /// <summary>Open the first row and move to the Data tab, where the kodeverk live.</summary>
    private IRenderedComponent<VariableSearch> OpenData(
        DetailClient client, Action<ComponentParameterCollectionBuilder<VariableSearch>>? p = null)
    {
        var cut = RenderWith(client, p);

        Toggles(cut)[0].Click();
        TabButton(cut, "Data").Click();

        return cut;
    }

    private static IReadOnlyList<string> KodeverkGroupHeadings(IRenderedComponent<VariableSearch> cut) =>
        [.. Panel(cut).QuerySelectorAll(".munin-explorer-group").Select(h => h.TextContent)];

    private static IReadOnlyList<AngleSharp.Dom.IElement> KodeverkLines(
        IRenderedComponent<VariableSearch> cut) =>
        [.. Panel(cut).QuerySelectorAll("li.munin-explorer-kodeverk__item")];

    // A link's heading stands right before the one-item list that holds its line.
    private static AngleSharp.Dom.IElement LineHeading(AngleSharp.Dom.IElement line) =>
        line.ParentElement!.PreviousElementSibling!;

    private static IReadOnlyList<AngleSharp.Dom.IElement> CodeToggles(
        IRenderedComponent<VariableSearch> cut) =>
        [.. Panel(cut).QuerySelectorAll("li.munin-explorer-kodeverk__item > button")];

    [Fact]
    public async Task Panel_WhileANamelessKodeverksCodesLoad_ThenItIsAlreadyDrawn()
    {
        // The detail answers after a real wait, as it does in a browser: an instant answer leaves
        // the codes' stall as the handler's first yield, and Blazor draws then anyway.
        var client = KodeverkRows();
        client.StallDetail = true;
        client.StallCodes = true;
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        await cut.InvokeAsync(() => client.AnswerStalled(WithKodeverk(TaleId)));

        cut.WaitForAssertion(() => Assert.Single(client.RequestsFor("2336")));
        cut.WaitForAssertion(() => Assert.NotNull(Panel(cut).QuerySelector("[role=tablist]")));
        Assert.Equal("Henter koder …", KodeverkLines(cut)[0].QuerySelector(".munin-explorer-kodeverk__name")!.TextContent);
    }

    [Fact]
    public async Task NamelessCodes_WhenThePanelClosesWhileTheyLoad_ThenTheRestAreNotAskedFor()
    {
        var twoNameless = WithKodeverk(TaleId) with
        {
            KodeverkLinks =
            [
                new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2336", HasCodeValues = true },
                new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2338", HasCodeValues = true },
            ]
        };
        var client = KodeverkRows().Knows(twoNameless);
        client.StallCodes = true;
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        Toggles(cut)[0].Click();
        await cut.InvokeAsync(() => client.AnswerStalledCodes(Codes2336()));

        Assert.Single(client.RequestsFor("2336"));
        Assert.Empty(client.RequestsFor("2338"));
    }

    private static VariableDetail TwoNameless(Guid id) => WithKodeverk(id) with
    {
        KodeverkLinks =
        [
            new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2336", HasCodeValues = true },
            new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2338", HasCodeValues = true },
        ]
    };

    [Fact]
    public async Task NamelessCodes_WhenAnotherRowOpensDuringARestore_ThenTheyAreNeverAskedForUnderIt()
    {
        var page = TwoPages with { Items = [Row(TaleId, "1. Tale"), Row(SpyttId, "2. Spytt")] };
        var threeNameless = TwoNameless(TaleId) with
        {
            KodeverkLinks =
            [
                .. TwoNameless(TaleId).KodeverkLinks,
                new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2339", HasCodeValues = true },
            ]
        };
        var client = new DetailClient(page).Knows(threeNameless).Knows(Detail(SpyttId, "2. Spytt") with { KodeverkLinks = [] });
        client.StallCodes = true;
        var hold = new TaskCompletionSource();
        var holding = false;
        var cut = RenderWith(client, b => b.Add(c => c.SelectedVariableIdChanged, async (Guid? id) =>
        {
            if (holding && id == TaleId)
            {
                holding = false;
                await hold.Task;
            }
        }));

        Toggles(cut)[0].Click();
        var retreat = new TaskCompletionSource();
        client.SearchGates[3] = retreat;
        client.Then(new Page<VariableSummary>()).Then(null);
        Next(cut).Click();
        await cut.InvokeAsync(() => client.AnswerStalledCodes(Codes2336()));
        holding = true;
        await cut.InvokeAsync(retreat.SetResult);

        // The host is still being told about the restored row when the reader opens the other one;
        // the rows are drawn by then wherever anything else rendered meanwhile.
        cut.Render();
        cut.WaitForAssertion(() => Assert.Equal(2, Toggles(cut).Count));
        Toggles(cut)[1].Click();
        await cut.InvokeAsync(hold.SetResult);
        await cut.InvokeAsync(() => client.AnswerStalledCodes(Codes2336() with { KodeverkReference = "2338" }));

        Assert.DoesNotContain(client.CodeRequests, request => request.VariableId == SpyttId);
        Assert.Empty(client.RequestsFor("2339"));
    }

    [Fact]
    public async Task Retry_WhenItsRetreatRestoresAPanelWithCodesStillToFetch_ThenItSettlesWithoutWaitingForThem()
    {
        var client = new DetailClient(TwoPages).Knows(TwoNameless(TaleId));
        client.StallCodes = true;
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        client.Then(null);
        Next(cut).Click();
        cut.WaitForAssertion(() => Assert.Single(RetryButtons(cut)));

        var retreat = new TaskCompletionSource();
        client.SearchGates[client.SearchCalls + 2] = retreat;
        client.Then(new Page<VariableSummary>()).Then(null);
        Retry(cut, RetryRows).Click();
        await cut.InvokeAsync(() => client.AnswerStalledCodes(Codes2336()));
        await cut.InvokeAsync(retreat.SetResult);

        cut.WaitForAssertion(() => Assert.Single(client.RequestsFor("2338")));
        cut.WaitForAssertion(() => Assert.DoesNotContain(
            "Prøver igjen", string.Join("", AlertMessages(cut).Select(p => p.TextContent))));
    }

    [Fact]
    public async Task Codes_WhenTheTabsAreRoundTrippedWhileTheyLoad_ThenTheAnswerStillShows()
    {
        var client = KodeverkRows();
        var cut = OpenData(client);
        client.StallCodes = true;
        CodeToggles(cut)[0].Click();
        TabButton(cut, "Detaljer").Click();
        TabButton(cut, "Data").Click();
        Assert.Equal("Henter koder …", Panel(cut).QuerySelector(".munin-explorer-codes p")!.TextContent);

        await cut.InvokeAsync(() => client.AnswerStalledCodes(Codes2337()));

        cut.WaitForAssertion(() =>
            Assert.NotNull(Panel(cut).QuerySelector(".munin-explorer-codes table")), TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Codes_WhenTheWholeVariableOpensWhileTheyLoad_ThenTheAnswerShowsThere()
    {
        var client = KodeverkRows();
        var cut = OpenData(client);
        client.StallCodes = true;
        CodeToggles(cut)[0].Click();
        cut.FindAll("button").First(b => b.TextContent == "Vis hele variabelen").Click();
        Assert.NotNull(cut.Find(".munin-explorer-drilldown .munin-explorer-codes p"));

        await cut.InvokeAsync(() => client.AnswerStalledCodes(Codes2337()));

        cut.WaitForAssertion(() =>
            Assert.NotNull(cut.Find(".munin-explorer-drilldown").QuerySelector(".munin-explorer-codes table")), TimeSpan.FromSeconds(2));
    }

    private static readonly Page<VariableSummary> TwoPages = new()
    {
        Items = [Row(TaleId, "1. Tale")],
        TotalCount = 30,
        PageNumber = 1,
        Size = 25,
        TotalPages = 2
    };

    [Fact]
    public async Task NamelessCodes_WhenAFailedPageTurnRestoresThePanel_ThenTheSkippedOnesAreAskedFor()
    {
        var twoNameless = WithKodeverk(TaleId) with
        {
            KodeverkLinks =
            [
                new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2336", HasCodeValues = true },
                new() { KodeverkType = "Kildekodeverk", KodeverkReference = "2338", HasCodeValues = true },
            ]
        };
        var client = new DetailClient(TwoPages).Knows(twoNameless);
        client.StallCodes = true;
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        Assert.Single(client.RequestsFor("2336"));

        // Page 2 comes back empty, the retreat to page 1 is held, and then fails.
        var retreat = new TaskCompletionSource();
        client.SearchGates[3] = retreat;
        client.Then(new Page<VariableSummary>()).Then(null);
        Next(cut).Click();
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));

        await cut.InvokeAsync(() => client.AnswerStalledCodes(Codes2336()));
        await cut.InvokeAsync(retreat.SetResult);

        cut.WaitForAssertion(() => Assert.Equal("true", Toggles(cut)[0].GetAttribute("aria-expanded")));
        cut.WaitForAssertion(() => Assert.Single(client.RequestsFor("2338")));
        Assert.Single(client.RequestsFor("2336"));
    }

    [Fact]
    public void Codes_WhenAFailedPageTurnRestoresThePanel_ThenTheOpenListComesBackWithoutAskingAgain()
    {
        var client = new DetailClient(TwoPages)
            .Knows(WithKodeverk(TaleId)).Knows(Codes2336()).Knows(Codes2337()).Knows(Codes3402());
        var cut = OpenData(client);
        CodeToggles(cut)[0].Click();
        Assert.NotNull(Panel(cut).QuerySelector(".munin-explorer-codes table"));

        client.Then(new Page<VariableSummary>()).Then(null);
        Next(cut).Click();

        cut.WaitForAssertion(() => Assert.Equal("true", Toggles(cut)[0].GetAttribute("aria-expanded")));
        TabButton(cut, "Data").Click();
        Assert.NotNull(Panel(cut).QuerySelector(".munin-explorer-codes table"));
        Assert.Single(client.RequestsFor("2337"));
    }

    [Fact]
    public void Kodeverk_WhenTheDataTabIsOpen_ThenTheLinksOfOneKindStayTogetherInPayloadOrder()
    {
        var cut = OpenData(KodeverkRows());

        // Kinds in the order the payload first mentions each, not an order of ours. The two
        // kildekodeverk are apart in the payload, so an ordering that only kept adjacent links
        // together would put Administrativt between them.
        Assert.Equal(["Kildekodeverk: 2336", "Kildekodeverk: 2337", "Administrativt kodeverk: 3402",
                      "Helsefaglig kodeverk: ICD-10"],
                     KodeverkGroupHeadings(cut));

        // A list per link, each under its heading; a nameless link's code preview is a list nested in its item.
        var lists = Panel(cut).QuerySelectorAll("ul.munin-explorer-kodeverk");
        Assert.Equal([1, 1, 1, 1], lists.Select(l => l.QuerySelectorAll("li.munin-explorer-kodeverk__item").Length));
        Assert.All(lists, l => Assert.Contains("munin-explorer-group", l.PreviousElementSibling!.ClassList));
    }

    [Fact]
    public void Kodeverk_WhenTheApiResolvedNoName_ThenItSaysSoUnderTheHeadingRatherThanTheReferenceStandingIn()
    {
        // Still the rule for every kind but Kildekodeverk. A V-AK's OId is an official number, so a
        // missing name is an ordinary lookup miss: it is said out loud, and the reference stays in
        // the heading rather than standing in as the name.
        var id = Guid.NewGuid();
        var cut = OpenData(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(Detail(id) with
        {
            KodeverkLinks =
            [
                new() { KodeverkType = "AdministrativtKodeverk", KodeverkReference = "3402", HasCodeValues = true }
            ]
        }));

        var nameless = KodeverkLines(cut)[0];

        Assert.Equal("Ukjent navn", nameless.QuerySelector(".munin-explorer-kodeverk__name")!.TextContent);
        Assert.Equal("Administrativt kodeverk: 3402", LineHeading(nameless).TextContent);
    }

    [Fact]
    public void Kodeverk_WhenTheApiResolvedAName_ThenBothTheNameAndTheReferenceAreShown()
    {
        // The reference is in every line's heading, named one and nameless alike: it is the thing a
        // reader can look the kodeverk up by, and a name alone cannot be typed into anything.
        var cut = OpenData(KodeverkRows());

        var named = KodeverkLines(cut)[1];

        Assert.Equal("Skjemastatus", named.QuerySelector(".munin-explorer-kodeverk__name")!.TextContent);
        Assert.Equal("Kildekodeverk: 2337", LineHeading(named).TextContent);

        // The catalogue's own name, so a screen reader on an English page still says it in
        // Norwegian rather than reading it with English phonetics.
        Assert.Equal("no", named.QuerySelector(".munin-explorer-kodeverk__name")!.GetAttribute("lang"));
    }

    [Fact]
    public void DataTab_WhenNeitherKodeverkNorStatisticsAreRegistered_ThenTheTabSaysSoOnceMuted()
    {
        // Each section draws nothing when it has nothing, as the whole variable does, so without
        // this line the tab would open onto a blank panel. (Fhi.Metadata-35w0p.24)
        var id = Guid.NewGuid();
        var cut = OpenData(new DetailClient(OnePage(Row(id, "1. Tale")))
            .Knows(Detail(id) with { KodeverkLinks = [] }));

        var line = Assert.Single(Panel(cut).QuerySelectorAll("[role=tabpanel] > p"));

        Assert.Equal("Ingen kodeverk eller statistikk registrert", line.TextContent);
        Assert.Contains(DetailBlocks.Absent, line.ClassList);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Absence_WhenTheDataTabAndTheWholeVariableShowTheSameVariable_ThenTheyAgreeSectionBySection(
        bool kodeverk, bool statistics)
    {
        // The row panel said "Ingen kodeverk registrert" where the whole variable drew no section,
        // so one variable disagreed with itself, and no test rendered both. (Fhi.Metadata-35w0p.24)
        var id = Guid.NewGuid();
        var variable = Detail(id) with
        {
            KodeverkLinks = kodeverk ? Detail(id).KodeverkLinks : [],
            Statistics = statistics
                ? [new() { AdditionalProperties = new Dictionary<string, string?> { ["SisteOppdaterteAarssett"] = "2022", ["MIN"] = "1" } }]
                : [],
        };
        var cut = OpenData(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(variable));

        var tab = Panel(cut).QuerySelector("[role=tabpanel]")!;
        var tabKodeverk = tab.QuerySelector("ul.munin-explorer-kodeverk") is not null;
        var tabStatistics = tab.QuerySelector("dl.munin-explorer-figures") is not null;
        var tabSaysNothingIsThere = tab.Children
            .Where(e => e.LocalName == "p")
            .Select(p => p.TextContent)
            .ToList();

        WholeVariableToggle(cut).Click();

        Assert.Equal(kodeverk, tabKodeverk);
        Assert.Equal(statistics, tabStatistics);
        Assert.Equal(kodeverk, cut.FindAll($"#{DetailSectionIds.CodeLists}").Count == 1);
        Assert.Equal(statistics, cut.FindAll($"#{DetailSectionIds.Statistics}").Count == 1);

        // Only the one line for a tab with nothing in it at all; a missing section says nothing.
        Assert.Equal(kodeverk || statistics ? [] : ["Ingen kodeverk eller statistikk registrert"],
                     tabSaysNothingIsThere);
    }

    [Fact]
    public void Codes_WhenTheTabIsOpened_ThenOnlyTheNamelessLinksCodesAreFetched()
    {
        // The reason the codes are their own endpoint at all. Kommunenummer is 885 codes and most
        // readers open none of them, so opening a row must not pay for a list nobody reads. The one
        // exception is a link with no name: its codes are the only thing that identifies it, so
        // they are fetched with the variable and nothing else is (Fhi.Metadata-l9l2n.38).
        var client = KodeverkRows();
        var cut = OpenData(client);

        Assert.Equal((TaleId, "Kildekodeverk", "2336"), Assert.Single(client.CodeRequests));

        // Both named links keep their collapsed control and have been asked for nothing.
        Assert.Equal(["Vis koder", "Vis koder"], CodeToggles(cut).Select(b => b.TextContent));
        Assert.All(CodeToggles(cut), b => Assert.Equal("false", b.GetAttribute("aria-expanded")));
    }

    [Fact]
    public void Codes_WhenTheLinkServesNone_ThenThereIsNoControlToPress()
    {
        // Every HelsefagligKodeverk link answers 404, which the payload says up front with
        // harKodeverdier. A button that could only ever report "no code values" is worse than none.
        var cut = OpenData(KodeverkRows());

        Assert.Equal(4, KodeverkLines(cut).Count);
        Assert.Empty(KodeverkLines(cut)[3].QuerySelectorAll("button"));

        // Two controls, not three: the nameless link's two codes are already on its line, so there
        // is nothing a press could reveal. The other reason for no button, and a different one.
        Assert.Equal(2, CodeToggles(cut).Count);
        Assert.Empty(KodeverkLines(cut)[0].QuerySelectorAll("button"));
    }

    [Fact]
    public void Codes_WhenVisKoderIsPressed_ThenOneRequestIsMadeAndTheFourColumnsAreShown()
    {
        // The rest of the acceptance criterion: the codes arrive from their own endpoint, for the
        // link that was pressed, and read as Verdi / Navn / Gyldig fra / Gyldig til.
        var client = KodeverkRows();
        var cut = OpenData(client);

        CodeToggles(cut)[0].Click();

        // 2337 rather than 2336: the nameless link's codes are on its line already, so the first
        // control on the page belongs to the named kildekodeverk beneath it.
        Assert.Equal((TaleId, "Kildekodeverk", "2337"), Assert.Single(client.RequestsFor("2337")));

        var table = Panel(cut).QuerySelector(".munin-explorer-codes table")!;

        Assert.Equal(["Verdi", "Navn", "Gyldig fra", "Gyldig til"],
                     table.QuerySelectorAll("thead th").Select(th => th.TextContent));

        var rows = table.QuerySelectorAll("tbody tr");
        var first = rows[0].QuerySelectorAll("td").Select(td => td.TextContent).ToArray();

        Assert.Equal("0", first[0]);
        Assert.Equal("Velg verdi", first[1]);

        // Written out rather than shown as a dash: there is no visually-hidden helper in this
        // package to whisper the meaning of a dash into, so a missing value says so for everyone.
        Assert.Equal("Ikke oppgitt", first[3]);

        var second = rows[1].QuerySelectorAll("td").Select(td => td.TextContent).ToArray();

        Assert.Equal("0: Tap av produktiv tale", second[1]);

        // The two validity columns are pinned by the theory below, which owns the format; here it
        // is only that the second row's end date is drawn at all.
        Assert.Equal(CatalogueDate.Day(ValidTo2336, null), second[3]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("en")]
    public void Codes_WhenAValidityDateIsShown_ThenItIsTheHouseDayFormatAndNotTheCulturesShortDate(
        string? language)
    {
        // ADO 121131 (Anne): this cell and the fact value one tab away must write a date the same way,
        // dd.mm.yyyy. Sameness with the helper AND the exact value, because the helper alone would
        // pass with any shape.
        var cut = OpenData(KodeverkRows(), p => p.Add(c => c.Language, language));

        CodeToggles(cut)[0].Click();

        var cells = Panel(cut).QuerySelectorAll(".munin-explorer-codes tbody td")
            .Select(td => td.TextContent).ToArray();

        // English is ISO, the date field's rule, rather than the culture's short date (Fhi.Metadata-49ahq).
        Assert.Equal(CatalogueDate.Day(ValidFrom2336, language), cells[2]);
        Assert.Equal(DateInput.Format(DateOnly.FromDateTime(ValidFrom2336.DateTime), language), cells[2]);
    }

    [Fact]
    public void Codes_WhenAKodeverkRecordsNoStartDates_ThenTheCellSaysSoRatherThanShowingYearOne()
    {
        // Kommunenummer's shape. A non-nullable date would render every one of its 885 codes as
        // starting on 01.01.0001, which reads as data rather than as an absence.
        var client = KodeverkRows();
        var cut = OpenData(client);

        CodeToggles(cut)[1].Click();

        var cells = Panel(cut).QuerySelectorAll(".munin-explorer-codes tbody td")
            .Select(td => td.TextContent).ToArray();

        Assert.Equal(["0101", "Halden"], cells[..2]);
        Assert.Equal("Ikke oppgitt", cells[2]);

        // The end date carries a time of day on the wire — the import ran at 13:13:41 — and the
        // cell shows the day alone, because the import's clock is not when Halden stopped existing.
        Assert.Equal(CatalogueDate.Day(ValidTo3402, null), cells[3]);
        Assert.DoesNotContain("13:13", cells[3], StringComparison.Ordinal);
    }

    [Fact]
    public void Codes_WhenAValidityDateIsTheDefaultSentinel_ThenItIsDrawnRatherThanReadAsAnAbsence()
    {
        // Why this cell keeps its own null branch instead of CatalogueDate.DayOrNothing, whose
        // nothing is a default as well as a null: a sentinel the catalogue really sent is shown, so
        // it gets fixed at source, where "Ikke oppgitt" reads as a field nobody filled in.
        var sentinel = Codes2336() with
        {
            KodeverkReference = "2337",
            // default(DateTimeOffset) and not `default`, which on a nullable property is null —
            // the same trap CatalogueDate.Written's own remarks are written against.
            Codes = [new() { Value = "0", Name = "Velg verdi", ValidFrom = default(DateTimeOffset) }]
        };
        var cut = OpenData(KodeverkRows().Knows(sentinel));

        CodeToggles(cut)[0].Click();

        var cells = Panel(cut).QuerySelectorAll(".munin-explorer-codes tbody td")
            .Select(td => td.TextContent).ToArray();

        Assert.Equal(CatalogueDate.Day(default(DateTimeOffset), null), cells[2]);
        Assert.NotEqual("Ikke oppgitt", cells[2]);
    }

    [Fact]
    public void Codes_WhenTheListIsCollapsedAndOpenedAgain_ThenItIsNotFetchedTwice()
    {
        var client = KodeverkRows();
        var cut = OpenData(client);

        CodeToggles(cut)[0].Click();

        Assert.Equal("Skjul koder", CodeToggles(cut)[0].TextContent);
        Assert.Equal("true", CodeToggles(cut)[0].GetAttribute("aria-expanded"));

        CodeToggles(cut)[0].Click();

        Assert.Empty(Panel(cut).QuerySelectorAll(".munin-explorer-codes"));
        Assert.Equal("Vis koder", CodeToggles(cut)[0].TextContent);

        CodeToggles(cut)[0].Click();

        // The answer was kept, so re-opening costs nothing. Without the cache a reader comparing
        // two kodeverk pays for the same list every time they look back at it.
        Assert.Single(client.RequestsFor("2337"));
        Assert.NotNull(Panel(cut).QuerySelector(".munin-explorer-codes table"));
    }

    [Fact]
    public void Codes_WhenTwoListsAreOpened_ThenBothStayOpenWithTheirOwnCodes()
    {
        // Unlike the kilde and datasamling panels, which are one at a time: those answer the same
        // question about the same variable twice, where two kodeverk are two different things.
        var client = KodeverkRows();
        var cut = OpenData(client);

        CodeToggles(cut)[0].Click();
        CodeToggles(cut)[1].Click();

        var tables = Panel(cut).QuerySelectorAll(".munin-explorer-codes table");

        Assert.Equal(2, tables.Length);
        Assert.Contains("Velg verdi", tables[0].TextContent);
        Assert.Contains("Halden", tables[1].TextContent);
        Assert.Single(client.RequestsFor("2337"));
        Assert.Single(client.RequestsFor("3402"));
    }

    /// <summary>
    /// A pointer press on a kodeverk line's "Vis koder" control. <paramref name="clicks"/> is the
    /// browser's click count, so 2 is the second click of a double-click gesture and 0 is how a
    /// browser reports Enter or Space on a button, and <paramref name="shift"/> is the modifier held
    /// to extend a selection to where the pointer is.
    /// </summary>
    /// <remarks>The control is found on every call rather than held: each press re-renders the line.</remarks>
    private static void PressCodeToggle(
        IRenderedComponent<VariableSearch> cut, int control = 0, long clicks = 1, bool shift = false) =>
        CodeToggles(cut)[control].Click(new MouseEventArgs { Detail = clicks, ShiftKey = shift });

    [Fact]
    public void Codes_WhenOpened_ThenTheirScrollBoxIsANamedRegionTheKeyboardReaches()
    {
        var cut = OpenData(KodeverkRows());

        CodeToggles(cut)[0].Click();

        var box = Panel(cut).QuerySelector(".munin-explorer-codes")!;
        var name = cut.Find($"#{box.GetAttribute("aria-labelledby")}");
        Assert.Equal("region", box.GetAttribute("role"));
        Assert.Equal("0", box.GetAttribute("tabindex"));
        Assert.Equal(box.QuerySelector("table")!.GetAttribute("aria-labelledby"), name.Id);
        Assert.Contains("munin-explorer-kodeverk__name", name.ClassName);
    }

    [Fact]
    public void CodeToggle_WhenItIsDoubleClicked_ThenTheCodeTableIsLeftOpen()
    {
        // The same double-click clause as the chevron's and the row name's, on the same
        // parameterless lambda both of those were. The rest of this panel caught up under
        // Fhi.Metadata-j1j3i, and the four disclosures outside it under Fhi.Metadata-zel47.
        var client = KodeverkRows();
        var cut = OpenData(client);

        Assert.Equal("false", CodeToggles(cut)[0].GetAttribute("aria-expanded"));

        PressCodeToggle(cut);
        PressCodeToggle(cut, clicks: 2);

        Assert.Equal("true", CodeToggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Equal("Skjul koder", CodeToggles(cut)[0].TextContent);
        Assert.NotNull(Panel(cut).QuerySelector(".munin-explorer-codes table"));

        // Pinned as an invariant, not as evidence of the guard: a reopen is served from _codes, so
        // an unswallowed second click costs no request either — see the collapse-and-reopen test
        // above. The stalled-fetch test below is the one that shows the click reached no toggle.
        Assert.Single(client.RequestsFor("2337"));
    }

    [Fact]
    public void CodeToggle_WhenAClickExtendsASelectionWithShift_ThenNoCodeTableIsOpened()
    {
        // A kodeverk line is codes and names, so it is read across rather than pressed once, and
        // the other gesture that stands still has to be refused here as well.
        var client = KodeverkRows();
        var cut = OpenData(client);

        PressCodeToggle(cut, shift: true);

        Assert.Equal("false", CodeToggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Null(Panel(cut).QuerySelector(".munin-explorer-codes table"));
        Assert.Empty(client.RequestsFor("2337"));
    }

    [Fact]
    public void CodeToggle_WhenItIsDoubleClickedWhileTheFetchIsOut_ThenTheListIsStillOpenAndLoading()
    {
        // What tells a guard in front of the toggle from one inside it, which counting requests
        // cannot: a fetch already in flight is de-duplicated either way. Only a second click that
        // never reached ToggleCodesAsync leaves the list open on its "Henter koder …" line.
        var client = KodeverkRows();
        var cut = OpenData(client);

        client.StallCodes = true;

        PressCodeToggle(cut);
        PressCodeToggle(cut, clicks: 2);

        Assert.Equal("true", CodeToggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Equal("Henter koder \u2026",
                     Panel(cut).QuerySelector(".munin-explorer-codes p")!.TextContent);
        Assert.Single(client.RequestsFor("2337"));
    }

    [Fact]
    public void CodeToggle_WhenItIsPressedTwiceAsSeparateGestures_ThenItStillTogglesBothWays()
    {
        // The guard is per gesture, not per control: two deliberate presses each arrive with a click
        // count of one, and a reader who opened a code table must still be able to shut it.
        var cut = OpenData(KodeverkRows());

        PressCodeToggle(cut);

        Assert.Equal("true", CodeToggles(cut)[0].GetAttribute("aria-expanded"));

        PressCodeToggle(cut);

        Assert.Equal("false", CodeToggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Empty(Panel(cut).QuerySelectorAll(".munin-explorer-codes"));
    }

    [Fact]
    public void CodeToggle_WhenItIsActivatedFromTheKeyboard_ThenEachActivationToggles()
    {
        // Enter and Space on a <button> arrive as a click with a count of zero, which is what keeps a
        // guard on the second click of a pointer gesture from swallowing a second keypress. Verified
        // rather than assumed, because a guard that caught this would make the table unclosable.
        var cut = OpenData(KodeverkRows());

        PressCodeToggle(cut, clicks: 0);

        Assert.Equal("true", CodeToggles(cut)[0].GetAttribute("aria-expanded"));

        PressCodeToggle(cut, clicks: 0);

        Assert.Equal("false", CodeToggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Empty(Panel(cut).QuerySelectorAll(".munin-explorer-codes"));
    }

    [Fact]
    public void Codes_WhenAListIsOpen_ThenEveryClassNameIsOneSomeStylesheetActuallyDefines()
    {
        // The Orphans check reaches only as far as the markup a render produces, and the renders
        // that carry it elsewhere in this file all stop at a closed result list or an opened panel
        // with no code list in it. So the names under an open kodeverk — `munin-explorer-codes` and
        // its table — were the guard's blind spot rather than its coverage: emptying their rules in
        // both sample stylesheets left the whole suite green while the shell guard went red.
        //
        // This render is the deepest the component goes: a row open, the Data tab selected, and a
        // code list fetched and drawn under it.
        var cut = OpenData(KodeverkRows());

        CodeToggles(cut)[0].Click();

        Assert.NotNull(Panel(cut).QuerySelector(".munin-explorer-codes table"));
        Assert.Equal([], HostClassNames.Orphans(HostClassNames.Of(cut.FindAll("[class]"))));
    }

    [Fact]
    public void Codes_WhenTheApiPublishesNoneForTheLink_ThenTheListSaysSoRatherThanFailing()
    {
        // A reference the upstream register does not know answers 404, which the client reports as
        // null. That is not a fault and must not be dressed as one — nor asked for again on every
        // expand, which is why the empty answer is cached like any other.
        //
        // Its own fixture rather than a link out of KodeverkRows: every named link there is one the
        // fake now knows, because a named link is the only kind left with a control to press.
        var id = Guid.NewGuid();
        var client = new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(Detail(id) with
        {
            KodeverkLinks =
            [
                new()
                {
                    KodeverkType = "Kildekodeverk",
                    KodeverkReference = "2337",
                    DisplayName = "Skjemastatus",
                    HasCodeValues = true
                }
            ]
        });

        var cut = OpenData(client);

        CodeToggles(cut)[0].Click();

        Assert.Equal("Ingen kodeverdier tilgjengelig",
                     Panel(cut).QuerySelector(".munin-explorer-codes p")!.TextContent);

        CodeToggles(cut)[0].Click();
        CodeToggles(cut)[0].Click();

        Assert.Single(client.CodeRequests);
    }

    [Fact]
    public void Codes_WhenTheFetchFails_ThenOnlyThatListSaysSoAndPressingAgainRetries()
    {
        // What failed is one collapsed list inside one panel. The rows behind it and every other
        // line on the panel describe exactly what they described before, so the failure is reported
        // where it happened rather than in the component's alert region.
        var client = KodeverkRows();
        client.FailCodes = true;

        var cut = OpenData(client);

        CodeToggles(cut)[0].Click();

        var message = Panel(cut).QuerySelector(".munin-explorer-codes p")!;

        Assert.Contains("Kunne ikke hente kodene", message.TextContent);
        Assert.Contains("infobox", message.ClassName!);

        // The panel around it is untouched: the other lines still offer their codes, and the rows
        // are still the rows the search returned. Three controls, because the nameless link's own
        // fetch failed too and a failed one keeps its control — that is the reader's retry.
        Assert.Equal(3, CodeToggles(cut).Count);
        Assert.Equal(2, Toggles(cut).Count);
        Assert.Empty(cut.Find("[role='alert']").TextContent.Trim());

        // Pressing again is the only retry a reader has, and there is no answer being cached over.
        client.FailCodes = false;
        CodeToggles(cut)[0].Click();
        CodeToggles(cut)[0].Click();

        Assert.Equal(3, client.RequestsFor("2336").Count);

        // And the retry that landed puts the codes where they belonged all along — on the line, in
        // place of the name — so the control that offered the retry has nothing left to reveal.
        Assert.Equal(["0 Velg verdi", "1 0: Tap av produktiv tale"],
                     PreviewItems(KodeverkLines(cut)[0]).Select(li => li.TextContent));
        Assert.Empty(KodeverkLines(cut)[0].QuerySelectorAll("button"));
    }

    [Fact]
    public void Codes_WhenTheFetchIsRateLimited_ThenOnlyThatListSaysTheReaderAskedTooOften()
    {
        // Expanding one kodeverk after another is exactly the rhythm that meets the limiter, so a
        // throttled reader arrives here with one list already filled. The sentence is written into
        // the per-key dictionary, so the failure has to land on the key that was pressed and on no
        // other: a sibling that answered perfectly must not inherit it.
        var client = KodeverkRows();
        var cut = OpenData(client);

        CodeToggles(cut)[0].Click();

        Assert.NotNull(Panel(cut).QuerySelector(".munin-explorer-codes table"));

        client.RateLimitCodes = true;
        CodeToggles(cut)[1].Click();

        var lists = Panel(cut).QuerySelectorAll(".munin-explorer-codes");

        Assert.Equal(2, lists.Length);

        // The one that was refused says so, and says the throttled sentence rather than the
        // generic one or the not-published one.
        var refused = lists[1];

        Assert.Contains("for mange forespørsler", refused.TextContent);
        Assert.DoesNotContain("Kunne ikke hente kodene", refused.TextContent);
        Assert.DoesNotContain("Ingen kodeverdier tilgjengelig", refused.TextContent);
        Assert.Contains("infobox", refused.QuerySelector("p")!.ClassName!);

        // The one that arrived is untouched — still its table, and no borrowed sentence.
        Assert.NotNull(lists[0].QuerySelector("table"));
        Assert.DoesNotContain("for mange forespørsler", lists[0].TextContent);

        // And the panel around them, and the component's own alert region, are not the place this
        // was reported.
        Assert.Empty(cut.Find("[role='alert']").TextContent.Trim());

        // Pressing again is the only retry a reader has, and nothing was cached over.
        client.RateLimitCodes = false;
        CodeToggles(cut)[1].Click();
        CodeToggles(cut)[1].Click();

        Assert.Equal(2, client.RequestsFor("3402").Count);
        Assert.Equal(2, Panel(cut).QuerySelectorAll(".munin-explorer-codes table").Length);
    }

    [Fact]
    public void Codes_WhenAnotherVariableIsOpened_ThenTheFirstOnesCodesAreNotInherited()
    {
        // Two variables can share a reference, so a cache left behind would look right and be
        // another variable's answer. The fetch is per variable as well as per reference.
        var client = KodeverkRows();
        var cut = OpenData(client);

        CodeToggles(cut)[0].Click();

        Assert.Equal(TaleId, Assert.Single(client.RequestsFor("2337")).VariableId);

        Toggles(cut)[1].Click();
        TabButton(cut, "Data").Click();

        // Every list starts collapsed again, and opening one asks for the new variable's codes.
        Assert.All(CodeToggles(cut), b => Assert.Equal("false", b.GetAttribute("aria-expanded")));

        CodeToggles(cut)[0].Click();

        Assert.Equal([TaleId, SpyttId], client.RequestsFor("2337").Select(r => r.VariableId));

        // The nameless link is per variable too, and it was asked once for each without a press.
        Assert.Equal([TaleId, SpyttId], client.RequestsFor("2336").Select(r => r.VariableId));
    }

    [Fact]
    public void Codes_WhileTheFetchIsStillOut_ThenTheListSaysItIsLoadingRatherThanEmpty()
    {
        // The window between the ask and the answer is a state of its own. Without it the open
        // list falls through to the empty case and reads "Ingen kodeverdier tilgjengelig" — an
        // answer, and the wrong one, about codes that are still on their way.
        var client = KodeverkRows();
        var cut = OpenData(client);

        client.StallCodes = true;
        CodeToggles(cut)[0].Click();

        var message = Panel(cut).QuerySelector(".munin-explorer-codes p")!;

        Assert.Equal("Henter koder \u2026", message.TextContent);
        Assert.Equal("caption", message.ClassName);
    }

    [Fact]
    public async Task Codes_WhenAStalledListIsOpenedAgain_ThenTheFetchAlreadyOutIsTheOneItWaitsFor()
    {
        // Collapsing and re-opening is what a reader does when a list is slow, and the request
        // already in flight is the one that will fill it. Without the in-flight check each press
        // starts another fetch of the same link — Kommunenummer's 885 codes, once per press.
        var client = KodeverkRows();
        var cut = OpenData(client);

        client.StallCodes = true;
        CodeToggles(cut)[0].Click();

        CodeToggles(cut)[0].Click();
        CodeToggles(cut)[0].Click();

        Assert.Single(client.RequestsFor("2337"));
        Assert.Equal("Henter koder \u2026",
                     Panel(cut).QuerySelector(".munin-explorer-codes p")!.TextContent);

        // And the one answer fills the list that was re-opened, rather than being orphaned by it.
        await cut.InvokeAsync(() => client.AnswerStalledCodes(Codes2337()));

        cut.WaitForAssertion(() =>
            Assert.Contains("Velg verdi", Panel(cut).QuerySelector(".munin-explorer-codes table")!.TextContent));

        Assert.Single(client.RequestsFor("2337"));
    }

    [Fact]
    public async Task Codes_WhenAnotherVariableIsOpenedWhileTheFetchIsOut_ThenTheAbandonedAnswerIsNotShown()
    {
        // The generation guard, and the reason the kilde panel has one. Two variables in this very
        // fixture link to reference 2337, so an answer that outlives the panel it was asked for
        // lands in the next variable's list looking entirely correct — and is another variable's
        // codes, never fetched for the one on screen.
        var client = KodeverkRows();
        var cut = OpenData(client);

        client.StallCodes = true;
        CodeToggles(cut)[0].Click();

        // The reader gave up on the hanging list and opened the other variable instead.
        Toggles(cut)[1].Click();
        TabButton(cut, "Data").Click();

        client.StallCodes = false;

        // The oldest hanging fetch is the one this answers: 2337 for the variable the reader left.
        await cut.InvokeAsync(() => client.AnswerStalledCodes(Codes2337() with
        {
            Codes = [new() { Value = "9", Name = "STALE" }]
        }));

        // The abandoned answer has landed by the line above, not merely been nudged towards
        // landing: the stall runs its continuations inline, so the component's has run before
        // AnswerStalledCodes returned. That ordering is what gives the rest of this test its bite.
        // Waiting for the fresh answer instead would not: both answers write the same _codes entry,
        // so with the guard broken the last writer wins, and a wait that ends once the fresh one is
        // in reads a table the abandoned write has already been erased from.
        CodeToggles(cut)[0].Click();

        // And the table this press produces is there by the time Click returns, so the read below
        // needs no wait of its own: StallCodes is off again, GetKodeverkCodesAsync hands back a
        // Task.FromResult, and KodeverkCodeLists neither yields nor leaves the dispatcher — so its
        // await continues inline, inside the dispatch bUnit blocks on. Deterministic rather than
        // fast, which is why load does not change it, and why every other codes test in this file
        // reads the table straight after the press as well.
        var table = Panel(cut).QuerySelector(".munin-explorer-codes table")!;

        Assert.DoesNotContain("STALE", table.TextContent);
        Assert.Contains("Velg verdi", table.TextContent);

        // Nothing was cached under the new variable, so its list was fetched for it. Break the
        // guard and this fails too: the abandoned answer fills _codes for the key about to be
        // opened, so the toggle finds it there and never asks. Checked by removing the guard —
        // the STALE row shows up first, and this line behind it.
        Assert.Equal([TaleId, SpyttId], client.RequestsFor("2337").Select(r => r.VariableId));
    }

    [Fact]
    public void Codes_WhenTheListIsOpen_ThenTheControlAndTheTableSayWhatTheyBelongTo()
    {
        // aria-expanded and aria-controls on the control, and the table named from the line above
        // it. Set only while the list is open, the rule the owner toggles follow: an aria-controls
        // naming an element that is not in the document is worse than none.
        var client = KodeverkRows();
        var cut = OpenData(client);

        Assert.Null(CodeToggles(cut)[0].GetAttribute("aria-controls"));

        CodeToggles(cut)[0].Click();

        var region = Panel(cut).QuerySelector(".munin-explorer-codes")!;

        // Line 1, not line 0: the first control on the page belongs to the named kildekodeverk,
        // because the nameless one above it draws its codes without a control at all.
        Assert.Equal(region.Id, CodeToggles(cut)[0].GetAttribute("aria-controls"));
        Assert.Equal(KodeverkLines(cut)[1].QuerySelector(".munin-explorer-kodeverk__name")!.Id,
                     region.QuerySelector("table")!.GetAttribute("aria-labelledby"));

        // Column headers, so a screen reader can say which column a cell is in.
        Assert.All(region.QuerySelectorAll("thead th"), th => Assert.Equal("col", th.GetAttribute("scope")));
    }

    // ---------------------------------------------------------------------------------
    // A kildekodeverk with no name (Fhi.Metadata-l9l2n.38). The API stopped sending a name it could
    // not trust, for the majority of V-KK links on helsedata.no, so what identifies such a link is
    // its codes — and that is what its line shows.
    // ---------------------------------------------------------------------------------

    /// <summary>Nine codes behind the nameless link: one more than fits on the line.</summary>
    private static KodeverkCodes ManyCodes2336() => Codes2336() with
    {
        Codes = [.. Enumerable.Range(0, 9).Select(i => new KodeverkCode { Value = $"{i}", Name = $"Verdi {i}" })]
    };

    /// <summary>One nameless kildekodeverk and nothing else, so a line can be read on its own.</summary>
    private static DetailClient OneNamelessLink(Guid id, bool hasCodeValues = true) =>
        new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(Detail(id) with
        {
            KodeverkLinks =
            [
                new()
                {
                    KodeverkType = "Kildekodeverk",
                    KodeverkReference = "2336",
                    HasCodeValues = hasCodeValues
                }
            ]
        });

    /// <summary>The list items a nameless line draws in its name's place.</summary>
    private static IReadOnlyList<AngleSharp.Dom.IElement> PreviewItems(AngleSharp.Dom.IElement line) =>
        [.. line.QuerySelectorAll(".munin-explorer-kodeverk__name > ul > li")];

    private static KodeverkCodes ThreeCodes2336() => Codes2336() with
    {
        Codes = [.. Enumerable.Range(1, 3).Select(i => new KodeverkCode { Value = $"{i}", Name = $"Verdi {i}" })]
    };

    [Fact]
    public void Codes_WhenAnUnnamedKildekodeverkHasThreeCodes_ThenThePreviewIsAListOfThreeItems()
    {
        // Sak #6132: the preview was one bold run-on line joined by " · ". Queried by element, so
        // a change that only swaps the separator still fails here (Fhi.Metadata-0ajsy).
        var cut = OpenData(OneNamelessLink(Guid.NewGuid()).Knows(ThreeCodes2336()));
        var nameless = KodeverkLines(cut)[0];

        Assert.Equal(["1 Verdi 1", "2 Verdi 2", "3 Verdi 3"], PreviewItems(nameless).Select(li => li.TextContent));
        Assert.All(PreviewItems(nameless), li => Assert.Equal("no", li.Closest("[lang]")!.GetAttribute("lang")));
    }

    [Fact]
    public void Codes_WhenANamelessLinkIsPreviewed_ThenTheKodeverkSectionHasNoBlockInsideAParagraph()
    {
        // A <ul> inside a <p> is not markup a browser keeps: the parser closes the <p> before it,
        // leaving the class on an empty paragraph and the list unstyled beside it.
        var cut = OpenData(KodeverkRows().Knows(ManyCodes2336()));
        var list = Panel(cut).QuerySelector(".munin-explorer-kodeverk")!;

        Assert.Empty(list.QuerySelectorAll("p ul, p ol, p li, p div"));
        Assert.Equal("DIV", KodeverkLines(cut)[0].QuerySelector(".munin-explorer-kodeverk__name")!.TagName);
        Assert.DoesNotContain(" · ", KodeverkLines(cut)[0].TextContent);
    }

    [Fact]
    public void Codes_WhenAKildekodeverkHasAName_ThenItsLineIsItsHeadingItsNameAndItsControl()
    {
        // The whole markup of a named line less bUnit's handler ids, under its heading «kind: reference»:
        // the name as plain text, then the control. (Fhi.Metadata-0ajsy, Fhi.Metadata-9huq2.19)
        var cut = OpenData(KodeverkRows());
        var named = KodeverkLines(cut)[1];
        var nameId = named.QuerySelector(".munin-explorer-kodeverk__name")!.Id;

        Assert.Equal("<h4 class=\"headline headline-xxs margin--none munin-explorer-group\">Kildekodeverk: 2337</h4>",
                     LineHeading(named).OuterHtml);
        Assert.Equal(
            $"<li class=\"munin-explorer-kodeverk__item\"><p class=\"munin-explorer-kodeverk__name\" id=\"{nameId}\" lang=\"no\">Skjemastatus</p>"
            + "<button class=\"hd-button-square button-square--ghost margin-bottom\" type=\"button\" aria-expanded=\"false\">Vis koder</button></li>",
            System.Text.RegularExpressions.Regex.Replace(named.OuterHtml, @" blazor:\w+=""\d+""", ""));
    }

    [Fact]
    public void Codes_WhenAKildekodeverkHasNoName_ThenItsCodesStandWhereTheNameWould()
    {
        // What a helsedata reader used to get instead: "Ukjent navn", an internal Munin id under
        // it, and the meaning behind a press. Runa has shown the codes inline since #5478.
        var cut = OpenData(KodeverkRows());
        var nameless = KodeverkLines(cut)[0];

        // Built from the stub rather than typed out here, and read item by item: TextContent
        // concatenates whatever the markup, so a one-span run-on line would pass a text compare.
        Assert.Equal(Codes2336().Codes.Select(code => $"{code.Value} {code.Name}"),
                     PreviewItems(nameless).Select(li => li.TextContent));

        // No «Ukjent navn» and no control; the reference is the heading's, as on every line.
        Assert.DoesNotContain("Ukjent navn", Panel(cut).TextContent);
        Assert.Equal("Kildekodeverk: 2336", LineHeading(nameless).TextContent);
        Assert.Empty(nameless.QuerySelectorAll("button"));

        // The catalogue's own words, so an English page still has them said in Norwegian — the rule
        // the table's own name column follows.
        Assert.Equal("no", nameless.QuerySelector(".munin-explorer-kodeverk__name > ul")!.GetAttribute("lang"));
    }

    [Fact]
    public void Codes_WhenTheInlinePreviewIsDrawn_ThenEachCodeAndNameIsACellOfItsOwn()
    {
        // Stiler sets the two cells in columns so names line up whatever the code's width; one
        // text node per line would leave it nothing to align. (Fhi.Metadata-gdek7, sak #6132)
        var cut = OpenData(KodeverkRows());

        Assert.Equal(Codes2336().Codes.Select(code => new[] { code.Value, code.Name }),
                     PreviewItems(KodeverkLines(cut)[0])
                         .Select(li => li.Children.Select(cell => cell.TextContent).ToArray()));
        Assert.All(PreviewItems(KodeverkLines(cut)[0]),
                   li => Assert.All(li.Children, cell => Assert.Equal("SPAN", cell.TagName)));
    }

    [Fact]
    public void Codes_WhenAPreviewedCodeHasNoName_ThenItIsTheCodeCellAlone()
    {
        // No empty name cell and no trailing space: the line reads as the code and nothing else.
        var unnamed = Codes2336() with
        {
            Codes = [new KodeverkCode { Value = "1", Name = "" }, new KodeverkCode { Value = "10", Name = "  " }]
        };
        var cut = OpenData(KodeverkRows().Knows(unnamed));

        Assert.All(PreviewItems(KodeverkLines(cut)[0]), li => Assert.Single(li.Children));
        Assert.Equal(["1", "10"], PreviewItems(KodeverkLines(cut)[0]).Select(li => li.TextContent));
    }

    [Fact]
    public void Codes_WhenANamelessLinkHasMoreCodesThanFitInline_ThenAControlOpensTheSameFullList()
    {
        var client = KodeverkRows().Knows(ManyCodes2336());
        var cut = OpenData(client);
        var all = ManyCodes2336().Codes;

        // Eight, which is Runa's INLINE_CODE_PREVIEW — matched so the two clients do not draw the
        // same list to different lengths.
        Assert.Equal(all.Take(8).Select(code => $"{code.Value} {code.Name}"),
                     PreviewItems(KodeverkLines(cut)[0]).Select(li => li.TextContent));

        // The total is on the control itself, so it is announced and not merely drawn beside it.
        Assert.Equal("Vis alle (9)", AccessibleName.Of(CodeToggles(cut)[0]));

        CodeToggles(cut)[0].Click();

        // The list the named links' control opens, drawn by the same fragment — not a second one
        // holding only what the line left out.
        var table = Panel(cut).QuerySelector(".munin-explorer-codes table")!;

        Assert.Single(Panel(cut).QuerySelectorAll(".munin-explorer-codes"));
        Assert.Equal(all.Count, table.QuerySelectorAll("tbody tr").Length);
        Assert.Equal(["Verdi", "Navn", "Gyldig fra", "Gyldig til"],
                     table.QuerySelectorAll("thead th").Select(th => th.TextContent));

        // And nothing was fetched twice: the line and the table are the same answer.
        Assert.Single(client.RequestsFor("2336"));
        Assert.Equal("Skjul koder", CodeToggles(cut)[0].TextContent);
    }

    [Fact]
    public void Codes_WhenAnAdministrativtKodeverkHasAName_ThenNothingAboutItsLineChanged()
    {
        // The control on the fix. A change applied to every kind rather than to nameless
        // kildekodeverk alone would pass the two tests above and break this one — a V-AK's OId is
        // an official number, so a resolved name is trustworthy and its codes stay behind a press.
        var client = KodeverkRows();
        var cut = OpenData(client);
        var named = KodeverkLines(cut)[2];

        Assert.Equal("Kommunenummer", named.QuerySelector(".munin-explorer-kodeverk__name")!.TextContent);
        Assert.Equal("Administrativt kodeverk: 3402", LineHeading(named).TextContent);

        var control = Assert.Single(named.QuerySelectorAll("button"));

        Assert.Equal("Vis koder", control.TextContent);
        Assert.Equal("false", control.GetAttribute("aria-expanded"));
        Assert.Empty(client.RequestsFor("3402"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Codes_WhenTheNamelessLinksFetchFails_ThenItFallsBackAndTheComponentStaysUp(bool rateLimited)
    {
        // This fetch runs without anyone having pressed anything, and helsedata's legacy Blazor
        // Server host loses the whole CMS page on an unhandled exception — so a throw here takes
        // down a page the reader never touched. Both kinds: the limiter is the likelier of the two.
        var client = KodeverkRows();

        client.RateLimitCodes = rateLimited;
        client.FailCodes = !rateLimited;

        var cut = OpenData(client);
        var nameless = KodeverkLines(cut)[0];

        // The heading's reference is what tells two such links apart; the control is back, the only retry a reader has.
        Assert.Equal("Ukjent navn", nameless.QuerySelector(".munin-explorer-kodeverk__name")!.TextContent);
        Assert.Equal("Kildekodeverk: 2336", LineHeading(nameless).TextContent);
        Assert.Equal("Vis koder", Assert.Single(nameless.QuerySelectorAll("button")).TextContent);

        // Still mounted, and the failure reported nowhere but on its own line: the rows, the rest of
        // the panel and the component's alert region all say what they said before.
        Assert.Equal(2, Toggles(cut).Count);
        Assert.Equal(4, KodeverkLines(cut).Count);
        Assert.Empty(cut.Find("[role='alert']").TextContent.Trim());
    }

    [Fact]
    public void Codes_WhenTheHostSuppliesTheSelectionAndTheFetchFails_ThenTheFirstRenderSurvivesIt()
    {
        // The other way in, and the one that runs from a lifecycle method rather than from a click:
        // a shared link lands with the panel already open, so the failing fetch is the component's
        // own first render and there is no event handler to carry the exception.
        var id = Guid.NewGuid();
        var client = OneNamelessLink(id);

        client.FailCodes = true;

        var cut = RenderWith(client, b => b.Add(c => c.SelectedVariableId, (Guid?)id));

        TabButton(cut, "Data").Click();

        Assert.Equal("Ukjent navn",
                     KodeverkLines(cut)[0].QuerySelector(".munin-explorer-kodeverk__name")!.TextContent);
        Assert.Single(client.RequestsFor("2336"));
    }

    [Fact]
    public void Codes_WhileTheNamelessLinksFetchIsOut_ThenItsLineSaysSoRatherThanStandingEmpty()
    {
        // The window between the ask and the answer. Without it the line falls through to the empty
        // case and says "Ingen kodeverdier tilgjengelig" about codes that are still on their way.
        var client = KodeverkRows();

        client.StallCodes = true;

        var cut = OpenData(client);
        var nameless = KodeverkLines(cut)[0];

        Assert.Equal("Henter koder …", nameless.QuerySelector(".munin-explorer-kodeverk__name")!.TextContent);
        Assert.Equal("Kildekodeverk: 2336", LineHeading(nameless).TextContent);
    }

    [Fact]
    public void Codes_WhenTheNamelessLinkPublishesNone_ThenItsReferenceIsWhatIdentifiesIt()
    {
        // A reference the register does not know answers 404, which the client reports as null.
        // Two such links have nothing else to tell them apart, which is the reference's one job
        // left here — and it is not a failure, so it must not be dressed as one.
        var cut = OpenData(OneNamelessLink(Guid.NewGuid()));
        var nameless = KodeverkLines(cut)[0];

        Assert.Equal("Ingen kodeverdier tilgjengelig",
                     nameless.QuerySelector(".munin-explorer-kodeverk__name")!.TextContent);
        Assert.Equal("Kildekodeverk: 2336", LineHeading(nameless).TextContent);
        Assert.Empty(nameless.QuerySelectorAll("button"));
    }

    [Fact]
    public void Codes_WhenANamelessKildekodeverkServesNoCodes_ThenItIsLeftAsItWas()
    {
        // Runa's guard, and the reason it is there: without harKodeverdier the codes call is a
        // certain 404, so there is nothing to draw in place of the name and nothing to gain from
        // asking for it.
        var client = OneNamelessLink(Guid.NewGuid(), hasCodeValues: false);
        var cut = OpenData(client);
        var nameless = KodeverkLines(cut)[0];

        Assert.Equal("Ukjent navn", nameless.QuerySelector(".munin-explorer-kodeverk__name")!.TextContent);
        Assert.Equal("Kildekodeverk: 2336", LineHeading(nameless).TextContent);
        Assert.Empty(nameless.QuerySelectorAll("button"));
        Assert.Empty(client.CodeRequests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Codes_WhenAnAbandonedDetailFetchThrows_ThenItDoesNotAskAgainForTheOpenPanel(
        bool rateLimited)
    {
        // Copilot on #167. LoadDetailAsync's success path returns out of the try, but both catch
        // branches fall through to the tail — so a call that had lost the panel and then threw
        // would fetch nameless codes for whichever panel took its place.
        // Two nameless links, because the loop asks for them one at a time: while the first is out,
        // the second is in none of the three sets the de-duplication consults, and so is exactly
        // what a call that has lost the panel would ask for.
        var twoNameless = new[]
        {
            new KodeverkLink { KodeverkType = "Kildekodeverk", KodeverkReference = "2336", HasCodeValues = true },
            new KodeverkLink { KodeverkType = "Kildekodeverk", KodeverkReference = "9999", HasCodeValues = true }
        };

        var client = new DetailClient(OnePage(Row(TaleId, "1. Tale"), Row(SpyttId, "2. Spyttsekresjon")))
            .Knows(Detail(TaleId) with { KodeverkLinks = twoNameless })
            .Knows(Detail(SpyttId, "2. Spyttsekresjon") with { KodeverkLinks = twoNameless });

        var cut = RenderWith(client);

        // The reader opens Tale, whose detail hangs, and gives up on it.
        client.StallDetail = true;
        Toggles(cut)[0].Click();

        // Spytt answers at once, and its first nameless fetch hangs — so its second link has not
        // been asked for yet, and nothing marks it as spoken for.
        client.StallDetail = false;
        client.StallCodes = true;
        Toggles(cut)[1].Click();

        Assert.Equal([SpyttId], client.RequestsFor("2336").Select(request => request.VariableId));
        Assert.Empty(client.RequestsFor("9999"));

        // Now Tale's abandoned fetch fails.
        await cut.InvokeAsync(rateLimited ? client.RateLimitStalled : client.FailStalled);

        // A flush rather than a WaitForAssertion, because a guard that works leaves nothing to wait
        // for. One turn is enough: that continuation was queued before this call, and the fetch it
        // would have made records itself before returning its stalled task.
        await cut.InvokeAsync(() => { });

        // The second link is still unasked. Without the guard the abandoned call reaches it, having
        // skipped the first only because that one happens to be in flight.
        Assert.Empty(client.RequestsFor("9999"));
        Assert.Equal([SpyttId], client.RequestsFor("2336").Select(request => request.VariableId));
    }

    [Fact]
    public async Task Kodeverk_WhenThePayloadNamesOneLinkTwice_ThenTheListSurvivesBeingDiffed()
    {
        // Two siblings carrying one @key throw inside Blazor's diff — in helsedata's legacy Server
        // host that is the whole CMS page. Latent on main, where nothing re-renders this list until
        // a press; reachable on open here, because the nameless fetch re-renders it.
        var id = Guid.NewGuid();
        var link = new KodeverkLink
        {
            KodeverkType = "Kildekodeverk",
            KodeverkReference = "2336",
            HasCodeValues = true
        };

        var client = new DetailClient(OnePage(Row(id, "1. Tale")))
            .Knows(Detail(id) with { KodeverkLinks = [link, link] });

        // Stalled on purpose. A fetch that answers at once never lets the list reach the DOM before
        // the codes do, so the whole open coalesces into one render and nothing is ever diffed —
        // which is a test of this that passes with the key broken.
        client.StallCodes = true;

        var cut = OpenData(client);

        Assert.Equal(2, KodeverkLines(cut).Count);
        Assert.All(KodeverkLines(cut), line => Assert.Equal(
            "Henter koder …", line.QuerySelector(".munin-explorer-kodeverk__name")!.TextContent));

        // The answer re-renders the list that is already on screen, which is the diff.
        await cut.InvokeAsync(() => client.AnswerStalledCodes(Codes2336()));

        cut.WaitForAssertion(() => Assert.All(KodeverkLines(cut), line => Assert.Equal(
            ["0 Velg verdi", "1 0: Tap av produktiv tale"],
            PreviewItems(line).Select(li => li.TextContent))));

        // Both lines are the same kodeverk, so they share one cache entry and one answer.
        Assert.Equal(2, KodeverkLines(cut).Count);
        Assert.Single(client.RequestsFor("2336"));
    }

    // The de-duplication in LoadUnnamedCodesAsync has no test of its own: the payload that reaches
    // it is the one above, and there the first fetch succeeds, so the second mention is skipped on
    // the cache rather than on the error entry the guard was widened for (Fhi.Metadata-l9l2n.38).

    [Fact]
    public void Codes_WhenTheLanguageIsEnAndTheCodesDoNotFit_ThenTheControlIsTranslatedToo()
    {
        // The Texts parity test cannot compare a sentence-building delegate — it has no arguments
        // there — so each is asserted where it renders, the rule PageOf and ResultSummary follow.
        var cut = OpenData(KodeverkRows().Knows(ManyCodes2336()), b => b.Add(c => c.Language, "en"));

        Assert.Equal("Show all (9)", AccessibleName.Of(CodeToggles(cut)[0]));
    }

    [Fact]
    public void Codes_WhenTheLanguageIsEn_ThenTheHeadingsColumnsAndControlFollowIt()
    {
        var client = KodeverkRows();
        var cut = OpenData(client, b => b.Add(c => c.Language, "en"));

        // The two facet words are the filter panel's own, deliberately: a helsefaglig kodeverk is
        // the same thing whether it is being filtered on or read off a variable.
        Assert.Equal(["Source code system: 2336", "Source code system: 2337", "Administrative code system: 3402",
                      "Clinical code system: ICD-10"],
                     KodeverkGroupHeadings(cut));
        // The nameless link's codes are the catalogue's own words, so they stay Norwegian on an
        // English page — and it says nothing about being unnamed, in either language.
        Assert.Equal(["0 Velg verdi", "1 0: Tap av produktiv tale"],
                     PreviewItems(KodeverkLines(cut)[0]).Select(li => li.TextContent));
        Assert.DoesNotContain("Unnamed", Panel(cut).TextContent);

        CodeToggles(cut)[0].Click();

        Assert.Equal("Hide codes", CodeToggles(cut)[0].TextContent);
        Assert.Equal(["Value", "Name", "Valid from", "Valid to"],
                     Panel(cut).QuerySelectorAll(".munin-explorer-codes thead th").Select(th => th.TextContent));

        // The date follows the page too. The format itself is pinned by
        // Codes_WhenAValidityDateIsShown_ThenItIsTheHouseDayFormatAndNotTheCulturesShortDate.
        Assert.Equal(CatalogueDate.Day(ValidFrom2336, "en"),
                     Panel(cut).QuerySelectorAll(".munin-explorer-codes tbody td")[2].TextContent);
    }

    [Fact]
    public void Codes_WhenTheDataTabIsOpen_ThenItIsBuiltFromShapesRatherThanFromNewClassNames()
    {
        // The same rule the Details tab is held to. Four names of ours here, all handles that carry
        // no styling anywhere, plus the group heading the Details tab already introduced — and
        // Stiler's own ghost square button, infobox and caption for everything that has a name to
        // borrow. The table is an element rather than a class: Stiler styles no table, and an
        // unstyled table still aligns its columns where an invented class name renders as nothing.
        var client = KodeverkRows();
        var cut = OpenData(client);

        CodeToggles(cut)[0].Click();

        var invented = Panel(cut).QuerySelectorAll("[class]")
            .SelectMany(e => e.ClassName!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(HostClassNames.IsOwnStructureName)
            .Distinct()
            .ToList();

        Assert.Equal(
        [
            "munin-explorer-group",                 // ours, already in use on the Details tab
            "munin-explorer-kodeverk",              // ours, a handle — the list of links
            "munin-explorer-kodeverk__item",
            "munin-explorer-kodeverk__name",
            "munin-explorer-codes",                 // ours, a handle — the open code list
            "munin-explorer-codes__table",
        ], invented);

        var toggle = CodeToggles(cut)[0].ClassName!;

        Assert.Contains("hd-button-square", toggle);
        Assert.Contains("button-square--ghost", toggle);
        // Each line's heading is Stiler's headline, as the Details tab's group headings are.
        Assert.Contains("headline", LineHeading(KodeverkLines(cut)[1]).ClassName!);
    }

    // Every dl but the chassis's hero row, which repeats six of the kilde's fields above the body:
    // counted in, it would shift every index here by six the moment a source is opened inside the
    // panel. (Fhi.Metadata-35w0p.26)
    private static IReadOnlyList<AngleSharp.Dom.IElement> Values(IRenderedComponent<VariableSearch> cut) =>
        [.. Panel(cut).QuerySelectorAll("dl:not(.munin-explorer-page__facts) dd")];

    private static DetailClient TwoRows() =>
        new DetailClient(OnePage(Row(TaleId, "1. Tale"), Row(SpyttId, "2. Spyttsekresjon")))
            .Knows(Detail(TaleId))
            .Knows(Detail(SpyttId, "2. Spyttsekresjon"))
            // Both variables sit in the same datasamling in the same kilde, which is what the
            // catalogue actually looks like — and what lets a test open either row's owners.
            .Knows(Kilde())
            .Knows(Datasamling());

    [Fact]
    public void Detail_WhenAVariableIsSelected_ThenItsDetailIsShownWithoutAPageNavigation()
    {
        // The acceptance criterion. The component holds no NavigationManager and the card is not a
        // link, so the only way the detail can arrive is the way it does: into the same rendered
        // component, from a second call to the same client the search came from.
        var client = TwoRows();
        var cut = RenderWith(client);
        var navigation = Services.GetRequiredService<NavigationManager>();
        var before = navigation.Uri;

        Toggles(cut)[0].Click();

        Assert.Equal(before, navigation.Uri);
        Assert.Empty(cut.FindAll("ul.munin-explorer-data-list a"));
        Assert.Equal(TaleId, client.LastDetailId);
        Assert.Contains("Angir pasientens grad av utfall", AboutText(cut));
        Assert.Equal("true", Toggles(cut)[0].GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Detail_WhenTheChevronItselfIsClicked_ThenTheRowExpands()
    {
        // The reported bug: the chevron was a sibling span with no handler, so aiming at it hit
        // nothing (Fhi.Metadata-zqe14). Clicking the row or the name would pass either way, so
        // the click has to land on the icon itself to mean anything.
        var cut = RenderWith(TwoRows());
        var chevron = Toggles(cut)[0].QuerySelector(".munin-explorer-dataitem-main__expand-icon");

        Assert.NotNull(chevron);
        chevron!.Click();

        // Re-fetched rather than a captured reference: the click re-renders the row.
        Assert.Equal("true", Toggles(cut)[0].GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Detail_WhenTheChevronIsDrawn_ThenItsGlyphIsTheNameButtonsFirstChildAndNowhereElse()
    {
        // The trap zqe14 closed still applies: a click handler on the aria-hidden glyph would give
        // assistive tech one control and a mouse two. The glyph is the name button's first child,
        // and there is no other in the row. (Fhi.Metadata-35w0p.78)
        var cut = RenderWith(TwoRows());
        var toggle = Toggles(cut)[0];
        var chevron = toggle.QuerySelector(".munin-explorer-dataitem-main__expand-icon");

        Assert.NotNull(chevron);
        Assert.Same(chevron, toggle.FirstElementChild);
        Assert.Equal("true", chevron!.GetAttribute("aria-hidden"));
        Assert.Equal("false", toggle.GetAttribute("aria-expanded"));
        Assert.Equal("1. Tale", toggle.TextContent.Trim());
        Assert.Single(cut.FindAll("li.munin-explorer-data-list__item")[0].QuerySelectorAll(".munin-explorer-dataitem-main__expand-icon"));
    }

    [Fact]
    public void Detail_WhenARowIsOpened_ThenTheCodeIsThereWhateverThePickerSaysAboutTheColumn()
    {
        // Where the code went when it left the hit list, and the half of that move a picker test
        // cannot see: the panel carries it unconditionally, because this is the moment a reader
        // has found their variable and is asking for it by name. Turning the column on and off
        // above the list must not reach in here — delete this and hiding the column could take
        // the code off the screen entirely, which is the one outcome the move must not have.
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();
        ShowAbout(cut);

        Assert.Equal("Kode", Panel(cut).QuerySelector("dl dt")!.TextContent);
        Assert.Equal("V_ALS.F1.1. Tale", Values(cut)[0].TextContent);

        ToggleColumn(cut, "Kode");

        Assert.Equal("V_ALS.F1.1. Tale", Values(cut)[0].TextContent);

        ToggleColumn(cut, "Kode");

        Assert.Equal("V_ALS.F1.1. Tale", Values(cut)[0].TextContent);
    }

    [Fact]
    public void Detail_WhenTheDetailArrives_ThenItSaysWhatItsDataHoldsAndWhatTheVariableIs()
    {
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();

        // Data first. Which kind a link is says what "2336" alone cannot: a kildekodeverk the
        // register defined is not a national classification. Each link's heading says it, with the reference.
        Assert.Equal(["Kildekodeverk: 2336", "Administrativt kodeverk: 2.16.578.1.12.4.1.1.7110"],
                     KodeverkGroupHeadings(cut));

        // This fake serves no codes for 2336, so the nameless link says the endpoint published none
        // rather than guessing — and keeps its reference, which is then all that identifies it.
        Assert.Equal(["Ingen kodeverdier tilgjengelig", "ICD-10"],
                     KodeverkLines(cut).Select(l => l.QuerySelector(".munin-explorer-kodeverk__name")!.TextContent));

        var about = ShowAbout(cut);

        Assert.Equal("Angir pasientens grad av utfall på «1. Tale».", about.Children[0].TextContent);
        Assert.Equal(["Kode", "Datatype", "Datasamlinger"], about.QuerySelectorAll("dl dt").Select(t => t.TextContent));
        Assert.Equal("V_ALS.F1.1. Tale", Values(cut)[0].TextContent);
    }

    [Fact]
    public void Detail_WhenAValueIsMissing_ThenTheRowStillDrawsAndSaysSo()
    {
        // A variable with nothing but a name is a normal row in this catalogue, and a panel that
        // renders nothing for it would look like a panel that failed to load. Nothing but a name
        // means the code as well, now that the panel is where the code is shown.
        var bare = new VariableDetail { Id = TaleId, PreferredTerm = "1. Tale" };
        var cut = RenderWith(new DetailClient(OnePage(Row(TaleId, "1. Tale"))).Knows(bare));

        Toggles(cut)[0].Click();

        Assert.All(Values(cut), v => Assert.Equal("Ikke oppgitt", v.TextContent));
    }

    [Fact]
    public void Detail_WhenTheOpenRowIsPressedAgain_ThenThePanelCloses()
    {
        // What aria-expanded promises: the same press that opened it closes it. The button itself
        // stays exactly where it was, so the focus does not go anywhere.
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();
        Toggles(cut)[0].Click();

        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
        Assert.Equal("false", Toggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Equal("Vis detaljer for 1. Tale", AccessibleName.Of(Toggles(cut)[0]));
    }

    [Fact]
    public void Detail_WhenASecondRowIsOpened_ThenOnlyOnePanelIsEverOpen()
    {
        // One selection, one fetched detail, one thing to tell the host — and a list of 25 rows
        // that cannot be turned into a page of expanded cards with no way back through it.
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();
        Toggles(cut)[1].Click();

        Assert.Single(cut.FindAll(".munin-explorer-detail"));
        Assert.Equal("false", Toggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Equal("true", Toggles(cut)[1].GetAttribute("aria-expanded"));
        Assert.Contains("2. Spyttsekresjon", AboutText(cut));
    }

    /// <summary>
    /// A pointer press on the row's name, which is the disclosure. <paramref name="clicks"/> is the
    /// browser's click count, so 2 is the second click of a double-click gesture and 0 is how a
    /// browser reports Enter or Space on a button.
    /// </summary>
    /// <remarks>The toggle is found on every call rather than held: each press re-renders the row.</remarks>
    private static void PressRowHeading(
        IRenderedComponent<VariableSearch> cut, int row = 0, long clicks = 1) =>
        Toggles(cut)[row].Click(new MouseEventArgs { Detail = clicks });

    /// <summary>
    /// What the row's own name button says about itself, which is the state a reader is told.
    /// </summary>
    /// <remarks>
    /// Asked of that button and never of the page, because an open panel adds disclosures of its
    /// own — "Vis datakilde", "Vis datasamling", "Vis koder" — so a page-wide aria-expanded query
    /// stops being about the row the moment the panel it is checking for opens.
    /// </remarks>
    private static string? Discloses(IRenderedComponent<VariableSearch> cut, int row = 0) =>
        Toggles(cut)[row].GetAttribute("aria-expanded");

    [Fact]
    public void RowHeading_WhenItIsDoubleClicked_ThenThePanelIsLeftOpen()
    {
        // Fhi.Metadata-l9l2n.72 closed this on the kildeutforsker's chevron and deliberately left
        // this one alone: the two share no handler, and this callback took no MouseEventArgs at all.
        var client = TwoRows();
        var reported = new List<Guid?>();
        var cut = RenderWith(client, b => b.Add(c => c.SelectedVariableIdChanged, id => reported.Add(id)));

        Assert.Equal("false", Discloses(cut));
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));

        PressRowHeading(cut);
        PressRowHeading(cut, clicks: 2);

        Assert.Equal("true", Discloses(cut));
        Assert.Single(cut.FindAll(".munin-explorer-detail"));

        // The swallowed click is not a second GetVariableAsync either.
        Assert.Equal(1, client.DetailCalls);

        // Nor a second SelectedVariableIdChanged: the host wrote the id into its URL, and the
        // "selection cleared" the old second toggle raised would have taken the reader off it.
        Assert.Equal([TaleId], reported);
    }

    [Fact]
    public void RowHeading_WhenItIsPressedTwiceAsSeparateGestures_ThenItStillTogglesBothWays()
    {
        // The guard is per gesture, not per control: two deliberate presses each arrive with a click
        // count of one, and a reader who opens a panel must still be able to shut it.
        var cut = RenderWith(TwoRows());

        PressRowHeading(cut);

        Assert.Equal("true", Discloses(cut));

        PressRowHeading(cut);

        Assert.Equal("false", Discloses(cut));
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
    }

    [Fact]
    public void RowHeading_WhenItIsActivatedFromTheKeyboard_ThenEachActivationToggles()
    {
        // Enter and Space on a <button> arrive as a click with a count of zero, which is what keeps a
        // guard on the second click of a pointer gesture from swallowing a second keypress. Verified
        // rather than assumed, because a guard that caught this would make the panel unclosable.
        var cut = RenderWith(TwoRows());

        PressRowHeading(cut, clicks: 0);

        Assert.Equal("true", Discloses(cut));

        PressRowHeading(cut, clicks: 0);

        Assert.Equal("false", Discloses(cut));
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
    }

    /// <summary>The row's column strip, which is the element a press on the row lands in.</summary>
    /// <remarks>
    /// Found on every call rather than held, here and in everything layered on it: a press
    /// re-renders the row, and an element found before that belongs to the markup as it was.
    /// </remarks>
    private static IElement RowStrip(IRenderedComponent<VariableSearch> cut, int row = 0) =>
        cut.FindAll("ul.munin-explorer-data-list .munin-explorer-dataitem-main")[row];

    /// <summary>A cell of the row that holds no control, so the press lands on the row itself.</summary>
    private static IElement RowBody(IRenderedComponent<VariableSearch> cut, int row = 0) =>
        RowStrip(cut, row).QuerySelector(".munin-explorer-dataitem-main__column")!;

    /// <summary>
    /// A pointer press on the row that travels <paramref name="right"/> CSS pixels across and
    /// <paramref name="down"/> down it before it is released, which is what tells a press meant to
    /// open the panel from a drag-selection. <paramref name="clicks"/> is the browser's click count,
    /// so 2 is the second click of a double-click, and <paramref name="shift"/> is the modifier held
    /// to extend a selection to where the pointer is.
    /// </summary>
    /// <remarks>
    /// All three events go through <see cref="RowBody"/> rather than one held element: the mousedown
    /// re-renders the row, and the element found before it belongs to the markup as it was. The
    /// mouseup is dispatched because a browser dispatches one — it is where the row settles what the
    /// gesture was, and a test that skipped it would prove a gesture no pointer makes.
    /// </remarks>
    private static void PressRow(
        IRenderedComponent<VariableSearch> cut,
        int row = 0,
        double right = 0,
        double down = 0,
        long clicks = 1,
        bool shift = false)
    {
        RowBody(cut, row).MouseDown(new MouseEventArgs { ClientX = 120, ClientY = 240 });
        RowBody(cut, row).MouseUp(new MouseEventArgs
        {
            ClientX = 120 + right,
            ClientY = 240 + down,
            Detail = clicks,
            ShiftKey = shift,
        });
        RowBody(cut, row).Click(new MouseEventArgs
        {
            ClientX = 120 + right,
            ClientY = 240 + down,
            Detail = clicks,
            ShiftKey = shift,
        });
    }

    /// <summary>Whether a press on <paramref name="control"/> stops there rather than reaching the row.</summary>
    /// <remarks>
    /// Read off the markup rather than proved by clicking, and that is the point. bUnit dispatches a
    /// bubbling event to the handler ids it collected before the first handler ran and skips any the
    /// re-render has since disposed — which is the row's, since each of these controls re-renders it.
    /// A click here therefore cannot show the collision a browser would have, so the attribute the
    /// browser acts on is asserted instead.
    /// </remarks>
    private static bool StopsTheClick(IElement control) =>
        control.HasAttribute("blazor:onclick:stoppropagation");

    /// <summary>Whether a mousedown on <paramref name="control"/> reaches the row around it.</summary>
    /// <remarks>
    /// The opposite of <see cref="StopsTheClick"/> and deliberately so: the row measures a click
    /// against the press it saw go down, and the browser lands the click of a drag begun on one of
    /// these controls on the row. A press stopped here would arrive there as no press at all.
    /// </remarks>
    private static bool LetsThePressThrough(IElement control) =>
        !control.HasAttribute("blazor:onmousedown:stoppropagation");

    [Fact]
    public void Row_WhenTheRowItselfIsPressed_ThenItOpensThePanelTheNameOpens()
    {
        // Stiler computes cursor: pointer on the column strip and nothing was listening, so the row
        // said it was a control and was not — the defect Fhi.Metadata-zqe14 was filed for one control
        // over, and the complaint that produced Fhi.Metadata-l9l2n.55 for Kelda.
        var cut = RenderWith(TwoRows());

        PressRow(cut);

        Assert.Equal("true", Discloses(cut));
        Assert.Single(cut.FindAll(".munin-explorer-detail"));
        Assert.Contains("1. Tale", AboutText(cut));
    }

    [Fact]
    public void Row_WhenItIsPressedTwiceAsSeparateGestures_ThenItClosesAgain()
    {
        // The row reaches the name button's toggle and nothing of its own, so what aria-expanded
        // promises holds from the row too: the press that opened the panel closes it.
        var cut = RenderWith(TwoRows());

        PressRow(cut);
        PressRow(cut);

        Assert.Equal("false", Discloses(cut));
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
    }

    [Fact]
    public void Row_WhenThePointerDraggedAcrossItToSelectText_ThenThePanelStaysShut()
    {
        // The row is full of text worth copying — a reader takes a variable code out of it. A drag
        // that begins and ends inside the row lands a click on the strip too, so highlighting a code
        // would open the panel underneath the selection being made.
        var cut = RenderWith(TwoRows());

        PressRow(cut, right: 48);

        Assert.Equal("false", Discloses(cut));
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));

        // And the drag leaves nothing behind that would swallow the next ordinary press.
        PressRow(cut);

        Assert.Equal("true", Discloses(cut));
    }

    [Fact]
    public void Row_WhenADragIsFollowedByAClickWithNoPressBehindIt_ThenThatClickOpensThePanel()
    {
        // What "leaves nothing behind" has to mean. A click with no mousedown of its own — how
        // assistive tooling activates a row — reports no click count, and RowPress measures no
        // verdict against one, whether or not anything spent it. (Fhi.Metadata-l9l2n.81)
        var cut = RenderWith(TwoRows());

        PressRow(cut, right: 48);

        Assert.Equal("false", Discloses(cut));

        RowBody(cut).Click(new MouseEventArgs());

        Assert.Equal("true", Discloses(cut));
    }

    [Fact]
    public void Row_WhenTheHandWobblesWithinAFewPixels_ThenItIsStillAPressAndThePanelOpens()
    {
        // The other side of the drag guard: a pointer that moves a pixel or two between press and
        // release is a click, not a selection, and a row that ignored it would be back to the control
        // that does nothing when pressed.
        var cut = RenderWith(TwoRows());

        PressRow(cut, right: 2, down: 1);

        Assert.Equal("true", Discloses(cut));
    }

    [Theory]
    [InlineData(4, 0, true)]
    [InlineData(5, 0, false)]
    [InlineData(0, 4, true)]
    [InlineData(0, 5, false)]
    public void Row_WhenThePointerTravels_ThenTheSlackIsADistanceInEitherDirection(
        double right, double down, bool opens)
    {
        // Where the boundary the slack sets actually is, in a test rather than in the prose above the
        // constant: 4px is still a press and 5px is a selection. Down as well as across, because a
        // reader dragging from the name onto the code beside it moves in Y as much as in X.
        var cut = RenderWith(TwoRows());

        PressRow(cut, right: right, down: down);

        Assert.Equal(opens ? "true" : "false", Discloses(cut));
    }

    [Fact]
    public void Row_WhenItIsDoubleClicked_ThenThePanelIsNotToggledTwice()
    {
        // Fhi.Metadata-kbwo3's defect one element out: double-click is how a reader takes a short
        // token, and it travels no pixels at all, so a guard that only measures distance would let
        // the second click shut the panel again and buy a second detail fetch with it.
        var client = TwoRows();
        var reported = new List<Guid?>();
        var cut = RenderWith(client, b => b.Add(c => c.SelectedVariableIdChanged, id => reported.Add(id)));

        PressRow(cut);
        PressRow(cut, clicks: 2);

        Assert.Equal("true", Discloses(cut));
        Assert.Single(cut.FindAll(".munin-explorer-detail"));
        Assert.Equal(1, client.DetailCalls);

        // Nor a second SelectedVariableIdChanged: the host writes the id into its URL, and a
        // "selection cleared" from the swallowed click would take the reader off it.
        Assert.Equal([TaleId], reported);
    }

    [Fact]
    public void Row_WhenAClickExtendsASelectionWithShift_ThenThePanelStaysShut()
    {
        // The other gesture that stands still: shift-click extends the selection to the pointer, so
        // it is two stationary clicks and neither has travelled anywhere.
        var cut = RenderWith(TwoRows());

        PressRow(cut, shift: true);

        Assert.Equal("false", Discloses(cut));
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
    }

    [Fact]
    public void Row_WhenTheLastPressWasOnAnotherRow_ThenThisRowIsNotMeasuredAgainstIt()
    {
        // One coordinate for the whole list would read a click on this row against a press left on
        // that one, and a row far enough down the page would silently do nothing — the control that
        // does nothing when pressed, back again. Keyed like every other per-row state here.
        var cut = RenderWith(TwoRows());

        RowBody(cut).MouseDown(new MouseEventArgs { ClientX = 120, ClientY = 240 });
        RowBody(cut, 1).MouseUp(new MouseEventArgs { ClientX = 600, ClientY = 900 });
        RowBody(cut, 1).Click(new MouseEventArgs { ClientX = 600, ClientY = 900, Detail = 1 });

        Assert.Equal("true", Discloses(cut, 1));
    }

    [Fact]
    public void Row_WhenAClickArrivesWithNoPressBehindIt_ThenItOpensAsABarePressDoes()
    {
        // How speech control and some assistive tooling activate an element: a synthetic click, with
        // no mousedown before it and no coordinates to measure. Nothing travelled across the row, so
        // it is a press — refusing it would be the control-that-does-nothing this bead exists to fix.
        var cut = RenderWith(TwoRows());

        RowBody(cut).Click(new MouseEventArgs());

        Assert.Equal("true", Discloses(cut));
    }

    [Fact]
    public void Row_WhenAPressOnItIsReleasedOffTheList_ThenALaterBareClickStillOpensIt()
    {
        // A press is only ever measured against the click of its own gesture. This one has no
        // click at all — the pointer left the list before it came up — and what it leaves behind
        // must not be read against the tooling click below. (Fhi.Metadata-l9l2n.81)
        var cut = RenderWith(TwoRows());

        RowBody(cut).MouseDown(new MouseEventArgs { ClientX = 120, ClientY = 240 });

        RowBody(cut).Click(new MouseEventArgs());

        Assert.Equal("true", Discloses(cut));
        Assert.Single(cut.FindAll(".munin-explorer-detail"));
    }

    [Fact]
    public void Row_WhenItIsRightClicked_ThenItOpensNothingAndSwallowsNoLaterClick()
    {
        // The likeliest gesture on a row full of copyable text, and the browser sends no click after
        // it. Two things have to hold: the context menu does not open the panel, and the press it
        // did leave is not what the next click is measured against.
        var cut = RenderWith(TwoRows());

        RowBody(cut).MouseDown(new MouseEventArgs { ClientX = 120, ClientY = 240, Button = 2 });
        RowBody(cut).MouseUp(new MouseEventArgs { ClientX = 120, ClientY = 240, Button = 2 });

        Assert.Equal("false", Discloses(cut));

        RowBody(cut).Click(new MouseEventArgs());

        Assert.Equal("true", Discloses(cut));
    }

    [Fact]
    public void Row_WhenTheDragBeganOnTheNameAndEndedOnTheRow_ThenThePanelStaysShut()
    {
        // The variable's name is the likeliest text in the row to want copied, and a drag from it
        // across the Kode cell lands its click on the row rather than on the name. The row only
        // knows it was a drag because the press on the name reached it. (Fhi.Metadata-l9l2n.81)
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].MouseDown(new MouseEventArgs { ClientX = 120, ClientY = 240 });
        RowBody(cut).MouseUp(new MouseEventArgs { ClientX = 400, ClientY = 240 });
        RowBody(cut).Click(new MouseEventArgs { ClientX = 400, ClientY = 240, Detail = 1 });

        Assert.Equal("false", Discloses(cut));
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
    }

    [Fact]
    public void RowHeading_WhenADragBeginsAndEndsOnTheName_ThenThePanelStaysShutAndTheNextClickOpens()
    {
        // The gesture the strip's mouseup sees and its click never does: both ends are inside the
        // name button, so the click stops there. The name reads the same verdict the row would, and
        // no click of the row's is left to spend it. (Fhi.Metadata-l9l2n.81)
        var client = TwoRows();
        var cut = RenderWith(client);

        Toggles(cut)[0].MouseDown(new MouseEventArgs { ClientX = 120, ClientY = 240 });
        Toggles(cut)[0].MouseUp(new MouseEventArgs { ClientX = 200, ClientY = 240 });
        Toggles(cut)[0].Click(new MouseEventArgs { ClientX = 200, ClientY = 240, Detail = 1 });

        // Copying the term is not a request to read the variable, and the panel would have opened
        // underneath the words the reader had just highlighted.
        Assert.Equal("false", Discloses(cut));
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
        Assert.Equal(0, client.DetailCalls);

        // And the verdict that gesture left is not what the tooling click after it is answered by.
        RowBody(cut).Click(new MouseEventArgs());

        Assert.Equal("true", Discloses(cut));
    }

    [Fact]
    public void Row_WhenADragEndsWithNoClickAndAFreshPressFollows_ThenTheStaleVerdictIsNotReused()
    {
        // The other end of the same rule: a drag whose click never arrived — the row went out from
        // under it while a search landed — leaves its answer standing, and the press after it is
        // still in flight. Neither is what a click with no gesture behind it is measured by.
        var cut = RenderWith(TwoRows());

        RowBody(cut).MouseDown(new MouseEventArgs { ClientX = 120, ClientY = 240 });
        RowBody(cut).MouseUp(new MouseEventArgs { ClientX = 168, ClientY = 240 });

        RowBody(cut).MouseDown(new MouseEventArgs { ClientX = 120, ClientY = 240 });
        RowBody(cut).Click(new MouseEventArgs());

        Assert.Equal("true", Discloses(cut));
    }

    [Fact]
    public void Row_WhenTheGestureBeganOutsideTheList_ThenTheRowIsNotMeasuredAgainstIt()
    {
        // A selection begun in the filter panel and released in a row: the row saw no press, so there
        // is nothing to measure and it opens. In a browser that gesture's click is dispatched above
        // the row and never arrives, which is why this is the tooling click's path and not a guard.
        var cut = RenderWith(TwoRows());

        // A gesture of the row's own, run to the end first: a press is spent by its release, so the
        // one below is measured against nothing rather than against where that one went down.
        PressRow(cut, right: 48);

        RowBody(cut).MouseUp(new MouseEventArgs { ClientX = 600, ClientY = 900 });
        RowBody(cut).Click(new MouseEventArgs { ClientX = 600, ClientY = 900, Detail = 1 });

        Assert.Equal("true", Discloses(cut));
    }

    [Fact]
    public void Row_Always_ThenItIsNoTabStopOfItsOwnAndPreventsNoDefault()
    {
        // WCAG 2.1.1: the row press is a pointer shortcut over controls that are already in the tab
        // order — the name disclosure, and Lagre i liste where the reader is signed in — so it adds
        // no third stop and reaches no behaviour a keyboard cannot.
        var cut = RenderWith(TwoRows());

        var row = RowStrip(cut);

        Assert.False(row.HasAttribute("tabindex"));
        Assert.Equal("none", row.GetAttribute("role"));
        Assert.Throws<MissingEventHandlerException>(() => row.KeyDown("Enter"));

        // The mousedown only records where the press began. preventDefault on it is what would make
        // the row's text unselectable, and that is the whole reason the drag guard reads a coordinate
        // rather than suppressing the selection outright.
        Assert.False(row.HasAttribute("blazor:onmousedown:preventdefault"));

        // Everything focusable in the row is a control that was focusable before it — the name
        // disclosure, and the save button where the reader is signed in — and never the strip.
        Assert.All(
            row.QuerySelectorAll("a, button, input, select, textarea, [tabindex]"),
            control => Assert.Equal("BUTTON", control.TagName));
    }

    [Fact]
    public void RowHeading_WhenPressedOnce_ThenThePanelOpensRatherThanTogglingTwice()
    {
        // The collision the row handler invites: the name button is inside the strip, so a bare
        // handler there handles the same click and one press opens the panel and closes it again —
        // the disclosure reading as a control that does nothing, which is where this came in.
        var cut = RenderWith(TwoRows());

        Assert.True(
            StopsTheClick(Toggles(cut)[0]),
            "The name lets the click through to the row, which would close what it just opened.");

        Assert.True(
            LetsThePressThrough(Toggles(cut)[0]),
            "A press on the name never reaches the row, so a drag off it opens the panel.");

        PressRowHeading(cut);

        Assert.Equal("true", Discloses(cut));
        Assert.Single(cut.FindAll(".munin-explorer-detail"));
    }

    [Fact]
    public void Detail_WhenTheFetchFails_ThenThePanelSaysSoAndTheRowsStay()
    {
        // A panel that failed has not changed which rows are on screen, so the failure is reported
        // inside it rather than in the component's own alert region — and the panel stays open,
        // because closing it would take the button that was just pressed out of the document.
        var client = TwoRows();
        var cut = RenderWith(client);

        client.FailDetail = true;
        Toggles(cut)[0].Click();

        Assert.Contains("Kunne ikke hente detaljene nå", Panel(cut).TextContent);
        Assert.Contains("infobox", Panel(cut).QuerySelector("p")!.ClassName!);
        Assert.Equal(2, cut.FindAll("ul.munin-explorer-data-list > li").Count);
        Assert.Equal("true", Toggles(cut)[0].GetAttribute("aria-expanded"));

        // The component's own alert region is for the list, and the list is fine.
        Assert.Equal(string.Empty, cut.Find("[role='alert']").TextContent.Trim());
    }

    [Fact]
    public void Detail_WhenTheFetchIsRateLimited_ThenThePanelSaysTheReaderAskedTooOften()
    {
        // Opening one row after another is what meets the per-address limiter, so this is the
        // branch a throttled reader is likeliest to reach. "Prøv igjen om litt" in the panel would
        // be advising the next press, which is what the limiter is counting.
        var client = TwoRows();
        var cut = RenderWith(client);

        client.RateLimitDetail = true;
        Toggles(cut)[0].Click();

        Assert.Contains("for mange forespørsler", Panel(cut).TextContent);
        Assert.DoesNotContain("Kunne ikke hente detaljene", Panel(cut).TextContent);

        // Not "Fant ingen detaljer" either: a detail that was refused is not a variable the
        // catalogue does not publish.
        Assert.DoesNotContain("Fant ingen detaljer", Panel(cut).TextContent);

        // Reported where it happened. The rows and the component's own alert region are untouched.
        Assert.Equal(2, cut.FindAll("ul.munin-explorer-data-list > li").Count);
        Assert.Equal(string.Empty, cut.Find("[role='alert']").TextContent.Trim());
    }

    [Fact]
    public async Task Detail_WhenAReopenedRowsAbandonedFetchIsRateLimited_ThenItIsNotReportedInTheNewPanel()
    {
        // The generation guard, on the 429 branch's own copy of it. The generic branch's copy is
        // pinned by the test below; an inverted or forgotten comparison on this one would paint an
        // abandoned fetch's sentence over a panel the reader is still waiting on, with nothing else
        // failing.
        var client = TwoRows();
        var cut = RenderWith(client);

        client.StallDetail = true;
        Toggles(cut)[0].Click();
        Toggles(cut)[0].Click();
        Toggles(cut)[0].Click();

        Assert.Equal(2, client.Stalls);

        await cut.InvokeAsync(client.RateLimitStalled);

        Assert.Equal("true", Panel(cut).GetAttribute("aria-busy"));
        Assert.Contains("Henter detaljer", Panel(cut).TextContent);
        Assert.DoesNotContain("for mange forespørsler", Panel(cut).TextContent);

        // And the fetch that does own the panel still gets to fill it.
        await cut.InvokeAsync(() => client.AnswerStalled(Detail(TaleId)));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("false", Panel(cut).GetAttribute("aria-busy"));
            Assert.Contains("Angir pasientens grad av utfall", AboutText(cut));
        });
    }

    [Fact]
    public void Detail_WhenTheVariableIsNotPublished_ThenItSaysSoRatherThanOfferingARetry()
    {
        // The client answers null for something that is not published rather than throwing, and
        // "prøv igjen om litt" is advice that would never come good for it.
        var cut = RenderWith(new DetailClient(OnePage(Row(TaleId, "1. Tale"))));

        Toggles(cut)[0].Click();

        Assert.Contains("Fant ingen detaljer", Panel(cut).TextContent);
        Assert.DoesNotContain("Prøv igjen", Panel(cut).TextContent);
    }

    [Fact]
    public void Detail_WhenHistoricalVariablesAreShown_ThenTheDetailIsAskedForThemToo()
    {
        // The endpoint hides them by default. Without this a reader who turned "Vis historiske" on
        // would be told that a row they are looking at does not exist.
        var client = TwoRows();
        var cut = RenderWith(client, b => b.Add(c => c.Filter, new VariableFilter { IncludeHistorical = true }));

        Toggles(cut)[0].Click();

        Assert.True(client.LastIncludeHistorical);
    }

    [Fact]
    public void Detail_WhenTheReaderOpensAndClosesIt_ThenTheHostIsToldWhatIsOpen()
    {
        // The host writes this into its own URL, which is the whole of what "surfaced via
        // parameters" buys: a reader's place in the catalogue can be linked to.
        var reported = new List<Guid?>();
        var cut = RenderWith(TwoRows(), b => b.Add(c => c.SelectedVariableIdChanged, id => reported.Add(id)));

        Toggles(cut)[0].Click();
        Toggles(cut)[0].Click();

        Assert.Equal([TaleId, null], reported);
    }

    [Fact]
    public void Detail_WhenTheHostSuppliesASelection_ThenThatRowIsOpenOnTheFirstRender()
    {
        // The other half of the round trip: a shared link has to land with the panel open, not
        // merely with the row somewhere in the list.
        var client = TwoRows();

        var cut = RenderWith(client, b => b.Add(c => c.SelectedVariableId, (Guid?)SpyttId));

        Assert.Equal(SpyttId, client.LastDetailId);
        Assert.Equal("true", Toggles(cut)[1].GetAttribute("aria-expanded"));
        Assert.Contains("2. Spyttsekresjon", AboutText(cut));
    }

    [Fact]
    public void Detail_WhenTheHostSuppliesAVariableTheResultDoesNotHold_ThenItIsDroppedAndTheHostIsTold()
    {
        // The panel is drawn inside its own row, so an id the result does not contain is a
        // selection nothing can render. Fetching it would be a request for a panel with nowhere to
        // go, and leaving it set would let it spring open the moment the reader paged past that row.
        var client = TwoRows();
        Guid? reported = SpyttId;

        RenderWith(client,
                   b => b.Add(c => c.SelectedVariableId, (Guid?)Guid.NewGuid())
                         .Add(c => c.SelectedVariableIdChanged, id => reported = id));

        Assert.Equal(0, client.DetailCalls);
        Assert.Null(reported);
    }

    [Fact]
    public void Detail_WhenALinkSuppliesASearchAndFilterWithTheSelection_ThenTheRowStaysOpen()
    {
        // A shared variable link searches its code within its kilde (Fhi.Metadata-igb8z). The fixture
        // assumes the API ranks the exact code first, as Munin #6716 makes it; page one then holds it.
        var exactId = Guid.NewGuid();
        var client = CodeSearchClient(exactId);
        var reported = new List<Guid?>();

        var cut = RenderWith(client, b => b.Add(c => c.Search, "ALDER")
                                           .Add(c => c.Filter, new VariableFilter { KildeIds = [AlsId] })
                                           .Add(c => c.SelectedVariableId, (Guid?)exactId)
                                           .Add(c => c.SelectedVariableIdChanged, id => reported.Add(id)));

        Assert.Equal("ALDER", client.LastSearch);
        Assert.Equal([AlsId], client.LastFilter?.KildeIds);
        Assert.Equal(exactId, client.LastDetailId);
        Assert.Equal("true", Toggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.DoesNotContain(null, reported);
    }

    /// <summary>Page one of 26 codes containing ALDER, ranked exact code first; by name it would sort last.</summary>
    private static DetailClient CodeSearchClient(Guid exactId)
    {
        var others = Enumerable.Range(1, 25)
            .Select(i => Row(Guid.NewGuid(), $"{i:D2}. Alder") with { Code = $"ALDER_{i:D2}" });
        var ranked = others.Prepend(Row(exactId, "Ø alder") with { Code = "ALDER" }).ToArray();
        const int pageSize = 20;
        var page = new Page<VariableSummary>
        {
            Items = ranked.Take(pageSize).ToArray(),
            TotalCount = ranked.Length,
            PageNumber = 1,
            Size = pageSize,
            TotalPages = (ranked.Length + pageSize - 1) / pageSize,
        };

        return new DetailClient(page)
            .Knows(Detail(exactId, "Ø alder") with { Code = "ALDER" })
            .Knows(Kilde())
            .Knows(Datasamling());
    }

    [Fact]
    public void Detail_WhenANewSearchLeavesTheOpenRowBehind_ThenThePanelClosesAndTheHostIsTold()
    {
        // Otherwise the selection is state the reader can neither see nor get rid of, and the
        // host's URL names a variable the page is not showing.
        var client = TwoRows();
        var reported = new List<Guid?>();
        var cut = RenderWith(client, b => b.Add(c => c.SelectedVariableIdChanged, id => reported.Add(id)));

        Toggles(cut)[0].Click();
        client.Answer = OnePage(Row(Guid.NewGuid(), "3. Svelging"));
        cut.Find("button[type=submit]").Click();

        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
        Assert.Equal([TaleId, null], reported);
    }

    [Fact]
    public async Task Detail_WhenASlowAnswerArrivesAfterAnotherRowWasOpened_ThenItIsDropped()
    {
        // Two rows opened in quick succession are two requests in flight, and nothing says the
        // first answers first. Without the guard the slower one paints itself under the other
        // row's heading — a panel describing a variable the reader is not looking at, which reads
        // as correct rather than as broken.
        var client = TwoRows();
        var cut = RenderWith(client);

        client.StallDetail = true;
        Toggles(cut)[0].Click();

        client.StallDetail = false;
        Toggles(cut)[1].Click();

        await cut.InvokeAsync(() => client.AnswerStalled(Detail(TaleId)));

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".munin-explorer-detail"));
            var about = AboutText(cut);
            Assert.Contains("2. Spyttsekresjon", about);
            Assert.DoesNotContain("«1. Tale»", about);
        });
    }

    [Fact]
    public async Task Detail_WhenAReopenedRowsAbandonedFetchFails_ThenItIsNotReportedInTheNewPanel()
    {
        // Close-then-reopen is two fetches carrying one id, so a guard on the id alone would let the
        // first — already thrown away — answer for the second. Its failure would be written into a
        // panel that is still waiting and announced in the panel's own live region, then replaced
        // when the request that is actually running lands.
        var client = TwoRows();
        var cut = RenderWith(client);

        client.StallDetail = true;
        Toggles(cut)[0].Click();
        Toggles(cut)[0].Click();
        Toggles(cut)[0].Click();

        Assert.Equal(2, client.Stalls);

        await cut.InvokeAsync(client.FailStalled);

        Assert.Equal("true", Panel(cut).GetAttribute("aria-busy"));
        Assert.Contains("Henter detaljer", Panel(cut).TextContent);
        Assert.DoesNotContain("Kunne ikke hente detaljene", Panel(cut).TextContent);

        // And the fetch that does own the panel still gets to fill it.
        await cut.InvokeAsync(() => client.AnswerStalled(Detail(TaleId)));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("false", Panel(cut).GetAttribute("aria-busy"));
            Assert.Contains("Angir pasientens grad av utfall", AboutText(cut));
        });
    }

    [Fact]
    public void Detail_WhenASearchFailsWithAPanelOpen_ThenTheSelectionGoesWithTheRows()
    {
        // A failed search clears the rows, so the panel leaves the document with them. The
        // selection has to go too: left set it is state the reader can neither see nor get rid of,
        // and the host's URL would keep naming a variable the page is no longer showing.
        var client = TwoRows();
        var reported = new List<Guid?>();
        var cut = RenderWith(client, b => b.Add(c => c.SelectedVariableIdChanged, id => reported.Add(id)));

        Toggles(cut)[0].Click();
        client.Then(null);
        cut.Find("button[type=submit]").Click();

        Assert.Empty(cut.FindAll("ul.munin-explorer-data-list > li"));
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
        Assert.Equal([TaleId, null], reported);
    }

    [Fact]
    public void Detail_WhenASearchRecoversFromAFailure_ThenTheClosedPanelDoesNotSpringBackOpen()
    {
        // The other half of the same rule. With the selection dropped there is nothing left to
        // reopen from, so the rows come back closed rather than the panel re-rendering the payload
        // fetched for the search before last — a detail nothing has confirmed is still current.
        var client = TwoRows();
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        client.Then(null);
        cut.Find("button[type=submit]").Click();
        cut.Find("button[type=submit]").Click();

        Assert.Equal(2, cut.FindAll("ul.munin-explorer-data-list > li").Count);
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
        Assert.Equal("false", Toggles(cut)[0].GetAttribute("aria-expanded"));

        // Opening it again is a fetch, not a redraw of what was kept.
        Toggles(cut)[0].Click();

        Assert.Equal(2, client.DetailCalls);
    }

    [Fact]
    public void Detail_WhenAFailedRetreatRollsThePageBack_ThenTheOpenPanelComesBackWithIt()
    {
        // The empty page 2 closes the panel on the way past, and then the retreat to page 1 fails.
        // _page and _result are put back, and the panel is part of the same undo: without it the
        // reader is left standing on the row they opened, shut, with their URL no longer naming it.
        var page1 = new Page<VariableSummary>
        {
            Items = [Row(TaleId, "1. Tale")],
            TotalCount = 30,
            PageNumber = 1,
            Size = 25,
            TotalPages = 2
        };
        var client = new DetailClient(page1).Knows(Detail(TaleId));
        var reported = new List<Guid?>();
        var cut = RenderWith(client, b => b.Add(c => c.SelectedVariableIdChanged, id => reported.Add(id)));

        Toggles(cut)[0].Click();

        // Page 2 comes back empty the way a 404 does, and the retreat to page 1 throws.
        client.Then(new Page<VariableSummary>()).Then(null);
        Next(cut).Click();

        Assert.Equal("1/2", Position(cut));
        Assert.Single(cut.FindAll("ul.munin-explorer-data-list > li"));
        Assert.Equal("true", Toggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Contains("Angir pasientens grad av utfall", AboutText(cut));

        // Told null on the way through and told the id again on the way back, so the URL it ends up
        // with is the row that is on screen.
        Assert.Equal([TaleId, null, TaleId], reported);

        // Rolled back, not re-fetched: the payload put back is the one that described these rows.
        Assert.Equal(1, client.DetailCalls);

        // Three searches and no more: the first render, the page turn, and the retreat that failed.
        // A rollback that searched again would be the second failure the undo exists to avoid.
        Assert.Equal(3, client.SearchCalls);
    }

    [Fact]
    public async Task Detail_WhenAFailedRetreatRollsBackAPanelCaughtMidFetch_ThenItIsAskedForAgain()
    {
        // The other arm of the same rollback. The panel was captured with nothing in it — its own
        // detail fetch was still running when the page turn closed it — so there is no payload to
        // put back and the reopened panel has to ask again. The one place in the component that
        // starts a request from inside a rollback.
        var page1 = new Page<VariableSummary>
        {
            Items = [Row(TaleId, "1. Tale")],
            TotalCount = 30,
            PageNumber = 1,
            Size = 25,
            TotalPages = 2
        };
        var client = new DetailClient(page1).Knows(Detail(TaleId));
        var reported = new List<Guid?>();
        var cut = RenderWith(client, b => b.Add(c => c.SelectedVariableIdChanged, id => reported.Add(id)));

        client.StallDetail = true;
        Toggles(cut)[0].Click();

        // Page 2 comes back empty the way a 404 does, and the retreat to page 1 throws — with the
        // panel's first fetch still hanging, so what CapturePanel recorded is an empty panel.
        client.Then(new Page<VariableSummary>()).Then(null);
        Next(cut).Click();

        // Reopened and asking again, rather than put back blank and left that way for good.
        Assert.Equal("1/2", Position(cut));
        Assert.Equal("true", Toggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Equal("true", Panel(cut).GetAttribute("aria-busy"));
        Assert.Contains("Henter detaljer", Panel(cut).TextContent);
        Assert.Equal(2, client.DetailCalls);

        // The host has only been told the panel closed. On this arm the id waits on the re-fetch,
        // so a slow one leaves the URL naming nothing while the panel is open on screen.
        Assert.Equal([null], reported);

        // The fetch the page turn disowned now fails. Its failure belongs to a panel that is gone,
        // so the generation the rollback claimed has to keep it out of the one on screen.
        await cut.InvokeAsync(client.FailStalled);

        Assert.Equal("true", Panel(cut).GetAttribute("aria-busy"));
        Assert.DoesNotContain("Kunne ikke hente detaljene", Panel(cut).TextContent);

        // And the fetch the rollback started fills the panel it started for.
        await cut.InvokeAsync(() => client.AnswerStalled(Detail(TaleId)));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("false", Panel(cut).GetAttribute("aria-busy"));
            Assert.Contains("Angir pasientens grad av utfall", AboutText(cut));
            Assert.Equal(TaleId, reported[^1]);
        });

        Assert.Equal(2, client.DetailCalls);
    }

    [Fact]
    public async Task Detail_WhenThePanelIsClosedWhileARollbackRefetchesIt_ThenTheHostIsToldWhatIsOpen()
    {
        // The rollback's re-fetch yields with the rows back on screen and clickable, so the reader
        // can shut the panel again before it answers. What the host is told has to be what is open
        // — the captured id would leave the URL naming a variable whose panel is closed.
        var page1 = new Page<VariableSummary>
        {
            Items = [Row(TaleId, "1. Tale")],
            TotalCount = 30,
            PageNumber = 1,
            Size = 25,
            TotalPages = 2
        };
        var client = new DetailClient(page1).Knows(Detail(TaleId));
        var reported = new List<Guid?>();
        var cut = RenderWith(client, b => b.Add(c => c.SelectedVariableIdChanged, id => reported.Add(id)));

        client.StallDetail = true;
        Toggles(cut)[0].Click();

        client.Then(new Page<VariableSummary>()).Then(null);
        Next(cut).Click();

        // Reopened by the rollback and shut again by the reader while its fetch hangs.
        Toggles(cut)[0].Click();

        Assert.Empty(cut.FindAll(".munin-explorer-detail"));

        // Oldest first: the page turn's abandoned fetch, then the rollback's, which is the one
        // whose continuation reports to the host.
        await cut.InvokeAsync(client.FailStalled);
        await cut.InvokeAsync(client.FailStalled);

        cut.WaitForAssertion(() => Assert.Equal(4, reported.Count));

        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
        Assert.All(reported, Assert.Null);
    }

    /// <summary>
    /// Nineteen datasamlinger over two period bands that do not meet — the worst case measured in
    /// the catalogue on 2026-09-11, on V_MS.IDENT "PasientFnr".
    /// </summary>
    private static IReadOnlyList<DatasamlingReference> Nineteen() =>
    [
        .. Enumerable.Range(1, 19).Select(n => new DatasamlingReference
        {
            Id = new Guid($"eeeeeeee-0000-0000-0000-{n:000000000000}"),
            Name = $"MS-oppfølging {n}",
            ValidFrom = n <= 12
                ? new DateTimeOffset(2023, 1, 1, 0, 0, 0, TimeSpan.Zero)
                : new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero),
            ValidTo = n <= 12 ? new DateTimeOffset(2024, 5, 1, 0, 0, 0, TimeSpan.Zero) : null
        })
    ];

    [Fact]
    public void Detail_WhileItIsLoading_ThenThePanelSaysSoAndIsMarkedBusy()
    {
        var client = TwoRows();
        var cut = RenderWith(client);

        client.StallDetail = true;
        Toggles(cut)[0].Click();

        Assert.Equal("true", Panel(cut).GetAttribute("aria-busy"));
        Assert.Contains("Henter detaljer", Panel(cut).TextContent);

        // Never disabled, including while its own fetch runs: disabling the element that has
        // focus drops focus to <body>, which is the rule the Søk button and the pager follow.
        Assert.False(Toggles(cut)[0].HasAttribute("disabled"));
    }

    [Fact]
    public void Detail_WhenThePanelShowsTheDescription_ThenTheCardDoesNotRepeatIt()
    {
        // The two come from different payloads but say the same thing, and printing both would
        // put one paragraph on screen twice inside one card.
        var client = new DetailClient(OnePage(Row(TaleId, "1. Tale", "Hvordan er talen?")))
            .Knows(Detail(TaleId) with { Description = "Hvordan er talen?" });
        var cut = RenderWith(client);
        // The description is not in the row any more — see the panel.

        Toggles(cut)[0].Click();
        // The description is not in the row any more — see the panel.
        Assert.Equal("Hvordan er talen?", ShowAbout(cut).Children[0].TextContent);
    }

    [Fact]
    public void Detail_WhenTheDescriptionCarriesMarkdown_ThenThePanelRendersItAsElements()
    {
        // V_LMR.VARE_ADMINISTRASJONSVEI_BESKRIVELSE's shape on the test API, 2026-09-15.
        var client = new DetailClient(OnePage(Row(TaleId, "1. Tale")))
            .Knows(Detail(TaleId) with
            {
                Code = "V_LMR.VARE_ADMINISTRASJONSVEI_BESKRIVELSE",
                Description = "Administrasjonsveier. <br><br> Tilgjengelig på [FinnKode](https://finnkode.helsedirektoratet.no/adm/collections).",
            });
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();

        var description = ShowAbout(cut).Children[0];
        var anchor = Assert.Single(description.QuerySelectorAll("span[lang=no] a"));
        Assert.Equal("https://finnkode.helsedirektoratet.no/adm/collections", anchor.GetAttribute("href"));
        Assert.Equal(2, description.QuerySelectorAll("br").Length);
        Assert.Equal("V_LMR.VARE_ADMINISTRASJONSVEI_BESKRIVELSE", Values(cut)[0].TextContent);
    }

    [Fact]
    public void Detail_WhenTheCodeLooksLikeMarkdown_ThenThePanelLeavesItAsText()
    {
        // Markup renders only in the fields that carry it (Robin, 2026-09-02, Fhi.Metadata-5bcr7).
        var client = new DetailClient(OnePage(Row(TaleId, "1. Tale")))
            .Knows(Detail(TaleId) with { Code = "V_X.[KODE](https://example.org)" });
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        ShowAbout(cut);

        Assert.Empty(Values(cut)[0].QuerySelectorAll("a"));
        Assert.Equal("V_X.[KODE](https://example.org)", Values(cut)[0].TextContent);
    }

    [Fact]
    public void Detail_Always_ThenTheToggleIsWiredToThePanelAndNamedAfterItsRow()
    {
        // Twenty-five buttons all called "Vis detaljer" say nothing about which row they open when
        // a screen reader lists them out of context, so the chevron's label carries the row's
        // name, as Kelda's does. The panel is labelled by its own heading, not by that sentence.
        var cut = RenderWith(TwoRows());
        var heading = cut.FindAll("ul.munin-explorer-data-list button.munin-explorer-dataitem-main__name")[0];

        // Closed: nothing to control yet, and aria-controls pointing at an element that is not in
        // the document is a dangling reference.
        Assert.False(Toggles(cut)[0].HasAttribute("aria-controls"));
        Assert.False(Toggles(cut)[0].HasAttribute("aria-labelledby"));
        Assert.Equal($"Vis detaljer for {heading.TextContent.Trim()}", AccessibleName.Of(Toggles(cut)[0]));

        Toggles(cut)[0].Click();

        Assert.Equal(Panel(cut).Id, Toggles(cut)[0].GetAttribute("aria-controls"));
        Assert.Equal("region", Panel(cut).GetAttribute("role"));
        Assert.Equal(Panel(cut).QuerySelector("h3.munin-explorer-meta__heading")!.Id,
                     Panel(cut).GetAttribute("aria-labelledby"));
        Assert.Equal(heading.TextContent.Trim(), AccessibleName.Of(Panel(cut)));
    }

    [Fact]
    public void Detail_WhenTwoInstancesShareAPage_ThenTheirPanelIdsDoNotCollide()
    {
        // Two explorers on one page can list the same variable, and a duplicated id is a WCAG
        // 4.1.1 failure as well as pointing both panels' wiring at whichever came first.
        Services.AddSingleton<IMuninExplorerClient>(TwoRows());

        var a = Render<VariableSearch>();
        var b = Render<VariableSearch>();

        Toggles(a)[0].Click();
        Toggles(b)[0].Click();

        Assert.NotEqual(Panel(a).Id, Panel(b).Id);
        Assert.NotEqual(Panel(a).GetAttribute("aria-labelledby"), Panel(b).GetAttribute("aria-labelledby"));
    }

    [Fact]
    public void Detail_WhenTheLanguageIsEn_ThenThePanelIsEnglishAndTheCatalogueStaysNorwegian()
    {
        // The UI turns English; Munin's metadata does not. The labels are ours and follow Language;
        // the code beside them is the catalogue's and stays marked Norwegian.
        var cut = RenderWith(TwoRows(), b => b.Add(c => c.Language, "en"));

        // The chevron's words follow Language; the name inside them is the catalogue's, and stays
        // Norwegian whatever the UI is.
        Assert.Equal("Show details for 1. Tale", AccessibleName.Of(Toggles(cut)[0]));

        Toggles(cut)[0].Click();
        TabButton(cut, "Details").Click();

        Assert.Equal(["Code", "Data type", "Data collections"], Panel(cut).QuerySelectorAll("dl dt").Select(t => t.TextContent));
        Assert.Equal("no", Values(cut)[0].QuerySelector("span")!.GetAttribute("lang"));
        var datasamlinger = Panel(cut).QuerySelectorAll("dd ul li");
        Assert.NotEmpty(datasamlinger);
        Assert.All(datasamlinger, li => Assert.Equal("no", li.GetAttribute("lang")));
        Assert.Equal("Hide details for 1. Tale", AccessibleName.Of(Toggles(cut)[0]));
    }

    [Fact]
    public void Render_WhenAPanelIsOpen_ThenItIsBuiltFromShapesRatherThanFromNewClassNames()
    {
        // The rule this guards has changed, and it is worth being precise about what it is now.
        // The component used to wear helsedata's variable-page vocabulary, so several names in
        // this prefix were THEIRS rather than ours - what are now munin-explorer-container
        // (10 rules), munin-explorer-results (6), and the column picker's header trio plus its
        // dropdown all sat in their variables.css, loaded on every page of their site. After the
        // rename they are ours, and their rules live in Stiler under components/munin-explorer/.
        //
        // That collapses the old two-way split, but not the thing it protected. What must never
        // grow is the list of names we INVENT and never style - the handles below, which carry
        // no rule anywhere by design and exist only so a host can find the component in the DOM.
        // A name in this prefix that is neither styled in Stiler nor one of those handles is a
        // name that renders as a raw browser default.
        //
        // Rendered with a hierarchy chosen as well as a panel open, so the trail over the results
        // is on screen: this list is the central registry, and names that only appear under a
        // filter would otherwise be invisible to it and pinned only by their own feature's tests.
        var cut = RenderWith(TwoRows(), b => b.Add(c => c.Filter, new VariableFilter { KildeIds = [Tromso] }));

        Toggles(cut)[0].Click();

        var invented = cut.FindAll("[class]")
            .SelectMany(e => e.ClassName!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(HostClassNames.IsOwnStructureName)
            .Distinct()
            .ToList();

        Assert.Equal(
        [
            "munin-explorer",            // ours, a handle
            // No munin-explorer-search__clear here: this render leaves the box empty, and the
            // clear control is drawn only when there is something to clear. Render_Always is where
            // that name is pinned, because that one searches. (Fhi.Metadata-ag4n7)
            "munin-explorer-filters__toggle",
            "munin-explorer-filters__collapse", // the wide screen's fold (Fhi.Metadata-amp8c)
            "munin-explorer-filters",    // ours, a handle
            "munin-explorer-filters__facets",
            // The toolbar row: a container of its own, because in inline flow the last button's
            // trailing margin counted against the line and the row broke apart under a scrollbar.
            "munin-explorer-filters__toolbar",
            // Nivålinjer and Ikoner, the toolbar's two switches, drawn from one shape and so one
            // name here. Each wears it ALONE — the toolbar rule above selects hd-button-square,
            // and the house classes squeeze a switch to one character wide. (Fhi.Metadata-l9l2n.87)
            "munin-explorer-switch",
            "munin-explorer-switch__track",
            "munin-explorer-switch__thumb",
            // The Ikonforklaring legend under the facets. Its glyph wears the facet value's own
            // name, which no value row in this render draws, so the legend is what brings it into
            // this list — and it wears that name alone, having no slot. (Fhi.Metadata-zllxt)
            "munin-explorer-filters__legend",
            "munin-explorer-filters__legend-item",
            "munin-explorer-filters__icon",
            // The chip row. This client answers the facet endpoint with nothing in it, so the
            // chosen kilde is named by no facet — and it still gets a chip, because the trail no
            // longer removes anything and every chosen value needs one. (Fhi.Metadata-oj286)
            "munin-explorer-filters__active",
            "munin-explorer-filters__chip",
            "munin-explorer-filters__chip-remove",
            "munin-explorer-breadcrumb", // ours — the trail over the results; its steps filter
                                            // rather than navigate, so .breadcrumbs does not apply
            "munin-explorer-crumb",      // ours — one step of the hierarchy trail
            // The row the count shares with the column picker, above the results container and
            // outside it — the name the kildeutforsker already emits. (Fhi.Metadata-l9l2n.68)
            "munin-explorer-results__toolbar",
            "munin-explorer-header",     // ours now; their own variable page hangs the
            "munin-explorer-header__actions",        // column picker in, and the ghost button
            "munin-explorer-list-menu",              // «Last ned utvalg», ahead of the picker in its row
            "munin-explorer-list-menu__panel",
            "munin-explorer-list-menu__panel--rows",
            "munin-explorer-list-menu__check",
            "munin-explorer-list-menu__item",
            "munin-explorer-list-menu__hint",
            "munin-explorer-list-menu__close",       // «Lukk», on a phone's bottom sheet only (Fhi.Metadata-mhqx0.8)
            "munin-explorer-header__actions-button",
            "munin-explorer-container",  // ours, Stiler components/munin-explorer/
            "munin-explorer-results",    // ours, Stiler components/munin-explorer/
            "munin-explorer-detail",     // ours, a handle
            // The Data tab, which opens first (Fhi.Metadata-l9l2n.101): each kodeverk link's
            // heading, «kind: reference», and the list under it.
            "munin-explorer-group",      // ours — helsedata's panel is flat, so it has no
                                            // group heading to borrow a name from
            "munin-explorer-kodeverk",
            "munin-explorer-kodeverk__item",
            "munin-explorer-kodeverk__name",
        ], invented);

        // The definition list lives in Detaljer.
        var panel = ShowAbout(cut);

        // The definition list stays a definition list — it is labels and the values they name, and
        // helsedata's grid is class-based (`.variable-meta__grid { display: grid }`, with only a
        // `p { margin: 0 }` rule touching an element name), so their layout applies to dt/dd just
        // as it applies to their own spans. Semantics kept, styling borrowed.
        // Both of helsedata's grid variants are in use: -1 for a group with one field, -2 for the
        // ones with several. Runa's panel does the same.
        Assert.All(panel.QuerySelectorAll("dl"),
                   e => Assert.Contains("munin-explorer-meta__grid", e.ClassName!));
        // The multi-field group wears the plain grid, which is helsedata's two-lane one; a group
        // with a single field wears -1, their single-column variant. Both are theirs.
        Assert.All(panel.QuerySelectorAll("dl"),
                   e => Assert.Matches(@"^munin-explorer-meta__grid( munin-explorer-meta__grid-1)?$", e.ClassName!));
        Assert.All(panel.QuerySelectorAll("ol, ul"), e => Assert.False(e.HasAttribute("class")));
        Assert.All(panel.QuerySelectorAll("dl dt"),
                   e => Assert.Equal("headline headline-xxs margin--none", e.ClassName));
        Assert.Equal("munin-explorer-dataitem-main__name", Toggles(cut)[0].ClassName);
    }

    // ---------------------------------------------------------------------------------
    // The kilde and datasamling panel. The acceptance criterion is that both render from
    // the Explorer API, reached from a variable result row — so the tests that must hold
    // are the two payloads arriving from their own endpoints into the panel a row opened.
    // The rest follow from the panel hanging inside the variable's: it is one at a time,
    // it cannot outlive the variable it belongs to, and a failure at this depth leaves
    // both the variable above it and the rows around it alone.
    // ---------------------------------------------------------------------------------

    private static readonly Guid BiodataId = new("eeeeeeee-0000-0000-0000-000000000003");
    private static readonly Guid ProverId = new("eeeeeeee-0000-0000-0000-000000000004");
    private static readonly Guid Runde2Id = new("eeeeeeee-0000-0000-0000-000000000005");
    private static readonly Guid Runde2SkjemaId = new("eeeeeeee-0000-0000-0000-000000000006");

    /// <summary>
    /// A kilde payload shaped like the captured one, with a delkilde tree two levels deep.
    /// </summary>
    /// <remarks>
    /// The nesting is the point of the fixture rather than decoration: the panel reports how many
    /// datasamlinger the kilde holds, and a count that stopped at the top of the tree would report
    /// a fraction of a study series. There are three here — one on the kilde, one on the delkilde,
    /// one on the delkilde's own child.
    /// </remarks>
    private static KildeDetail Kilde() => new()
    {
        Id = AlsId,
        Code = "K_ALS",
        PreferredTerm = "Als registeret",
        ShortName = "ALS",
        Description = "Norsk register for ALS og andre motonevronsykdommer.",
        Kildetype = "nasjonaltMedisinskKvalitetsregister",
        LegalBasis = "Forskrift om medisinske kvalitetsregistre § 2-3.",
        DataController = "St. Olavs hospital HF",
        DataProcessor = "St. Olavs hospital HF",
        PersonIdentificationLevel = "indirectlyIdentifiable",
        ValidFrom = new DateTimeOffset(2023, 1, 1, 0, 0, 0, TimeSpan.Zero),
        // Set on purpose: the panel drops this row when the payload carries no timestamp, and
        // without it the two label lists below asserted a row that only existed because an absent
        // date formatted as the year 1. (Fhi.Metadata-6r6rf)
        LastUpdated = new DateTimeOffset(2026, 3, 4, 9, 30, 0, TimeSpan.Zero),
        DataFrom = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
        DataTo = new DateTimeOffset(2025, 6, 1, 0, 0, 0, TimeSpan.Zero),
        TotalVariables = 312,
        Datasamlinger = [new() { Id = InklusjonId, Name = "Inklusjon" }],
        Delkilder =
        [
            new()
            {
                Id = BiodataId,
                Code = "K_ALS.BIODATA",
                Name = "Biodata",
                Datasamlinger = [new() { Id = ProverId, Name = "Prøver" }],
                Children =
                [
                    new()
                    {
                        Id = Runde2Id,
                        Code = "K_ALS.BIODATA.R2",
                        Name = "Runde 2",
                        Datasamlinger = [new() { Id = Runde2SkjemaId, Name = "Runde 2, skjema" }]
                    }
                ]
            }
        ]
    };

    /// <summary>
    /// A datasamling payload shaped like the captured one.
    /// </summary>
    /// <remarks>
    /// Every own value is left null and only the <c>Effective…</c> ones are filled, which is what
    /// the real payload for this datasamling looks like: Munin curates dataansvarlig on the kilde
    /// and the datasamling inherits it. A panel drawing the own values would report "Ikke oppgitt"
    /// for all of them, which is why this fixture is shaped this way rather than fully populated.
    /// </remarks>
    private static DatasamlingDetail Datasamling() => new()
    {
        Id = InklusjonId,
        Code = "K_ALS.INKLUSJON",
        PreferredTerm = "Inklusjon",
        Description = "Skjemaet inneholder opplysninger om utredning og oppstart av behandling.",
        ParentKildeId = AlsId,
        ParentKildeName = "Als registeret",
        InclusionAndExclusionCriteria = "Alle pasienter som er 18 år eller eldre.",
        EffectiveDataController = "St. Olavs hospital HF",
        EffectiveDataProcessor = "St. Olavs hospital HF",
        EffectivePersonIdentificationLevel = "indirectlyIdentifiable",
        EffectiveLegalBasis = "Forskrift om medisinske kvalitetsregistre § 2-3.",
        EffectiveValidFrom = new DateTimeOffset(2010, 1, 1, 0, 0, 0, TimeSpan.Zero),
        EffectiveKildetype = "nasjonaltMedisinskKvalitetsregister",
        LastUpdated = new DateTimeOffset(2026, 3, 4, 9, 30, 0, TimeSpan.Zero),
        // Every datasamling in the test catalogue carries a statistikktype. It names the statistics
        // heading and fills a row of its own: the heading finds the section, the row states the fact.
        StatisticsType = "yearly",
        Frequency = "Fortløpende",
        // Observed as an empty string in the captured payload rather than as null, which is a
        // different thing for the markup to get right than a missing field.
        CountingUnit = "",
        VariableCount = 99
    };

    /// <summary>Leaves whichever drill-in is on screen and returns to the list.</summary>
    /// <remarks>
    /// The kilde and the whole variable render the same region class and each opens with its own
    /// way out first, so this presses "Tilbake til variabler" in both — two different handlers, one
    /// affordance, which is what the pair is meant to look like to a reader.
    /// </remarks>
    private static void Back(IRenderedComponent<VariableSearch> cut) =>
        cut.Find(".munin-explorer-drilldown button").Click();

    /// <summary>The buttons that open an owner — the kilde and the datasamling.</summary>
    /// <remarks>
    /// <c>button[id]</c>, not every button in the panel: the whole-variable button sits beside these
    /// and is not one of them. Selecting all of them made this helper mean "every button in the
    /// panel" the moment a third arrived, which is not what its name says or what its callers want.
    /// </remarks>
    private static IReadOnlyList<AngleSharp.Dom.IElement> SourceToggles(IRenderedComponent<VariableSearch> cut) =>
        [.. cut.FindAll(".munin-explorer-detail > button[id]")];

    /// <summary>
    /// The kilde or datasamling view. It is no longer a panel inside the open row — it takes over
    /// the component's area, so the list is not on screen while it is.
    /// </summary>
    private static AngleSharp.Dom.IElement SourcePanel(IRenderedComponent<VariableSearch> cut) =>
        cut.Find(".munin-explorer-drilldown");

    // The fact lists alone, not every dl in the drill-in: the chassis's hero row is a dl too, and
    // it repeats six of these fields above the body — so an unscoped selector reads the summary
    // back and reports the sections as having moved. (Fhi.Metadata-35w0p.26)
    private static IReadOnlyList<string> SourceLabels(IRenderedComponent<VariableSearch> cut) =>
        [.. SourcePanel(cut).QuerySelectorAll("dl.munin-explorer-page__fields dt").Select(t => t.TextContent)];

    private static IReadOnlyList<string> SourceValues(IRenderedComponent<VariableSearch> cut) =>
        [.. SourcePanel(cut).QuerySelectorAll("dl.munin-explorer-page__fields dd").Select(d => d.TextContent)];

    /// <summary>Open the first row's detail panel and then one of its two owners.</summary>
    private IRenderedComponent<VariableSearch> OpenOwner(DetailClient client, int index)
    {
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        SourceToggles(cut)[index].Click();

        return cut;
    }

    [Fact]
    public void Source_WhenTheKildeIsOpened_ThenItsRecordIsShownFromTheApi()
    {
        // Half the acceptance criterion. The kilde arrives from GetKildeAsync — its own endpoint,
        // not a field of the variable — into the panel the row already opened, with no navigation:
        // the component holds no NavigationManager and nothing in a card is a link.
        var client = TwoRows();
        var cut = RenderWith(client);
        var navigation = Services.GetRequiredService<NavigationManager>();
        var before = navigation.Uri;

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();

        Assert.Equal(1, client.KildeCalls);
        Assert.Equal(AlsId, client.LastSourceId);
        Assert.Equal(before, navigation.Uri);

        // The source information, in Runa's order. Beskrivelse is not in it any more: it moved up
        // to the ingress under the name, where a description belongs and where Runa puts it. The two
        // counts left too — the variable count is under Statistikk, and the datasamling count is
        // the table rather than a number.
        Assert.Equal(
            ["Type datakilde", "Lovverk", "Dataansvarlig", "Databehandler",
             "Grad av personidentifikasjon", "Gyldighet", "Sist oppdatert i katalogen",
             "Totalt antall variabler", "Dataperiode"],
            SourceLabels(cut));

        var values = SourceValues(cut);

        Assert.Equal("Nasjonalt medisinsk kvalitetsregister", values[0]);
        Assert.Equal("St. Olavs hospital HF", values[2]);
        Assert.Equal("Indirekte identifiserbar", values[4]);
        Assert.Equal("312", values[7]);

        // The description reads as prose above the metadata, not as a row in a record.
        Assert.Equal(
            "Norsk register for ALS og andre motonevronsykdommer.",
            SourcePanel(cut).QuerySelector(".munin-explorer-kilde__description")!.TextContent.Trim());
    }

    [Theory]
    [InlineData(null, "01.01.2023")]
    [InlineData("en", "2023-01-01")]
    public void Source_WhenADateIsShown_ThenItIsWrittenTheWayTheReadersLanguageWritesDates(
        string? language,
        string expected)
    {
        // The dot after the day is not punctuation, it is what makes the number an ordinal in
        // Norwegian. English does not use it, so handing an English reader the Norwegian skeleton
        // with English month names — "1. January 2023" — is neither language.
        var cut = RenderWith(TwoRows(), b => b.Add(c => c.Language, language));

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();

        Assert.Contains(expected, SourceValues(cut)[5]);
    }

    [Fact]
    public void Source_WhenDatasamlingerShareARank_ThenTheyFallBackToOrdinalName()
    {
        // Ties break as the filter tree's do, by ordinal name, so the source panel and the tree
        // cannot disagree about the same kilde whoever is reading (Fhi.Metadata-fuzw0). That is not
        // the Norwegian alphabet: ordinal puts Å before Æ and Ø.
        var client = TwoRows().Knows(Kilde() with
        {
            Datasamlinger =
            [
                Datasamling("Ålesund") with { DisplayOrder = 1 },
                Datasamling("Oslo") with { DisplayOrder = 1 },
                Datasamling("Bergen") with { DisplayOrder = 1 }
            ],
            Delkilder = [],
        });

        var cut = RenderWith(client, b => b.Add(c => c.Language, "en"));

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();

        var names = SourcePanel(cut).QuerySelectorAll("table tbody th").Select(e => e.TextContent);

        Assert.Equal(["Bergen", "Oslo", "Ålesund"], names);
    }

    [Fact]
    public void Source_WhenNoDatasamlingHasARank_ThenThePayloadOrderIsKept()
    {
        // An API predating displayOrder is not re-sorted by name: the order it sent is the only
        // curation there is, and SiblingOrder.Merge keeps it.
        var client = TwoRows().Knows(Kilde() with
        {
            Datasamlinger = [Datasamling("Ålesund"), Datasamling("Oslo"), Datasamling("Bergen")],
            Delkilder = [],
        });

        var cut = RenderWith(client, b => b.Add(c => c.Language, "en"));

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();

        var names = SourcePanel(cut).QuerySelectorAll("table tbody th").Select(e => e.TextContent);

        Assert.Equal(["Ålesund", "Oslo", "Bergen"], names);
    }

    private static KildeDatasamling Datasamling(string name) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Description = name,
        VariableCount = 1,
    };

    [Fact]
    public void Source_WhenTheKildeHasADelkildeTree_ThenTheDatasamlingerAreCountedThroughIt()
    {
        // A study series keeps its datasamlinger one per wave, under nested delkilder. Counting
        // only the kilde's own would report 1 where the reader can reach 3, which reads as a small
        // register rather than as a miscount.
        var cut = OpenOwner(TwoRows(), 0);

        // Once the table replaced the flat count, this got stricter rather than weaker: all three
        // have to be reachable as rows, not merely add up to a number.
        Assert.Equal(3, SourcePanel(cut).QuerySelectorAll("table tbody tr").Length);
    }

    [Fact]
    public void Source_WhenTheDatasamlingIsOpened_ThenItsEffectiveValuesAreShownFromTheApi()
    {
        // The other half of the acceptance criterion, and the inheritance rule with it: this
        // datasamling sets none of dataansvarlig, databehandler, lovverk or identification level
        // itself. Drawing its own values would report "Ingen" four times for a datasamling whose
        // controller is perfectly well known one level up.
        var client = TwoRows();

        var cut = OpenOwner(client, 1);

        Assert.Equal(1, client.DatasamlingCalls);
        Assert.Equal(InklusjonId, client.LastSourceId);

        // The source information, in the order the kilde view puts the same fields in. Beskrivelse
        // and the criteria are not in it: both are prose and both moved into the main column, where a
        // description and a page of inclusion criteria can be read (Fhi.Metadata-jgfum).
        Assert.Equal(
            ["Kilde", "Type datakilde", "Lovverk", "Dataansvarlig", "Databehandler",
             "Grad av personidentifikasjon", "Gyldighet", "Sist oppdatert i katalogen", "Opprettet i katalogen",
             "Statistikktype", "Frekvens", "Telleenhet", "Antall variabler"],
            SourceLabels(cut));

        var values = SourceValues(cut);

        Assert.Equal("Als registeret", values[0]);
        Assert.Equal("St. Olavs hospital HF", values[3]);
        Assert.Equal("Indirekte identifiserbar", values[5]);
        Assert.Equal("01.01.2010 – Pågående", values[6]);
        Assert.Equal("Årsbasert", values[9]);
        Assert.Equal("Fortløpende", values[10]);
        Assert.Equal("99", values[12]);

        var panel = SourcePanel(cut);

        // Telleenhet arrives as an empty string, which reads "Ingen" like any other absence rather
        // than "Ikke oppgitt" or a blank — the rule the fact boxes follow. (Fhi.Metadata-35w0p.24)
        Assert.Equal("Ingen", values[11]);

        Assert.Equal(
            "Skjemaet inneholder opplysninger om utredning og oppstart av behandling.",
            panel.QuerySelector(".munin-explorer-datasamling__description")!.TextContent.Trim());

        Assert.Equal(
            "Alle pasienter som er 18 år eller eldre.",
            panel.QuerySelector(".munin-explorer-datasamling__criteria")!.TextContent.Trim());
    }

    [Fact]
    public void Source_WhenTheOtherOwnerIsOpened_ThenItReplacesTheFirstRatherThanStacking()
    {
        // One owner at a time, the rule the variable panels themselves follow. Two open at once
        // inside one result card is a card nobody can find their way back out of.
        var cut = OpenOwner(TwoRows(), 0);

        // Both owners cannot be open at once because only one view is on screen at a time; the
        // reader returns to the row and opens the other from there.
        Back(cut);
        SourceToggles(cut)[1].Click();

        Assert.Single(cut.FindAll(".munin-explorer-drilldown"));
        Assert.Equal("Inklusjon", SourcePanel(cut).QuerySelector(".headline-s")!.TextContent);

        // The datasamling view shows the datasamling, not a count that belongs to the kilde.
        Assert.DoesNotContain("Antall datasamlinger", SourcePanel(cut).TextContent);

        Back(cut);

        // Only one owner is ever marked open, because only one view is ever on screen.
        Assert.Equal("false", SourceToggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Equal("false", SourceToggles(cut)[1].GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Source_WhenBackIsPressed_ThenTheListReturnsAndNothingIsRefetched()
    {
        // The toggle is how the panel is closed, which is why it is never disabled while its own
        // fetch runs — the same rule the disclosure above it follows.
        var client = TwoRows();
        var cut = OpenOwner(client, 0);

        // The kilde takes over the component's area, so the way out is the back control rather
        // than pressing a toggle that is no longer on screen.
        Back(cut);

        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));

        // The list comes back as it was — the row is still open, because nothing was torn down.
        Assert.Equal(2, cut.FindAll("ul.munin-explorer-data-list > li").Count);
        Assert.Equal("true", Toggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Equal("false", SourceToggles(cut)[0].GetAttribute("aria-expanded"));

        // Closing asks the API for nothing: it is the panel that is being dropped, not the answer.
        Assert.Equal(1, client.KildeCalls);
    }

    /// <summary>
    /// A pointer press on a control that opens an owner. <paramref name="clicks"/> is the browser's
    /// click count, so 2 is the second click of a double-click gesture and 0 is how a browser
    /// reports Enter or Space on a button, and <paramref name="shift"/> is the modifier held to
    /// extend a selection to where the pointer is.
    /// </summary>
    /// <remarks>
    /// One press per call, rather than the pair "Vis koder" is sent: opening an owner replaces the
    /// list with the owner's view, so the control the gesture began on is gone from this renderer
    /// while the browser still has it and still lands the second click there.
    /// </remarks>
    private static void PressOwnerControl(
        AngleSharp.Dom.IElement control, long clicks = 1, bool shift = false) =>
        control.Click(new MouseEventArgs { Detail = clicks, ShiftKey = shift });

    [Fact]
    public void SourceToggle_WhenTheSecondClickOfADoubleClickReachesIt_ThenNoOwnerIsOpened()
    {
        // The guard the chevron, the row name and "Vis koder" carry, on a disclosure that was still
        // built from a parameterless lambda: unguarded, the second click of a double-click reached
        // ToggleSourceAsync and shut the owner the first click had just opened. (Fhi.Metadata-j1j3i)
        var client = TwoRows();
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        PressOwnerControl(SourceToggles(cut)[0], clicks: 2);

        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));
        Assert.Equal("false", SourceToggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Equal(0, client.KildeCalls);
    }

    [Fact]
    public void SourceToggle_WhenAClickExtendsASelectionWithShift_ThenNoOwnerIsOpened()
    {
        // RowPress's other standing gesture, which a control that stops the click can tell as
        // plainly as the row can: a reader extending a selection across the panel's text must not
        // have the list swapped out from under the words they are taking. (Fhi.Metadata-j1j3i)
        var client = TwoRows();
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        PressOwnerControl(SourceToggles(cut)[0], shift: true);

        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));
        Assert.Equal("false", SourceToggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Equal(0, client.KildeCalls);
    }

    [Fact]
    public void SourceToggle_WhenEachPressIsItsOwnGesture_ThenTheOwnerOpensEveryTime()
    {
        // The guard is per gesture, not per control: a reader leaves the view by its own way back,
        // so the next press of this button is a fresh gesture and has to open the kilde again. The
        // second one reports no click count at all, which is how a browser sends Enter and Space.
        var client = TwoRows();
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();
        PressOwnerControl(SourceToggles(cut)[0]);

        Assert.Single(cut.FindAll(".munin-explorer-drilldown"));

        Back(cut);
        PressOwnerControl(SourceToggles(cut)[0], clicks: 0);

        Assert.Single(cut.FindAll(".munin-explorer-drilldown"));
        Assert.Equal(2, client.KildeCalls);
    }

    /// <summary>The panel's "Vis hele variabelen" button.</summary>
    /// <remarks>
    /// Found by its words rather than by index: it is drawn after the owner toggles in the same
    /// block, so a rename fails this helper rather than quietly moving the press onto one of them.
    /// </remarks>
    private static AngleSharp.Dom.IElement WholeVariableToggle(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll(".munin-explorer-detail > button")
           .Single(b => b.TextContent.Contains("hele variabelen", StringComparison.Ordinal));

    [Fact]
    public void WholeVariable_WhenTheButtonIsDrawn_ThenItPromisesNoDisclosureInPlace()
    {
        // The view replaces the list, so there is nothing on the same screen to expand: an
        // aria-expanded that can never turn true and an aria-controls naming an element that is
        // only in the document once this button is not. The trail's kilde step carries neither.
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();

        Assert.False(WholeVariableToggle(cut).HasAttribute("aria-expanded"));
        Assert.False(WholeVariableToggle(cut).HasAttribute("aria-controls"));
    }

    [Fact]
    public void WholeVariable_WhenTheSecondClickOfADoubleClickReachesIt_ThenTheViewIsNotOpened()
    {
        // The third button in the block the two owner toggles are in, over a toggle of the same
        // shape: unguarded, the second click reached ToggleWholeVariableAsync and shut the view
        // the first click had just opened. (Fhi.Metadata-j1j3i)
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();
        PressOwnerControl(WholeVariableToggle(cut), clicks: 2);

        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));
    }

    [Fact]
    public void WholeVariable_WhenAClickExtendsASelectionWithShift_ThenTheViewIsNotOpened()
    {
        // The same standing gesture the owner toggles beside it refuse, on the button that swaps
        // the furthest: it replaces the list with a view of its own. (Fhi.Metadata-j1j3i)
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();
        PressOwnerControl(WholeVariableToggle(cut), shift: true);

        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));
    }

    [Fact]
    public void WholeVariable_WhenEachPressIsItsOwnGesture_ThenTheViewOpensEveryTime()
    {
        // Both counts a real activation arrives with: one for an ordinary click, none for Enter or
        // Space on the button. Nothing is fetched either time, so the view opening is the whole
        // observation there is to make.
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();
        PressOwnerControl(WholeVariableToggle(cut));

        Assert.Single(cut.FindAll(".munin-explorer-drilldown"));

        Back(cut);
        PressOwnerControl(WholeVariableToggle(cut), clicks: 0);

        Assert.Single(cut.FindAll(".munin-explorer-drilldown"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WholeVariable_WhenOpened_ThenTheContentsNavListsTheKodeverkSectionExactlyWhenItIsDrawn(bool kodeverk)
    {
        // The kodeverk section reached the view as bare markup with no id, so the nav on the page
        // that draws it could not offer it (Fhi.Metadata-fkiz9).
        var detail = kodeverk ? WithKodeverk(TaleId) : Detail(TaleId) with { KodeverkLinks = [] };
        var cut = RenderWith(new DetailClient(OnePage(Row(TaleId, "1. Tale"))).Knows(detail));

        Toggles(cut)[0].Click();
        PressOwnerControl(WholeVariableToggle(cut));

        var view = cut.Find(".munin-explorer-drilldown");
        // The fragment alone. In front of it every href carries this page's own path and query,
        // which stops a bare "#id" resolving against a host's <base href>; that prefix says
        // nothing about which block an entry names and is pinned in DetailTocTest.
        var targets = view.QuerySelectorAll(".munin-explorer-page__toc a")
                          .Select(link => link.GetAttribute("href")!)
                          .Select(href => href[href.IndexOf('#', StringComparison.Ordinal)..])
                          .ToList();

        Assert.Equal(view.QuerySelectorAll("section[data-nav-section]").Select(section => "#" + section.Id), targets);
        Assert.Equal(kodeverk, targets.Contains("#" + DetailSectionIds.CodeLists));

        if (kodeverk)
        {
            Assert.Equal("Kodeverk", view.QuerySelector($"#{DetailSectionIds.CodeLists}")!.FirstElementChild!.TextContent);
            Assert.Equal(4, view.QuerySelectorAll($"#{DetailSectionIds.CodeLists} li.munin-explorer-kodeverk__item").Length);
        }
    }

    [Fact]
    public void WholeVariableBack_WhenTheSecondClickOfADoubleClickReachesIt_ThenTheViewIsNotClosed()
    {
        // The way out is the same handler as the way in, so it carried the same defect the other
        // way round: a double-click on "Tilbake til variabler" left the reader back inside the view
        // they were leaving. (Fhi.Metadata-j1j3i)
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();
        PressOwnerControl(WholeVariableToggle(cut));

        // Only the gesture's second click is dispatched, over a view that is still open: in a
        // browser the first has closed it and taken this button with it, a state no renderer here
        // can be put in. What is left to assert is that a count above one is refused.
        PressOwnerControl(cut.Find(".munin-explorer-drilldown button"), clicks: 2);

        Assert.Single(cut.FindAll(".munin-explorer-drilldown"));
    }

    /// <summary>
    /// The drill-in's second way out: back to the list, narrowed to the owner on screen.
    /// </summary>
    /// <remarks>
    /// Found by its own words among the region's direct children rather than by index, so it
    /// cannot silently start matching a button <see cref="KildeView"/> draws inside the same
    /// region — and so a rename fails this helper rather than moving the click onto "Tilbake".
    /// </remarks>
    private static AngleSharp.Dom.IElement NarrowButton(IRenderedComponent<VariableSearch> cut) =>
        SourcePanel(cut).QuerySelectorAll(":scope > button, .munin-explorer-datasamling > .munin-explorer-page__actions button")
            .Single(button => button.TextContent.StartsWith("Vis bare variabler", StringComparison.Ordinal));

    [Fact]
    public void Source_WhenTheCollectionSourceActionIsPressed_ThenItOpensItsParentAndCanFilterThatSource()
    {
        VariableFilter? reported = null;
        var parent = Guid.NewGuid();
        var client = TwoRows().Knows(Datasamling() with { ParentKildeId = parent })
            .Knows(Kilde() with { Id = parent });
        var cut = RenderWith(client, b => b.Add(c => c.FilterChanged, f => reported = f));
        Toggles(cut)[0].Click();
        SourceToggles(cut)[1].Click();
        cut.FindAll(".munin-explorer-datasamling > .munin-explorer-page__actions button")
            .Single(button => AccessibleName.Of(button) == "Vis datakilden").Click();
        Assert.Equal(parent, client.LastSourceId);
        Assert.Single(cut.FindAll(".munin-explorer-kilde"));
        Assert.Empty(cut.FindAll(".munin-explorer-datasamling"));
        NarrowButton(cut).Click();
        Assert.Equal(new VariableFilter { KildeIds = [parent] }, reported);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Source_WhenAFailedRetreatRestoresACollectionParent_ThenItsFilterKeepsTheRequestedTarget(bool pending)
    {
        VariableFilter? reported = null;
        var parent = Guid.NewGuid();
        var source = Kilde() with { Id = parent };
        var client = new DetailClient(new Page<VariableSummary>
        {
            Items = [Row(TaleId, "1. Tale")],
            TotalCount = 30,
            PageNumber = 1,
            Size = 25,
            TotalPages = 2
        }).Knows(Detail(TaleId)).Knows(Datasamling() with { ParentKildeId = parent }).Knows(source);
        client.StallKilde = pending;
        var cut = RenderWith(client, b => b.Add(c => c.FilterChanged, f => reported = f));
        Toggles(cut)[0].Click();
        SourceToggles(cut)[1].Click();
        cut.FindAll(".munin-explorer-datasamling > .munin-explorer-page__actions button")
            .Single(button => AccessibleName.Of(button) == "Vis datakilden").Click();

        // The source view hides the pager; exercise its rollback directly to pin the snapshot
        // contract, including a parent different from the variable's original kilde.
        client.Then(new Page<VariableSummary>()).Then(null);
        var retreat = Task.CompletedTask;
        await cut.InvokeAsync(() =>
        {
            retreat = (Task)typeof(VariableSearch).GetMethod("GoToPageAsync",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(cut.Instance, [2])!;
        });

        Assert.Equal(pending ? 2 : 1, client.KildeCalls);
        Assert.Equal(parent, client.LastSourceId);
        if (pending)
        {
            await cut.InvokeAsync(() => client.AnswerStalledKilde(source));
            Assert.Empty(cut.FindAll(".munin-explorer-kilde"));
            await cut.InvokeAsync(() => client.AnswerStalledKilde(source));
        }

        await cut.InvokeAsync(() => retreat);
        cut.Render();
        Assert.Single(cut.FindAll(".munin-explorer-kilde"));
        Assert.Equal(3, client.SearchCalls);
        NarrowButton(cut).Click();
        Assert.Equal(new VariableFilter { KildeIds = [parent] }, reported);
    }

    [Fact]
    public void Source_WhenTheCollectionSectionActionIsPressed_ThenItReplacesTheFacetAndClosesDetail()
    {
        VariableFilter? reported = null;
        var cut = RenderWith(TwoRows(), b => b
            .Add(c => c.Filter, new VariableFilter { DatasamlingIds = [Guid.NewGuid()], DataTypes = ["Integer"] })
            .Add(c => c.FilterChanged, f => reported = f));

        Toggles(cut)[0].Click();
        SourceToggles(cut)[1].Click();
        cut.Find(".munin-explorer-datasamling .munin-explorer-page__main button").Click();

        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));
        Assert.Equal(new VariableFilter { DatasamlingIds = [InklusjonId], DataTypes = ["Integer"] }, reported);
    }

    [Fact]
    public void Source_WhenTheKildesVariablesAreAskedFor_ThenTheViewClosesAndTheFilterIsSet()
    {
        // The acceptance criterion, and the trap it warns about. A list that merely came back
        // shorter would satisfy a row count and still be wrong: the filter has to be SET, so the
        // facet panel shows it as active and the reader can take it off again. FilterChanged is
        // what the component reports as actually in force, and it is the same value the host
        // writes into its own URL — which is what makes the narrowed list a shareable link.
        VariableFilter? reported = null;
        var client = TwoRows();
        var cut = RenderWith(client, b => b.Add(c => c.FilterChanged, f => reported = f));

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();
        NarrowButton(cut).Click();

        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));
        Assert.Equal(new VariableFilter { KildeIds = [AlsId] }, reported);
    }

    [Fact]
    public void Source_WhenTheDatasamlingsVariablesAreAskedFor_ThenTheFilterNamesTheDatasamling()
    {
        // The sibling the bead asks for by name. The datasamling view had the same gap and gets
        // the same button; what differs is only which facet it writes, so a shared handler that
        // wrote KildeIds for both would pass the kilde test and quietly mis-file this one.
        VariableFilter? reported = null;
        var client = TwoRows();
        var cut = RenderWith(client, b => b.Add(c => c.FilterChanged, f => reported = f));

        Toggles(cut)[0].Click();
        SourceToggles(cut)[1].Click();
        NarrowButton(cut).Click();

        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));
        Assert.Equal(new VariableFilter { DatasamlingIds = [InklusjonId] }, reported);
    }

    [Fact]
    public void Source_WhenTheKildesVariablesAreAskedFor_ThenTheReadersOtherFacetsSurvive()
    {
        // The button narrows to one kilde; it does not start a new search. The facets the reader
        // already set are what the variable was found under, and dropping them silently would
        // undo work the button never mentions — and hand back a wider list than the one they
        // drilled in from, which is the opposite of what it says it does.
        VariableFilter? reported = null;
        var client = TwoRows();
        var cut = RenderWith(client, b => b
            .Add(c => c.Filter, new VariableFilter { DataTypes = ["Integer"] })
            .Add(c => c.FilterChanged, f => reported = f));

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();
        NarrowButton(cut).Click();

        Assert.Equal(new VariableFilter { DataTypes = ["Integer"], KildeIds = [AlsId] }, reported);
    }

    /// <summary>Holds the host on the first load's search notice, or on the one for «tale».</summary>
    private static Func<string?, Task> HoldTelling(bool firstLoad, Task told)
    {
        var calls = 0;

        return text => ++calls == 1 ? (firstLoad ? told : Task.CompletedTask) : text == "tale" ? told : Task.CompletedTask;
    }

    private static void SearchUnlessFirst(IRenderedComponent<VariableSearch> cut, bool firstLoad)
    {
        if (!firstLoad)
        {
            cut.Find(SearchField).Change("tale");
            cut.Find(SearchForm).Submit();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Trail_WhenAStepIsPressedWhileTheHostIsToldOfASearch_ThenItIsApplied(bool firstLoad)
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new FilteringClient(OnePage(), FacetsWithOneGroupAtTwoPlacements());
        var cut = RenderWith(client, b => b
            .Add(c => c.Filter, new VariableFilter { KildeIds = [Tromso], VariabelgruppeScopes = [new VariabelgruppeScope(TestResults, Tromso1)] })
            .Add(c => c.SearchChanged, HoldTelling(firstLoad, told.Task)));
        SearchUnlessFirst(cut, firstLoad);

        Crumbs(cut)[0].Click();
        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Empty(client.SearchFilter!.VariabelgruppeScopes));
        Assert.Equal([Tromso], client.SearchFilter!.KildeIds);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Source_WhenItsVariablesAreAskedForWhileTheHostIsToldOfASearch_ThenTheyAreShown(bool firstLoad)
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        VariableFilter? reported = null;
        var cut = RenderWith(TwoRows(), b => b
            .Add(c => c.FilterChanged, f => reported = f)
            .Add(c => c.SearchChanged, HoldTelling(firstLoad, told.Task)));
        SearchUnlessFirst(cut, firstLoad);

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();
        NarrowButton(cut).Click();
        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Equal(new VariableFilter { KildeIds = [AlsId] }, reported));
    }

    [Fact]
    public async Task Source_WhenItsFilterIsInForceAlreadyWhileTheHostIsTold_ThenTheListIsShownAtOnce()
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = RenderWith(TwoRows(), b => b
            .Add(c => c.Filter, new VariableFilter { KildeIds = [AlsId] })
            .Add(c => c.SearchChanged, HoldTelling(false, told.Task)));
        SearchUnlessFirst(cut, false);

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();
        NarrowButton(cut).Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(Toggles(cut)));
        await cut.InvokeAsync(told.SetResult);
    }

    // The trail is built on the filter in force, so a step pressed in each of these would undo or replace another press.
    [Theory]
    [InlineData("rows out")]
    [InlineData("host told of a filter")]
    [InlineData("filter held")]
    public async Task Trail_WhenAFetchOrAFilterPressIsAtWork_ThenAStepIsStillDropped(string busy)
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new FilteringClient(OnePage(), FacetsWithOneGroupAtTwoPlacements());
        var scope = new VariabelgruppeScope(TestResults, Tromso1);
        var cut = RenderWith(client, b => b
            .Add(c => c.Filter, new VariableFilter { KildeIds = [Tromso], VariabelgruppeScopes = [scope] })
            .Add(c => c.FilterChanged, (VariableFilter _) => busy == "host told of a filter" ? told.Task : Task.CompletedTask)
            .Add(c => c.SearchChanged, HoldTelling(false, busy == "filter held" ? told.Task : Task.CompletedTask)));

        if (busy == "rows out")
        {
            client.StallSearch = true;
        }

        if (busy != "host told of a filter")
        {
            SearchUnlessFirst(cut, false);
        }

        if (busy != "rows out")
        {
            ClickFacet(cut, "Vis historiske");
        }

        Crumbs(cut)[0].Click();
        client.StallSearch = false;
        await cut.InvokeAsync(() => client.AnswerStalled(OnePage()));
        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Equal("false", cut.Find("fieldset.munin-explorer-filters").GetAttribute("aria-busy")));
        cut.WaitForAssertion(() => Assert.Equal(busy != "rows out", client.SearchFilter!.IncludeHistorical));
        Assert.Equal([scope], client.SearchFilter!.VariabelgruppeScopes);
    }

    [Fact]
    public async Task Trail_WhenAStepIsHeldTogetherWithSearches_ThenNeitherRunsInsideTheCallbackAndTheLastSearchStands()
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new FilteringClient(OnePage(), FacetsWithOneGroupAtTwoPlacements());
        var cut = RenderWith(client, b => b
            .Add(c => c.Filter, new VariableFilter { KildeIds = [Tromso], VariabelgruppeScopes = [new VariabelgruppeScope(TestResults, Tromso1)] })
            .Add(c => c.SearchChanged, HoldTelling(false, told.Task)));
        SearchUnlessFirst(cut, false);
        var calls = client.SearchCalls;

        cut.Find(SearchField).Change("syn");
        cut.Find(SearchForm).Submit();
        Crumbs(cut)[0].Click();
        cut.Find(SearchField).Change("feber");
        cut.Find(SearchForm).Submit();
        Assert.Equal(calls, client.SearchCalls);
        await cut.InvokeAsync(told.SetResult);

        cut.WaitForAssertion(() => Assert.Equal("feber", client.LastSearch));
        Assert.Equal([Tromso], client.SearchFilter!.KildeIds);
        Assert.Empty(client.SearchFilter!.VariabelgruppeScopes);
    }

    [Fact]
    public void Source_WhenAnotherKildeWasAlreadyChosen_ThenNarrowingReplacesItRatherThanAdding()
    {
        // "Vis bare variabler fra denne datakilden" has to mean bare. Appending to KildeIds is
        // what the facet panel's own toggle does, and it would widen the list to two kilder while
        // the button claims to have narrowed it to one.
        var other = new Guid("eeeeeeee-0000-0000-0000-0000000000ff");
        VariableFilter? reported = null;
        var client = TwoRows();
        var cut = RenderWith(client, b => b
            .Add(c => c.Filter, new VariableFilter { KildeIds = [other] })
            .Add(c => c.FilterChanged, f => reported = f));

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();
        NarrowButton(cut).Click();

        Assert.Equal(new VariableFilter { KildeIds = [AlsId] }, reported);
    }

    [Fact]
    public void Source_WhenTheTreeTicksWereOred_ThenNarrowingToTheKildeAndsItWithTheOtherTicks()
    {
        // «This kilde's variabler in that datasamling» (Fhi.Metadata-emsc0.1.1): an OR would widen it instead.
        var datasamling = new Guid("eeeeeeee-0000-0000-0000-0000000000fe");
        VariableFilter? reported = null;
        var cut = RenderWith(TwoRows(), b => b
            .Add(c => c.Filter, new VariableFilter { DatasamlingIds = [datasamling], OrTreeTicks = true })
            .Add(c => c.FilterChanged, f => reported = f));

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();
        NarrowButton(cut).Click();

        Assert.False(reported!.OrTreeTicks);
        Assert.DoesNotContain("treeTicks", reported.ToQueryString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Source_WhenTheListIsShowing_ThenThereIsNoNarrowingButton()
    {
        // It belongs to the drill-in, not to the list: on the list there is no owner to narrow to,
        // and a button offering to filter by "this kilde" with no kilde on screen has nothing to
        // name. This is what SourceVariablesText returning null buys.
        var cut = RenderWith(TwoRows());

        Toggles(cut)[0].Click();

        Assert.DoesNotContain("Vis bare variabler", cut.Markup);
    }

    [Fact]
    public void Source_WhenOpened_ThenTheToggleAndTheRegionAreWiredToEachOther()
    {
        // aria-controls only on the toggle that opened it: both buttons point at the same panel, so
        // the closed one carrying the reference too would be read as one region with two names.
        var cut = OpenOwner(TwoRows(), 0);

        var panel = SourcePanel(cut);

        Assert.Equal("region", panel.GetAttribute("role"));

        // Named after the thing it shows, and the catalogue keeps its own language.
        var heading = cut.Find($"#{panel.GetAttribute("aria-labelledby")}");

        Assert.Equal("Als registeret", heading.TextContent);

        // Unmarked here, and that is the point: the reader is already Norwegian, so lang="no" would
        // assert something the page already says. It appears on an English page — see
        // Source_WhenTheLanguageIsEn_ThenThePanelIsEnglishAndTheCatalogueStaysNorwegian.
        Assert.Null(heading.GetAttribute("lang"));

        Back(cut);

        // Back on the list, the toggle that opened it reads shut again, and the one never
        // pressed points at nothing.
        Assert.Equal("false", SourceToggles(cut)[0].GetAttribute("aria-expanded"));
        Assert.Null(SourceToggles(cut)[1].GetAttribute("aria-controls"));
    }

    [Fact]
    public void Source_WhenTheFetchFails_ThenTheOwnerPanelSaysSoAndLeavesEverythingElseAlone()
    {
        // What failed is one panel inside one panel inside one card. Reporting it in the
        // component's own alert region would say the whole list was stale, and reporting it in the
        // variable's would say the variable was.
        var client = TwoRows();
        client.FailSource = true;

        var cut = OpenOwner(client, 0);

        Assert.Contains("Kunne ikke hente datakilden", SourcePanel(cut).TextContent);
        Assert.Contains("infobox", SourcePanel(cut).QuerySelector("p")!.ClassName!);

        // The variable above it is untouched, and so are the rows.

        // Nothing behind the view was disturbed by the failure.
        Back(cut);

        Assert.Contains("Angir pasientens grad av utfall", AboutText(cut));
        Assert.Equal(2, cut.FindAll("ul.munin-explorer-data-list > li").Count);
        Assert.Empty(cut.FindAll("div[role='alert'] p"));
    }

    [Fact]
    public void Source_WhenTheFetchIsRateLimited_ThenTheOwnerPanelSaysTheReaderAskedTooOften()
    {
        // One sentence for both owner kinds, unlike the generic branch: which endpoint the limiter
        // refused is not what the reader has to know, and it changes nothing about waiting.
        var client = TwoRows();
        client.RateLimitSource = true;

        var cut = OpenOwner(client, 0);

        Assert.Contains("for mange forespørsler", SourcePanel(cut).TextContent);
        Assert.DoesNotContain("Kunne ikke hente datakilden", SourcePanel(cut).TextContent);
        Assert.DoesNotContain("Fant ingen detaljer", SourcePanel(cut).TextContent);

        // Reported where it happened, like the generic failure: nothing behind the view moved.
        Back(cut);

        Assert.Contains("Angir pasientens grad av utfall", AboutText(cut));
        Assert.Equal(2, cut.FindAll("ul.munin-explorer-data-list > li").Count);
        Assert.Empty(cut.FindAll("div[role='alert'] p"));
    }

    [Fact]
    public void Source_WhenTheCatalogueHasNoSuchDatasamling_ThenItSaysSoRatherThanAskingForARetry()
    {
        // Null is not a failure — the client answers it for something that is not published — so
        // "try again in a moment" would be advice that never comes good.
        var client = new DetailClient(OnePage(Row(TaleId, "1. Tale"))).Knows(Detail(TaleId));

        var cut = OpenOwner(client, 1);

        Assert.Contains("Fant ingen detaljer for denne datasamlingen", SourcePanel(cut).TextContent);
        Assert.Empty(SourcePanel(cut).QuerySelectorAll("dl"));
    }

    [Fact]
    public void Source_WhenAnotherVariableIsOpened_ThenTheOwnerPanelDoesNotFollowIt()
    {
        // The owner is drawn from the variable's own detail, so it cannot survive that detail being
        // replaced: left behind, the first row's kilde would sit under the second row's name until
        // its own fetch landed.
        var cut = OpenOwner(TwoRows(), 0);

        // Back to the list, then open a different variable: its owner view does not come along.
        Back(cut);
        Toggles(cut)[1].Click();

        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));
        Assert.Contains("2. Spyttsekresjon", AboutText(cut));
        Assert.Equal("false", SourceToggles(cut)[0].GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Source_WhenTheVariablePanelIsClosedAfterReturning_ThenTheOwnerIsNotReachable()
    {
        // State the reader cannot see and cannot get rid of is what closing the variable panel
        // exists to avoid one level up; an owner left set behind it would come back the moment the
        // same row was opened again.
        var cut = OpenOwner(TwoRows(), 0);

        // While the kilde view is showing, the row and its panel are not on screen at all.
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));

        Back(cut);
        Toggles(cut)[0].Click();

        // Closing the row takes its owner buttons with it, so there is no way back into the kilde
        // view from a row that is shut.
        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));

        Toggles(cut)[0].Click();

        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));
    }

    [Fact]
    public void Source_WhenASearchReplacesTheRows_ThenTheOwnerPanelGoesWithTheSelection()
    {
        // The selection is always a row on screen, and the owner hangs inside the selection — so a
        // search that leaves the open row behind has to take both with it, not just the outer one.
        var client = TwoRows();
        var cut = OpenOwner(client, 0);

        client.Then(OnePage(Row(SpyttId, "2. Spyttsekresjon")));
        // The search box is on the list, so the reader is back there before searching.
        Back(cut);
        cut.Find("form").Submit();

        Assert.Empty(cut.FindAll(".munin-explorer-detail"));
        Assert.Empty(cut.FindAll(".munin-explorer-drilldown"));
    }

    [Fact]
    public void Source_WhenTheVariableNamesNoOwner_ThenNoButtonOffersOne()
    {
        // A button that could only ever report "not found" is worse than no button: the reader
        // presses it, waits, and is told the catalogue is missing something it never claimed.
        var bare = Detail(TaleId) with { KildeId = Guid.Empty, DatasamlingId = null };
        var client = new DetailClient(OnePage(Row(TaleId, "1. Tale"))).Knows(bare);
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();

        Assert.Empty(SourceToggles(cut));

        // The whole variable is still reachable: it is about this row, not about an owner the row
        // does not name, so it does not disappear with them.
        Assert.Contains(cut.FindAll(".munin-explorer-detail > button"),
                        b => b.TextContent.Contains("hele variabelen", StringComparison.Ordinal));
        Assert.Equal(0, client.KildeCalls);
        Assert.Equal(0, client.DatasamlingCalls);
    }

    [Fact]
    public void Drilldown_WhenAViewIsOpen_ThenBothWaysBackAreBlueRatherThanPlainGhosts()
    {
        // Both drilldowns say "Tilbake til variabler", so they cannot look like two different
        // controls. A plain ghost shows nothing until :hover; blue says link. (Fhi.Metadata-l9l2n.34)
        var cut = OpenOwner(TwoRows(), 0);

        Assert.Contains("button-square--ghost-blue", BackClasses(cut));
        Assert.DoesNotContain("button-square--ghost", BackClasses(cut));

        Back(cut);

        cut.FindAll(".munin-explorer-detail > button")
           .First(b => b.TextContent.Contains("hele variabelen", StringComparison.Ordinal))
           .Click();

        Assert.Contains("button-square--ghost-blue", BackClasses(cut));
        Assert.DoesNotContain("button-square--ghost", BackClasses(cut));
    }

    /// <summary>The class tokens on the way out of whichever drilldown is on screen.</summary>
    private static AngleSharp.Dom.ITokenList BackClasses(IRenderedComponent<VariableSearch> cut) =>
        cut.Find(".munin-explorer-drilldown button").ClassList;

    [Fact]
    public async Task Source_WhenTheOtherOwnerIsOpenedFirst_ThenTheAbandonedFetchIsNotShown()
    {
        // Two owners opened in quick succession are two requests in flight against two endpoints,
        // and nothing says the first one answers first. Without the generation guard the slower
        // answer paints itself over the panel the reader is actually looking at — which reads as
        // correct rather than as broken.
        var client = TwoRows();
        var cut = RenderWith(client);

        Toggles(cut)[0].Click();

        client.StallKilde = true;
        SourceToggles(cut)[0].Click();

        // The reader gave up on the stalled kilde and went back for the datasamling instead.
        Back(cut);

        SourceToggles(cut)[1].Click();

        await cut.InvokeAsync(() => client.AnswerStalledKilde(Kilde()));

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".munin-explorer-drilldown"));

            // Each owner has a view of its own now, so which one is on screen is a question about
            // the markup rather than about which labels happen to differ between two field lists.
            Assert.NotNull(SourcePanel(cut).QuerySelector(".munin-explorer-datasamling"));
            Assert.Null(SourcePanel(cut).QuerySelector(".munin-explorer-kilde"));
        });
    }

    [Fact]
    public void Source_WhenTheLanguageIsEn_ThenThePanelIsEnglishAndTheCatalogueStaysNorwegian()
    {
        // The same split the variable panel makes, one level in: our labels and our prose for the
        // kildetype and the identification level follow Language, and Munin's own words do not.
        var cut = RenderWith(TwoRows(), b => b.Add(c => c.Language, "en"));

        Toggles(cut)[0].Click();

        Assert.Equal(["Show data source", "Show data collection"],
                     SourceToggles(cut).Select(t => t.TextContent));

        SourceToggles(cut)[0].Click();

        Assert.Equal(
            ["Type of data source", "Legal basis", "Data controller", "Data processor",
             "Level of personal identification", "Validity", "Last updated in the catalogue",
             "Total number of variables", "Data period"],
            SourceLabels(cut));

        // The fact lists alone: the hero row above them repeats six of these fields, so an
        // unscoped selector reads the summary rather than the sections. (Fhi.Metadata-35w0p.26)
        var values = SourcePanel(cut).QuerySelectorAll("dl.munin-explorer-page__fields dd");

        // Our prose, so no lang of its own; the register's own name keeps one.
        Assert.Equal("National medical quality registry", values[0].TextContent);

        // The catalogue holds one name and one description, both Norwegian. On this page they are
        // the only Norwegian left, and both say so.
        var heading = SourcePanel(cut).QuerySelector(".headline-s")!;
        var description = SourcePanel(cut).QuerySelector(".munin-explorer-kilde__description")!;

        Assert.Equal("Als registeret", heading.TextContent);
        Assert.Equal("no", heading.GetAttribute("lang"));
        Assert.Equal("no", description.GetAttribute("lang"));
        Assert.Equal("Indirectly identifiable", values[4].TextContent);

        // The fact box is mixed, and each cell says which it is: the kildetype and the identification
        // level are vocabularies this package translates, so they are English here and unmarked. The
        // legal basis and the controller are the catalogue's own words, stored once in Norwegian.
        Assert.Null(values[0].GetAttribute("lang"));
        Assert.Null(values[4].GetAttribute("lang"));
        Assert.Equal("no", values[1].GetAttribute("lang"));
        Assert.Equal("no", values[2].GetAttribute("lang"));

        Back(cut);

        // The toggle that opened it reads shut again, in English.
        Assert.Equal("Show data source", SourceToggles(cut)[0].TextContent);
    }

    [Fact]
    public void Source_WhenAPanelIsOpen_ThenItIsBuiltFromShapesRatherThanFromANewStyleName()
    {
        // Neither stylesheet has a key/value block that can be read back off it, so the owner is a
        // heading wearing Stiler's own headline classes and a <dl> under the detail chassis's own
        // munin-explorer-page__fields, rather than a shape of its own.
        var cut = OpenOwner(TwoRows(), 0);

        var invented = cut.FindAll("[class]")
            .SelectMany(e => e.ClassName!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(HostClassNames.IsOwnStructureName)
            .Distinct()
            .ToList();

        // Every name this package invents, and the list is meant to stay short: each one is a class
        // helsedata's stylesheet has never heard of, so it is inert until Stiler is asked for it.
        // The kilde view adds a layout - a name block over a main column - that no existing
        // helsedata class describes, which is why these exist at all. Anything inside that layout
        // uses helsedata's own names.
        //
        // The three delkilde names are here because this fixture's kilde has a delkilde tree two
        // levels deep, which is deliberate: a source with no delkilder draws none of them, so a
        // list taken off a flat source would pin the ones that need Stiler least. `__identifiers`
        // is emitted twice over now - once by the kilde's own name block, once per delkilde - and
        // appears once, this being a set.
        Assert.Equal(
            [
                "munin-explorer",
                "munin-explorer-drilldown",
                // The chassis the three detail views share. Each of its names comes first on the
                // element it dresses, with the name that element wore before it beside it — except
                // the body, which wears the chassis name alone.
                "munin-explorer-page",
                "munin-explorer-kilde",
                // The sticky bar, first in the chassis so it pins to the top of the page. Drawn on
                // every page with a name and a hero row, this panel included, and always `hidden`:
                // the browser module is the only thing that shows it, and bUnit runs none.
                // `--on` is the module's to write and so is not here.
                "munin-explorer-page__stuckbar",
                "munin-explorer-page__stuckbar-inner",
                "munin-explorer-page__stuckbar-name",
                // The kildetype over the name, as Skuld's top has it (Fhi.Metadata-4ggs9).
                "munin-explorer-page__eyebrow",
                "munin-explorer-kilde__header",
                "munin-explorer-kilde__identifiers",
                "munin-explorer-kilde__description",
                "munin-explorer-kilde__jumps",
                // The hero row, between the name block and the body. Always drawn on a source:
                // two of its six facts fall back to Texts.NotSpecified rather than to nothing.
                "munin-explorer-page__facts",
                "munin-explorer-page__body",
                // The contents column, ahead of the main one: the nav fills it, and the nav's own
                // list wears helsedata's form-menu names rather than anything in this prefix.
                "munin-explorer-page__toc",
                "munin-explorer-page__toc-toggle",
                "munin-explorer-page__main",
                "munin-explorer-kilde__main",
                // The wrapper each block below the name sits in. First seen on the datasamlinger,
                // this fixture's kilde having no metadata groups to open a section before it.
                "munin-explorer-page__section",
                "munin-explorer-hierarchy",
                "munin-explorer-retry",
                "munin-explorer-hierarchy__metadata",
                // No displayOrder in this fixture, so the payload's order stands: delkilder first,
                // and the first table is the one under a delkilde (Fhi.Metadata-fuzw0).
                "munin-explorer-kilde__delkilder",
                "munin-explorer-kilde__delkilde",
                "munin-explorer-kilde__delkilde-name",
                "munin-explorer-kilde__datasamlinger",
                // The fact lists of the two blocks that close the kilde view. The chassis's own
                // name since Fhi.Metadata-35w0p.11; the drill-in PANEL keeps munin-explorer-meta__grid.
                "munin-explorer-page__fields",
            ],
            invented);

        var panel = SourcePanel(cut);

        // The prefix above is only half the guard: a borrowed name that no stylesheet defines is
        // just as inert as an invented one, and harder to notice, because it sits in a family that
        // does exist. headline-sm did exactly that on the four block headings until
        // Fhi.Metadata-e4bj2 — the family is real, that member of it is not. So the headline scale
        // is pinned to the three names the samples stand in for and the repository can point at.
        Assert.All(panel.QuerySelectorAll("[class]")
                        .SelectMany(e => e.ClassName!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                        .Where(k => k.StartsWith("headline-", StringComparison.Ordinal))
                        .Distinct(),
                   k => Assert.Contains(k, (string[])["headline-3", "headline-s", "headline-xxs"]));

        // The fact lists wear the detail chassis's own name, which is what separates them from the
        // result row's drill-in panel: both are pairs of label and value, and until
        // Fhi.Metadata-35w0p.11 both said so with the panel's class.
        // GetAttribute, not ClassName: AngleSharp reports a missing class attribute as "" rather
        // than null, so the null branch of this list was unreachable and the assertion did not mean
        // what it said.
        // The hero row is the third shape a <dl> takes here, and the one name that is not a fact
        // list: it is the chassis's own row above the body, not a block inside one.
        Assert.All(panel.QuerySelectorAll("dl"),
                   e => Assert.Contains(e.GetAttribute("class"),
                                        (string?[])[null, "munin-explorer-page__fields",
                                                    "munin-explorer-page__facts"]));

        Back(cut);

        Assert.Contains("hd-button-square", SourceToggles(cut)[0].ClassName!);
    }

    [Fact]
    public void Source_WhenTheDrillInIsOpen_ThenTheNameIsAnIdPrefixAndStaysExemptFromTheStylesheetGuards()
    {
        // The trap that comes with asking every name for a declaration rather than for a mention.
        //
        // `munin-explorer-source` is not a class. It is the prefix of the id that names the
        // drill-in region — `munin-explorer-source-{instance}`, so two mounts on one page cannot
        // collide — and the region itself wears `munin-explorer-drilldown`. So
        // `.munin-explorer-source` selects nothing, no stylesheet can have a rule for it, and no
        // amount of adding CSS would satisfy a guard that demanded one.
        //
        // scripts/assert-sample-css-in-step.sh reads names statically out of src/, prose and all,
        // so it does see the name — in the very paragraph explaining that it is an id — and IDS is
        // why it skips it. Under the old mention-only check that exemption looked like a rule
        // somebody had not got round to writing; under the stricter one it is the only thing
        // standing between the guard and a failure that cannot be fixed. The lazy repair is to
        // delete the entry, so this test asserts both halves: that the name really is an id prefix,
        // and that the entry survives.
        var cut = OpenOwner(TwoRows(), 0);

        // Nothing wears it. Rendered, not read off the source, because the question is what the
        // DOM contains — which is also why the C# guard is immune to this trap and the shell one
        // is not: HostClassNames only ever sees names in a rendered class attribute.
        Assert.Empty(cut.FindAll(".munin-explorer-source"));

        // What does carry the name is an id, on an element whose class is the drill-in handle.
        var panel = SourcePanel(cut);

        Assert.StartsWith("munin-explorer-source-", panel.Id, StringComparison.Ordinal);
        Assert.Equal("munin-explorer-drilldown", panel.GetAttribute("class"));

        // And the shell guard still lets it through. An `IDS=(` block that has lost this entry is
        // a guard that will go red on the next run against a name no rule can ever satisfy.
        //
        // The block is matched rather than sliced out on two unchecked indices. Reformatting the
        // array, renaming it, or closing it as `  )` is exactly the edit that would take the entry
        // with it, and slicing would meet that edit with an ArgumentOutOfRangeException pointing at
        // a string index — a reader would be told a number was out of range, in the one test
        // written to tell them why this entry has to survive.
        var guard = File.ReadAllText(Repo.In("scripts", "assert-sample-css-in-step.sh"));
        var ids = System.Text.RegularExpressions.Regex.Match(
            guard, @"^IDS=\((?<entries>.*?)^\)",
            System.Text.RegularExpressions.RegexOptions.Multiline
            | System.Text.RegularExpressions.RegexOptions.Singleline);

        Assert.True(ids.Success,
            "No `IDS=(` … `)` block in scripts/assert-sample-css-in-step.sh. The exemption list is " +
            "what keeps the guard off munin-explorer-source, which is an id prefix and not a class: " +
            ".munin-explorer-source selects nothing, so no stylesheet can ever have a rule for it " +
            "and a guard demanding one fails forever. If the list has moved, this test follows it; " +
            "if it has been deleted, the guard is about to go red on a name nothing can satisfy.");

        Assert.Contains("munin-explorer-source", ids.Groups["entries"].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Source_WhenThePanelIsOpen_ThenItsHeadingSitsBelowTheCardsInTheOutline()
    {
        // A heading level the host cannot see is a broken outline, so it is derived rather than
        // hard-coded: title, then card, then owner. Mounted at h1 that is h1 › h2 › h3.
        var cut = RenderWith(TwoRows(), b => b.Add(c => c.HeadingLevel, 1));

        Toggles(cut)[0].Click();
        SourceToggles(cut)[0].Click();

        // The kilde view's heading sits one below the component's own title, so the outline holds
        // whichever view is showing. The rows are not on screen to compare against — that is the
        // point of the view — so the comparison is against the component title.
        // One below the component's own title. It used to be H3 because it hung under the row's
        // H2; as a view of its own it is no longer inside the row, so H2 is what keeps the outline
        // unbroken.
        Assert.Equal("H2", SourcePanel(cut).QuerySelector(".headline-s")!.TagName);

        Back(cut);

        Assert.Equal("H1", cut.Find(".munin-explorer > [class*='headline']").TagName);
        Assert.Equal("BUTTON", cut.Find(".munin-explorer-data-list__item__row button.munin-explorer-dataitem-main__name").TagName);
    }

    [Fact]
    public void Source_WhenTwoExplorersAreOnOnePage_ThenTheirPanelsDoNotShareIds()
    {
        // Two instances of the component on one CMS page. Duplicate ids are a WCAG 4.1.1 failure
        // and would point both toggles at whichever panel rendered first.
        Services.AddSingleton<IMuninExplorerClient>(TwoRows());

        var a = Render<VariableSearch>();
        var b = Render<VariableSearch>();

        Toggles(a)[0].Click();
        SourceToggles(a)[0].Click();
        Toggles(b)[0].Click();
        SourceToggles(b)[0].Click();

        Assert.NotEqual(SourcePanel(a).Id, SourcePanel(b).Id);

        // The toggles live in the row, which is not on screen while the kilde view is.
        Back(a);
        Back(b);

        Assert.NotEqual(SourceToggles(a)[0].Id, SourceToggles(b)[0].Id);
    }

    [Fact]
    public void ClearSearch_WhenPressed_ThenTheSearchIsRunAgainWithNothingInIt()
    {
        // The control that replaces the user-agent ✕, and here it has to be a real search rather
        // than a field assignment: these rows came from the API. Pressing it must therefore ask
        // again with no term - anything less leaves the reader looking at results for a search the
        // box no longer shows, and the host mirroring that search into a URL.
        var client = new FakeClient(new Page<VariableSummary>());

        var cut = RenderWith(client);

        cut.Find(SearchField).Change("alder");
        cut.Find(SearchForm).Submit();

        Assert.Equal("alder", client.LastSearch);

        cut.Find(".munin-explorer-search__clear").Click();

        Assert.Null(client.LastSearch);
        Assert.Empty(cut.FindAll(".munin-explorer-search__clear"));
    }

    /// <summary>The search box, scoped to the search landmark.</summary>
    /// <remarks>
    /// <c>searchbox__freetext</c> is not unique here — the account link's code field wears it too,
    /// so unscoped reaches whichever comes first. The landmark survives a wrapper being retired,
    /// which is how this went wrong (Fhi.Metadata-ag4n7).
    /// </remarks>
    private const string SearchField = "form[role=search] .searchbox__freetext";

    /// <summary>The search form itself, which is not the only form this component can render.</summary>
    private const string SearchForm = "form[role=search]";

    [Fact]
    public void ClearSearch_WhenThereIsASearch_ThenTheControlIsInsideTheFieldAheadOfTheSubmit()
    {
        // Where it is, asserted as position rather than as styling, because the CSS is a host's and
        // this is the part the package decides. Before Søk in document order is what puts it to the
        // left of Søk on screen and, more to the point, ahead of it in the tab order — a reader
        // tabbing out of the field meets clear, then submit. (Fhi.Metadata-ag4n7)
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))));

        cut.Find(SearchField).Change("tale");

        var container = cut.Find("form[role=search] .searchbox__freetext-container");
        var controls = container.QuerySelectorAll("button");

        // DOM order and identity, not the order of tokens inside a class attribute: reshuffling
        // those changes nothing a reader can tell and must not fail this.
        Assert.Equal(2, controls.Length);
        Assert.True(controls[0].ClassList.Contains("munin-explorer-search__clear"),
                    "The clear control is not the first button inside the field.");
        Assert.True(controls[1].ClassList.Contains("searchbox__freetext-submit-button"),
                    "The submit button is not the second button inside the field.");

        // Still a text input. The user-agent ✕ that type="search" draws is the defect 5ghur
        // removed — it fires a DOM event Blazor does not bind, so it emptied the box without
        // applying it — and reverting to it would look exactly like this change on a screenshot.
        Assert.Equal("text", cut.Find(SearchField).GetAttribute("type"));
    }

    [Fact]
    public void ClearSearch_WhenPressed_ThenFocusGoesToTheFieldRatherThanTheDocument()
    {
        // The control removes itself from the DOM as it acts, which drops the reader's focus to
        // <body> and starts their next Tab at the top of the host's page. It is the same defect
        // aria-disabled was chosen to avoid while the button stood outside the field, reached by
        // the other door. (Fhi.Metadata-ag4n7)
        var cut = RenderWith(new FakeClient(new Page<VariableSummary>()));

        cut.Find(SearchField).Change("alder");
        cut.Find(SearchForm).Submit();
        cut.Find(".munin-explorer-search__clear").Click();

        JSInterop.VerifyInvoke("Blazor._internal.domWrapper.focus");
    }

    [Fact]
    public void ClearSearch_WhenTheSearchItStartsIsSlow_ThenFocusHasMovedBeforeTheWait()
    {
        // Ordering, not just destination. Clearing runs a search, SearchAsync yields at the
        // request, and the render at that yield takes the control off the page — so focus moved
        // after the await would reach the field only once the answer landed, and sit on <body>
        // for however long that took. This client never answers, so a late refocus never happens
        // at all and the assertion below is the difference between the two orders.
        var client = new SlowClient(OnePage(Variable("1. Tale", "KODE")));

        var cut = RenderWith(client, b => b.Add(c => c.Search, "alder"));

        cut.Find(".munin-explorer-search__clear").Click();

        // The search it started is still out — so this is focus that moved ahead of it.
        Assert.Equal(2, client.Calls);
        JSInterop.VerifyInvoke("Blazor._internal.domWrapper.focus");
    }

    [Fact]
    public void ClearSearch_WhenAFetchIsInFlight_ThenTheControlSaysItWillNotActYet()
    {
        // Drawn on having a term but live only while nothing is in flight, so between those two
        // sits a press that does nothing — silently, without this. aria-disabled, not disabled:
        // disabled cannot hold focus, which is what moving it inside the field protects (ag4n7).
        var cut = RenderWith(new SlowClient(OnePage(Variable("1. Tale", "KODE"))),
                            b => b.Add(c => c.Search, "alder"));

        // Settled: the term is there, nothing is in flight, so the control is live.
        Assert.Null(cut.Find(".munin-explorer-search__clear").GetAttribute("aria-disabled"));

        // A search that never answers leaves it on screen and inert.
        cut.Find(SearchForm).Submit();

        var clear = cut.Find(".munin-explorer-search__clear");

        Assert.Equal("true", clear.GetAttribute("aria-disabled"));
        Assert.False(clear.HasAttribute("disabled"));
    }

    [Fact]
    public void ClearSearch_WhenAFetchIsInFlight_ThenFocusIsLeftWhereTheReaderPutIt()
    {
        // The other half of the guard: a refused clear leaves the control on screen with the
        // reader's focus still on it, so moving focus would be a jump with nothing behind it.
        var cut = RenderWith(new SlowClient(OnePage(Variable("1. Tale", "KODE"))));

        cut.Find(SearchField).Change("alder");
        cut.Find(SearchForm).Submit();
        cut.Find(".munin-explorer-search__clear").Click();

        Assert.Empty(JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);
    }

    [Theory]
    [InlineData("no", "Tøm søket")]
    [InlineData("en", "Clear search")]
    public void ClearSearch_WhenItIsAGlyph_ThenItStillAnnouncesAsTheWordsItReplaced(
        string language, string expected)
    {
        // A ✕ with no name announces as "✕" or as nothing, and AccessibleName refuses the
        // attributes that only look like names. The words that used to be on the button are what
        // it has to keep saying, in whichever language the host set.
        var cut = RenderWith(new FakeClient(OnePage(Variable("1. Tale", "KODE"))),
                            b => b.Add(c => c.Language, language));

        cut.Find(SearchField).Change("tale");

        Assert.Equal(expected, AccessibleName.Of(cut.Find(".munin-explorer-search__clear")));
    }

    [Fact]
    public void ClearSearch_WhenAFetchIsInFlight_ThenTheBoxDoesNotEmptyAheadOfTheRows()
    {
        // Guard before mutation, as on SortAsync: an empty box over the old rows, with the host still
        // holding the previous search for its URL, describes a list nobody is looking at.
        var client = new SlowClient(OnePage(Variable("1. Tale", "KODE")));

        var reported = new List<string?>();

        var cut = RenderWith(client, b => b.Add(
            c => c.SearchChanged, EventCallback.Factory.Create<string?>(this, reported.Add)));

        // A search that never answers, so the component is left mid-fetch.
        cut.Find(SearchField).Change("alder");
        cut.Find(SearchForm).Submit();

        var callsWhileLoading = client.Calls;

        // Counted rather than inspected for null: SearchChanged carries null on the initial load
        // too, by design, so one is already in the list before the button is anywhere near it.
        var reportsWhileLoading = reported.Count;

        cut.Find(".munin-explorer-search__clear").Click();

        // The box still says what the rows on screen came from, and nothing was asked or reported.
        Assert.Equal("alder", cut.Find(SearchField).GetAttribute("value"));
        Assert.Equal(callsWhileLoading, client.Calls);
        Assert.Equal(reportsWhileLoading, reported.Count);
    }

    [Fact]
    public void ClearSearch_WhenPressed_ThenTheHostIsToldTheSearchIsGone()
    {
        // The half with no visible symptom. A host mirrors SearchChanged into its URL, so a clear
        // that did not report itself would hand out a link reopening the search just cleared.
        var reported = new List<string?>();

        var cut = RenderWith(new FakeClient(new Page<VariableSummary>()), b => b.Add(
            c => c.SearchChanged, EventCallback.Factory.Create<string?>(this, reported.Add)));

        cut.Find(SearchField).Change("alder");
        cut.Find(SearchForm).Submit();
        cut.Find(".munin-explorer-search__clear").Click();

        Assert.Null(reported[^1]);
    }

    [Fact]
    public void SearchField_WhenItIsRendered_ThenItIsNotASearchInputWithAClearButtonWeCannotHook()
    {
        // The same rule Kelda's field follows, and it binds both explorers because both bind on
        // change: a type="search" input carries a user-agent clear button this package cannot hook.
        // The ✕ fires the DOM `search` event, which Blazor does not know, so the box empties while
        // the search it ran stays in force - and here that is worse than in Kelda, because the
        // search reached the API and the host has been told to put it in a URL. The reader would be
        // looking at results for a query the box no longer shows, with a link to match.
        //
        // Found in Kelda first, on 2026-08-27. The two fields are one pattern and must not diverge.
        var cut = RenderWith(new FakeClient(new Page<VariableSummary>()));

        var field = cut.Find(".searchbox__freetext");

        Assert.Equal("text", field.GetAttribute("type"));
        Assert.Equal("search", field.GetAttribute("enterkeyhint"));
    }

    /// <summary>
    /// The client the retry tests fetch against: thirteen pages, and every switch those tests need
    /// already on <see cref="FilteringClient"/> rather than on a fifth near-identical fake.
    /// </summary>
    private static FilteringClient RetryClient(
        bool failSearch = false, Page<VariableSummary>? filtered = null) =>
        new(ResultPage(312), filteredAnswer: filtered) { FailSearch = failSearch };

    /// <summary>
    /// The retry controls, selected through the alert region rather than by their own class.
    /// </summary>
    /// <remarks>
    /// The selector is the assertion in every test below that uses it: a button outside
    /// <c>role="alert" aria-live="assertive"</c> is a failure announced with no way forward
    /// mentioned, and a plain search for a button would find one there and call it done.
    /// </remarks>
    private static IReadOnlyList<IElement> RetryButtons(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("div[role='alert'][aria-live='assertive'] button");

    private static IElement Retry(IRenderedComponent<VariableSearch> cut, string label) =>
        RetryButtons(cut).Single(b => b.TextContent == label);

    private const string RetryRows = "Prøv søket på nytt";
    private const string RetryFacets = "Prøv filtrene på nytt";

    /// <summary>
    /// The sentences in the alert region, which is where both failures report.
    /// </summary>
    /// <remarks>
    /// Scoped to the <c>div</c>. Every saveable row carries a <c>role="alert"</c> span of its own
    /// (<c>VariableSearch.SaveButton.cs</c>), and an unscoped selector would start counting those.
    /// </remarks>
    private static IReadOnlyList<IElement> AlertMessages(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("div[role='alert'] p");

    [Fact]
    public void Retry_WhenTheSearchFails_ThenTheButtonIsInsideTheRegionTheFailureIsAnnouncedFrom()
    {
        // The whole point of the change. A message with no control is a dead end for everyone, and
        // a control outside the assertive region is a dead end for a screen-reader user only: the
        // interruption says something went wrong and stops there, while the way out sits silently
        // somewhere further down the page.
        var cut = RenderWith(new FailingClient());

        Assert.Contains("Kunne ikke hente variabler", cut.Find("[role='alert']").TextContent);
        Assert.Equal(RetryRows, Assert.Single(RetryButtons(cut)).TextContent);
    }

    [Fact]
    public void Retry_WhenTheSearchFails_ThenTheButtonStandsBesideItsOwnSentence()
    {
        // A message and a control that answers it belong on one row. Stacked, and drawn as a
        // ghost on a coloured infobox, the offer read as stray text under a box rather than as
        // something to press. (Fhi.Metadata-31ogu)
        var cut = RenderWith(new FailingClient());

        var row = cut.Find("div[role='alert'] > div.munin-explorer-alert");

        Assert.NotNull(row.QuerySelector("p.infobox"));
        Assert.Equal(RetryRows, row.QuerySelector("button")!.TextContent);

        // Filled rather than a ghost, the pair Tøm søket already uses for a control that acts.
        Assert.Contains("button-square--secondary", Retry(cut, RetryRows).ClassName!);
        Assert.DoesNotContain("button-square--ghost", Retry(cut, RetryRows).ClassName!);
    }

    [Fact]
    public void Retry_WhenNothingHasFailed_ThenTheRegionHoldsNoRowAtAll()
    {
        // The region itself is always in the DOM and deliberately classless — an announcement is
        // unreliable when the element arrives with its text. The row inside it is what must not
        // be there when there is nothing to say, or every quiet page draws an empty box.
        var cut = RenderWith(new PagedClient(312));

        Assert.NotNull(cut.Find("div[role='alert']"));
        Assert.Empty(cut.FindAll("div.munin-explorer-alert"));
    }

    [Fact]
    public void Retry_WhenTheApiAnswersOnTheSecondTry_ThenTheRowsArriveAndTheMessageIsGone()
    {
        // The trap: a retry that fetches without clearing the failure shows the rows and the
        // sentence saying they could not be fetched, side by side, and passes any test that only
        // asks whether the results came back.
        var client = RetryClient(failSearch: true);
        var cut = RenderWith(client);

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        Assert.NotEmpty(cut.FindAll("ul.munin-explorer-data-list > li"));
        Assert.Empty(AlertMessages(cut));
    }

    [Fact]
    public void Retry_WhenTheApiRateLimits_ThenNoRetryIsOfferedBesideTheSentenceTellingThemToWait()
    {
        // The one failure a retry cannot answer: the catalogue is up and the reader has asked too
        // often, so the button would invite the exact action the sentence beside it advises against
        // — and would feed the burst that caused the 429. A test throwing a generic exception never
        // reaches this branch and stays green whatever this branch does.
        var cut = RenderWith(new RateLimitedClient());

        Assert.Contains("for mange forespørsler", cut.Find("[role='alert']").TextContent);
        Assert.Empty(RetryButtons(cut));
    }

    [Fact]
    public void Retry_WhenARateLimitFollowsAFailureThatOfferedOne_ThenTheButtonIsInertRatherThanGone()
    {
        // The 429 arriving over a button already on screen. It cannot leave — that is the focus
        // rule below — so it goes inert instead, and pressing it sends nothing.
        var client = RetryClient(failSearch: true);
        var cut = RenderWith(client);

        client.FailSearch = false;
        client.RateLimitSearch = true;
        Retry(cut, RetryRows).Click();

        var button = Retry(cut, RetryRows);
        var calls = client.SearchCalls;

        Assert.Contains("for mange forespørsler", cut.Find("[role='alert']").TextContent);
        Assert.Equal("true", button.GetAttribute("aria-disabled"));

        button.Click();

        Assert.Equal(calls, client.SearchCalls); // inert: no request went out
    }

    [Fact]
    public void Retry_WhenAPageTurnFailed_ThenItAsksForThatPageAgainAndNotForWhatIsInTheBox()
    {
        // The trap the whole handler exists for. Wiring the button to SearchAsync passes a test
        // that only ever fails the first search, and throws away both the reader's position and the
        // query the rows came from: the box holds text that was never submitted, and every caller
        // that fails has already rolled the page back to the one still on screen.
        var client = RetryClient();
        var cut = RenderWith(client, b => b.Add(c => c.Search, "tale"));

        Next(cut).Click(); // page 2, which arrives

        client.FailSearch = true;
        Next(cut).Click(); // page 3, which does not

        cut.Find(".searchbox__freetext").Change("noe helt annet");

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        Assert.Equal(3, client.LastPage);
        Assert.Equal("tale", client.LastSearch);
        Assert.Equal("3/13", Position(cut));
        Assert.Empty(AlertMessages(cut));
    }

    [Fact]
    public void Retry_WhenASortFailed_ThenItAsksForTheOrderThatFailedRatherThanTheOneOnScreen()
    {
        // Same trap one control along, and the reason the request is captured rather than read back
        // off the fields: a failed sort rolls the order back, so a retry built from _sort would
        // fetch the ordering the reader was already looking at and report success for it.
        var client = RetryClient();
        var cut = RenderWith(client);

        client.FailSearch = true;
        ClickSort(cut, "Kilde");

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        Assert.Equal(SortField.Kilde, client.LastSort);
        Assert.Empty(AlertMessages(cut));
    }

    [Fact]
    public void Retry_WhenADirectionReversalFailed_ThenItAsksForThatDirectionAndTellsTheHostSo()
    {
        // The other half of the captured request, and the one a retry built off the fields would
        // get wrong without any test noticing: a second click on the active column reverses to
        // descending, and the failure rolls the direction back to ascending — so _direction names
        // the order still on screen, not the order the reader asked for. The host was told the
        // rolled-back value too, so it is holding ascending until this retry says otherwise.
        var raised = new List<string>();
        SortDirection? direction = null;
        var client = RetryClient();

        var cut = RenderWith(client, b => b
            .Add(c => c.SortChanged, _ => raised.Add("sort"))
            .Add(c => c.DirectionChanged, d => { direction = d; raised.Add("direction"); }));

        ClickSort(cut, "Kilde");   // ascending, which arrives

        raised.Clear();

        client.FailSearch = true;
        ClickSort(cut, "Kilde");   // its reversal, which does not

        Assert.Empty(raised); // the rollback said nothing, so the host still has ascending

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        Assert.Equal(SortField.Kilde, client.LastSort);
        Assert.Equal(SortDirection.Descending, client.LastDirection);

        // The field never moved — the host was told it two clicks ago and this request kept it.
        Assert.Equal(["direction"], raised);
        Assert.Equal(SortDirection.Descending, direction);
        Assert.Empty(AlertMessages(cut));
    }

    [Fact]
    public void Retry_WhenAFilterChangeFailed_ThenTheCountsAndThePagerFollowTheFilterThatWentOut()
    {
        // The third caller that can leave a failed request behind, and the only one where the
        // filter half of it matters. Two things a retried narrowing has to bring with it: the
        // counts, which are cross-filtered and would otherwise go on describing the selection the
        // reader left; and the pager flag, which the narrowing cleared on its way to page one and
        // its rollback put back, leaving "Side 1 av 1" between two inert buttons over a result the
        // same narrowing would have hidden it for on the first attempt.
        var client = RetryClient(filtered: ResultPage(4));
        var cut = RenderWith(client);

        Next(cut).Click(); // page 2, so the pager is on screen by the reader's own doing

        var facetCalls = client.FacetCalls;

        client.FailSearch = true;
        ClickFacet(cut, "Dødsårsaksregisteret");

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        Assert.Equal(1, client.SearchFilter!.ActiveCount);
        Assert.Equal(1, client.LastPage);
        Assert.Equal(facetCalls + 1, client.FacetCalls);
        Assert.Equal(client.SearchFilter, client.FacetFilter);
        Assert.Empty(AlertMessages(cut));
        Assert.Empty(cut.FindAll("div.munin-explorer-pagination"));
    }

    [Fact]
    public void Retry_WhenASubmittedSearchFailed_ThenTheCountsFollowTheTermThatFinallyWentOut()
    {
        // The scenario the change is named for, and the second of the three things that move the
        // counts: they are cross-filtered against the query as well as the filter, so a retried
        // search that leaves them alone leaves every number describing the term the reader typed
        // over — with a panel that says nothing about being stale, because that message belongs to
        // the facets' own failure and this was the rows'.
        var client = RetryClient();
        var cut = RenderWith(client);

        client.FailSearch = true;
        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        var facetCalls = client.FacetCalls;

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        Assert.Equal("svelging", client.LastSearch);
        Assert.Equal(facetCalls + 1, client.FacetCalls);
        Assert.Equal("svelging", client.FacetSearch);
        Assert.Empty(AlertMessages(cut));
    }

    [Fact]
    public void Retry_WhenTheFirstLoadFailed_ThenTheFilterPanelArrivesWithTheRows()
    {
        // The worst case of not refreshing the counts: OnInitializedAsync never asked for them, so
        // _facets is null and the whole fieldset is off the page. Rows without filters, silently,
        // with nothing to say so and no way back short of submitting a fresh search — which is the
        // page reload this change exists to remove.
        var client = RetryClient(failSearch: true);
        var cut = RenderWith(client);

        Assert.Empty(cut.FindAll("fieldset.munin-explorer-filters"));

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        Assert.NotEmpty(cut.FindAll("ul.munin-explorer-data-list > li"));
        Assert.Single(cut.FindAll("fieldset.munin-explorer-filters"));
        Assert.Empty(AlertMessages(cut));
    }

    [Fact]
    public void Retry_WhenASortFailed_ThenTheHostIsToldTheFieldThatFinallyTookEffect()
    {
        // The failure rolled the order back and told the host nothing, so the host is holding the
        // order that is still on screen. Without these callbacks a host mirroring sort into its URL
        // keeps a URL that reopens the list in the wrong order — and every assertion about the
        // request that went out stays green, because none of them looks at what was raised.
        var raised = new List<string>();
        SortField? sort = null;
        var client = RetryClient();

        var cut = RenderWith(client, b => b
            .Add(c => c.SortChanged, f => { sort = f; raised.Add("sort"); })
            .Add(c => c.DirectionChanged, _ => raised.Add("direction")));

        client.FailSearch = true;
        ClickSort(cut, "Kilde");

        Assert.Empty(raised); // the failure rolled it back and said nothing

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        // The field, and only the field: a first sort starts ascending, which is what the host was
        // handed at mount and has been holding ever since.
        Assert.Equal(["sort"], raised);
        Assert.Equal(SortField.Kilde, sort);
    }

    [Fact]
    public void Retry_WhenAPageTurnFailed_ThenTheHostIsToldThePageMovedAndNothingElse()
    {
        // The opposite regression, and the one a blanket four-callback ending causes: GoToPageAsync
        // deliberately raises the page alone, so a retried page turn that also raises sort,
        // direction and filter hands a host that navigates or pushes history on them three entries
        // for values it was already holding and this request never touched.
        var raised = new List<string>();
        var client = RetryClient();

        var cut = RenderWith(client, b => b
            .Add(c => c.SortChanged, _ => raised.Add("sort"))
            .Add(c => c.DirectionChanged, _ => raised.Add("direction"))
            .Add(c => c.FilterChanged, _ => raised.Add("filter"))
            .Add(c => c.PageChanged, _ => raised.Add("page")));

        raised.Clear(); // the mount echoes the page it was given

        client.FailSearch = true;
        Next(cut).Click();

        raised.Clear();

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        Assert.Equal(["page"], raised);
    }

    [Fact]
    public void Retry_WhenItSucceeds_ThenTheButtonStaysInTheDocumentInsteadOfLeavingWithTheMessage()
    {
        // A successful retry clears the message, and the button belongs to the message. Removing it
        // would take the element the reader has just pressed — and is therefore focused — out of the
        // document, dropping focus to <body> and sending a keyboard user back to the top of
        // helsedata's page. The same failure the pager's buttons and Fjern alle filtre refuse the same way.
        //
        // bUnit reparses the markup on every render, so document.activeElement cannot be inspected
        // across one here. What is pinned instead is the condition focus survives on: the pressed
        // element is still in the document, and inert rather than disabled — the attribute would
        // drop focus without removing anything.
        var client = RetryClient(failSearch: true);
        var cut = RenderWith(client);

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        var button = Retry(cut, RetryRows);

        Assert.Equal("true", button.GetAttribute("aria-disabled"));
        Assert.False(button.HasAttribute("disabled"));
    }

    [Fact]
    public void Retry_WhenTheButtonIsShown_ThenItsClassNamesAreOnesSomeStylesheetActuallyDefines()
    {
        // Every other sweep in this file renders a page with nothing wrong, so the one control that
        // exists only after a failure is past all of them.
        var cut = RenderWith(RetryClient(failSearch: true));

        Assert.Equal(RetryRows, Assert.Single(RetryButtons(cut)).TextContent);
        Assert.Equal([], HostClassNames.Orphans(HostClassNames.Of(cut.FindAll("[class]"))));
    }

    [Fact]
    public void Retry_WhenALaterFetchSucceedsOnItsOwn_ThenTheDeadOfferLeavesTheRegion()
    {
        // The region is aria-atomic, so everything in it is announced together. A button kept for
        // good is read out beside every failure after it — "Tallene kan være utdaterte … Prøv søket
        // på nytt Prøv filtrene på nytt", one live offer and one dead one with nothing but
        // aria-disabled telling them apart. So it stays only until the next fetch someone started
        // elsewhere comes back, which is long enough for the press that kept it to hold its focus.
        var client = RetryClient();
        var cut = RenderWith(client);

        client.FailSearch = true;
        Next(cut).Click();

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        Assert.Equal(RetryRows, Assert.Single(RetryButtons(cut)).TextContent);

        client.FailFacets = true;
        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.Contains("Tallene kan være utdaterte", cut.Find("[role='alert']").TextContent);
        Assert.Equal(RetryFacets, Assert.Single(RetryButtons(cut)).TextContent);
    }

    [Fact]
    public void Retry_WhenALaterFetchIsRateLimited_ThenTheDeadOfferLeavesRatherThanSittingBesideVentLitt()
    {
        // A 429 is neither a success nor a failure that can be retried, so an offer already
        // answered survives it unless this branch clears it too — and the atomic region then reads
        // the wait instruction and a dead button out as one utterance, which is the exact
        // re-announcement clearing it on success exists to stop. No focus argument keeps it here:
        // the reader's finger is on whatever control started the fetch that got throttled.
        var client = RetryClient();
        var cut = RenderWith(client);

        client.FailSearch = true;
        Next(cut).Click();

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        client.RateLimitSearch = true;
        cut.Find(".searchbox__freetext").Change("svelging");
        cut.Find("form").Submit();

        Assert.Contains("for mange forespørsler", cut.Find("[role='alert']").TextContent);
        Assert.Empty(RetryButtons(cut));
    }

    [Fact]
    public void Retry_WhenTheButtonIsInert_ThenItCarriesTheNameThatDrawsItThatWay()
    {
        // aria-disabled says it to a screen reader and to nobody else. The pager and the filter
        // panel are drawn inert by rules scoped to their containers; this button's container is the
        // alert region, which carries no class, so neither rule reaches it and it needs its own
        // name. Without one a sighted reader presses a normal-looking ghost button that does
        // nothing — the exact failure the aria-disabled styling exists to prevent.
        var client = RetryClient(failSearch: true);
        var cut = RenderWith(client);

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        var button = Retry(cut, RetryRows);

        Assert.Equal("true", button.GetAttribute("aria-disabled"));
        Assert.Contains("munin-explorer-retry", button.ClassName!.Split(' '));
    }

    [Fact]
    public void Retry_WhenNothingHasFailed_ThenThereIsNoRetryButtonAndTheRegionIsStillEmpty()
    {
        // The container is deliberately always present and empty. A retry button parked in it would
        // be furniture on every page that has nothing to report, and would make the region announce
        // something the first time anything else changed inside it.
        var cut = RenderWith(RetryClient());

        Assert.Empty(RetryButtons(cut));
        Assert.Equal(string.Empty, cut.Find("[role='alert']").TextContent.Trim());
    }

    [Fact]
    public void Retry_WhenTheFacetRefreshFails_ThenItsOwnButtonRefreshesTheCountsAndNothingElse()
    {
        // The facets fail on their own request and clear their own message, so a handler shared
        // with the rows would answer this sentence by re-fetching a list nobody said was wrong.
        var client = RetryClient();
        var cut = RenderWith(client);

        client.FailFacets = true;
        ClickFacet(cut, "Dødsårsaksregisteret");

        Assert.Contains("Tallene kan være utdaterte", cut.Find("[role='alert']").TextContent);

        var searchCalls = client.SearchCalls;
        var facetCalls = client.FacetCalls;

        client.FailFacets = false;
        Retry(cut, RetryFacets).Click();

        Assert.Equal(facetCalls + 1, client.FacetCalls);
        Assert.Equal(searchCalls, client.SearchCalls); // the rows were never in doubt
        Assert.Empty(AlertMessages(cut));
    }

    [Fact]
    public void Retry_WhenBothFailuresAreReported_ThenEachSentenceHasItsOwnButtonAndItsOwnRequest()
    {
        // Both messages share one assertive region, so both buttons land in it together. Two
        // reading "Prøv igjen" would be two identical offers with nothing to choose between them,
        // and one button for both would clear one sentence with the answer to the other question.
        var client = RetryClient();
        var cut = RenderWith(client);

        client.FailFacets = true;
        ClickFacet(cut, "Dødsårsaksregisteret");

        client.FailSearch = true;
        Next(cut).Click();

        var buttons = RetryButtons(cut);

        Assert.Equal(2, buttons.Count);
        Assert.Equal(RetryRows, buttons[0].TextContent);
        Assert.Equal(RetryFacets, buttons[1].TextContent);
        Assert.Equal(2, AlertMessages(cut).Count);

        var facetCalls = client.FacetCalls;

        client.FailSearch = false;
        Retry(cut, RetryRows).Click();

        // The rows came back; the counts are still stale and still say so, in their own sentence.
        Assert.Equal(facetCalls, client.FacetCalls);
        Assert.DoesNotContain("Kunne ikke hente variabler", cut.Find("[role='alert']").TextContent);
        Assert.Contains("Tallene kan være utdaterte", cut.Find("[role='alert']").TextContent);

        var searchCalls = client.SearchCalls;

        client.FailFacets = false;
        Retry(cut, RetryFacets).Click();

        Assert.Equal(searchCalls, client.SearchCalls);
        Assert.Empty(AlertMessages(cut));
    }

    [Fact]
    public void Retry_WhenTheLanguageIsEn_ThenTheButtonsAreInEnglishToo()
    {
        // The reader parameter decides, not the machine's culture — and a button left in Norwegian
        // beside an English sentence is the half-translated release the parity guard cannot see,
        // because both languages would have a string and only one of them would be rendered.
        var client = RetryClient();
        var cut = RenderWith(client, b => b.Add(c => c.Language, "en"));

        client.FailFacets = true;
        ClickFacet(cut, "Dødsårsaksregisteret");

        client.FailSearch = true;
        Next(cut).Click();

        var buttons = RetryButtons(cut);

        Assert.Equal(2, buttons.Count);
        Assert.Equal("Try the search again", buttons[0].TextContent);
        Assert.Equal("Try the filters again", buttons[1].TextContent);
    }

    [Fact]
    public void Facet_WhenAValueHasNoName_ThenItsCheckboxIsNamedRatherThanLeftAsACount()
    {
        // A facet value's label IS its checkbox's accessible name, so an unnamed kilde announced as
        // "(30)". The kodeverk and instrument facets below already fall back this way; four of
        // their siblings did not. (Fhi.Metadata-w13lk)
        var facets = Facets() with
        {
            Kilder = [new() { Id = Dodsarsak, Name = "", ShortName = "DAR", Count = 30 }],
            Variabelgrupper = [new() { Id = Bakgrunn, Name = "", Count = 7 }]
        };

        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")), facets));

        var names = cut.FindAll(".munin-explorer-filters li > label input[type=checkbox]")
            .Select(AccessibleName.Of)
            .ToList();

        Assert.Contains(names, n => n.Contains("DAR", StringComparison.Ordinal));
        Assert.Contains(names, n => n.Contains("Ikke oppgitt", StringComparison.Ordinal));
    }

    [Fact]
    public void Facet_WhenAnAdministrativtKodeverkHasNoName_ThenItsCheckboxIsNamedWithItsOid()
    {
        // The OID rather than the "Ikke oppgitt" its siblings above fall back to, because it is the
        // value the filter sends and it tells two unresolved kodeverk apart. No row in filters.json
        // is nameless any more, so nothing else reaches this branch. (Fhi.Metadata-c7bb6)
        var facets = Facets() with
        {
            AdministrativtKodeverk = [new() { Oid = "8485", Name = null, Count = 2 }]
        };

        var cut = RenderWith(new FilteringClient(OnePage(Variable("1. Tale", "KODE")), facets));

        Assert.Equal("8485 (2)", AccessibleName.Of(FacetBox(cut, "8485")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void About_WhenKommentarAndTheDescriptionHoldBoldAndLists_ThenTheFlagDecidesWhetherTheyAreElements(bool on)
    {
        // The row panel draws Kommentar through Rows and the description through its own span.
        Services.AddSingleton(new CatalogueFormattingSwitch(on));

        var id = Guid.NewGuid();
        var detail = Detail(id) with
        {
            Description = "Hvordan er **talen**?\n- tydelig",
            PropertyMetadata =
            [
                new()
                {
                    Key = "Kommentar",
                    Type = "Text",
                    SortOrder = 50,
                    DisplayNameTranslations = new Dictionary<string, string> { ["no"] = "Kommentar" },
                },
            ],
            AdditionalProperties = new Dictionary<string, string?> { ["Kommentar"] = CatalogueFormattingTest.BarnetsHelseKommentar },
        };
        var cut = RenderWith(new DetailClient(OnePage(Row(id, "1. Tale"))).Knows(detail));

        Toggles(cut)[0].Click();

        var about = ShowAbout(cut);
        var lists = about.QuerySelectorAll($".{CatalogueMarkdown.ListClass}");

        Assert.Equal(on ? 4 : 0, lists.Length);
        Assert.Equal(on ? 4 : 0, about.QuerySelectorAll("strong").Length);
        Assert.All(lists, list => Assert.Null(list.Closest("span")));
        Assert.Equal(!on, about.TextContent.Contains("**kodeblokker**", StringComparison.Ordinal));
    }
}
