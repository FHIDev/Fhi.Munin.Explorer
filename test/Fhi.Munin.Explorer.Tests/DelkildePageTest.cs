using System.Text.Json;
using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>The delkilde page behind MuninExplorer:Features:DelkildePage (Fhi.Metadata-9huq2.71).</summary>
public class DelkildePageTest : ExplorerTestContext
{
    private static readonly Guid Tromso = Guid.NewGuid();
    private static readonly Guid Wave = Guid.NewGuid();
    private static readonly Guid Clinic = Guid.NewGuid();
    private static readonly Guid Blood = Guid.NewGuid();

    private sealed class Client : EmptyMuninExplorerClient
    {
        internal Func<Guid, Task<DelkildeDetail?>> Answer { get; set; } = id => Task.FromResult<DelkildeDetail?>(Detail(id));
        internal List<Guid> Asked { get; } = [];
        internal Func<Guid, Task<KildeHierarchy?>>? Tree { get; set; }
        internal IReadOnlyList<KildeSummary> Kilder { get; set; } = [];

        public override Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
            string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Kilder);

        public override Task<Guid?> FindKildeIdByCodeAsync(string code, CancellationToken cancellationToken = default) =>
            Task.FromResult<Guid?>(code.Equals("tr", StringComparison.OrdinalIgnoreCase) ? Tromso : null);

