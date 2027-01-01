using System.Net;
using System.Text.Json;
using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// The MeSH condition in avansert søk and its term picker, behind MuninExplorer:Features:MeshSearch (Fhi.Metadata-ipok2.16).
public class MeshSearchTest : ExplorerTestContext
{
    private static readonly IReadOnlyList<ConditionField> DefaultFields =
        JsonSerializer.Deserialize<IReadOnlyList<ConditionField>>(TestData.Read("vilkar.json"), MuninExplorerClient.Json)!;

    private static readonly ConditionField Mesh = new()
    {
        Field = "mesh",
        Type = ConditionField.MeshType,
        Operators = ["erEnAv", "erIkkeEnAv"]
    };

    private static readonly MeshTerm Diabetes = new()
    {
        DescriptorId = "D003920",
        Name = "Diabetes mellitus",
        EnglishName = "Diabetes Mellitus",
        HasNorwegianName = true
    };

    private static readonly MeshTerm TypeTwo = new()
    {
        DescriptorId = "D003924",
        Name = "Diabetes mellitus type 2",
        EnglishName = "Diabetes Mellitus, Type 2",
        HasNorwegianName = true
    };

    private static readonly MeshTerm Complications = new()
    {
        DescriptorId = "D048909",
        Name = "Diabetes Complications",
        EnglishName = "Diabetes Complications",
        HasNorwegianName = false
    };

    private const string Attribution = "MeSH (Medical Subject Headings) er fra U.S. National Library of Medicine.";

    private sealed class MeshClient : EmptyMuninExplorerClient
    {
        public List<VariableFilter?> Searches { get; } = [];

        public List<IReadOnlyCollection<string>?> FieldCalls { get; } = [];

        public List<(string Text, int Limit)> TermSearches { get; } = [];

        public IReadOnlyList<MeshTerm> Terms { get; init; } = [Diabetes, TypeTwo, Complications];

        public bool FailTermSearch { get; init; }

        public bool ThrottleTermSearch { get; init; }

        public bool ListMeshUnasked { get; init; }

        public TaskCompletionSource? HeldTermSearch { get; set; }

        // Per call, in order: the n-th term search waits on the n-th source, so two searches can land out of order.
        // Built without RunContinuationsAsynchronously on purpose: a release runs the held search inside the releasing call.
        public List<TaskCompletionSource> HeldInTurn { get; } = [];

        public bool FailFields { get; init; }

        public override Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(CancellationToken cancellationToken = default)
        {
            FieldCalls.Add(null);
            return FailFields
                ? Task.FromException<IReadOnlyList<ConditionField>>(new HttpRequestException("503"))
                : Task.FromResult<IReadOnlyList<ConditionField>>(ListMeshUnasked ? [.. DefaultFields, Mesh] : DefaultFields);
        }

        // As Munin answers: mesh only when asked for.
        public override Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(
            IReadOnlyCollection<string> optInFields, CancellationToken cancellationToken = default)
        {
            FieldCalls.Add(optInFields);
            return FailFields
                ? Task.FromException<IReadOnlyList<ConditionField>>(new HttpRequestException("503"))
                : Task.FromResult<IReadOnlyList<ConditionField>>(optInFields.Contains("mesh") ? [.. DefaultFields, Mesh] : DefaultFields);
        }

