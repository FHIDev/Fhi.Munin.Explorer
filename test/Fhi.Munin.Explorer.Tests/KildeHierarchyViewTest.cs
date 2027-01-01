using System.Text.Json;
using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public sealed class KildeHierarchyViewTest : ExplorerTestContext
{
    private sealed class Client : EmptyMuninExplorerClient
    {
        internal Func<Guid, CancellationToken, Task<KildeHierarchy?>> Fetch { get; set; } =
            (id, _) => Task.FromResult<KildeHierarchy?>(new() { KildeId = id });
        internal List<(Guid Id, CancellationToken Token)> Calls { get; } = [];

        public override Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Calls.Add((id, cancellationToken));
            return Fetch(id, cancellationToken);
        }

        public override Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeDetail?>(new()
            {
                Id = id,
                PreferredTerm = "Register",
                Datasamlinger =
                [new() { Id = Guid.NewGuid(), Name = "Collection", Description = "Retained description" }]
            });
    }

    private IRenderedComponent<KildeHierarchyView> Mount(
        Client client, Guid id, string language = "nb", Func<Guid, string>? datasamlingHref = null)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        return Render<KildeHierarchyView>(p => p
            .Add(c => c.KildeId, id)
            .Add(c => c.Language, language)
            .Add(c => c.DatasamlingHref, datasamlingHref));
    }

    /// <summary>The tree with a route out of every datasamling, which is what Kelda mounts.</summary>
    private IRenderedComponent<KildeHierarchyView> MountWithRoute(Guid id)
    {
        var client = new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id)) };

        return Mount(client, id, datasamlingHref: d => $"/kilder?kilde={id}&datasamling={d}");
    }

    private static IReadOnlyList<IElement> OpenLinks(IRenderedComponent<KildeHierarchyView> cut) =>
        cut.FindAll("a.munin-explorer-hierarchy__open");

    [Fact]
    public void Render_WhenADatasamlingCanBeOpened_ThenItsLinkIsOutsideEverySummary()
    {
        // The whole point of the control, and the one way it fails silently. Inside a <summary> the
        // link joins the summary's accessible name and — Blink exempts only form controls — a
        // Ctrl+click would open a tab AND toggle the node the reader was reading.
        var cut = MountWithRoute(Guid.NewGuid());

        Assert.NotEmpty(OpenLinks(cut));
        Assert.Empty(cut.FindAll("summary a"));
        Assert.All(OpenLinks(cut), link => Assert.Equal("li", link.ParentElement?.LocalName));
        Assert.All(cut.FindAll("summary"), summary =>
            Assert.DoesNotContain("Åpne", AccessibleName.Of(summary), StringComparison.Ordinal));
    }

    [Fact]
    public void Render_WhenADatasamlingHasVariabelgrupper_ThenItsLinkIsASiblingOfTheDisclosureRatherThanOfItsChildren()
    {
        // A node with children is the case the defect lived in: the link has to leave the <details>
        // entirely, not merely leave the <summary> — inside it, collapsed, it would not be there at
        // all, and the disclosure would still own the press.
        var cut = MountWithRoute(Guid.NewGuid());
        var branch = cut.FindAll("li").Single(li =>
            li.Children.Any(child => child.LocalName == "details")
            && li.Children.Any(child => child.ClassList.Contains("munin-explorer-hierarchy__open")));

        var details = branch.Children.Single(child => child.LocalName == "details");

        Assert.Contains("Collection", details.QuerySelector("summary")!.TextContent, StringComparison.Ordinal);

        // Its own <details> and not an ancestor's: inside it the link would be disclosure content,
        // hidden while the node is collapsed, which is every node the reader has not opened.
        Assert.Empty(details.QuerySelectorAll("a"));
    }

    [Fact]
    public void Render_WhenADatasamlingCanBeOpened_ThenTheLinkCarriesTheHrefAndNamesTheDatasamling()
    {
        var id = Guid.NewGuid();
        var cut = MountWithRoute(id);
        var direct = OpenLinks(cut).Single(link => AccessibleName.Of(link) == "Åpne datasamlingen Direct");

        // A real href rather than an onclick: middle-click and Ctrl+click are the reader's, and
        // nothing here intercepts the press.
        Assert.StartsWith($"/kilder?kilde={id}&datasamling=", direct.GetAttribute("href"), StringComparison.Ordinal);
        Assert.Equal("Åpne", direct.TextContent);
        Assert.Equal("Åpne datasamlingen Direct", AccessibleName.Of(direct));
    }

    [Fact]
    public void Render_WhenOnlyDatasamlingerCanBeOpened_ThenNoDelkildeOrVariabelgruppeCarriesALink()
    {
        // Only a datasamling has a page, so only a datasamling gets a link. The tree carries four
        // nodes that are not one, and a link on any of them would be a route to nowhere.
        var cut = MountWithRoute(Guid.NewGuid());

        Assert.Equal(2, OpenLinks(cut).Count);
        Assert.Equal(
            ["Åpne datasamlingen Collection", "Åpne datasamlingen Direct"],
            OpenLinks(cut).Select(AccessibleName.Of).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Render_WhenNoHostWiredARoute_ThenTheTreeDrawsNoLinkAtAll()
    {
        // The default, and Runa's mount: it reaches a datasamling through the variable that named
        // one, so a link here would be a second route with nothing behind it.
        var id = Guid.NewGuid();
        var cut = Mount(new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id)) }, id);

        Assert.Empty(OpenLinks(cut));
        Assert.Empty(cut.FindAll("a"));
    }

    [Fact]
    public void Render_WhenAllNodeKindsOccur_ThenTheirAncestryAndCollapsedDisclosuresArePreserved()
    {
        var id = Guid.NewGuid();
        var cut = Mount(new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id)) }, id);

        Assert.Equal(7, cut.FindAll("li").Count);
        Assert.All(cut.FindAll("ul"), list => Assert.Equal("list", list.GetAttribute("role")));
        Assert.Equal(3, cut.FindAll("details").Count);
        Assert.All(cut.FindAll("details"), d => Assert.False(d.HasAttribute("open")));
        Assert.Empty(cut.FindAll("[role=tree], input, button"));
        Assert.Contains("Orphan", cut.Find("li > details > ul").TextContent);
        Assert.Contains("Nested group", cut.Find("li > details > ul > li > details > ul").TextContent);
        Assert.All(cut.FindAll("summary"), summary => Assert.False(string.IsNullOrWhiteSpace(AccessibleName.Of(summary))));
        Assert.All(cut.FindAll(".munin-explorer-hierarchy__leaf"), leaf =>
            Assert.Null(leaf.QuerySelector("summary")));
        Assert.All(cut.FindAll(".munin-explorer-hierarchy__count"), count =>
            Assert.Contains("variabler", count.TextContent));
    }

    [Theory]
    [InlineData(nameof(SiblingOrderFixtures.KildeKK))]
    [InlineData(nameof(SiblingOrderFixtures.ManualCancerFirst))]
    [InlineData(nameof(SiblingOrderFixtures.NewChildAfterManualPrefix))]
    [InlineData(nameof(SiblingOrderFixtures.ResetToSource))]
    public void From_WhenTheAnswerRanksAKildesChildren_ThenTheyAreInTheResolvedOrder(string fixture)
    {
        // The rank the API resolved is the only way a curator's move, a new child or a reset reaches
        // the tree; presentationOrder numbers each kind apart, so it cannot interleave them.
        var scope = SiblingOrderFixtures.Named(fixture);
        var hierarchy = new KildeHierarchy
        {
            KildeId = SiblingOrderFixtures.KildeKkId,
            Delkilder = [.. scope.Delkilder.Select(s => new HierarchyDelkilde { Id = s.Id, Name = s.Name, DisplayOrder = s.DisplayOrder })],
            DirectDatasamlinger =
                [.. scope.Datasamlinger.Select(s => new HierarchyDatasamling { Id = s.Id, Name = s.Name, DisplayOrder = s.DisplayOrder })]
        };

        Assert.Equal(scope.Expected, KildeHierarchyNode.From(hierarchy).Select(n => n.Name));
    }

    [Fact]
    public void From_WhenRanksInterleaveTheKindsAtRootAndNested_ThenNeitherKindIsGroupedFirst()
    {
        // Either kind first, at either level, fails here — the same structure the filter panel's
        // tree is held to, so the two trees cannot drift apart.
        var nodes = KildeHierarchyNode.From(InterleavedKilde.Hierarchy(ranked: true));

        Assert.Equal(["Registrering", "Fødsel", "Oppfølging"], nodes.Select(n => n.Name));
        Assert.Equal(["Kontroll", "Svangerskap", "Utskriving"], nodes[1].Children.Select(n => n.Name));
        Assert.Equal(
            [KildeNodeKind.Datasamling, KildeNodeKind.Delkilde, KildeNodeKind.Datasamling],
            nodes[1].Children.Select(n => n.Kind));
    }

    [Fact]
    public void From_WhenTheAnswerPredatesDisplayOrder_ThenPayloadOrderHoldsAndPresentationOrderIsIgnored()
    {
        // An older API's payload order is the imported order it already applied. presentationOrder
        // counts each kind on its own scale, so sorting by it — or by name — would invent an order.
        var hierarchy = new KildeHierarchy
        {
            Delkilder = [new() { Name = "Ås" }, new() { Name = "First", PresentationOrder = 1 }],
            DirectDatasamlinger = [new() { Name = "Zulu", PresentationOrder = 2 }, new() { Name = "Ægir" }, new() { Name = "Beta" }]
        };

        Assert.Equal(["Ås", "First", "Zulu", "Ægir", "Beta"], KildeHierarchyNode.From(hierarchy).Select(n => n.Name));
    }

    [Fact]
    public void From_WhenAGroupOccursUnderTwoOwners_ThenItsPositionsHaveDifferentKeys()
    {
        var group = new HierarchyVariabelgruppe { Id = Guid.NewGuid(), Name = "Shared" };
        var hierarchy = new KildeHierarchy
        {
            DirectDatasamlinger =
            [new() { Id = Guid.NewGuid(), Variabelgrupper = [group] }, new() { Id = Guid.NewGuid(), Variabelgrupper = [group] }]
        };
        var nodes = KildeHierarchyNode.From(hierarchy);
        Assert.NotEqual(nodes[0].Children[0].Key, nodes[1].Children[0].Key);
    }

    [Fact]
    public void From_WhenVariabelgrupperCarryCuratedOrder_ThenTheyFollowItAndTheUnorderedFallBackToName()
    {
        // The level Fhi.Metadata-l9l2n.61 fixed. The two above it honoured presentationOrder from
        // the day the tree was drawn; a variabelgruppe was left in name order because the contract
        // had nowhere to put the number, so this node built with a literal null instead.
        var hierarchy = new KildeHierarchy
        {
            DirectDatasamlinger =
            [new()
            {
                Id = Guid.NewGuid(),
                Variabelgrupper =
                [
                    new() { Id = Guid.NewGuid(), Name = "ALCOHOL", PresentationOrder = 646 },
                    new() { Id = Guid.NewGuid(), Name = "GENERAL INFORMATION", PresentationOrder = 537 },
                    new()
                    {
                        Id = Guid.NewGuid(), Name = "BLOOD SAMPLES", PresentationOrder = 572,
                        ChildVariabelgrupper =
                        [
                            new() { Id = Guid.NewGuid(), Name = "Serum", PresentationOrder = 647 },
                            new() { Id = Guid.NewGuid(), Name = "Åpen" },
                            new() { Id = Guid.NewGuid(), Name = "Plasma", PresentationOrder = 609 }
                        ]
                    }
                ]
            }]
        };

        var groups = KildeHierarchyNode.From(hierarchy)[0].Children;

        Assert.Equal(["GENERAL INFORMATION", "BLOOD SAMPLES", "ALCOHOL"], groups.Select(n => n.Name));

        // The fallback the delkilder and datasamlinger already had: unordered sorts after every
        // ordered sibling rather than before it, and among themselves by the catalogue's collation.
        Assert.Equal(["Plasma", "Serum", "Åpen"], groups[1].Children.Select(n => n.Name));
    }

    [Fact]
    public void From_WhenADelkildesUnassignedGroupsCarryOrder_ThenTheyStaySortedBehindItsRealStructure()
    {
        // The other place reading a group's presentationOrder. Its number counts a sequence of its
        // own — the capture's Tromsø4 numbers datasamlinger 1..2 and groups 537..1189 — so feeding
        // it to the shared sort would let an orphan outrank a datasamling it cannot be compared to.
        var hierarchy = new KildeHierarchy
        {
            Delkilder =
            [new()
            {
                Id = Guid.NewGuid(), Name = "Parent",
                Children = [new() { Id = Guid.NewGuid(), Name = "Child", DisplayOrder = 2 }],
                Datasamlinger = [new() { Id = Guid.NewGuid(), Name = "Collection", DisplayOrder = 1 }],
                UnassignedVariabelgrupper =
                [
                    new() { Id = Guid.NewGuid(), Name = "Åpen gruppe" },
                    new() { Id = Guid.NewGuid(), Name = "Late orphan", PresentationOrder = 537 },
                    new() { Id = Guid.NewGuid(), Name = "Early orphan", PresentationOrder = 1 }
                ]
            }]
        };

        Assert.Equal(
            ["Collection", "Child", "Early orphan", "Late orphan", "Åpen gruppe"],
            KildeHierarchyNode.From(hierarchy)[0].Children.Select(n => n.Name));
    }

    [Fact]
    public void Render_WhenTheTreeIsTheCapturedPayload_ThenItsVariabelgrupperAreDrawnInTheCuratedOrder()
    {
        var hierarchy = JsonSerializer.Deserialize<KildeHierarchy>(
                TestData.Read("hierarchy.json"), MuninExplorerClient.Json)
            ?? throw new InvalidOperationException("hierarchy.json no longer reads as a KildeHierarchy.");

        // The capture's own kilde id: the view treats an answer about another kilde as a failure.
        var cut = Mount(
            new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(hierarchy) }, hierarchy.KildeId);

        // Read off the capture rather than a fixture, because the claim is about the catalogue: the
        // 32 groups under Tromsø4's first visit are a questionnaire's own sequence, and in name
        // order the same list opens on ALCOHOL, ALCOHOL PU70 - Q2, BLOOD SAMPLES.
        var firstVisit = cut.FindAll("details")
            .Single(d => Name(d) == "Tromsø4 - Den fjerde Tromsøundersøkelsen - føste besøk");

        Assert.Equal(
            ["GENERAL INFORMATION", "PHYSICAL EXAMINATION", "BLOOD SAMPLES"],
            firstVisit.QuerySelector("ul")!.Children.Take(3).Select(Name));
    }

    [Fact]
    public async Task Render_WhenTheSourceChangesDuringFetch_ThenLateResultsCannotReplaceTheNewSource()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var pending = new TaskCompletionSource<KildeHierarchy?>();
        var client = new Client { Fetch = (id, _) => id == first ? pending.Task : Task.FromResult<KildeHierarchy?>(Hierarchy(id)) };
        var cut = Mount(client, first);
        Assert.Contains("Laster", cut.Find("[role=status]").TextContent);

        cut.Render(p => p.Add(c => c.KildeId, second));
        Assert.True(client.Calls[0].Token.IsCancellationRequested);
        await cut.InvokeAsync(() => pending.SetResult(new() { KildeId = first }));
        Assert.Equal(7, cut.FindAll("li").Count);
        Assert.Equal("false", cut.Find(".munin-explorer-hierarchy").GetAttribute("aria-busy"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Render_WhenAnOldRequestFailsAfterSwitching_ThenTheCurrentHierarchyStillRenders(bool rateLimited)
    {
        var first = Guid.NewGuid();
        var pending = new TaskCompletionSource<KildeHierarchy?>();
        var client = new Client { Fetch = (id, _) => id == first ? pending.Task : Task.FromResult<KildeHierarchy?>(Hierarchy(id)) };
        var cut = Mount(client, first);
        cut.Render(p => p.Add(c => c.KildeId, Guid.NewGuid()));
        await cut.InvokeAsync(() => pending.SetException(rateLimited ? new MuninExplorerRateLimitedException() : new HttpRequestException("Late failure")));
        Assert.Equal(7, cut.FindAll("li").Count);
        Assert.Empty(cut.FindAll("button"));
    }

    [Fact]
    public void Render_WhenLanguageChanges_ThenLabelsChangeWithoutRefetching()
    {
        var id = Guid.NewGuid();
        var client = new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id)) };
        var cut = Mount(client, id);
        cut.Render(p => p.Add(c => c.Language, "en"));
        Assert.Single(client.Calls);
        Assert.Contains("variables", cut.Find(".munin-explorer-hierarchy__count").TextContent);
        // The name span, not the decorative icon slot that now opens the summary in front of it.
        Assert.Equal(
            "no",
            cut.Find("summary > span:not([aria-hidden]):not(.screenreader-only)").GetAttribute("lang"));
    }

    [Theory]
    [InlineData("nb", "Ingen delkilder")]
    [InlineData("en", "No sub-sources")]
    public void Render_WhenHierarchyIsEmpty_ThenTheLocalizedEmptyStateHasNoDisclosures(string language, string expected)
    {
        var cut = Mount(new Client(), Guid.NewGuid(), language);
        Assert.Contains(expected, cut.Find("[role=status]").TextContent);
        Assert.Empty(cut.FindAll("details"));
    }

    [Fact]
    public async Task Retry_WhenFetchFailed_ThenASecondRequestCanRestoreTheHierarchy()
    {
        var client = new Client { Fetch = (_, _) => throw new HttpRequestException() };
        var cut = Mount(client, Guid.NewGuid());
        Assert.Contains("Kunne ikke laste", cut.Find("[role=status]").TextContent);
        Assert.Equal("Prøv å laste strukturen på nytt", AccessibleName.Of(cut.Find("button")));
        client.Fetch = (id, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id));
        await cut.Find("button").ClickAsync(new());
        Assert.Equal(2, client.Calls.Count);
        Assert.Equal(7, cut.FindAll("li").Count);
    }

    [Theory]
    [InlineData("nb")]
    [InlineData("en")]
    public async Task Retry_WhenItSucceeds_ThenTheControlRemainsAndCompletionIsAnnounced(string language)
    {
        var id = Guid.NewGuid();
        var client = new Client { Fetch = (_, _) => throw new HttpRequestException() };
        var cut = Mount(client, id, language);
        var button = cut.Find("button");
        var pending = new TaskCompletionSource<KildeHierarchy?>();
        client.Fetch = (_, _) => pending.Task;
        var retry = button.ClickAsync(new());
        cut.WaitForAssertion(() => Assert.Equal("true", button.GetAttribute("aria-disabled")));
        Assert.False(button.HasAttribute("disabled"));
        await button.ClickAsync(new());
        Assert.Equal(2, client.Calls.Count);
        await cut.InvokeAsync(() => pending.SetResult(Hierarchy(id)));
        await retry;
        Assert.Single(cut.FindAll("button"));
        Assert.Equal("true", button.GetAttribute("aria-disabled"));
        Assert.Equal(Texts.For(language).HierarchyLoaded, cut.Find("[role=status]").TextContent);
        await button.ClickAsync(new());
        Assert.Equal(2, client.Calls.Count);
    }

    [Theory]
    [InlineData("nb")]
    [InlineData("en")]
    public void Render_WhenRateLimited_ThenItExplainsThrottlingAndTheRetryIsInert(string language)
    {
        var client = new Client { Fetch = (_, _) => throw new MuninExplorerRateLimitedException() };
        var cut = Mount(client, Guid.NewGuid(), language);
        Assert.Equal(Texts.For(language).RateLimitError, cut.Find("[role=status]").TextContent);
        Assert.Equal("true", cut.Find("button").GetAttribute("aria-disabled"));
        cut.Render();
        Assert.Single(client.Calls);
        client.Fetch = (id, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id));
        cut.Render(p => p.Add(c => c.KildeId, Guid.NewGuid()));
        Assert.Equal(7, cut.FindAll("li").Count);
        Assert.Empty(cut.FindAll("button"));
    }

    [Theory]
    [InlineData(null, 30)]
    [InlineData(45, 45)]
    public async Task Retry_WhenTheWaitAfterARateLimitIsOver_ThenThePressIsLetInAgain(int? asked, int seconds)
    {
        // Without this only loading the page again brought the tree back (Fhi.Metadata-l9l2n.258).
        var clock = new ManualClock();
        Services.AddSingleton<TimeProvider>(clock);
        var refusal = new MuninExplorerRateLimitedException(asked is { } wait ? TimeSpan.FromSeconds(wait) : null);
        var client = new Client { Fetch = (_, _) => throw refusal };
        var cut = Mount(client, Guid.NewGuid());

        clock.Advance(TimeSpan.FromSeconds(seconds - 1));
        await cut.Find("button").ClickAsync(new());
        Assert.Equal("true", cut.Find("button").GetAttribute("aria-disabled"));
        Assert.Single(client.Calls);

        clock.Advance(TimeSpan.FromSeconds(1));
        cut.WaitForAssertion(() => Assert.Null(cut.Find("button").GetAttribute("aria-disabled")));
        Assert.Single(client.Calls);

        client.Fetch = (id, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id));
        await cut.Find("button").ClickAsync(new());
        Assert.Equal(7, cut.FindAll("li").Count);
        Assert.Equal(Texts.For("nb").HierarchyLoaded, cut.Find("[role=status]").TextContent);
    }

    [Fact]
    public async Task Retry_WhenAFailureComesAfterARateLimit_ThenTheStatusSaysTheFailure()
    {
        // The rate limit's sentence is asked for first, so one left standing would hide what failed now.
        var clock = new ManualClock();
        Services.AddSingleton<TimeProvider>(clock);
        var client = new Client { Fetch = (_, _) => throw new MuninExplorerRateLimitedException() };
        var cut = Mount(client, Guid.NewGuid());
        Assert.Equal(Texts.For("nb").RateLimitError, cut.Find("[role=status]").TextContent);

        clock.Advance(TimeSpan.FromSeconds(30));
        cut.WaitForAssertion(() => Assert.Null(cut.Find("button").GetAttribute("aria-disabled")));
        client.Fetch = (_, _) => throw new HttpRequestException();
        await cut.Find("button").ClickAsync(new());

        Assert.Equal(2, client.Calls.Count);
        Assert.Equal(Texts.For("nb").HierarchyError, cut.Find("[role=status]").TextContent);
        Assert.Null(cut.Find("button").GetAttribute("aria-disabled"));
    }

    [Fact]
    public async Task OnParametersSetAsync_WhenAnotherKildeFailsDuringTheWait_ThenItCanBeTriedAgainAtOnce()
    {
        // The wait belongs to the kilde that was refused; the button would do nothing for the rest of it.
        Services.AddSingleton<TimeProvider>(new ManualClock());
        var client = new Client { Fetch = (_, _) => throw new MuninExplorerRateLimitedException() };
        var cut = Mount(client, Guid.NewGuid());
        Assert.Equal("true", cut.Find("button").GetAttribute("aria-disabled"));

        client.Fetch = (_, _) => throw new HttpRequestException();
        cut.Render(p => p.Add(c => c.KildeId, Guid.NewGuid()));

        Assert.Null(cut.Find("button").GetAttribute("aria-disabled"));
        await cut.Find("button").ClickAsync(new());
        Assert.Equal(3, client.Calls.Count);
    }

    [Fact]
    public async Task Retry_WhenRateLimited_ThenTheFocusedControlRemainsButCannotRequestAgain()
    {
        var client = new Client { Fetch = (_, _) => throw new HttpRequestException() };
        var cut = Mount(client, Guid.NewGuid());
        var button = cut.Find("button");
        client.Fetch = (_, _) => throw new MuninExplorerRateLimitedException();
        await button.ClickAsync(new());
        Assert.Single(cut.FindAll("button"));
        Assert.Equal("true", button.GetAttribute("aria-disabled"));
        Assert.Equal(Texts.For("nb").RateLimitError, cut.Find("[role=status]").TextContent);
        await button.ClickAsync(new());
        Assert.Equal(2, client.Calls.Count);
    }

    [Fact]
    public void Render_WhenHierarchyIsMissing_ThenItReportsFailureRatherThanAnEmptyCatalogue()
    {
        var cut = Mount(new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(null) }, Guid.NewGuid());
        Assert.Contains("Kunne ikke laste", cut.Find("[role=status]").TextContent);
        Assert.Single(cut.FindAll("button"));
    }

    [Fact]
    public async Task Dispose_WhenFetchIsPending_ThenItCancelsAndIgnoresLateCompletion()
    {
        var pending = new TaskCompletionSource<KildeHierarchy?>();
        var client = new Client { Fetch = (_, _) => pending.Task };
        var cut = Mount(client, Guid.NewGuid());
        await DisposeAsync();
        Assert.True(client.Calls[0].Token.IsCancellationRequested);
        pending.SetResult(new());
        await pending.Task;
    }

    /// <summary>Munin as it answers the two requests: the datasamling without variables only when it is asked for.</summary>
    private sealed class ForcePublishingClient : EmptyMuninExplorerClient, IMuninExplorerClient
    {
        internal const string Empty = "Force-published";

        public override Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeDetail?>(new() { Id = id, PreferredTerm = "Register" });

        public override Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeHierarchy?>(Hierarchy(id));

        public Task<KildeHierarchy?> GetKildeHierarchyAsync(
            Guid id, bool includeForcePublished, CancellationToken cancellationToken = default)
        {
            var tree = Hierarchy(id);
            return Task.FromResult<KildeHierarchy?>(!includeForcePublished ? tree : tree with
            {
                DirectDatasamlinger = [.. tree.DirectDatasamlinger, new() { Id = Guid.NewGuid(), Name = Empty }]
            });
        }
    }

    [Theory]
    [InlineData("nb", "(ingen variabler å vise)")]
    [InlineData("en", "(no variables to show)")]
    public void KildeSearch_WhenADatasamlingIsForcePublishedWithoutVariables_ThenTheSourcePageShowsItAndSaysSo(
        string language, string expected)
    {
        // The list and the page count it, so a tree without it holds one fewer than both say. (Fhi.Metadata-l9l2n.277)
        Services.AddSingleton<IMuninExplorerClient>(new ForcePublishingClient());
        var cut = Render<KildeSearch>(p => p
            .Add(c => c.SelectedKildeId, Guid.NewGuid())
            .Add(c => c.Language, language));

        var row = cut.FindAll(".munin-explorer-hierarchy__leaf")
            .Single(leaf => Name(leaf) == $"{ForcePublishingClient.Empty} {expected}");

        Assert.Empty(row.QuerySelectorAll(".munin-explorer-hierarchy__count"));

        // The words are the reader's language whatever the name's is, so a name marked as Norwegian holds the name alone.
        Assert.Equal(language == "en" ? [ForcePublishingClient.Empty] : [], row.QuerySelectorAll("span[lang]").Select(s => s.TextContent));
    }

    [Fact]
    public void Render_WhenTheClientPredatesTheParameter_ThenTheTreeIsTheOneItAlwaysAnswered()
    {
        // A host's own client without the overload, and an API that ignores the parameter, both answer this tree.
        var id = Guid.NewGuid();
        var client = new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id)) };
        var cut = Mount(client, id);

        Assert.Single(client.Calls);
        Assert.Equal(7, cut.FindAll("li").Count);
        Assert.DoesNotContain("ingen variabler", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Nodes_WhenANodeWithoutVariablesIsNoDatasamling_ThenNothingIsSaidOfItsVariables()
    {
        // A delkilde's nought can be a count nobody sent (KildeHierarchyNode.From(DelkildeDetail)), so the words would be a guess.
        var id = Guid.NewGuid();
        var cut = Mount(new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id)) }, id);

        Assert.Equal("Child", Row(cut, "Child").TextContent.Trim());
        Assert.Equal("Orphan", Row(cut, "Orphan").TextContent.Trim());
    }

    [Fact]
    public void KildeSearch_WhenOpeningDetails_ThenHierarchyAndMetadataDisclosureAreBothAvailable()
    {
        var client = new Client { Fetch = (id, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id)) };
        Services.AddSingleton<IMuninExplorerClient>(client);
        var cut = Render<KildeSearch>(p => p.Add(c => c.SelectedKildeId, Guid.NewGuid()));
        Assert.Single(cut.FindAll(".munin-explorer-hierarchy"));
        var metadata = cut.Find("details.munin-explorer-hierarchy__metadata");
        Assert.False(metadata.HasAttribute("open"));
        Assert.Contains("Retained description", metadata.TextContent);
        Assert.Equal("Beskrivelser og gyldighetsperioder", AccessibleName.Of(metadata.QuerySelector("summary")!));
    }

    [Fact]
    public void Render_WhenEveryNodeKindOccurs_ThenTheIconsFollowTheLevelTheRowCameFrom()
    {
        var id = Guid.NewGuid();
        var cut = Mount(new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id)) }, id);

        Assert.Equal(["kilde"], Icons(Row(cut, "Parent")));
        Assert.Equal(["kilde"], Icons(Row(cut, "Child")));

        // Deduplicated, and in the legend's order rather than the order the catalogue authored.
        Assert.Equal(["PHDR", "EINS"], Icons(Row(cut, "Collection")));

        // A datasamling with no datakategori draws no glyph: absence is not the catch-all. A
        // variabelgruppe has none of its own at any time, and nothing invents one.
        Assert.Empty(Icons(Row(cut, "Direct")));
        Assert.Empty(Icons(Row(cut, "Group")));
        Assert.Empty(Icons(Row(cut, "Orphan")));
    }

    [Fact]
    public void Render_WhenIconsAreDrawn_ThenTheyAreDecorativeAndNotKeyboardStops()
    {
        var id = Guid.NewGuid();
        var cut = Mount(new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id)) }, id);

        Assert.NotEmpty(cut.FindAll("svg"));
        Assert.All(cut.FindAll(".munin-explorer-hierarchy__icons"), slot =>
            Assert.Equal("true", slot.GetAttribute("aria-hidden")));
        Assert.All(cut.FindAll("svg"), icon =>
        {
            Assert.Equal("true", icon.GetAttribute("aria-hidden"));
            Assert.Equal("false", icon.GetAttribute("focusable"));
            Assert.False(icon.HasAttribute("tabindex"));

            // Sized and coloured off the words around it, so a host with no rule for the class
            // draws a glyph the size of one rather than an <svg>'s own 300x150 default.
            Assert.Equal("1em", icon.GetAttribute("width"));
            Assert.Equal("1em", icon.GetAttribute("height"));
            Assert.Equal("currentColor", icon.GetAttribute("stroke"));
        });

        // A folder says only what the nesting already says, so it adds nothing to the row's name.
        Assert.Equal("Parent 8 variabler", AccessibleName.Of(Row(cut, "Parent")));
    }

    [Fact]
    public void Render_WhenADatasamlingCarriesCategories_ThenItsRowSaysThemInWordsExactlyOnce()
    {
        // The glyphs are aria-hidden, so without this the datakategori is information only a
        // sighted reader gets - and axe cannot see the absence of something.
        var id = Guid.NewGuid();
        var cut = Mount(new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id)) }, id);
        var row = Row(cut, "Collection");

        Assert.Equal(
            ["Datakategori: Befolkningsbaserte helseregistre, Biobanker og prøvesamlinger."],
            row.QuerySelectorAll(".screenreader-only")
                .Select(span => span.TextContent.Trim())
                .Where(text => text.StartsWith("Datakategori", StringComparison.Ordinal)));

        Assert.Equal(
            "Collection Datakategori: Befolkningsbaserte helseregistre, "
            + "Biobanker og prøvesamlinger. 4 variabler",
            AccessibleName.Of(row));
    }

    [Fact]
    public void Render_WhenNodeIconsAreTurnedOff_ThenTheVariableCountsAreUntouched()
    {
        // Two separate offers: a reader who wants no glyphs still wants to know how much sits under
        // a node, and a toggle that took the counts with it would be read as a bug in the tree.
        var id = Guid.NewGuid();
        Services.AddSingleton<IMuninExplorerClient>(
            new Client { Fetch = (_, _) => Task.FromResult<KildeHierarchy?>(Hierarchy(id)) });
        var cut = Render<KildeHierarchyView>(p => p
            .Add(c => c.KildeId, id)
            .Add(c => c.Language, "nb")
            .Add(c => c.ShowNodeIcons, false));

        Assert.Empty(cut.FindAll("svg, .munin-explorer-hierarchy__icons"));
        Assert.DoesNotContain("Datakategori", cut.Markup);
        Assert.Equal(7, cut.FindAll("li").Count);
        Assert.Equal(
            ["2 variabler", "4 variabler", "4 variabler", "8 variabler"],
            cut.FindAll(".munin-explorer-hierarchy__count")
                .Select(count => count.TextContent.Trim())
                .OrderBy(text => text, StringComparer.Ordinal));
    }

    /// <summary>A node's own name, without the icons or the variable count drawn beside it.</summary>
    private static string Name(IElement node) =>
        node.QuerySelector(
            "summary > span:not([aria-hidden]):not(.screenreader-only), "
            + ".munin-explorer-hierarchy__leaf > span:not([aria-hidden]):not(.screenreader-only)")!
            .TextContent.Trim();

    /// <summary>The summary or leaf one named node is drawn in.</summary>
    private static IElement Row(IRenderedComponent<KildeHierarchyView> cut, string name) =>
        cut.FindAll("summary, .munin-explorer-hierarchy__leaf").Single(row => Name(row) == name);

    /// <summary>Which glyphs a row draws, in the order it draws them.</summary>
    private static IEnumerable<string?> Icons(IElement row) =>
        row.QuerySelectorAll("svg").Select(icon => icon.GetAttribute("data-node-icon"));

    private static KildeHierarchy Hierarchy(Guid id) => new()
    {
        KildeId = id,
        Delkilder =
        [new()
        {
            Id = Guid.NewGuid(), Name = "Parent", VariableCount = 8,
            Children = [new() { Id = Guid.NewGuid(), Name = "Child" }],
            UnassignedVariabelgrupper = [new() { Id = Guid.NewGuid(), Name = "Orphan" }],
            Datasamlinger = [new()
            {
                Id = Guid.NewGuid(), Name = "Collection", VariableCount = 4,
                // Authored the three ways the catalogue really authors them: prefixed, as a retired
                // slug, and again under a spelling already covered.
                Categories = ["ehds-cat:PHDR", "biobanks", "PHDR"],
                Variabelgrupper = [new()
                {
                    Id = Guid.NewGuid(), Name = "Group", VariableCount = 4,
                    ChildVariabelgrupper = [new() { Id = Guid.NewGuid(), Name = "Nested group" }]
                }]
            }]
        }],
        DirectDatasamlinger = [new() { Id = Guid.NewGuid(), Name = "Direct", VariableCount = 2 }]
    };
}