        public override Task<DelkildeDetail?> GetDelkildeAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Asked.Add(id);
            return Answer(id);
        }

        public override Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeDetail?>(new() { Id = id, Code = "K_TR", PreferredTerm = "Tromsøundersøkelsen" });

        public override Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default) =>
            Tree is { } held ? held(id) : Task.FromResult<KildeHierarchy?>(Hierarchy(id));

        internal static KildeHierarchy Hierarchy(Guid id) =>
            new()
            {
                KildeId = id,
                Delkilder =
                [
                    new()
                    {
                        Id = Wave,
                        Name = "Tromsø7",
                        Datasamlinger = [new() { Id = Blood, Name = "Blodprøver", VariableCount = 3 }],
                    },
                    new() { Id = Clinic, Name = "Klinikk" },
                ],
            };
    }

    private static DelkildeDetail Detail(Guid id) => new()
    {
        Id = id,
        Code = "K_TR.T7",
        PreferredTerm = "Tromsø7",
        PreferredTermEn = "Tromsø 7",
        Description = "Den sjuende undersøkelsen.",
        ParentKildeId = Tromso,
        ParentKildeName = "Tromsøundersøkelsen",
        Kilde = new()
        {
            Id = Tromso,
            PreferredTerm = "Tromsøundersøkelsen",
            AccessProperties = new Dictionary<string, string?>
            {
                ["TilgangsnivaaHelsedata"] = "tilgang-krever-soknad",
                ["SoknadOmTilgangUrl"] = "https://eksempel.no/soknad",
            },
        },
        VariableCount = 3,
        EffectiveDataController = "UiT",
        DataControllerSource = new() { SourceLevel = "kilde", SourceId = Tromso, SourceName = "Tromsøundersøkelsen" },
        DataProcessor = "Eget databehandlerfirma",
        EffectiveDataProcessor = "Eget databehandlerfirma",
        AdditionalProperties = new Dictionary<string, string?> { ["Dataansvarlig"] = "Gammel verdi i sekken" },
        PropertyMetadata = [],
        Datasamlinger = [new() { Id = Blood, Name = "Blodprøver", VariableCount = 3 }],
        Children = [new() { Id = Clinic, Name = "Klinikk" }],
    };

    // Continuations inline on purpose: a test fixes the order in which held answers land.
    private static TaskCompletionSource<T> Held<T>() => new();

    private void Register(Client client, bool? on)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<DelkildePageProbe>();
        if (on is { } value)
        {
            Services.AddSingleton(new DelkildePageSwitch(value));
        }
    }

    private IRenderedComponent<KildeHierarchyView> Tree(Guid kilde) =>
        Render<KildeHierarchyView>(p => p
            .Add(c => c.KildeId, kilde)
            .Add(c => c.DatasamlingHref, id => $"/kilder?datasamling={id}")
            .Add(c => c.DelkildeHref, id => $"/kilder?delkilde={id}"));

    private static IReadOnlyList<IElement> Links(IRenderedComponent<KildeHierarchyView> tree)
    {
        tree.WaitForAssertion(() => Assert.NotEmpty(tree.FindAll("a[href*='datasamling=']")));

        return tree.FindAll("a[href*='delkilde=']");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public void Tree_WhenTheFlagIsOff_ThenThereIsNoLinkAndNoRequest(bool? on)
    {
        var client = new Client();
        Register(client, on);

        Assert.Empty(Links(Tree(Tromso)));
        Assert.Empty(client.Asked);
    }

    [Fact]
    public void Tree_WhenMuninServesTheFirstDelkilde_ThenEveryDelkildeIsLinkedAndTheCircuitAsksOnce()
    {
        var client = new Client();
        Register(client, true);

        var first = Tree(Tromso);
        first.WaitForAssertion(() => Assert.Equal(2, Links(first).Count));
        var second = Tree(Guid.NewGuid());
        second.WaitForAssertion(() => Assert.Equal(2, Links(second).Count));

        Assert.Equal([Wave], client.Asked);
        Assert.Equal(["Åpne delkilden Tromsø7", "Åpne delkilden Klinikk"], Links(first).Select(link => link.GetAttribute("aria-label")));
        Assert.Empty(first.FindAll("summary a"));
    }

    [Fact]
    public void Tree_WhenOneKildesDelkildeAnswers404_ThenOnlyThatKildeIsWithoutLinks()
    {
        var client = new Client { Answer = _ => Task.FromResult<DelkildeDetail?>(null) };
        Register(client, true);

        Assert.Empty(Links(Tree(Tromso)));
        Assert.Empty(Links(Tree(Tromso)));
        Assert.Single(client.Asked);

        client.Answer = id => Task.FromResult<DelkildeDetail?>(Detail(id));
        var other = Tree(Guid.NewGuid());
        other.WaitForAssertion(() => Assert.Equal(2, Links(other).Count));
    }

    // The 404 is read before the circuit's yes: a kilde whose delkilde was missing stays without links
    // after another kilde's page has been served.
    [Fact]
    public async Task Probe_WhenAKildeAnswered404AndAnotherWasServedSince_ThenThatKildeStaysWithoutLinks()
    {
        var probe = new DelkildePageProbe();
        var other = Guid.NewGuid();
        var client = new Client { Answer = id => Task.FromResult<DelkildeDetail?>(id == Clinic ? null : Detail(id)) };

        Assert.False(await probe.ServedAsync(client, other, Clinic, CancellationToken.None));
        Assert.True(await probe.ServedAsync(client, Tromso, Wave, CancellationToken.None));
        Assert.False(await probe.ServedAsync(client, other, Clinic, CancellationToken.None));
    }

    [Fact]
    public void Tree_WhenTheAskFails_ThenTheTreeStandsWithoutLinksAndTheNextOneAsksAgain()
    {
        var client = new Client { Answer = _ => throw new HttpRequestException("down") };
        Register(client, true);

        Assert.Empty(Links(Tree(Tromso)));

        client.Answer = id => Task.FromResult<DelkildeDetail?>(Detail(id));
        var again = Tree(Tromso);
        again.WaitForAssertion(() => Assert.Equal(2, Links(again).Count));
        Assert.Equal(2, client.Asked.Count);
    }

    [Fact]
    public void Tree_WhenTheAnswerForTheKildeBeforeArrivesLate_ThenItDoesNotTouchTheTreeShownNow()
    {
        var other = Guid.NewGuid();
        var late = Held<DelkildeDetail?>();
        var client = new Client();
        client.Answer = _ => client.Asked.Count == 1 ? late.Task : Task.FromResult<DelkildeDetail?>(Detail(Wave));
        Register(client, true);

        var tree = Tree(Tromso);
        tree.Render(p => p.Add(c => c.KildeId, other));
        tree.WaitForAssertion(() => Assert.Equal(2, Links(tree).Count));

        tree.InvokeAsync(() => late.SetResult(null));

        Assert.Equal(2, Links(tree).Count);
    }

    [Fact]
    public void Tree_WhenTheAnswerArrivesWhileTheNextTreeLoads_ThenTheNextTreeAsksForItself()
    {
        var late = Held<DelkildeDetail?>();
        var next = Held<KildeHierarchy?>();
        var client = new Client { Answer = _ => late.Task };
        Register(client, true);
        var tree = Tree(Tromso);
        var other = Guid.NewGuid();
        client.Tree = _ => next.Task;
        tree.Render(p => p.Add(c => c.KildeId, other));

        tree.InvokeAsync(() => late.SetResult(null));
        client.Answer = id => Task.FromResult<DelkildeDetail?>(Detail(id));
        tree.InvokeAsync(() => next.SetResult(Client.Hierarchy(other)));

        tree.WaitForAssertion(() => Assert.Equal(2, Links(tree).Count));
        Assert.Equal(2, client.Asked.Count);
    }

    [Fact]
    public void Tree_WhenALateYesArrivesWhileAKildeWithA404Loads_ThenNoRenderShowsThatKildeWithLinks()
    {
        var refused = Guid.NewGuid();
        var late = Held<DelkildeDetail?>();
        var next = Held<KildeHierarchy?>();
        var client = new Client { Answer = _ => Task.FromResult<DelkildeDetail?>(null) };
        Register(client, true);
        var tree = Tree(refused);
        Assert.Empty(Links(tree));
        client.Answer = _ => late.Task;
        tree.Render(p => p.Add(c => c.KildeId, Tromso));
        client.Tree = _ => next.Task;
        tree.Render(p => p.Add(c => c.KildeId, refused));
        var linked = false;
        tree.OnMarkupUpdated += (_, _) => linked |= tree.Markup.Contains("delkilde=", StringComparison.Ordinal);

        tree.InvokeAsync(() => late.SetResult(Detail(Wave)));
        tree.InvokeAsync(() => next.SetResult(Client.Hierarchy(refused)));

        Assert.Empty(Links(tree));
        Assert.False(linked);
    }

    [Fact]
    public void Tree_WhenItIsDisposedWhileAsking_ThenTheLateAnswerIsIgnored()
    {
        var late = Held<DelkildeDetail?>();
        Register(new Client { Answer = _ => late.Task }, true);
        var tree = Tree(Tromso);

        tree.Instance.Dispose();
        tree.InvokeAsync(() => late.SetResult(Detail(Wave)));

        Assert.Empty(tree.FindAll("a[href*='delkilde=']"));
    }

    [Fact]
    public void Tree_WhenTheHostSuppliesTheAddressLater_ThenTheLinksAreDrawnThen()
    {
        Register(new Client(), true);
        var tree = Render<KildeHierarchyView>(p => p
            .Add(c => c.KildeId, Tromso).Add(c => c.DatasamlingHref, id => $"/kilder?datasamling={id}"));
        Assert.Empty(Links(tree));

        tree.Render(p => p.Add(c => c.DelkildeHref, id => $"/kilder?delkilde={id}"));

        tree.WaitForAssertion(() => Assert.Equal(2, Links(tree).Count));
    }

    [Fact]
    public void Tree_WhenADatasamlingComesBeforeTheFirstDelkilde_ThenTheDelkildeIsStillAskedForAndLinked()
    {
        var client = new Client
        {
            Tree = id => Task.FromResult<KildeHierarchy?>(new()
            {
                KildeId = id,
                DirectDatasamlinger = [new() { Id = Blood, Name = "Blodprøver", DisplayOrder = 1 }],
                Delkilder = [new() { Id = Wave, Name = "Tromsø7", DisplayOrder = 2 }],
            }),
        };
        Register(client, true);

        var tree = Tree(Tromso);

        tree.WaitForAssertion(() => Assert.Single(Links(tree)));
        Assert.Equal([Wave], client.Asked);
    }

    [Fact]
    public void Tree_WhenItIsDisposedTwice_ThenNothingIsThrown()
    {
        Register(new Client(), true);
        var tree = Tree(Tromso);

        tree.Instance.Dispose();

        Assert.Null(Record.Exception(tree.Instance.Dispose));
    }

    private static ValueSource From(string level, string name) => new() { SourceLevel = level, SourceId = Tromso, SourceName = name };

    private static DelkildeDetail Inheriting() => Detail(Wave) with
    {
        EffectiveLegalBasis = "Helseregisterloven",
        LegalBasisSource = From("kilde", "Lovverkets kilde"),
        DataControllerSource = From("delkilde", "Ansvarets delkilde"),
        DataProcessor = null,
        DataProcessorSource = From("kilde", "Behandlingens kilde"),
        EffectivePersonIdentificationLevel = "indirectlyIdentifiable",
        PersonIdentificationLevelSource = From("delkilde", "Gradens delkilde"),
        EffectiveValidFrom = new DateTimeOffset(2015, 1, 1, 0, 0, 0, TimeSpan.Zero),
        ValidFromSource = From("kilde", "Gyldighetens kilde"),
        InheritedProperties = new Dictionary<string, InheritedValue>
        {
            ["OrgnrDataansvarlig"] = new() { Value = "970422528", SourceLevel = "kilde", SourceName = "Orgnummerets kilde" },
        },
        OwnKildeProperties = new Dictionary<string, string?> { ["HERidDatakilde"] = "8094" },
    };

    [Theory]
    [InlineData("Lovverk", "Helseregisterloven", "Arvet fra kilden Lovverkets kilde")]
    [InlineData("Dataansvarlig", "UiT", "Arvet fra delkilden Ansvarets delkilde")]
    [InlineData("Databehandler", "Eget databehandlerfirma", "Arvet fra kilden Behandlingens kilde")]
    [InlineData("Grad av personidentifikasjon", "Indirekte identifiserbar", "Arvet fra delkilden Gradens delkilde")]
    [InlineData("Org.nr. dataansvarlig", "970422528", "Arvet fra kilden Orgnummerets kilde")]
    [InlineData("HER-ID datakilde", "8094", null)]
    [InlineData("Gyldighet", "2015", "Arvet fra kilden Gyldighetens kilde")]
    public void View_WhenAValueComesFromAbove_ThenItsOwnSourceIsNamedUnderIt(string label, string value, string? caption)
    {
        var access = View(Inheriting()).Find("#munin-explorer-access");
        var row = access.QuerySelectorAll("dt").Single(dt => dt.TextContent.Trim() == label).NextElementSibling!.TextContent;

        Assert.Contains(value, row, StringComparison.Ordinal);
        if (caption is null)
        {
            Assert.DoesNotContain("Arvet", row, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains(caption, row, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void View_WhenTheOtherLanguagesDescriptionOnlyRepeatsItsName_ThenItHasNoRow() =>
        Assert.Equal([("Name in Norwegian", "Tromsø7", "no")],
                     OtherLanguage(View(Bilingual() with { Description = "Tromsø7" }, "en")));

    private IRenderedComponent<DelkildeView> View(DelkildeDetail detail, string language = "nb")
    {
        Register(new Client(), true);

        return Render<DelkildeView>(p => p
            .Add(c => c.Delkilde, detail)
            .Add(c => c.Language, language)
            .Add(c => c.KildeHref, id => $"/kilder?kilde={id}")
            .Add(c => c.DelkildeHref, id => $"/kilder?delkilde={id}")
            .Add(c => c.DatasamlingHref, id => $"/kilder?datasamling={id}"));
    }

    [Fact]
    public void View_WhenADatasamlingHasNoVariables_ThenItsRowSaysSoAndADelkildesDoesNot()
    {
        // This payload carries no count per delkilde, so only a datasamling's nought is a fact. (Fhi.Metadata-l9l2n.277)
        var view = View(Detail(Wave) with { Datasamlinger = [new() { Id = Blood, Name = "Blodprøver" }] });
        var rows = view.FindAll(".munin-explorer-hierarchy__leaf").Select(row => row.TextContent.Trim());

        Assert.Equal(["Blodprøver (ingen variabler å vise)", "Klinikk"], rows.Order(StringComparer.Ordinal));
    }

    private static string Fact(IRenderedComponent<DelkildeView> view, string label) =>
        view.FindAll(".munin-explorer-page dt, dt").First(dt => dt.TextContent.Trim() == label && dt.NextElementSibling is { } dd
            && !dd.ClassList.Contains("munin-explorer-page__fact")).NextElementSibling!.TextContent;

    [Fact]
    public void View_WhenTheKildeSuppliesAValue_ThenItSaysSoAndTheBagsCopyIsNotDrawn()
    {
        var view = View(Detail(Wave));

        Assert.Contains("UiT", Fact(view, "Dataansvarlig"), StringComparison.Ordinal);
        Assert.Contains("Arvet fra kilden Tromsøundersøkelsen", Fact(view, "Dataansvarlig"), StringComparison.Ordinal);
        Assert.DoesNotContain("Arvet", Fact(view, "Databehandler"), StringComparison.Ordinal);
        Assert.DoesNotContain("Gammel verdi", view.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Lovverk")]
    [InlineData("Dataansvarlig")]
    [InlineData("Databehandler")]
    [InlineData("GradAvPersonidentifikasjon")]
    public void View_WhenTheBagHoldsAnOldCopy_ThenTheTypedValueIsDrawn(string key)
    {
        var view = View(Detail(Wave) with
        {
            EffectiveLegalBasis = "Helseregisterloven",
            EffectivePersonIdentificationLevel = "indirectlyIdentifiable",
            AdditionalProperties = new Dictionary<string, string?> { [key] = "Gammel verdi i sekken" },
            PropertyMetadata =
            [
                new()
                {
                    Key = key,
                    GroupKey = "ansvar",
                    Type = "String",
                    DisplayNameTranslations = new Dictionary<string, string> { ["no"] = key },
                    GroupTranslations = new Dictionary<string, string> { ["no"] = "Ansvar" },
                },
            ],
            Sections = [new() { Key = "ansvar" }],
        });

        Assert.DoesNotContain("Gammel verdi", view.Markup, StringComparison.Ordinal);
        Assert.Single(view.FindAll("dt"), dt => dt.TextContent.Trim() == key);
    }

    [Fact]
    public void View_WhenDelkilderStandAbove_ThenTheyAreStepsInThePlaceLineBetweenKildeAndName()
    {
        var above = Guid.NewGuid();
        var view = View(Detail(Wave) with { Path = [new() { Id = above, Code = "A", Name = "Alle undersøkelser" }] });

        Assert.Equal(["Tromsøundersøkelsen", "Alle undersøkelser", "Tromsø7"],
                     view.FindAll(".munin-explorer-datasamling__header nav li").Select(step => step.TextContent.Trim()));
        Assert.NotNull(view.Find($".munin-explorer-datasamling__header nav a[href='/kilder?delkilde={above}']"));
    }

    [Fact]
    public void View_WhenTheKildeTakesApplications_ThenSokOmTilgangPointsThere() =>
        Assert.Contains(View(Detail(Wave)).FindAll("a[href='https://eksempel.no/soknad']"),
                        link => link.TextContent.Trim() == "Søk om tilgang");

    [Fact]
    public void View_WhenItHasDelkilderAndDatasamlinger_ThenBothAreListedWithTheirLinks()
    {
        var view = View(Detail(Wave));

        Assert.NotNull(view.Find($"a[href='/kilder?delkilde={Clinic}']"));
        Assert.NotNull(view.Find($"a[href='/kilder?datasamling={Blood}']"));
    }

    // The page's own list recurses as the kilde tree does, so a delkilde two levels down keeps its link,
    // its English name and its datasamling's count.
    [Fact]
    public void View_WhenAChildDelkildeHasItsOwn_ThenTheGrandchildIsListedInTheReadersLanguageWithLinks()
    {
        var grandchild = Guid.NewGuid();
        var saliva = Guid.NewGuid();
        var view = View(Detail(Wave) with
        {
            Children =
            [
                new()
                {
                    Id = Clinic, Name = "Klinikk", NameEn = "Clinic",
                    Children =
                    [
                        new()
                        {
                            Id = grandchild, Name = "Poliklinikk", NameEn = "Outpatient clinic",
                            Datasamlinger = [new() { Id = saliva, Name = "Spytt", NameEn = "Saliva", VariableCount = 7 }],
                        },
                    ],
                },
            ],
        }, "en");

        Assert.NotNull(view.Find($"a[href='/kilder?delkilde={grandchild}']"));
        var row = view.Find($"a[href='/kilder?datasamling={saliva}']").Closest("li")!;
        Assert.Contains("Saliva", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("7", row.TextContent, StringComparison.Ordinal);
        Assert.Contains("Outpatient clinic", view.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Poliklinikk", view.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void View_WhenTheCatalogueGroupsDataansvarlig_ThenThatSectionDrawsItOnceWithItsCaptionAndTheAccessBlock()
    {
        var placed = JsonSerializer.Deserialize<DelkildeDetail>(
            """
            { "propertyMetadata": [{ "key": "Dataansvarlig", "displayNameTranslations": { "no": "Dataansvarlig" },
                "groupTranslations": { "no": "Ansvar" }, "groupKey": "ansvar", "sortOrder": 10, "type": "Text", "options": [] }],
              "sections": [{ "groupKey": "ansvar", "groupTranslations": { "no": "Ansvar" }, "isBuiltIn": false }] }
            """, MuninExplorerClient.Json)!;

        var view = View(Detail(Wave) with { PropertyMetadata = placed.PropertyMetadata, Sections = placed.Sections });

        Assert.Single(view.FindAll("dt"), dt => dt.TextContent.Trim() == "Dataansvarlig");
        Assert.Contains("Arvet fra kilden Tromsøundersøkelsen", Fact(view, "Dataansvarlig"), StringComparison.Ordinal);
        Assert.Contains("Databehandler", view.Find("#munin-explorer-section-ansvar").TextContent, StringComparison.Ordinal);
        Assert.Empty(view.FindAll("#munin-explorer-access"));
        Assert.DoesNotContain("Gammel verdi", view.Markup, StringComparison.Ordinal);
    }

    private static DelkildeDetail Bilingual() => Detail(Wave) with
    {
        DescriptionEn = "The seventh survey.",
        AdditionalProperties = new Dictionary<string, string?>
        {
            ["NavnEngelsk"] = "Tromsø 7",
            ["BeskrivelseEngelsk"] = "The seventh survey.",
        },
        PropertyMetadata = JsonSerializer.Deserialize<List<PropertyMetadataEntry>>(
            """
            [{ "key": "NavnEngelsk", "displayNameTranslations": { "no": "Navn på engelsk" }, "groupTranslations": { "no": "Identifikasjon" },
               "groupKey": "identifikasjon", "type": "String", "options": [] },
             { "key": "BeskrivelseEngelsk", "displayNameTranslations": { "no": "Beskrivelse på engelsk" }, "groupTranslations": { "no": "Beskrivelse" },
               "groupKey": "beskrivelse", "type": "Text", "options": [] }]
            """, MuninExplorerClient.Json)!,
        Sections = [new() { Key = "identifikasjon" }, new() { Key = "beskrivelse" }],
    };

    private static IReadOnlyList<(string Label, string Text, string? Lang)> OtherLanguage(IRenderedComponent<DelkildeView> view) =>
        [.. view.FindAll("#munin-explorer-metadata dt").Select(dt =>
            (dt.TextContent.Trim(), dt.NextElementSibling!.TextContent.Trim(),
             (dt.NextElementSibling!.QuerySelector("[lang]") ?? dt.NextElementSibling).GetAttribute("lang")))];

    [Theory]
    [InlineData("nb", "Navn på engelsk", "Tromsø 7", "Beskrivelse på engelsk", "The seventh survey.", "en")]
    [InlineData("en", "Name in Norwegian", "Tromsø7", "Description in Norwegian", "Den sjuende undersøkelsen.", "no")]
    public void View_WhenBothLanguagesAreHeld_ThenTheOtherOnesTwoTextsStandTogetherUnderMetadata(
        string reader, string nameLabel, string name, string descriptionLabel, string description, string lang)
    {
        var view = View(Bilingual(), reader);

        Assert.Equal([(nameLabel, name, lang), (descriptionLabel, description, lang)], OtherLanguage(view));
        Assert.Empty(view.FindAll("#munin-explorer-section-identifikasjon, #munin-explorer-section-beskrivelse"));
    }

    [Theory]
    [InlineData("nb")]
    [InlineData("en")]
    public void View_WhenTheEnglishTextsAreMissing_ThenNeitherPageDrawsARowForThem(string reader) =>
        Assert.Empty(OtherLanguage(View(Bilingual() with
        {
            PreferredTermEn = null,
            DescriptionEn = null,
            AdditionalProperties = new Dictionary<string, string?>(),
        }, reader)));

    [Fact]
    public void View_WhenOnlyTheEnglishNameIsHeld_ThenItsRowKeepsItsLabel() =>
        Assert.Equal([("Navn på engelsk", "Tromsø 7", "en")], OtherLanguage(View(Bilingual() with { DescriptionEn = null })));

    // The merged section holds the reader's-language block too, so it takes the block's lang, not the Norwegian group's.
    [Fact]
    public void View_WhenANorwegianOnlyMetadataGroupIsMergedForAnEnglishReader_ThenTheHeadingCarriesNoNorwegianLang()
    {
        var bilingual = Bilingual();
        var view = View(bilingual with
        {
            AdditionalProperties = new Dictionary<string, string?>(bilingual.AdditionalProperties) { ["Kildesystemdato"] = "11.05.2026" },
            PropertyMetadata = JsonSerializer.Deserialize<List<PropertyMetadataEntry>>(
                """
                [{ "key": "Kildesystemdato", "displayNameTranslations": { "no": "Sist oppdatert (kildesystem)" },
                   "groupTranslations": { "no": "Metadata" }, "groupKey": "versjonering", "type": "String", "options": [] }]
                """, MuninExplorerClient.Json)!,
            Sections = [new() { Key = "versjonering" }],
        }, "en");

        var heading = Assert.Single(view.FindAll("h2, h3, h4, h5"), heading => heading.TextContent.Trim() == "Metadata");
        Assert.Null(heading.Closest("[lang='no']"));
        Assert.Empty(heading.QuerySelectorAll("[lang='no']"));
        Assert.Contains("11.05.2026", view.Find($"#{DetailSectionIds.Metadata}").TextContent, StringComparison.Ordinal);
    }

    // Without the view's own block the first group keeps its id; every group is drawn, in order, whatever its casing.
    [Fact]
    public void View_WhenThreeCatalogueGroupsAreCalledMetadata_ThenTheFirstHoldsAllThree()
    {
        var view = View(Detail(Wave) with
        {
            PreferredTermEn = null,
            AdditionalProperties = new Dictionary<string, string?> { ["A"] = "en", ["B"] = "to", ["C"] = "tre" },
            PropertyMetadata = JsonSerializer.Deserialize<List<PropertyMetadataEntry>>(
                """
                [{ "key": "A", "displayNameTranslations": { "no": "Felt A" }, "groupTranslations": { "no": "Metadata" }, "groupKey": "a", "type": "String", "options": [] },
                 { "key": "B", "displayNameTranslations": { "no": "Felt B" }, "groupTranslations": { "no": "metadata" }, "groupKey": "b", "type": "String", "options": [] },
                 { "key": "C", "displayNameTranslations": { "no": "Felt C" }, "groupTranslations": { "no": "METADATA" }, "groupKey": "c", "type": "String", "options": [] }]
                """, MuninExplorerClient.Json)!,
            Sections = [new() { Key = "a" }, new() { Key = "b" }, new() { Key = "c" }],
        });

        var section = view.Find("#munin-explorer-section-a");

        Assert.Single(view.FindAll("h2, h3, h4, h5"), heading => heading.TextContent.Trim().Equals("Metadata", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(view.FindAll("#munin-explorer-section-b, #munin-explorer-section-c"));
        Assert.Equal(["Felt A", "Felt B", "Felt C"],
                     section.QuerySelectorAll("dt").Select(dt => dt.TextContent.Trim()).Where(label => label.StartsWith("Felt", StringComparison.Ordinal)));
    }

    // Runa's Wave 1 shape: a catalogue group called «Metadata» beside the view's own block of that name.
    [Theory]
    [InlineData("nb", "Beskrivelse på engelsk")]
    [InlineData("en", "Description in Norwegian")]
    public void View_WhenTheCatalogueCallsAGroupMetadata_ThenOneMetadataSectionHoldsItAndTheOtherLanguage(
        string reader, string otherLanguageLabel)
    {
        var bilingual = Bilingual();
        var view = View(bilingual with
        {
            AdditionalProperties = new Dictionary<string, string?>(bilingual.AdditionalProperties) { ["Kildesystemdato"] = "11.05.2026" },
            PropertyMetadata = JsonSerializer.Deserialize<List<PropertyMetadataEntry>>(
                """
                [{ "key": "Kildesystemdato", "displayNameTranslations": { "no": "Sist oppdatert (kildesystem)", "en": "Last updated (source system)" },
                   "groupTranslations": { "no": "Metadata", "en": "Metadata" }, "groupKey": "versjonering", "type": "String", "options": [] }]
                """, MuninExplorerClient.Json)!,
            Sections = [new() { Key = "versjonering" }],
        }, reader);

        var metadata = view.Find($"#{DetailSectionIds.Metadata}").TextContent;

        Assert.Single(view.FindAll("h2, h3, h4, h5"), heading => heading.TextContent.Trim() == "Metadata");
        Assert.Single(view.FindAll("nav a"), link => link.TextContent.Trim() == "Metadata");
        Assert.Contains("11.05.2026", metadata, StringComparison.Ordinal);
        Assert.Contains(otherLanguageLabel, metadata, StringComparison.Ordinal);
    }

    [Fact]
    public void View_WhenTheReaderReadsEnglish_ThenTheEnglishNameAndLabelsAreUsed()
    {
        var view = View(Detail(Wave), "en");

        Assert.Contains(view.FindAll("h2"), heading => heading.TextContent.Trim() == "Tromsø 7");
        Assert.Contains("Inherited from the source", Fact(view, "Data controller"), StringComparison.Ordinal);
    }

    private IRenderedComponent<KildeExplorer> Explorer(Client client, bool on, string query)
    {
        Register(client, on);
        SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost/kilder?{query}");

        return Render<KildeExplorer>();
    }

    [Fact]
    public void Explorer_WhenTheLinkNamesADelkilde_ThenItsPageOpensWithAWayBackToTheKilde()
    {
        var cut = Explorer(new Client(), on: true, $"kilde={Tromso}&delkilde={Wave}");

        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<DelkildeView>()));
        var back = cut.Find("a.munin-explorer-kilder__back").GetAttribute("href")!;
        Assert.Contains($"kilde={Tromso}", back, StringComparison.Ordinal);
        Assert.DoesNotContain("delkilde=", back, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(0, false)]
    public void Explorer_WhenTheDelkildeHasVariables_ThenTheLinkNarrowsTheVariableListToThatDelkilde(int variables, bool linked)
    {
        var client = new Client { Answer = id => Task.FromResult<DelkildeDetail?>(Detail(id) with { VariableCount = variables }) };
        Register(client, true);
        SetRendererInfo(new RendererInfo("Server", true));
        Go($"kilde={Tromso}&delkilde={Wave}");
        var cut = Render<KildeExplorer>(p => p.Add(c => c.VariableExplorerPath, "/variabler"));
        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<DelkildeView>()));

        var link = cut.FindAll("a").FirstOrDefault(a => a.TextContent.Trim() == "Vis bare variabler fra denne delkilden");

        Assert.Equal(linked, link is not null);
        if (link is not null)
        {
            Assert.EndsWith($"/variabler?delkildeIds={Wave}", link.GetAttribute("href"), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Explorer_WhenADatasamlingIsNamedByItsCodeToo_ThenTheDelkildeIsDropped()
    {
        var client = new Client();
        var cut = Explorer(client, on: true, $"kilde={Tromso}&datasamling=K_TR.X&delkilde={Wave}");

        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        Assert.Null(cut.FindComponent<KildeSearch>().Instance.SelectedDelkildeId);
        Assert.Empty(client.Asked);
    }

    // A link by the kilde's code is written back as it came, and a host's parameter added later arrives
    // as an alias of the open kilde; the delkilde has to stay in both, or a copied link loses the page.
    [Fact]
    public void Explorer_WhenTheAddressIsWrittenAgain_ThenTheDelkildeStaysInIt()
    {
        var history = new HistoryRecorder(JSInterop.JSRuntime);
        Services.AddSingleton<IJSRuntime>(history);
        var client = new Client();
        var cut = Explorer(client, on: true, $"kilde=tr&delkilde={Wave}");
        cut.WaitForAssertion(() => Assert.Equal($"/kilder?kilde=tr&delkilde={Wave}", history.Written.LastOrDefault()));

        Go($"kilde=tr&delkilde={Wave}&utm_source=x");

        cut.WaitForAssertion(() =>
            Assert.Equal($"/kilder?utm_source=x&kilde=tr&delkilde={Wave}", history.Written.LastOrDefault()));
        Assert.NotNull(cut.FindComponent<DelkildeView>());
        Assert.Equal([Wave], client.Asked);
    }

    private void Go(string query) => Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost/kilder?{query}");

    [Fact]
    public void Explorer_WhenTheOpenLinkIsFollowedAndTheKildesAddressComesBack_ThenThePageOpensAndTheKildeComesBack()
    {
        var cut = Explorer(new Client(), on: true, $"kilde={Tromso}");
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("a[href*='delkilde=']").Count));
        var href = cut.Find($"a[href*='delkilde={Wave}']").GetAttribute("href")!;

        Services.GetRequiredService<NavigationManager>().NavigateTo(href);
        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<DelkildeView>()));
        Go($"kilde={Tromso}");

        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<KildeView>()));
        Assert.Empty(cut.FindComponents<DelkildeView>());
    }

    [Fact]
    public void Explorer_WhenADelkildePageWasServed_ThenTheKildesTreeDoesNotAskAgain()
    {
        var client = new Client();
        var cut = Explorer(client, on: true, $"kilde={Tromso}&delkilde={Clinic}");
        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<DelkildeView>()));

        Go($"kilde={Tromso}");

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("a[href*='delkilde=']").Count));
        Assert.Equal([Clinic], client.Asked);
    }

    [Fact]
    public void Explorer_WhenTheKildeIsNamedByItsCode_ThenTheDelkildeStillOpens()
    {
        var cut = Explorer(new Client(), on: true, $"kilde=tr&delkilde={Wave}");

        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<DelkildeView>()));
    }

    [Fact]
    public void Explorer_WhenTheDelkildeHasNoKilde_ThenNothingIsOpened()
    {
        var client = new Client();
        var cut = Explorer(client, on: true, $"delkilde={Wave}");

        cut.WaitForAssertion(() => Assert.Null(cut.FindComponent<KildeSearch>().Instance.SelectedKildeId));
        Assert.Null(cut.FindComponent<KildeSearch>().Instance.SelectedDelkildeId);
        Assert.Empty(client.Asked);
    }

    [Theory]
    [InlineData(false, "Kunne ikke hente delkilden nå. Prøv igjen om litt.")]
    [InlineData(true, null)]
    public void Explorer_WhenTheDelkildeCannotBeRead_ThenTheStatusLineSaysWhy(bool limited, string? text)
    {
        var client = new Client
        {
            Answer = _ => throw (limited ? new MuninExplorerRateLimitedException(TimeSpan.FromSeconds(5)) : new HttpRequestException("down")),
        };
        var cut = Explorer(client, on: true, $"kilde={Tromso}&delkilde={Wave}");

        cut.WaitForAssertion(() => Assert.Equal(text ?? Texts.For("no").RateLimitError,
                                                cut.Find(".infobox--bg-yellow").TextContent.Trim()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void KildeSearch_WhenAHostMountsItWithADelkilde_ThenThePageNeedsTheFlag(bool on)
    {
        var client = new Client();
        Register(client, on);

        var cut = Render<KildeSearch>(p => p.Add(c => c.SelectedKildeId, Tromso).Add(c => c.SelectedDelkildeId, Wave));

        cut.WaitForAssertion(() => Assert.Equal(on ? 1 : 0, cut.FindComponents<DelkildeView>().Count));
        Assert.Equal(on ? [Wave] : [], client.Asked);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void KildeSearch_WhenTheDelkildeHasNoKildeOrStandsBesideADatasamling_ThenItIsIgnored(bool kilde, bool datasamling)
    {
        var client = new Client();
        Register(client, true);

        var cut = Render<KildeSearch>(p => p
            .Add(c => c.SelectedKildeId, kilde ? Tromso : null)
            .Add(c => c.SelectedDatasamlingId, datasamling ? Blood : null)
            .Add(c => c.SelectedDelkildeId, Wave));

        cut.WaitForAssertion(() => Assert.Equal(kilde, cut.FindAll(".munin-explorer-drilldown").Count == 1));
        Assert.Empty(cut.FindComponents<DelkildeView>());
        Assert.Empty(client.Asked);
    }

    [Fact]
    public void KildeSearch_WhenTheReaderGoesBackFromADelkildeAndOpensAnotherKilde_ThenThatKildeIsDrawn()
    {
        // No href from the host, so back is the button and the delkilde must leave with it (Fhi.Metadata-9huq2.71).
        var client = new Client { Kilder = [new() { Id = Guid.NewGuid(), Code = "K_ALS", Name = "Als registeret" }] };
        Register(client, true);
        var cut = Render<KildeSearch>(p => p.Add(c => c.SelectedKildeId, Tromso).Add(c => c.SelectedDelkildeId, Wave));
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<DelkildeView>()));

        cut.Find(".munin-explorer-drilldown > button.munin-explorer-kilder__back").Click();
        cut.WaitForElement(".munin-explorer-kilder tbody th button").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<KildeView>()));
        Assert.Empty(cut.FindComponents<DelkildeView>());
    }

    [Fact]
    public void Explorer_WhenTheDelkildeIsNotPublished_ThenItSaysNotFound()
    {
        var client = new Client { Answer = _ => Task.FromResult<DelkildeDetail?>(null) };
        var cut = Explorer(client, on: true, $"kilde={Tromso}&delkilde={Wave}");

        cut.WaitForAssertion(() =>
            Assert.Equal("Fant ingen detaljer for denne delkilden.", cut.Find(".infobox--bg-yellow").TextContent.Trim()));
        Assert.Empty(cut.FindComponents<DelkildeView>());
    }

    [Fact]
    public void Explorer_WhenTheFlagIsOff_ThenTheKeyIsTheHostsAndTheKildeOpens()
    {
        var client = new Client();
        var cut = Explorer(client, on: false, $"kilde={Tromso}&delkilde={Wave}");

        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<KildeView>()));
        Assert.Empty(client.Asked);
        var address = cut.FindComponent<KildeSearch>().Instance.DatasamlingHref!(null);
        Assert.Equal(1, address.Split("delkilde=").Length - 1);
        Assert.Null(cut.FindComponent<KildeSearch>().Instance.SelectedDelkildeId);
    }

    [Fact]
    public void Explorer_WhenADatasamlingIsNamedToo_ThenTheDelkildeIsDropped()
    {
        var client = new Client();
        var cut = Explorer(client, on: true, $"kilde={Tromso}&datasamling={Blood}&delkilde={Wave}");

        cut.WaitForAssertion(() => Assert.Equal(Blood, cut.FindComponent<KildeSearch>().Instance.SelectedDatasamlingId));
        Assert.Null(cut.FindComponent<KildeSearch>().Instance.SelectedDelkildeId);
        Assert.Empty(client.Asked);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    public void AddMuninExplorer_WhenTheKeyIsSet_ThenThePageFollowsItInBothOverloads(string? value, bool on)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MuninExplorer:ApiBaseUrl"] = "https://explorer.munin.skytest.fhi.no",
            ["MuninExplorer:Features:DelkildePage"] = value,
        }).Build();

        var section = new ServiceCollection().AddMuninExplorer(configuration).BuildServiceProvider();
        var code = new ServiceCollection().AddSingleton<IConfiguration>(configuration)
            .AddMuninExplorer(o => o.ApiBaseUrl = "https://explorer.munin.skytest.fhi.no").BuildServiceProvider();

        Assert.Equal(on, section.GetRequiredService<DelkildePageSwitch>().On);
        Assert.Equal(on, code.GetRequiredService<DelkildePageSwitch>().On);
    }

    // Copied from ExplorerDelkildeDetailDto and ExplorerDelkildeKildeDto on Munin main (#7680).
    private const string DetailNames =
        "id code kortNavn preferredTerm preferredTermEn beskrivelse beskrivelseEn opprettet sistOppdatert gyldigFra gyldigTil lovverk "
        + "dataansvarlig databehandler gradAvPersonidentifikasjon effectiveGyldigFra effectiveGyldigTil effectiveLovverk "
        + "effectiveDataansvarlig effectiveDatabehandler effectiveGradAvPersonidentifikasjon gyldigFraSource gyldigTilSource "
        + "lovverkSource dataansvarligSource databehandlerSource gradAvPersonidentifikasjonSource effectiveKildetype variableCount "
        + "additionalProperties inheritedProperties ownKildeProperties propertyMetadata sections parentDelkildeId path datasamlinger "
        + "children parentKildeId parentKildeNavn parentKildeNavnEn kilde";

    [Fact]
    public void Contract_WhenItsWireNamesAreListed_ThenTheyAreTheEndpoints()
    {
        static IEnumerable<string> Names(object value) =>
            JsonSerializer.SerializeToElement(value, value.GetType(), MuninExplorerClient.Json).EnumerateObject().Select(property => property.Name);

        Assert.Equal(DetailNames.Split(' ').Order(), Names(new DelkildeDetail { Kilde = new() }).Order());
        Assert.Equal(new[] { "id", "code", "kortNavn", "preferredTerm", "preferredTermEn", "kildetype", "dataansvarlig", "accessProperties" }.Order(),
                     Names(new DelkildeKilde()).Order());
        Assert.Equal(new[] { "id", "code", "name", "nameEn" }.Order(), Names(new DelkildePathStep()).Order());
    }

    [Fact]
    public void DelkildeDetail_WhenReadFromTheEndpointsShape_ThenTheTypedFieldsAndSourcesArrive()
    {
        // The wire names of ExplorerDelkildeDetailDto on Munin main (#7680); no capture exists until an environment serves it.
        var detail = JsonSerializer.Deserialize<DelkildeDetail>(
            """
            { "id": "0c027ce6-2994-45bf-99ec-facad3d1703e", "code": "K_TR.T7", "preferredTerm": "Tromsø7",
              "effectiveLovverk": "Helseregisterloven", "lovverkSource": { "sourceLevel": "kilde", "sourceName": "Tromsø" },
              "path": [{ "id": "83ced574-6d32-447e-ad65-c54c63327476", "code": "K_TR.A", "name": "A", "nameEn": null }],
              "kilde": { "preferredTerm": "Tromsø", "accessProperties": { "SoknadOmTilgangUrl": "https://eksempel.no" } },
              "datasamlinger": null, "children": null }
            """, MuninExplorerClient.Json)!;

        Assert.Equal(("Helseregisterloven", "kilde"), (detail.EffectiveLegalBasis, detail.LegalBasisSource?.SourceLevel));
        Assert.Equal("A", Assert.Single(detail.Path).Name);
        Assert.Equal("https://eksempel.no", detail.Kilde?.AccessProperties["SoknadOmTilgangUrl"]);
        Assert.Empty(detail.Children);
    }
}