        public override async Task<IReadOnlyList<MeshTerm>> SearchMeshTermsAsync(string text, int limit = 20, CancellationToken cancellationToken = default)
        {
            TermSearches.Add((text, limit));
            if (HeldTermSearch is { } held)
            {
                await held.Task;
            }

            if (TermSearches.Count <= HeldInTurn.Count)
            {
                await HeldInTurn[TermSearches.Count - 1].Task;
            }

            if (FailTermSearch)
            {
                throw new HttpRequestException("503");
            }

            if (ThrottleTermSearch)
            {
                throw new MuninExplorerRateLimitedException();
            }

            return [.. Terms.Where(t => string.Equals(t.DescriptorId, text, StringComparison.OrdinalIgnoreCase)
                || t.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase)).Take(limit)];
        }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Searches.Add(filter);
            return Task.FromResult(new Page<VariableSummary>
            {
                Items = [new VariableSummary { Id = Guid.NewGuid(), Code = "V_A", PreferredTerm = "Blodsukker" }],
                TotalCount = 1,
                PageNumber = 1,
                Size = 25,
                TotalPages = 1
            });
        }
    }

    private IRenderedComponent<VariableSearch> RenderWith(
        MeshClient client, bool mesh = true, bool advanced = true, VariableFilter? filter = null,
        Action<VariableFilter>? changed = null, string language = "no")
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton(new AdvancedSearchSwitch(advanced));
        Services.AddSingleton(new MeshSearchSwitch(mesh));
        return Render<VariableSearch>(b =>
        {
            b.Add(c => c.Filter, filter);
            b.Add(c => c.Language, language);
            if (changed is not null)
            {
                b.Add(c => c.FilterChanged, changed);
            }
        });
    }

    private static IElement? Toggle(IRenderedComponent<VariableSearch> cut) =>
        cut.FindAll("button[aria-expanded]").FirstOrDefault(b => b.TextContent.StartsWith("Avansert søk", StringComparison.Ordinal)
            || b.TextContent.StartsWith("Advanced search", StringComparison.Ordinal));

    private static IElement Button(IRenderedComponent<VariableSearch> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text);

    private static IReadOnlyList<IElement> Rows(IRenderedComponent<VariableSearch> cut, string legend = "Betingelse") =>
        cut.FindAll("fieldset fieldset").Where(f => f.QuerySelector("legend")?.TextContent.StartsWith(legend, StringComparison.Ordinal) == true).ToList();

    private static IReadOnlyList<IElement> Boxes(IRenderedComponent<VariableSearch> cut, int row = 0) =>
        Rows(cut)[row].QuerySelectorAll("input[type=checkbox]").ToList();

    // The row's own fieldset of terms, by its legend: a descendant selector would also match the row's own labels.
    private static IReadOnlyList<string> TermLabels(IRenderedComponent<VariableSearch> cut, string legend = "Emneord") =>
        Rows(cut)[0].QuerySelectorAll("fieldset").Single(f => f.QuerySelector("legend")?.TextContent == legend)
            .QuerySelectorAll("label").Select(l => l.TextContent.Trim()).ToList();

    private static SearchCondition Condition(string text) =>
        SearchCondition.TryParse(text, out var condition) ? condition : throw new ArgumentException(text);

    /// <summary>Open the form, make row <paramref name="row"/> a MeSH row and search it for <paramref name="text"/>.</summary>
    private static void SearchTerms(IRenderedComponent<VariableSearch> cut, string text, int row = 0)
    {
        if (Rows(cut).Count == 0)
        {
            cut.WaitForAssertion(() => Assert.NotNull(Toggle(cut)));
            cut.Act(() => Toggle(cut)!.Click());
            cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));
        }

        // A row just added with «Legg til betingelse» may not have rendered yet.
        cut.WaitForAssertion(() => Assert.True(Rows(cut).Count > row, $"row {row} has not rendered"));
        cut.Act(() => Rows(cut)[row].QuerySelectorAll("select")[0].Change("mesh"));
        cut.WaitForAssertion(() => Assert.NotNull(Rows(cut)[row].QuerySelector("input[type=search]")));
        cut.Act(() => Rows(cut)[row].QuerySelector("input[type=search]")!.Change(text));
        cut.Act(() => Rows(cut)[row].QuerySelector("form")!.Submit());
    }

    // --- The contract and the client ---

    [Theory]
    [InlineData("D003920", true)]
    [InlineData("d003920,D000000001", true)]
    [InlineData("D00392", false)]
    [InlineData("C003920", false)]
    [InlineData("D003920,diabetes", false)]
    [InlineData(" , ", false)]
    public void Accepts_WhenAMeshValueIsChecked_ThenOnlyDescriptorIdsPass(string value, bool accepted) =>
        Assert.Equal(accepted, Mesh.Accepts(new SearchCondition("mesh", "erEnAv", value)));

    [Theory]
    [InlineData(SearchCondition.MaxCodes, true)]
    [InlineData(SearchCondition.MaxCodes + 1, false)]
    public void Accepts_WhenTheIdsAreAtOrPastTheirCap_ThenOnlyTheCapPasses(int count, bool accepted) =>
        Assert.Equal(accepted, Mesh.Accepts(new SearchCondition("mesh", "erEnAv",
            string.Join(',', Enumerable.Range(0, count).Select(i => $"D{i:000000}")))));

    [Fact]
    public void Accepts_WhenTheOperatorIsNotTheFields_ThenItIsRefused() =>
        Assert.False(Mesh.Accepts(new SearchCondition("mesh", "harAlle", "D003920")));

    [Fact]
    public async Task GetConditionFieldsAsync_WhenMeshIsAskedFor_ThenTheRouteGetsFelter()
    {
        var handler = StubHttpHandler.Ok(TestData.Read("vilkar.json"));
        var client = new MuninExplorerClient(new HttpClient(handler) { BaseAddress = new Uri("https://runa.munin.skytest.fhi.no/") });

        await client.GetConditionFieldsAsync(["mesh"]);

        Assert.Equal("/api/explorer/variables/vilkar", handler.LastUri?.AbsolutePath);
        Assert.Equal("?felter=mesh", handler.LastUri?.Query);
    }

    [Fact]
    public async Task SearchMeshTermsAsync_WhenTheApiAnswers_ThenTheTermsAreReadFromItsRoute()
    {
        var handler = StubHttpHandler.Ok(
            """[{"deskriptorId":"D048909","navn":"Diabetes Complications","navnEngelsk":"Diabetes Complications","harNorskNavn":false}]""");
        var client = new MuninExplorerClient(new HttpClient(handler) { BaseAddress = new Uri("https://runa.munin.skytest.fhi.no/") });

        var terms = await client.SearchMeshTermsAsync("diabetes & co", 500);

        Assert.Equal("/api/explorer/mesh/search", handler.LastUri?.AbsolutePath);
        Assert.Equal("?q=diabetes%20%26%20co&limit=50", handler.LastUri?.Query);
        Assert.Equal(Complications, Assert.Single(terms));
    }

    [Fact]
    public async Task SearchMeshTermsAsync_WhenTheApiAnswers_ThenEachWireNameLandsInItsOwnProperty()
    {
        // Distinct values per property, and harNorskNavn true against the default false, so a swapped name fails.
        var handler = StubHttpHandler.Ok(
            """[{"deskriptorId":"D003920","navn":"Diabetes mellitus","navnEngelsk":"Diabetes Mellitus","harNorskNavn":true}]""");
        var client = new MuninExplorerClient(new HttpClient(handler) { BaseAddress = new Uri("https://runa.munin.skytest.fhi.no/") });

        var term = Assert.Single(await client.SearchMeshTermsAsync("D003920"));

        Assert.Equal("D003920", term.DescriptorId);
        Assert.Equal("Diabetes mellitus", term.Name);
        Assert.Equal("Diabetes Mellitus", term.EnglishName);
        Assert.True(term.HasNorwegianName);
    }

    [Fact]
    public void ConditionField_WhenTheApiListsMesh_ThenItIsReadAsAMeshField()
    {
        var field = Assert.Single(JsonSerializer.Deserialize<IReadOnlyList<ConditionField>>(
            """[{"felt":"mesh","type":"emneord","operators":["erEnAv","erIkkeEnAv"],"options":null}]""", MuninExplorerClient.Json)!);

        Assert.True(field.IsMesh);
        Assert.False(field.IsCodeList);
        Assert.True(field.Accepts(new SearchCondition("mesh", "erEnAv", "D003920")));
    }

    [Theory]
    [InlineData(new string[0], "")]
    [InlineData(new[] { "mesh", "annet felt" }, "?felter=mesh&felter=annet%20felt")]
    public async Task GetConditionFieldsAsync_WhenOptInFieldsAreGiven_ThenEachIsOneFelter(string[] optIn, string query)
    {
        var handler = StubHttpHandler.Ok(TestData.Read("vilkar.json"));
        var client = new MuninExplorerClient(new HttpClient(handler) { BaseAddress = new Uri("https://runa.munin.skytest.fhi.no/") });

        await client.GetConditionFieldsAsync(optIn);

        Assert.Equal(query, handler.LastUri?.Query);
    }

    [Fact]
    public async Task GetConditionFieldsAsync_WhenTheApiPredatesAvansertSokAndMeshIsAsked_ThenTheListIsEmpty()
    {
        var client = new MuninExplorerClient(new HttpClient(StubHttpHandler.Status(HttpStatusCode.NotFound))
        {
            BaseAddress = new Uri("https://runa.munin.skytest.fhi.no/")
        });

        Assert.Empty(await client.GetConditionFieldsAsync(["mesh"]));
    }

    [Fact]
    public async Task SearchMeshTermsAsync_WhenTheLimitIsBelowOne_ThenOneIsAsked()
    {
        var handler = StubHttpHandler.Ok("[]");
        var client = new MuninExplorerClient(new HttpClient(handler) { BaseAddress = new Uri("https://runa.munin.skytest.fhi.no/") });

        await client.SearchMeshTermsAsync("diabetes", 0);

        Assert.Equal("?q=diabetes&limit=1", handler.LastUri?.Query);
    }

    [Fact]
    public async Task SearchMeshTermsAsync_WhenTheApiPredatesTheRoute_ThenItThrowsSoThePickerSaysTheSearchFailed()
    {
        var client = new MuninExplorerClient(new HttpClient(StubHttpHandler.Status(HttpStatusCode.NotFound))
        {
            BaseAddress = new Uri("https://runa.munin.skytest.fhi.no/")
        });

        var thrown = await Assert.ThrowsAsync<HttpRequestException>(() => client.SearchMeshTermsAsync("diabetes"));

        Assert.Equal(HttpStatusCode.NotFound, thrown.StatusCode);
    }

    // --- The switch ---

    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    [InlineData("yes", false)]
    public void AddMuninExplorer_WhenTheConfigurationOverloadsSectionHasTheKey_ThenMeshSearchFollowsIt(string? value, bool on)
    {
        var settings = new Dictionary<string, string?> { ["MuninExplorer:ApiBaseUrl"] = "https://explorer.munin.skytest.fhi.no" };
        if (value is not null)
        {
            settings["MuninExplorer:Features:MeshSearch"] = value;
        }

        var provider = new ServiceCollection()
            .AddMuninExplorer(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .BuildServiceProvider();

        Assert.Equal(on, provider.GetRequiredService<MeshSearchSwitch>().On);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    public void AddMuninExplorer_WhenTheDelegateOverloadsHostHasTheKey_ThenMeshSearchFollowsIt(string? value, bool on)
    {
        var services = new ServiceCollection();
        var settings = new Dictionary<string, string?>();
        if (value is not null)
        {
            settings["MuninExplorer:Features:MeshSearch"] = value;
        }

        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        var provider = services.AddMuninExplorer(o => o.ApiBaseUrl = "https://explorer.munin.skytest.fhi.no").BuildServiceProvider();

        Assert.Equal(on, provider.GetRequiredService<MeshSearchSwitch>().On);
    }

    [Fact]
    public void AddMuninExplorer_WhenTheDelegateSetsMeshSearch_ThenItWinsOverTheKey()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["MuninExplorer:Features:MeshSearch"] = "true" }).Build());

        var provider = services.AddMuninExplorer(o =>
        {
            o.ApiBaseUrl = "https://explorer.munin.skytest.fhi.no";
            o.Features.MeshSearch = false;
        }).BuildServiceProvider();

        Assert.False(provider.GetRequiredService<MeshSearchSwitch>().On);
    }

    // --- The flag off ---

    [Fact]
    public void Open_WhenTheFlagIsOff_ThenMuninsDefaultFieldsAreAskedForAndMeshIsNotOffered()
    {
        // Acceptance 2: the RCL does not ask Munin for the mesh field.
        var client = new MeshClient();
        var cut = RenderWith(client, mesh: false);
        cut.WaitForAssertion(() => Assert.NotNull(Toggle(cut)));

        cut.Act(() => Toggle(cut)!.Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));

        Assert.All(client.FieldCalls, Assert.Null);
        Assert.DoesNotContain(Rows(cut)[0].QuerySelectorAll("select")[0].QuerySelectorAll("option"), o => o.GetAttribute("value") == "mesh");
        Assert.DoesNotContain(Attribution, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_WhenTheFlagIsOffAndALinkCarriesAMeshCondition_ThenItIsDroppedAndTheHostIsTold()
    {
        VariableFilter? reported = null;
        var client = new MeshClient();
        var cut = RenderWith(client, mesh: false,
            filter: new VariableFilter { Conditions = [Condition("navn:inneholder:blod"), Condition("mesh:erEnAv:D003920")] },
            changed: f => reported = f);

        cut.WaitForAssertion(() => Assert.NotEmpty(client.Searches));

        Assert.Equal([Condition("navn:inneholder:blod")], client.Searches[0]!.Conditions);
        Assert.Equal([Condition("navn:inneholder:blod")], reported!.Conditions);
        Assert.Empty(client.TermSearches);
    }

    [Fact]
    public void Render_WhenTheFlagIsOffAndTheFieldsCallFails_ThenALinksMeshConditionIsStillDropped()
    {
        // A failed fields call keeps a link's conditions unjudged; a mesh one must still go with the flag off.
        VariableFilter? reported = null;
        var client = new MeshClient { FailFields = true };
        var cut = RenderWith(client, mesh: false,
            filter: new VariableFilter { Conditions = [Condition("navn:inneholder:blod"), Condition("mesh:erEnAv:D003920")] },
            changed: f => reported = f);

        cut.WaitForAssertion(() => Assert.NotEmpty(client.Searches));

        Assert.Equal([Condition("navn:inneholder:blod")], client.Searches[0]!.Conditions);
        Assert.Equal([Condition("navn:inneholder:blod")], reported!.Conditions);
    }

    [Fact]
    public void Render_WhenTheFlagIsOnAndTheFieldsCallFails_ThenALinksMeshTermsStillKeepTheBudget()
    {
        var first = string.Join(',', Enumerable.Range(0, SearchCondition.MaxCodes).Select(i => $"D{i:000000}"));
        var client = new MeshClient { FailFields = true };
        var cut = RenderWith(client, filter: new VariableFilter
        {
            Conditions = [Condition($"mesh:erEnAv:{first}"), Condition("mesh:erIkkeEnAv:D999999")]
        });

        cut.WaitForAssertion(() => Assert.NotEmpty(client.Searches));

        Assert.Equal([Condition($"mesh:erEnAv:{first}")], client.Searches[0]!.Conditions);
    }

    [Fact]
    public void Open_WhenTheFlagIsOffAndAClientListsMeshUnasked_ThenMeshIsStillNotOffered()
    {
        var client = new MeshClient { ListMeshUnasked = true };
        var cut = RenderWith(client, mesh: false);
        cut.WaitForAssertion(() => Assert.NotNull(Toggle(cut)));

        cut.Act(() => Toggle(cut)!.Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));

        Assert.DoesNotContain(Rows(cut)[0].QuerySelectorAll("select")[0].QuerySelectorAll("option"), o => o.GetAttribute("value") == "mesh");
    }

    [Fact]
    public void Render_WhenOnlyMeshSearchIsOn_ThenNothingOfAvansertSokIsDrawn()
    {
        var client = new MeshClient();
        var cut = RenderWith(client, advanced: false);

        cut.WaitForAssertion(() => Assert.NotEmpty(client.Searches));

        Assert.Null(Toggle(cut));
        Assert.Empty(client.FieldCalls);
    }

    // --- The picker ---

    [Fact]
    public void Open_WhenTheFlagIsOn_ThenMeshIsAskedForAndOfferedUnderItsName()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.NotNull(Toggle(cut)));

        cut.Act(() => Toggle(cut)!.Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));

        Assert.Equal(["mesh"], Assert.Single(client.FieldCalls));
        var option = Rows(cut)[0].QuerySelectorAll("option").Single(o => o.GetAttribute("value") == "mesh");
        Assert.Equal("Emneord (MeSH)", option.TextContent);
    }

    [Fact]
    public void Search_WhenTermsMatch_ThenEachIsABoxNamedByTheTermWithTheCreditBelow()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);

        SearchTerms(cut, " Diabetes ");

        cut.WaitForAssertion(() => Assert.Equal(3, Boxes(cut).Count));
        // One past the 20 shown, to tell a cut list from a whole one.
        Assert.Equal(("Diabetes", 21), Assert.Single(client.TermSearches));
        Assert.Contains("3 emneord passer.", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent, StringComparison.Ordinal);
        Assert.Equal(["Diabetes mellitus D003920", "Diabetes mellitus type 2 D003924", "Diabetes Complications D048909"], TermLabels(cut));
        Assert.Contains(Attribution, Rows(cut)[0].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Search_WhenATermHasNoNorwegianName_ThenItsEnglishNameIsMarkedEnglish()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);

        SearchTerms(cut, "Diabetes");

        cut.WaitForAssertion(() => Assert.Equal(3, Boxes(cut).Count));
        var spans = Rows(cut)[0].QuerySelectorAll("label > span:not(.caption)").Where(span => span.ParentElement!.QuerySelector("input[type=checkbox]") is not null).ToList();
        Assert.Null(spans[0].GetAttribute("lang"));
        Assert.Equal("en", spans[2].GetAttribute("lang"));
    }

    [Fact]
    public void Search_WhenTheReaderIsEnglish_ThenTheEnglishNamesAreShown()
    {
        var client = new MeshClient();
        var cut = RenderWith(client, language: "en");
        cut.WaitForAssertion(() => Assert.NotNull(Toggle(cut)));
        cut.Act(() => Toggle(cut)!.Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut, "Condition")));

        cut.Act(() => Rows(cut, "Condition")[0].QuerySelectorAll("select")[0].Change("mesh"));
        cut.Act(() => Rows(cut, "Condition")[0].QuerySelector("input[type=search]")!.Change("Diabetes"));
        cut.Act(() => Rows(cut, "Condition")[0].QuerySelector("form")!.Submit());

        cut.WaitForAssertion(() => Assert.Contains("Diabetes Mellitus, Type 2", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("MeSH (Medical Subject Headings) is from the U.S. National Library of Medicine. The Norwegian translation is from Helsebiblioteket (2019 edition).", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Subject heading (MeSH)", cut.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" d ")]
    public void Search_WhenTheTextIsUnderTwoCharacters_ThenTheApiIsNotAskedAndTheReaderIsTold(string text)
    {
        var client = new MeshClient();
        var cut = RenderWith(client);

        SearchTerms(cut, text);

        cut.WaitForAssertion(() => Assert.Contains("Skriv minst to tegn.", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent, StringComparison.Ordinal));
        Assert.Empty(client.TermSearches);
    }

    [Fact]
    public void Search_WhenTheApiIsThrottled_ThenTheReaderIsToldSoAndNoBoxIsDrawn()
    {
        var client = new MeshClient { ThrottleTermSearch = true };
        var cut = RenderWith(client);

        SearchTerms(cut, "Diabetes");

        cut.WaitForAssertion(() => Assert.Equal(Texts.For("no").RateLimitError, Rows(cut)[0].QuerySelector("[role=status]")!.TextContent.Trim()));
        Assert.Empty(Boxes(cut));
    }

    [Fact]
    public void Search_WhenTheTextIsTooShortAfterHits_ThenOnlyThePickedTermsStay()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);
        SearchTerms(cut, "Diabetes");
        cut.WaitForAssertion(() => Assert.Equal(3, Boxes(cut).Count));
        cut.Act(() => Boxes(cut)[1].Change(true));

        cut.Act(() => Rows(cut)[0].QuerySelector("input[type=search]")!.Change("d"));
        cut.Act(() => Rows(cut)[0].QuerySelector("form")!.Submit());

        cut.WaitForAssertion(() => Assert.Contains("Skriv minst to tegn.", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent, StringComparison.Ordinal));
        Assert.Equal(["Diabetes mellitus type 2 D003924"], TermLabels(cut));
    }

    [Fact]
    public void ChooseField_WhenARowWithAPickTurnsToAnotherFieldAndBack_ThenItStartsEmpty()
    {
        // Left behind, the pick would be applied by «Vis treff» with no box showing it.
        VariableFilter? reported = null;
        var client = new MeshClient();
        var cut = RenderWith(client, changed: f => reported = f);
        SearchTerms(cut, "Diabetes");
        cut.WaitForAssertion(() => Assert.Equal(3, Boxes(cut).Count));
        cut.Act(() => Boxes(cut)[0].Change(true));

        cut.Act(() => Rows(cut)[0].QuerySelectorAll("select")[0].Change("navn"));
        cut.Act(() => Rows(cut)[0].QuerySelectorAll("select")[0].Change("mesh"));

        Assert.Empty(Boxes(cut));
        Assert.Equal("", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent.Trim());
        Assert.Equal("", Rows(cut)[0].QuerySelector("input[type=search]")!.GetAttribute("value") ?? "");
        cut.Act(() => Button(cut, "Vis treff").Click());
        cut.WaitForAssertion(() => Assert.Equal("false", Toggle(cut)!.GetAttribute("aria-expanded")));
        Assert.DoesNotContain(reported?.Conditions ?? [], c => c.Field == "mesh");
    }

    [Fact]
    public void Search_WhenTheApiFails_ThenTheReaderIsToldAndNoBoxIsDrawn()
    {
        var client = new MeshClient { FailTermSearch = true };
        var cut = RenderWith(client);

        SearchTerms(cut, "Diabetes");

        cut.WaitForAssertion(() => Assert.Contains("Kunne ikke søke i emneordene", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent, StringComparison.Ordinal));
        Assert.Empty(Boxes(cut));
    }

    [Fact]
    public async Task Search_WhenTheFieldChangesAndBackBeforeTheAnswer_ThenTheLateAnswerIsDropped()
    {
        // No RunContinuationsAsynchronously, on purpose: the release below runs the held search inside its own call.
        var held = new TaskCompletionSource();
        var client = new MeshClient { HeldTermSearch = held };
        var cut = RenderWith(client);

        SearchTerms(cut, "Diabetes");
        cut.WaitForAssertion(() => Assert.Single(client.TermSearches));
        cut.Act(() => Rows(cut)[0].QuerySelectorAll("select")[0].Change("navn"));
        cut.Act(() => Rows(cut)[0].QuerySelectorAll("select")[0].Change("mesh"));
        // The held search's continuation runs inside this call, so the row is settled when it returns.
        await cut.InvokeAsync(held.SetResult);

        // The row was emptied for a new field since the search went out, so its answer has no row to land in.
        Assert.Equal("", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent.Trim());
        Assert.Empty(Boxes(cut));
    }

    [Fact]
    public async Task Search_WhenAnEarlierSearchAnswersAfterALaterOne_ThenTheLaterOnesHitsStay()
    {
        var client = new MeshClient();
        client.HeldInTurn.AddRange([new TaskCompletionSource(), new TaskCompletionSource()]);
        var cut = RenderWith(client);

        SearchTerms(cut, "Diabetes");

        // The search renders «Søker …» before it asks, so the next press waits for the ask.
        cut.WaitForAssertion(() => Assert.Single(client.TermSearches));
        cut.Act(() => Rows(cut)[0].QuerySelector("input[type=search]")!.Change("Diabetes Complications"));
        cut.Act(() => Rows(cut)[0].QuerySelector("form")!.Submit());
        cut.WaitForAssertion(() => Assert.Equal(2, client.TermSearches.Count));

        // Each held search's continuation runs inside the call that releases it.
        await cut.InvokeAsync(client.HeldInTurn[1].SetResult);
        await cut.InvokeAsync(client.HeldInTurn[0].SetResult);

        Assert.Equal(["Diabetes Complications D048909"], TermLabels(cut));
        Assert.Contains("1 emneord passer.", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Untick_WhenThePickedTermIsNotAmongTheHits_ThenItsBoxStaysUntilTheNextSearch()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);
        SearchTerms(cut, "Diabetes Complications");
        cut.WaitForAssertion(() => Assert.Single(Boxes(cut)));
        cut.Act(() => Boxes(cut)[0].Change(true));
        cut.Act(() => Rows(cut)[0].QuerySelector("input[type=search]")!.Change("Diabetes mellitus"));
        cut.Act(() => Rows(cut)[0].QuerySelector("form")!.Submit());
        cut.WaitForAssertion(() => Assert.Equal(3, Boxes(cut).Count));

        cut.Act(() => Boxes(cut)[0].Change(false));

        Assert.Equal(["Diabetes Complications D048909", "Diabetes mellitus D003920", "Diabetes mellitus type 2 D003924"], TermLabels(cut));
        Assert.False(Boxes(cut)[0].HasAttribute("checked"));

        cut.Act(() => Rows(cut)[0].QuerySelector("form")!.Submit());
        cut.WaitForAssertion(() => Assert.Equal(2, Boxes(cut).Count));
    }

    [Fact]
    public void SearchButton_WhenTwoRowsSearchTerms_ThenEachButtonIsNamedByItsRow()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);
        SearchTerms(cut, "Diabetes");
        cut.Act(() => Button(cut, "Legg til betingelse").Click());
        SearchTerms(cut, "Diabetes", row: 1);

        var names = Rows(cut).Select(row => AccessibleName.Of(row.QuerySelector("form button[type=submit]")!)).ToList();

        Assert.Equal(["Betingelse 1 Søk", "Betingelse 2 Søk"], names);
    }

    [Fact]
    public void ShowHits_WhenATextConditionStandsBesideTwentyTerms_ThenItIsNotCountedAsATerm()
    {
        VariableFilter? reported = null;
        var many = Enumerable.Range(0, SearchCondition.MaxCodes)
            .Select(i => new MeshTerm { DescriptorId = $"D{i:000000}", Name = $"Term {i:00}", EnglishName = $"Term {i:00}", HasNorwegianName = true })
            .ToList();
        var client = new MeshClient { Terms = many };
        var cut = RenderWith(client, changed: f => reported = f);
        SearchTerms(cut, "Term");
        cut.WaitForAssertion(() => Assert.Equal(SearchCondition.MaxCodes, Boxes(cut).Count));
        for (var i = 0; i < SearchCondition.MaxCodes; i++)
        {
            cut.Act(() => Boxes(cut)[i].Change(true));
        }

        cut.Act(() => Button(cut, "Legg til betingelse").Click());
        cut.WaitForAssertion(() => Assert.True(Rows(cut).Count > 1, "row 1 has not rendered"));
        cut.Act(() => Rows(cut)[1].QuerySelector("input[type=text]")!.Change("blod"));
        cut.Act(() => Button(cut, "Vis treff").Click());

        cut.WaitForAssertion(() => Assert.Equal(2, reported?.Conditions.Count));
        Assert.Contains(Condition("navn:inneholder:blod"), reported!.Conditions);
    }

    [Fact]
    public void Render_WhenALinkCarriesATextConditionBesideTwentyTerms_ThenBothAreKept()
    {
        var ids = string.Join(',', Enumerable.Range(0, SearchCondition.MaxCodes).Select(i => $"D{i:000000}"));
        var client = new MeshClient();
        var cut = RenderWith(client, filter: new VariableFilter
        {
            // The text condition first, so the budget sees it in what is already kept.
            Conditions = [Condition("navn:inneholder:blod"), Condition($"mesh:erEnAv:{ids}")]
        });

        cut.WaitForAssertion(() => Assert.NotEmpty(client.Searches));

        Assert.Equal(2, client.Searches[0]!.Conditions.Count);
    }

    [Fact]
    public void Render_WhenALinksRowsNameOneTermInTwoCasings_ThenItCountsOnce()
    {
        var nineteen = string.Join(',', Enumerable.Range(1, SearchCondition.MaxCodes - 1).Select(i => $"D{i:000000}"));
        var client = new MeshClient();
        var cut = RenderWith(client, filter: new VariableFilter
        {
            Conditions = [Condition($"mesh:erEnAv:D000000,{nineteen}"), Condition("mesh:erIkkeEnAv:d000000")]
        });

        cut.WaitForAssertion(() => Assert.NotEmpty(client.Searches));

        Assert.Equal(2, client.Searches[0]!.Conditions.Count);
    }

    [Fact]
    public void ShowHits_WhenARefusedRowIsFixedByAnUntickOrASearch_ThenItsErrorGoes()
    {
        var many = Enumerable.Range(0, SearchCondition.MaxCodes + 1)
            .Select(i => new MeshTerm { DescriptorId = $"D{i:000000}", Name = $"Term {i:00}", EnglishName = $"Term {i:00}", HasNorwegianName = true })
            .ToList();
        var client = new MeshClient { Terms = many };
        var cut = RenderWith(client);
        SearchTerms(cut, "Term");
        cut.WaitForAssertion(() => Assert.Equal(SearchCondition.MaxCodes, Boxes(cut).Count));
        for (var i = 0; i < SearchCondition.MaxCodes; i++)
        {
            cut.Act(() => Boxes(cut)[i].Change(true));
        }

        cut.Act(() => Button(cut, "Legg til betingelse").Click());
        SearchTerms(cut, "Term 20", row: 1);
        cut.WaitForAssertion(() => Assert.Single(Boxes(cut, 1)));
        cut.Act(() => Boxes(cut, 1)[0].Change(true));
        const string refusal = "høyst 20 ulike emneord";

        cut.Act(() => Button(cut, "Vis treff").Click());
        cut.WaitForAssertion(() => Assert.Contains(refusal, Rows(cut)[1].TextContent, StringComparison.Ordinal));
        cut.Act(() => Boxes(cut, 1)[0].Change(false));
        Assert.DoesNotContain(refusal, Rows(cut)[1].TextContent, StringComparison.Ordinal);

        cut.Act(() => Boxes(cut, 1)[0].Change(true));
        cut.Act(() => Button(cut, "Vis treff").Click());
        cut.WaitForAssertion(() => Assert.Contains(refusal, Rows(cut)[1].TextContent, StringComparison.Ordinal));
        cut.Act(() => Rows(cut)[1].QuerySelector("form")!.Submit());
        cut.WaitForAssertion(() => Assert.DoesNotContain(refusal, Rows(cut)[1].TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void ShowHits_WhenTermsArePicked_ThenTheConditionCarriesTheirIdsSortedAndTheChipNamesThem()
    {
        // Acceptance 1: a pick filters the variable list through Munin's mesh condition.
        VariableFilter? reported = null;
        var client = new MeshClient();
        var cut = RenderWith(client, changed: f => reported = f);

        SearchTerms(cut, "Diabetes");
        cut.WaitForAssertion(() => Assert.Equal(3, Boxes(cut).Count));
        cut.Act(() => Boxes(cut)[1].Change(true));
        cut.Act(() => Boxes(cut)[0].Change(true));
        cut.Act(() => Rows(cut)[0].QuerySelectorAll("select")[1].Change("erIkkeEnAv"));
        cut.Act(() => Button(cut, "Vis treff").Click());

        cut.WaitForAssertion(() => Assert.Equal([Condition("mesh:erIkkeEnAv:D003920,D003924")], client.Searches[^1]!.Conditions));
        Assert.Equal([Condition("mesh:erIkkeEnAv:D003920,D003924")], reported!.Conditions);
        var chip = cut.FindAll(".munin-explorer-filters__chip").Single(c => c.TextContent.Contains("Emneord", StringComparison.Ordinal));
        Assert.Contains("Emneord (MeSH) er ikke en av Diabetes mellitus, Diabetes mellitus type 2", chip.TextContent, StringComparison.Ordinal);
        Assert.Contains(Attribution, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Pick_WhenAHitIsTicked_ThenItStaysInItsPlace()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);

        SearchTerms(cut, "Diabetes");
        cut.WaitForAssertion(() => Assert.Equal(3, Boxes(cut).Count));
        cut.Act(() => Boxes(cut)[2].Change(true));

        // The tick can reach the markup after Change() returns, so wait for it before reading the order.
        cut.WaitForAssertion(() => Assert.Single(Boxes(cut), box => box.HasAttribute("checked")));
        Assert.Equal(["Diabetes mellitus D003920", "Diabetes mellitus type 2 D003924", "Diabetes Complications D048909"], TermLabels(cut));
        Assert.True(Boxes(cut)[2].HasAttribute("checked"));
    }

    [Fact]
    public void Search_WhenAPickedTermIsNotAmongTheNewHits_ThenItStaysAboveThem()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);
        SearchTerms(cut, "Diabetes Complications");
        cut.WaitForAssertion(() => Assert.Single(Boxes(cut)));
        cut.Act(() => Boxes(cut)[0].Change(true));

        cut.Act(() => Rows(cut)[0].QuerySelector("input[type=search]")!.Change("Diabetes mellitus"));
        cut.Act(() => Rows(cut)[0].QuerySelector("form")!.Submit());

        cut.WaitForAssertion(() => Assert.Equal(3, Boxes(cut).Count));
        Assert.Equal(["Diabetes Complications D048909", "Diabetes mellitus D003920", "Diabetes mellitus type 2 D003924"], TermLabels(cut));
    }

    [Fact]
    public void Render_WhenTheFlagIsOnAndOnlyATextConditionShows_ThenNoCreditLineIsDrawn()
    {
        var client = new MeshClient();
        var cut = RenderWith(client, filter: new VariableFilter { Conditions = [Condition("navn:inneholder:blod")] });

        cut.WaitForAssertion(() => Assert.Contains("Navn inneholder «blod»", cut.Markup, StringComparison.Ordinal));

        Assert.DoesNotContain(Attribution, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ShowHits_WhenASearchIsTypedButNoTermIsPicked_ThenTheRowIsRefusedAndNothingIsApplied()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);

        SearchTerms(cut, "Diabetes");
        cut.WaitForAssertion(() => Assert.Equal(3, Boxes(cut).Count));
        var searches = client.Searches.Count;
        cut.Act(() => Button(cut, "Vis treff").Click());

        cut.WaitForAssertion(() => Assert.Contains("Søk og velg minst ett emneord", Rows(cut)[0].TextContent, StringComparison.Ordinal));
        Assert.Equal(searches, client.Searches.Count);
        Assert.Equal("true", Toggle(cut)!.GetAttribute("aria-expanded"));
    }

    [Fact]
    public void ShowHits_WhenAMeshRowIsUntouched_ThenItIsLeftOut()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);
        cut.WaitForAssertion(() => Assert.NotNull(Toggle(cut)));
        cut.Act(() => Toggle(cut)!.Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(Rows(cut)));
        cut.Act(() => Rows(cut)[0].QuerySelectorAll("select")[0].Change("mesh"));

        cut.Act(() => Button(cut, "Vis treff").Click());

        cut.WaitForAssertion(() => Assert.Equal("false", Toggle(cut)!.GetAttribute("aria-expanded")));
        Assert.All(client.Searches, filter => Assert.Empty(filter?.Conditions ?? []));
        Assert.DoesNotContain(Attribution, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Search_WhenMoreTermsMatchThanAreShown_ThenTheStatusSaysTheListIsCut()
    {
        var many = Enumerable.Range(0, 25)
            .Select(i => new MeshTerm { DescriptorId = $"D{i:000000}", Name = $"Term {i:00}", EnglishName = $"Term {i:00}", HasNorwegianName = true })
            .ToList();
        var client = new MeshClient { Terms = many };
        var cut = RenderWith(client);

        SearchTerms(cut, "Term");

        cut.WaitForAssertion(() => Assert.Equal(20, Boxes(cut).Count));
        Assert.Equal("Viser de første 20 emneordene som passer. Skriv mer for å snevre inn.",
            Rows(cut)[0].QuerySelector("[role=status]")!.TextContent.Trim());
    }

    [Fact]
    public void Search_WhenExactlyTwentyMatch_ThenTheStatusCountsThem()
    {
        var twenty = Enumerable.Range(0, 20)
            .Select(i => new MeshTerm { DescriptorId = $"D{i:000000}", Name = $"Term {i:00}", EnglishName = $"Term {i:00}", HasNorwegianName = true })
            .ToList();
        var client = new MeshClient { Terms = twenty };
        var cut = RenderWith(client);

        SearchTerms(cut, "Term");

        cut.WaitForAssertion(() => Assert.Equal("20 emneord passer.", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent.Trim()));
    }

    [Fact]
    public async Task Search_WhenASecondSearchIsOut_ThenTheFirstResultIsNoLongerSaid()
    {
        // Emptied while a search is out, so the same sentence after it is a change a screen reader announces.
        var client = new MeshClient();
        client.HeldInTurn.AddRange([new TaskCompletionSource(), new TaskCompletionSource()]);
        var cut = RenderWith(client);
        SearchTerms(cut, "Diabetes");
        await cut.InvokeAsync(client.HeldInTurn[0].SetResult);
        cut.WaitForAssertion(() => Assert.Equal("3 emneord passer.", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent.Trim()));

        cut.Act(() => Rows(cut)[0].QuerySelector("input[type=search]")!.Change("Diab"));
        cut.Act(() => Rows(cut)[0].QuerySelector("form")!.Submit());

        cut.WaitForAssertion(() => Assert.Equal("Søker …", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent.Trim()));
        await cut.InvokeAsync(client.HeldInTurn[1].SetResult);
        cut.WaitForAssertion(() => Assert.Equal("3 emneord passer.", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent.Trim()));
    }

    [Fact]
    public async Task Search_WhenTheSameTextIsSubmittedWhileItIsOut_ThenOneRequestIsSent()
    {
        // No RunContinuationsAsynchronously, on purpose: the release runs the held search inside its own call.
        var held = new TaskCompletionSource();
        var client = new MeshClient { HeldTermSearch = held };
        var cut = RenderWith(client);

        SearchTerms(cut, "Diabetes");
        cut.WaitForAssertion(() => Assert.Single(client.TermSearches));
        cut.Act(() => Rows(cut)[0].QuerySelector("form")!.Submit());
        await cut.InvokeAsync(held.SetResult);

        // Settled: the answer is drawn, so a second request would have been sent by now.
        cut.WaitForAssertion(() => Assert.Equal("3 emneord passer.", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent.Trim()));
        Assert.Single(client.TermSearches);
    }

    [Fact]
    public void Search_WhenTheTextIsLongerThanTheRouteTakes_ThenItIsCut()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);

        // The box itself takes 200; a host or a pasted value past it is cut the same.
        SearchTerms(cut, new string('a', 250));

        cut.WaitForAssertion(() => Assert.Single(client.TermSearches));
        Assert.Equal(200, client.TermSearches[0].Text.Length);
    }

    [Fact]
    public void Search_WhenAClientAnswersOneIdTwice_ThenItIsOneBox()
    {
        var client = new MeshClient { Terms = [Diabetes, Diabetes with { Name = "Diabetes mellitus" }] };
        var cut = RenderWith(client);

        SearchTerms(cut, "Diabetes");

        cut.WaitForAssertion(() => Assert.Single(Boxes(cut)));
        Assert.Equal("1 emneord passer.", Rows(cut)[0].QuerySelector("[role=status]")!.TextContent.Trim());
    }

    [Fact]
    public async Task Render_WhenTheComponentGoesWhileALinksTermsAreLookedUp_ThenTheRestAreNotAsked()
    {
        var client = new MeshClient();
        client.HeldInTurn.Add(new TaskCompletionSource());
        var cut = RenderWith(client, filter: VariableFilter.Parse("vilkar=mesh%3AerEnAv%3AD003920%2CD003924"));
        cut.WaitForAssertion(() => Assert.Single(client.TermSearches));

        await Renderer.DisposeComponents();
        await cut.InvokeAsync(client.HeldInTurn[0].SetResult);

        Assert.Single(client.TermSearches);
    }

    [Fact]
    public async Task Search_WhenTheFieldChangesWhileASearchIsOut_ThenTheSameTextCanBeSearchedAgain()
    {
        var client = new MeshClient();
        client.HeldInTurn.Add(new TaskCompletionSource());
        var cut = RenderWith(client);
        SearchTerms(cut, "Diabetes");
        cut.WaitForAssertion(() => Assert.Single(client.TermSearches));

        cut.Act(() => Rows(cut)[0].QuerySelectorAll("select")[0].Change("navn"));
        SearchTerms(cut, "Diabetes");

        cut.WaitForAssertion(() => Assert.Equal(2, client.TermSearches.Count));
        await cut.InvokeAsync(client.HeldInTurn[0].SetResult);
    }

    [Fact]
    public void Search_WhenTermsAreShown_ThenTheCreditNamesTheNorwegianEdition()
    {
        var client = new MeshClient();
        var cut = RenderWith(client);

        SearchTerms(cut, "Diabetes");

        cut.WaitForAssertion(() => Assert.Contains("Den norske oversettelsen er fra Helsebiblioteket (utgave 2019).", Rows(cut)[0].TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void Pick_WhenTwentyTermsArePicked_ThenTheOtherBoxesAreDisabledAndTheCapIsSaid()
    {
        var many = Enumerable.Range(0, SearchCondition.MaxCodes + 1)
            .Select(i => new MeshTerm { DescriptorId = $"D{i:000000}", Name = $"Term {i:00}", EnglishName = $"Term {i:00}", HasNorwegianName = true })
            .ToList();
        var client = new MeshClient { Terms = many };
        var cut = RenderWith(client);

        SearchTerms(cut, "Term");
        cut.WaitForAssertion(() => Assert.Equal(SearchCondition.MaxCodes, Boxes(cut).Count));
        cut.Act(() => Rows(cut)[0].QuerySelector("input[type=search]")!.Change("Term 20"));
        cut.Act(() => Rows(cut)[0].QuerySelector("form")!.Submit());
        cut.WaitForAssertion(() => Assert.Single(Boxes(cut)));
        cut.Act(() => Boxes(cut)[0].Change(true));
        cut.Act(() => Rows(cut)[0].QuerySelector("input[type=search]")!.Change("Term"));
        cut.Act(() => Rows(cut)[0].QuerySelector("form")!.Submit());
        cut.WaitForAssertion(() => Assert.Equal(SearchCondition.MaxCodes + 1, Boxes(cut).Count));
        for (var i = 1; i < SearchCondition.MaxCodes; i++)
        {
            cut.Act(() => Boxes(cut)[i].Change(true));
        }

        var boxes = Boxes(cut);
        Assert.Equal(SearchCondition.MaxCodes, boxes.Count(b => b.HasAttribute("checked")));
        var unpicked = Assert.Single(boxes, b => !b.HasAttribute("checked"));
        Assert.True(unpicked.HasAttribute("disabled"));
        Assert.All(boxes.Where(b => b.HasAttribute("checked")), b => Assert.False(b.HasAttribute("disabled")));
        Assert.Contains("Du kan velge høyst 20 emneord.", Rows(cut)[0].QuerySelectorAll("[role=status]")[1].TextContent, StringComparison.Ordinal);

        // A picked box stays free to untick at the cap, and that frees the others.
        cut.Act(() => Boxes(cut)[0].Change(false));
        Assert.DoesNotContain(Boxes(cut), b => b.HasAttribute("disabled"));
    }

    [Fact]
    public void ShowHits_WhenTwoRowsHoldMoreThanTwentyDifferentTerms_ThenTheSecondRowIsRefusedAndNothingIsApplied()
    {
        // Munin refuses the whole search past 20 distinct ids across the mesh conditions.
        var many = Enumerable.Range(0, SearchCondition.MaxCodes + 1)
            .Select(i => new MeshTerm { DescriptorId = $"D{i:000000}", Name = $"Term {i:00}", EnglishName = $"Term {i:00}", HasNorwegianName = true })
            .ToList();
        var client = new MeshClient { Terms = many };
        var cut = RenderWith(client);
        SearchTerms(cut, "Term");
        cut.WaitForAssertion(() => Assert.Equal(SearchCondition.MaxCodes, Boxes(cut).Count));
        for (var i = 0; i < SearchCondition.MaxCodes; i++)
        {
            cut.Act(() => Boxes(cut)[i].Change(true));
        }

        cut.Act(() => Button(cut, "Legg til betingelse").Click());
        SearchTerms(cut, "Term 20", row: 1);
        cut.WaitForAssertion(() => Assert.Single(Boxes(cut, 1)));
        cut.Act(() => Boxes(cut, 1)[0].Change(true));
        var searches = client.Searches.Count;
        cut.Act(() => Button(cut, "Vis treff").Click());

        cut.WaitForAssertion(() => Assert.Contains("høyst 20 ulike emneord", Rows(cut)[1].TextContent, StringComparison.Ordinal));
        Assert.Equal(searches, client.Searches.Count);
        Assert.Equal("true", Toggle(cut)!.GetAttribute("aria-expanded"));
    }

    // --- A link ---

    [Fact]
    public void Render_WhenALinkCarriesAMeshCondition_ThenItIsSearchedAndItsChipNamesTheTerm()
    {
        var client = new MeshClient();
        var cut = RenderWith(client, filter: VariableFilter.Parse("vilkar=mesh%3AerEnAv%3Ad003920"));

        cut.WaitForAssertion(() => Assert.NotEmpty(client.Searches));

        Assert.Equal([Condition("mesh:erEnAv:d003920")], client.Searches[0]!.Conditions);
        Assert.Contains(("D003920", 1), client.TermSearches);
        cut.WaitForAssertion(() => Assert.Contains("Emneord (MeSH) er en av Diabetes mellitus", cut.Markup, StringComparison.Ordinal));
        Assert.Contains(Attribution, cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_WhenALinksTermCannotBeNamed_ThenTheChipReadsTheId()
    {
        var client = new MeshClient { FailTermSearch = true };
        var cut = RenderWith(client, filter: VariableFilter.Parse("vilkar=mesh%3AerEnAv%3AD003920"));

        cut.WaitForAssertion(() => Assert.NotEmpty(client.Searches));

        Assert.Contains("Emneord (MeSH) er en av D003920", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_WhenALinkCarriesMoreThanTwentyDifferentTerms_ThenTheConditionPastTheCapIsDropped()
    {
        VariableFilter? reported = null;
        var first = string.Join(',', Enumerable.Range(0, SearchCondition.MaxCodes).Select(i => $"D{i:000000}"));
        var client = new MeshClient();
        var cut = RenderWith(client, filter: new VariableFilter
        {
            Conditions = [Condition($"mesh:erEnAv:{first}"), Condition("mesh:erIkkeEnAv:D000000"), Condition("mesh:erIkkeEnAv:D999999")]
        }, changed: f => reported = f);

        cut.WaitForAssertion(() => Assert.NotEmpty(client.Searches));

        Assert.Equal([Condition($"mesh:erEnAv:{first}"), Condition("mesh:erIkkeEnAv:D000000")], client.Searches[0]!.Conditions);
        Assert.Equal(2, reported!.Conditions.Count);
    }

    [Fact]
    public void Edit_WhenTheFormReopensOnAMeshCondition_ThenItsTermIsPickedAndNamed()
    {
        var client = new MeshClient();
        var cut = RenderWith(client, filter: VariableFilter.Parse("vilkar=mesh%3AerEnAv%3AD003920"));
        cut.WaitForAssertion(() => Assert.NotEmpty(client.Searches));

        cut.Act(() => Button(cut, "Endre avansert søk").Click());

        cut.WaitForAssertion(() => Assert.Single(Boxes(cut)));
        Assert.True(Boxes(cut)[0].HasAttribute("checked"));
        Assert.Equal(["Diabetes mellitus D003920"], TermLabels(cut));
        Assert.Equal("mesh", Rows(cut)[0].QuerySelectorAll("select")[0].QuerySelectorAll("option").Single(o => o.HasAttribute("selected")).GetAttribute("value"));
    }
}
