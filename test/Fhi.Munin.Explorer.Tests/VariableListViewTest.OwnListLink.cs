using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A link that opens one of the reader's own lists (Fhi.Metadata-9huq2.61): helsedata's application form links back
/// to each of a reader's lists, and the link has to open that list, or say why it cannot.
/// </summary>
public partial class VariableListViewTest
{
    private readonly List<Guid?> _ownListReported = [];

    private IRenderedComponent<VariableListView> RenderOwnListLink(
        ListClient client, Guid ownListId, bool signedIn = true, bool browserList = false)
    {
        Services.AddSingleton(new CodePickerSwitch(browserList));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        JSInterop.Mode = JSRuntimeMode.Loose;

        return Render<VariableListView>(p => p
            .Add(c => c.IsAuthenticated, signedIn)
            .Add(c => c.OwnListId, ownListId)
            .Add(c => c.OwnListIdChanged, EventCallback.Factory.Create<Guid?>(this, id => _ownListReported.Add(id))));
    }

    private static string ShownHeading(IRenderedComponent<VariableListView> cut) =>
        cut.Find("h2[id^='munin-explorer-list-heading-'], h3[id^='munin-explorer-list-heading-']").TextContent.Trim();

    [Fact]
    public void OwnListId_WhenItIsOneOfTheReadersLists_ThenThatListIsShownAndTheIdIsReportedUsed()
    {
        // Without this the link opens the reader's first list, which is the wrong list for every link but one.
        var client = new ListClient { ListCount = 3 };

        var cut = RenderOwnListLink(client, ListClient.SecondListId);

        cut.WaitForAssertion(() => Assert.Equal("Hjerte og kar", ShownHeading(cut)));
        Assert.Contains(ListClient.SecondListId, client.VariablesAskedFor);
        Assert.Equal([null], _ownListReported);
        Assert.DoesNotContain("Fant ikke variabellisten", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void OwnListId_WhenTheListIsNotTheReaders_ThenTheViewSaysItWasNotFound()
    {
        // Somebody else's list id, or a deleted one: the reader must be told, not silently shown a list of their own.
        var client = new ListClient { ListCount = 2 };

        var cut = RenderOwnListLink(client, Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains(
            "Fant ikke variabellisten lenken viser til.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.Equal([null], _ownListReported);
    }

    [Fact]
    public void OwnListId_WhenTheReaderHasNoListsAtAll_ThenTheViewSaysItWasNotFound()
    {
        var client = new ListClient { HasList = false };

        var cut = RenderOwnListLink(client, ListClient.SecondListId);

        cut.WaitForAssertion(() => Assert.Contains(
            "Fant ikke variabellisten lenken viser til.", cut.Markup, StringComparison.Ordinal));
        Assert.Equal([null], _ownListReported);
    }

    [Fact]
    public void OwnListId_WhenTheReaderIsSignedOut_ThenTheyAreAskedToSignInAndTheIdIsKept()
    {
        // Reported used here, the host would drop the id from its address, and signing in would open no list.
        var client = new ListClient { ListCount = 2 };

        var cut = RenderOwnListLink(client, ListClient.SecondListId, signedIn: false, browserList: true);

        cut.WaitForAssertion(() => Assert.Contains(
            "Logg inn for å åpne variabellisten lenken viser til.", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(_ownListReported);
        Assert.DoesNotContain(ListClient.SecondListId, client.VariablesAskedFor);
    }

    [Fact]
    public void OwnListId_WhenTheReaderLaterChoosesAnotherList_ThenTheLinkDoesNotTakeThemBack()
    {
        // Followed once per id: a render after the reader's own choice must not snap the view back to the linked list.
        var client = new ListClient { ListCount = 3 };
        var cut = RenderOwnListLink(client, ListClient.SecondListId);
        cut.WaitForAssertion(() => Assert.Equal("Hjerte og kar", ShownHeading(cut)));

        cut.Find("select").Change(ListClient.ThirdListId.ToString());
        cut.Render();

        cut.WaitForAssertion(() => Assert.Equal("Kreft og svulster", ShownHeading(cut)));
    }

    private sealed class HeldSwitchClient : ListClient
    {
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool SwitchAsked { get; private set; }

        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            if (id == SecondListId)
            {
                SwitchAsked = true;
                await Release.Task;
            }

            return await base.GetMyListVariablesAsync(id, page, pageSize, kildeIds, cancellationToken);
        }
    }

    [Fact]
    public void OwnListId_WhenTheHostDropsItWhileTheListIsStillLoading_ThenTheLateAnswerReportsNothing()
    {
        // A late report would clear the id the host holds by then, which in the explorer is a newer link's.
        var client = new HeldSwitchClient { ListCount = 2 };
        var cut = RenderOwnListLink(client, ListClient.SecondListId);
        cut.WaitForAssertion(() => Assert.True(client.SwitchAsked));

        cut.Render(p => p.Add(c => c.OwnListId, (Guid?)null));
        client.Release.SetResult();

        cut.WaitForAssertion(() => Assert.Equal("Hjerte og kar", ShownHeading(cut)));
        Assert.Empty(_ownListReported);
    }

    [Fact]
    public void OwnListId_WhenASignedOutReaderOpensASharedListBesideIt_ThenTheIdIsKeptForTheSignIn()
    {
        // Dropped here, the address the host's sign-in returns to would no longer name the reader's list.
        var client = new SharedAndOwnClient { ListCount = 2 };
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = Render<VariableListView>(p => p
            .Add(c => c.IsAuthenticated, false)
            .Add(c => c.ShareCode, "AB12CD")
            .Add(c => c.OwnListId, ListClient.SecondListId)
            .Add(c => c.OwnListIdChanged, EventCallback.Factory.Create<Guid?>(this, id => _ownListReported.Add(id))));

        cut.WaitForAssertion(() => Assert.Contains("Alder ved diagnose", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(_ownListReported);
    }

    [Fact]
    public void OwnListId_WhenTheReaderActsAfterTheNotFoundSentence_ThenTheSentenceGoes()
    {
        // Ranked above most sentences in the alert region, a sentence that stayed would hide every later one.
        var client = new ListClient { ListCount = 2 };
        var cut = RenderOwnListLink(client, Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains("Fant ikke variabellisten", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));

        cut.Find("select").Change(ListClient.SecondListId.ToString());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Hjerte og kar", ShownHeading(cut));
            Assert.DoesNotContain("Fant ikke variabellisten", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        });
    }

    /// <summary>A reader whose list is made elsewhere after the first my/lists read: every later read has it.</summary>
    private sealed class ListMadeLaterClient : ListClient
    {
        public static readonly Guid MadeLaterId = new("44444444-4444-4444-4444-444444444444");

        public bool LaterReadsFail { get; set; }

        /// <summary>Holds the later reads until <see cref="ReleaseLaterReads"/>; <see cref="LaterReadAsked"/> says one is out.</summary>
        public bool HoldLaterReads { get; init; }

        public bool LaterReadAsked { get; private set; }

        public bool LaterReadAnswered { get; private set; }

        private readonly TaskCompletionSource _laterReads = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void ReleaseLaterReads() => _laterReads.TrySetResult();

        private int _reads;

        public override async Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default)
        {
            var lists = await base.GetMyListsAsync(cancellationToken);

            if (++_reads == 1)
            {
                return lists;
            }

            LaterReadAsked = true;

            if (HoldLaterReads)
            {
                await _laterReads.Task;
            }

            LaterReadAnswered = true;

            if (LaterReadsFail)
            {
                throw new InvalidOperationException("too many requests");
            }

            return [.. lists, new VariableList { Id = MadeLaterId, Name = "Laget i en annen fane" }];
        }
    }

    [Fact]
    public void OwnListId_WhenTheListWasMadeAfterTheFirstRead_ThenTheListsAreReadAgainAndItOpens()
    {
        // Read once per circuit, the lists miss one made in another tab, and the link said «not found» for the reader's own list.
        var client = new ListMadeLaterClient { ListCount = 2 };

        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);

        cut.WaitForAssertion(() => Assert.Equal("Laget i en annen fane", ShownHeading(cut)));
        Assert.Equal(2, client.ListsCalls);
        Assert.Contains(ListMadeLaterClient.MadeLaterId, client.VariablesAskedFor);
        Assert.Equal([null], _ownListReported);
        Assert.DoesNotContain("Fant ikke variabellisten", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void OwnListId_WhenTheSecondReadFails_ThenTheIdIsKeptAndTheRetryOpensTheList()
    {
        // Reported used here, the host drops the id from its address and the reader's list is lost with the failed read.
        var client = new ListMadeLaterClient { ListCount = 2, LaterReadsFail = true };

        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);

        cut.WaitForAssertion(() => Assert.Contains(
            "Kunne ikke hente listen nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.Empty(_ownListReported);
        Assert.DoesNotContain("Fant ikke variabellisten", cut.Markup, StringComparison.Ordinal);

        client.LaterReadsFail = false;
        cut.Find("button.munin-explorer-retry").Click();

        cut.WaitForAssertion(() => Assert.Equal("Laget i en annen fane", ShownHeading(cut)));
        Assert.Equal([null], _ownListReported);
        Assert.Equal(3, client.ListsCalls);
        Assert.DoesNotContain("Kunne ikke hente listen", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void OwnListId_WhenTheIdIsUnknownAfterTheSecondRead_ThenItIsStillNotFound()
    {
        // Read again, a dead link must still be told as one, and the id still reported used.
        var client = new ListMadeLaterClient { ListCount = 2 };
        var cut = RenderOwnListLink(client, Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains(
            "Fant ikke variabellisten lenken viser til.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.Equal(2, client.ListsCalls);
        Assert.Equal([null], _ownListReported);
    }

    [Fact]
    public void OwnListId_WhenTheHostRendersAgainAfterTheSecondReadFailed_ThenTheFailureAndItsRetryStay()
    {
        // A host renders on every search and facet answer; the page read that render starts took the retry away.
        var client = new ListMadeLaterClient { ListCount = 2, LaterReadsFail = true };
        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button.munin-explorer-retry")));

        cut.Render();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Kunne ikke hente listen nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
            Assert.NotNull(cut.Find("button.munin-explorer-retry"));
        });
        Assert.Empty(_ownListReported);
    }

    [Fact]
    public void OwnListId_WhenTheReaderActsAfterTheSecondReadFailed_ThenTheActionsOwnFailureIsSaid()
    {
        // The link's failure lasts until the lists are read again; ranked first, it would hide every refusal after it.
        var client = new ListMadeLaterClient { ListCount = 2, LaterReadsFail = true, CreateThrows = true };
        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button.munin-explorer-retry")));

        Press(cut, "Legg til ny liste");
        CreateField(cut).Change("Ny");
        Press(cut, "Opprett liste");

        cut.WaitForAssertion(() => Assert.Contains(
            "Kunne ikke lagre nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void OwnListId_WhenTheSecondReadFailsAfterAnEarlierSentence_ThenTheFailureIsWhatIsSaid()
    {
        // Ranked after the action sentences, the failure would sit under a sentence from before the link was followed.
        var client = new ListMadeLaterClient { ListCount = 2, LaterReadsFail = true, CreateThrows = true };
        var cut = RenderOwnListLink(client, ListClient.SecondListId);
        cut.WaitForAssertion(() => Assert.Equal("Hjerte og kar", ShownHeading(cut)));
        Press(cut, "Legg til ny liste");
        CreateField(cut).Change("Ny");
        Press(cut, "Opprett liste");
        cut.WaitForAssertion(() => Assert.Contains("Kunne ikke lagre nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));

        cut.Render(p => p.Add(c => c.OwnListId, ListMadeLaterClient.MadeLaterId));

        cut.WaitForAssertion(() => Assert.Contains(
            "Kunne ikke hente listen nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.NotNull(cut.Find("button.munin-explorer-retry"));
    }

    [Fact]
    public void OwnListId_WhenTheHostDropsItAfterTheSecondReadFailed_ThenTheFailureGoesWithIt()
    {
        // The failure is the link's: with the link gone, a retry beside the list would offer to open nothing.
        var client = new ListMadeLaterClient { ListCount = 2, LaterReadsFail = true };
        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button.munin-explorer-retry")));

        cut.Render(p => p.Add(c => c.OwnListId, (Guid?)null));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("button.munin-explorer-retry")));
        Assert.DoesNotContain("Kunne ikke hente listen", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void OwnListId_WhenTheRetryAfterAFailedReadStillLacksTheId_ThenItIsNotFoundWithoutAnotherRead()
    {
        // The retry has just read the lists: reading them again for the same id would double every retry of a dead link.
        var client = new ListMadeLaterClient { ListCount = 2, LaterReadsFail = true };
        var cut = RenderOwnListLink(client, Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button.munin-explorer-retry")));

        client.LaterReadsFail = false;
        cut.Find("button.munin-explorer-retry").Click();

        cut.WaitForAssertion(() => Assert.Contains(
            "Fant ikke variabellisten lenken viser til.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.Equal(3, client.ListsCalls);
        Assert.Equal([null], _ownListReported);
    }

    [Fact]
    public async Task OwnListId_WhenTheReaderSignsOutWhileTheListsAreReadAgain_ThenNothingIsReportedOrSaid()
    {
        // Answered after a sign-out, the empty lists would say «not found» and the host would drop the id the sign-in needs.
        var client = new ListMadeLaterClient { ListCount = 2, HoldLaterReads = true };
        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);
        cut.WaitForAssertion(() => Assert.True(client.LaterReadAsked));

        cut.Render(p => p.Add(c => c.IsAuthenticated, false));
        client.ReleaseLaterReads();

        cut.WaitForState(() => client.LaterReadAnswered);

        // An absence: the read has answered, so the view's continuation is given a moment to show anything it would.
        await Task.Delay(100);
        Assert.Empty(_ownListReported);
        Assert.DoesNotContain("Fant ikke variabellisten", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void OwnListId_WhenTheHostDropsItWhileTheListsAreReadAgain_ThenTheListIsNotOpened()
    {
        // The read answers for a link the host has left; opening its list would take the reader somewhere they did not ask.
        var client = new ListMadeLaterClient { ListCount = 2, HoldLaterReads = true };
        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);
        cut.WaitForAssertion(() => Assert.True(client.LaterReadAsked));

        cut.Render(p => p.Add(c => c.OwnListId, (Guid?)null));
        client.ReleaseLaterReads();

        cut.WaitForAssertion(() => Assert.Contains(
            "Laget i en annen fane", cut.Find("select").TextContent, StringComparison.Ordinal));
        Assert.Equal("Mine hjertevariabler", ShownHeading(cut));
        Assert.DoesNotContain(ListMadeLaterClient.MadeLaterId, client.VariablesAskedFor);
        Assert.Empty(_ownListReported);
    }

    [Fact]
    public async Task OwnListId_WhenTheHostDropsItWhileAFailingReadIsOut_ThenTheListOnScreenStays()
    {
        // The failure belongs to a link the host has left; saying it would replace the reader's list with a retry.
        var client = new ListMadeLaterClient { ListCount = 2, HoldLaterReads = true, LaterReadsFail = true };
        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);
        cut.WaitForAssertion(() => Assert.True(client.LaterReadAsked));

        cut.Render(p => p.Add(c => c.OwnListId, (Guid?)null));
        client.ReleaseLaterReads();

        cut.WaitForState(() => Services.GetRequiredService<VariableListState>().ListsReadFailed);

        // An absence: the failure has landed, so its handling is given a moment to show anything it would.
        await Task.Delay(100);
        Assert.Equal("Mine hjertevariabler", ShownHeading(cut));
        Assert.Empty(cut.FindAll("button.munin-explorer-retry"));
        Assert.Empty(_ownListReported);
    }

    [Fact]
    public async Task OwnListId_WhenTheViewIsRemovedWhileTheListsAreReadAgain_ThenTheListIsNotOpened()
    {
        // A view the explorer remounted meanwhile must not open a list, or report, for the id its successor holds.
        var client = new ListMadeLaterClient { ListCount = 2, HoldLaterReads = true };
        var cut = RenderOwnListLink(client, ListMadeLaterClient.MadeLaterId);
        cut.WaitForAssertion(() => Assert.True(client.LaterReadAsked));

        await Renderer.DisposeComponents();
        client.ReleaseLaterReads();

        cut.WaitForState(() => client.LaterReadAnswered);

        // An absence: the read has answered, so the view's continuation is given a moment to show anything it would.
        await Task.Delay(100);
        Assert.DoesNotContain(ListMadeLaterClient.MadeLaterId, client.VariablesAskedFor);
        Assert.Empty(_ownListReported);
    }

    [Fact]
    public void OwnListId_WhenTheSameIdIsSetAgainAfterNull_ThenTheListsAreReadAgainForIt()
    {
        // Followed again after null by the documented contract, so it reads again too: the list may have been made since.
        var client = new ListMadeLaterClient { ListCount = 2 };
        var unknown = Guid.NewGuid();
        var cut = RenderOwnListLink(client, unknown);
        cut.WaitForAssertion(() => Assert.Equal(2, client.ListsCalls));

        cut.Render(p => p.Add(c => c.OwnListId, (Guid?)null));
        cut.Render(p => p.Add(c => c.OwnListId, unknown));

        cut.WaitForAssertion(() => Assert.Equal(3, client.ListsCalls));
    }

    private sealed class DeletedElsewhereClient : ListClient
    {
        public Guid? Deleted { get; init; } = SecondListId;

        // Set during a test: a second list deleted elsewhere after the view opened it.
        public Guid? AlsoDeleted { get; set; }

        // Only the page read, not the membership walk (1000 a page), so the switch succeeds and the page read fails.
        public Guid? PageReadFailsFor { get; set; }

        // Holds the deleted list's page read, so a test can dispose the view while it is out.
        public TaskCompletionSource? HoldDeletedPageRead { get; init; }

        public bool DeletedPageReadAsked { get; private set; }

        // Null is the API's "no such list of yours": the list was deleted in another tab after the lists were read.
        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            if (id == PageReadFailsFor && pageSize != 1000)
            {
                throw new InvalidOperationException("page refused");
            }

            if (id == Deleted && pageSize != 1000 && HoldDeletedPageRead is { } hold)
            {
                DeletedPageReadAsked = true;
                await hold.Task;
            }

            return id == Deleted || id == AlsoDeleted
                ? null
                : await base.GetMyListVariablesAsync(id, page, pageSize, kildeIds, cancellationToken);
        }
    }

    [Fact]
    public void OwnListId_WhenTheListWasDeletedElsewhereButIsStillCached_ThenItIsNotFoundAndTheListBeforeStays()
    {
        // Without this the link opens the deleted list as an empty «Variabelliste», and the id leaves the address.
        // The third list is open first, so going back to it is told apart from falling back to the reader's first list.
        var client = new DeletedElsewhereClient { ListCount = 3 };
        var cut = RenderOwnListLink(client, ListClient.ThirdListId);
        cut.WaitForAssertion(() => Assert.Equal("Kreft og svulster", ShownHeading(cut)));

        cut.Render(p => p.Add(c => c.OwnListId, ListClient.SecondListId));

        cut.WaitForAssertion(() => Assert.Contains(
            "Fant ikke variabellisten lenken viser til.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.Equal("Kreft og svulster", ShownHeading(cut));
        Assert.Equal([null, null], _ownListReported);
        Assert.Empty(cut.FindAll($"option[value='{ListClient.SecondListId}']"));
    }

    [Fact]
    public void OwnListId_WhenTheShownListWasDeletedElsewhere_ThenItIsNotFoundAndNoEmptyListIsOpen()
    {
        // The linked list is the one the mount opened, so no switch is made: the page read on screen already answered null.
        var client = new DeletedElsewhereClient { Deleted = ListId };

        var cut = RenderOwnListLink(client, ListId);

        cut.WaitForAssertion(() => Assert.Contains(
            "Fant ikke variabellisten lenken viser til.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.Contains("Du har ingen variabellister ennå.", cut.Markup, StringComparison.Ordinal);
        Assert.Equal([null], _ownListReported);

        // Still pointing at the deleted list, the menu would offer to rename, share, copy or empty a list that is gone.
        var menuItems = cut.FindAll("button.munin-explorer-list-menu__item").Select(b => b.TextContent.Trim()).ToList();
        Assert.Contains("Åpne delt liste", menuItems);
        Assert.DoesNotContain("Gi nytt navn", menuItems);
    }

    [Fact]
    public void OwnListId_WhenTheListBeforeWasDeletedElsewhereToo_ThenItIsForgottenAndTheFirstListOpens()
    {
        // Going back to a list that is also gone would open it empty and leave it in the picker.
        var client = new DeletedElsewhereClient { ListCount = 3 };
        var cut = RenderOwnListLink(client, ListClient.ThirdListId);
        cut.WaitForAssertion(() => Assert.Equal("Kreft og svulster", ShownHeading(cut)));
        client.AlsoDeleted = ListClient.ThirdListId;

        cut.Render(p => p.Add(c => c.OwnListId, ListClient.SecondListId));

        cut.WaitForAssertion(() => Assert.Contains(
            "Fant ikke variabellisten lenken viser til.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.Equal("Mine hjertevariabler", ShownHeading(cut));
        Assert.Equal([ListId], Services.GetRequiredService<VariableListState>().Lists.Select(l => l.Id));
        Assert.Equal([null, null], _ownListReported);
    }

    [Fact]
    public void OwnListId_WhenTheListBeforeFailsToReadAfterTheDeletedOne_ThenTheRetryIsOfferedAndTheDeletedOneIsGone()
    {
        // The way back failing is a failed read, not a missing list: the retry is offered, and the deleted list stays gone.
        var client = new DeletedElsewhereClient { ListCount = 3 };
        var cut = RenderOwnListLink(client, ListClient.ThirdListId);
        cut.WaitForAssertion(() => Assert.Equal("Kreft og svulster", ShownHeading(cut)));
        client.PageReadFailsFor = ListClient.ThirdListId;

        cut.Render(p => p.Add(c => c.OwnListId, ListClient.SecondListId));

        cut.WaitForAssertion(() => Assert.Equal([null, null], _ownListReported));
        Assert.Contains("Kunne ikke hente listen nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal);
        Assert.NotNull(cut.Find("button.munin-explorer-retry"));
        Assert.DoesNotContain(
            ListClient.SecondListId, Services.GetRequiredService<VariableListState>().Lists.Select(l => l.Id));
    }

    [Fact]
    public async Task OwnListId_WhenTheViewIsDisposedWhileTheDeletedListIsRead_ThenTheSharedStateIsNotSwitched()
    {
        // A successor shares the state: a switch made by the disposed view would point its save buttons elsewhere.
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new DeletedElsewhereClient { ListCount = 2, HoldDeletedPageRead = hold };
        var cut = RenderOwnListLink(client, ListClient.SecondListId);
        cut.WaitForAssertion(() => Assert.True(client.DeletedPageReadAsked));
        var state = Services.GetRequiredService<VariableListState>();
        var forgotten = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        state.Changed += _ =>
        {
            if (state.Lists.All(l => l.Id != ListClient.SecondListId))
            {
                forgotten.TrySetResult();
            }
        };

        await Renderer.DisposeComponents();
        hold.SetResult();
        await forgotten.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Whatever the leave does after forgetting runs in the same dispatcher turn, so this waits it out.
        await cut.InvokeAsync(() => { });
        Assert.Null(state.ActiveListId);
    }

    [Fact]
    public void OwnListId_WhenTheShownListWasDeletedElsewhereAndAnotherRemains_ThenTheRemainingListOpens()
    {
        // The deleted list was the active one, so there is no list before it to go back to: the reader's first one opens.
        // Three lists, so the picker stays drawn and the deleted one's absence from it is a real check.
        var client = new DeletedElsewhereClient { ListCount = 3, Deleted = ListId };

        var cut = RenderOwnListLink(client, ListId);

        cut.WaitForAssertion(() => Assert.Contains(
            "Fant ikke variabellisten lenken viser til.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.Equal("Hjerte og kar", ShownHeading(cut));
        Assert.NotEmpty(cut.FindAll($"option[value='{ListClient.ThirdListId}']"));
        Assert.Empty(cut.FindAll($"option[value='{ListId}']"));
        Assert.Equal([null], _ownListReported);
    }

    [Fact]
    public void OwnListId_WhenTheListExistsButItsPageReadFails_ThenTheIdIsKeptAndTheRetryIsOffered()
    {
        // A failed read is not a missing list: said not found, the host would drop an id that a retry can still open.
        var client = new DeletedElsewhereClient { ListCount = 2, Deleted = null, PageReadFailsFor = ListClient.SecondListId };

        var cut = RenderOwnListLink(client, ListClient.SecondListId);

        cut.WaitForAssertion(() => Assert.Contains(
            "Kunne ikke hente listen nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.NotNull(cut.Find("button.munin-explorer-retry"));
        Assert.Empty(_ownListReported);
        Assert.DoesNotContain("Fant ikke variabellisten", cut.Markup, StringComparison.Ordinal);
        Assert.NotEmpty(cut.FindAll($"option[value='{ListClient.SecondListId}']"));
    }

    [Fact]
    public void OwnListId_WhenTheSwitchToTheListFails_ThenTheIdIsKeptAndTheRetryIsOffered()
    {
        // Throttled on the membership walk, so the switch itself fails before any page read.
        var client = new ListClient { ListCount = 2, ThrottledList = ListClient.SecondListId };

        var cut = RenderOwnListLink(client, ListClient.SecondListId);

        cut.WaitForAssertion(() => Assert.Contains(
            "Kunne ikke hente listen nå.", cut.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.NotNull(cut.Find("button.munin-explorer-retry"));
        Assert.Empty(_ownListReported);
        Assert.DoesNotContain("Fant ikke variabellisten", cut.Markup, StringComparison.Ordinal);
    }
}
