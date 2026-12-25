using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A shared list that could not be opened is tried again from the sentence that says so, with the same code
/// (Fhi.Metadata-l9l2n.270). Without the button a reader has to find the link once more.
/// </summary>
public class SharedListRetryTest : ExplorerTestContext
{
    private const string Code = "AB12CD";

    private static readonly Guid OwnList = Guid.NewGuid();

    private readonly ManualClock _clock = new();

    private readonly RecordingLoggerProvider _log = new();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            _log.Dispose();
        }
    }

    /// <summary>One answer per read of the shared list, in order; the last one stands for every later read.</summary>
    private sealed class AnsweringClient : EmptyMuninExplorerClient
    {
        public List<Func<Task<SharedList?>>> Answers { get; } = [];

        public List<string?> Asked { get; } = [];

        public override Task<SharedList?> GetSharedListAsync(string? code, CancellationToken cancellationToken = default)
        {
            Asked.Add(code);
            return Answers[Math.Min(Asked.Count, Answers.Count) - 1]();
        }

        /// <summary>Null for a reader with no list; else whether the page of the one they have can be read.</summary>
        public bool? OwnListRead { get; set; }

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(OwnListRead is not null ? [new VariableList { Id = OwnList, Name = "Min egen" }] : []);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            OwnListRead is true ? Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem>()) : throw new HttpRequestException("500");
    }

    private static Task<SharedList?> Fails() => throw new HttpRequestException("500");

    private static Task<SharedList?> Throttled() => throw new MuninExplorerRateLimitedException(TimeSpan.FromSeconds(20));

    private static Task<SharedList?> NotFound() => Task.FromResult<SharedList?>(null);

    private static Task<SharedList?> Opens() => Task.FromResult<SharedList?>(new SharedList("Kollegas liste",
        [new VariableListItem { VariableId = Guid.NewGuid(), VariableName = "Kjønn", VariableCode = "KJONN" }]));

    private void Register(AnsweringClient client)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddLogging(logging => logging.AddProvider(_log));
        Services.AddScoped<VariableListState>();
        SetRendererInfo(new RendererInfo("Server", true));
    }

    private (IRenderedComponent<VariableListView> Cut, AnsweringClient Client, List<string?> Announced) Mount(
        bool signedIn, string language, params Func<Task<SharedList?>>[] answers)
    {
        var client = new AnsweringClient();
        client.Answers.AddRange(answers);
        Register(client);
        List<string?> announced = [];
        var host = Render<BindingHost>(p => p
            .Add(c => c.SignedIn, signedIn)
            .Add(c => c.Language, language)
            .Add(c => c.Announced, announced));

        return (host.FindComponent<VariableListView>(), client, announced);
    }

    /// <summary>A host that binds the code, as <c>@bind-ShareCode</c> does: what is announced comes back as the parameter.</summary>
    private sealed class BindingHost : ComponentBase
    {
        private string? _code = Code;

        [Parameter] public bool SignedIn { get; set; }

        [Parameter] public string Language { get; set; } = "no";

        [Parameter] public List<string?> Announced { get; set; } = [];

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<VariableListView>(0);
            builder.AddComponentParameter(1, nameof(VariableListView.IsAuthenticated), SignedIn);
            builder.AddComponentParameter(2, nameof(VariableListView.Language), Language);
            builder.AddComponentParameter(3, nameof(VariableListView.ShareCode), _code);
            builder.AddComponentParameter(4, nameof(VariableListView.ShareCodeChanged), EventCallback.Factory.Create<string?>(this, code =>
            {
                Announced.Add(code);
                _code = code;
            }));
            builder.CloseComponent();
        }
    }

    private static IElement Alert(IRenderedComponent<VariableListView> cut) =>
        cut.Find("div[role=alert][aria-live=assertive]");

    private static string? Sentence(IRenderedComponent<VariableListView> cut) =>
        Alert(cut).QuerySelector("p")?.TextContent.Trim() ?? Alert(cut).TextContent.Trim();

    private static IElement? Retry(IRenderedComponent<VariableListView> cut) =>
        Alert(cut).QuerySelector("button.munin-explorer-retry");

    private static bool Inert(IRenderedComponent<VariableListView> cut) =>
        Retry(cut)?.GetAttribute("aria-disabled") == "true";

    [Theory]
    [InlineData(true, "no", "Kunne ikke åpne den delte listen nå. Prøv igjen om litt.", "Prøv å åpne listen på nytt")]
    [InlineData(false, "no", "Kunne ikke åpne den delte listen nå. Prøv igjen om litt.", "Prøv å åpne listen på nytt")]
    [InlineData(true, "en", "Could not open the shared list just now. Try again shortly.", "Try opening the list again")]
    [InlineData(false, "en", "Could not open the shared list just now. Try again shortly.", "Try opening the list again")]
    public void Retry_WhenTheLookupFailed_ThenTheSameCodeIsLookedUpAgainAndTheListOpens(
        bool signedIn, string language, string sentence, string button)
    {
        var (cut, client, announced) = Mount(signedIn, language, Fails, Opens);
        cut.WaitForAssertion(() => Assert.Equal(sentence, Sentence(cut)));
        Assert.Equal(button, AccessibleName.Of(Retry(cut)!));

        Retry(cut)!.Click();

        cut.WaitForAssertion(() => Assert.Contains("Kollegas liste", cut.Markup));
        Assert.Equal([Code, Code], client.Asked);
        cut.WaitForAssertion(() => Assert.Equal("", Alert(cut).TextContent.Trim()));

        // Signed in, the failure took the code out of the address; signed out it never left.
        cut.WaitForAssertion(() => Assert.Equal(signedIn ? [null, Code] : [], announced));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Retry_WhenTheListOpens_ThenFocusIsAskedOntoItsHeading(bool signedIn)
    {
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        var (cut, _, _) = Mount(signedIn, "no", Fails, Opens);
        cut.WaitForAssertion(() => Assert.NotNull(Retry(cut)));
        Assert.DoesNotContain(module.Invocations, i => i.Identifier == "focusIfLost");

        Retry(cut)!.Click();

        cut.WaitForAssertion(() =>
        {
            var asked = Assert.Single(module.Invocations, i => i.Identifier == "focusIfLost");
            var heading = cut.Find($"#{asked.Arguments[0]}");
            Assert.Equal("Kollegas liste", heading.TextContent);
            Assert.Equal("-1", heading.GetAttribute("tabindex"));
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Open_WhenTheCodeDoesNotExist_ThenNoRetryIsOffered(bool signedIn)
    {
        var (cut, _, _) = Mount(signedIn, "no", NotFound);

        cut.WaitForAssertion(() => Assert.StartsWith("Fant ingen delt liste med koden AB12CD.", Sentence(cut)));
        Assert.Null(Retry(cut));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Retry_WhenPressedAgainWhileOut_ThenOneLookupIsMadeAndASecondFailureIsSaidAnew(bool signedIn)
    {
        var held = new TaskCompletionSource<SharedList?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (cut, client, _) = Mount(signedIn, "no", Fails, () => held.Task);
        cut.WaitForAssertion(() => Assert.NotNull(Retry(cut)));

        Retry(cut)!.Click();

        // Another sentence while it is out: the same one drawn twice is no change, and is not read out.
        cut.WaitForAssertion(() => Assert.True(Inert(cut)));
        Assert.Equal("Prøver igjen …", Sentence(cut));
        Retry(cut)!.Click();
        Assert.Equal(2, client.Asked.Count);

        await cut.InvokeAsync(() => held.SetException(new HttpRequestException("500")));

        cut.WaitForAssertion(() => Assert.Equal("Kunne ikke åpne den delte listen nå. Prøv igjen om litt.", Sentence(cut)));
        Assert.False(Inert(cut));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Retry_WhenTheLookupWasThrottled_ThenItWaitsUntilTheApiLetsItIn(bool signedIn)
    {
        var (cut, client, _) = Mount(signedIn, "no", Throttled, Opens);
        cut.WaitForAssertion(() => Assert.True(Inert(cut)));

        Retry(cut)!.Click();
        Assert.Single(client.Asked);

        await cut.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(20)));
        cut.WaitForAssertion(() => Assert.False(Inert(cut)));
        Retry(cut)!.Click();

        cut.WaitForAssertion(() => Assert.Contains("Kollegas liste", cut.Markup));
    }

    [Fact]
    public async Task Retry_WhenAnotherCodeIsOpenedWhileItIsOut_ThenTheLaterListStays()
    {
        var held = new TaskCompletionSource<SharedList?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var (cut, _, _) = Mount(true, "no", Fails, () => held.Task, Opens);
        cut.WaitForAssertion(() => Assert.NotNull(Retry(cut)));
        Retry(cut)!.Click();

        OpenFromField(cut, "ZZ99ZZ");
        cut.WaitForAssertion(() => Assert.Contains("Kollegas liste", cut.Markup));

        // Before the overtaken answer too, or its «Prøver igjen …» stands over the later list for as long as it hangs.
        Assert.Equal("", Alert(cut).TextContent.Trim());

        await AnswerAsync(cut, held, new HttpRequestException("500"));

        Assert.Contains("Kollegas liste", cut.Markup);
        Assert.Equal("", Alert(cut).TextContent.Trim());
    }

    // The wait belongs to the code that was refused: another code that fails may be tried again at once.
    [Fact]
    public void Retry_WhenAnotherCodeFailsAfterAThrottledOne_ThenItDoesNotWait()
    {
        var (cut, _, _) = Mount(true, "no", Throttled, Fails);
        cut.WaitForAssertion(() => Assert.True(Inert(cut)));

        OpenFromField(cut, "ZZ99ZZ");

        cut.WaitForAssertion(() => Assert.Equal("Kunne ikke åpne den delte listen nå. Prøv igjen om litt.", Sentence(cut)));
        Assert.False(Inert(cut));
    }

    [Fact]
    public async Task Retry_WhenAnOvertakenLookupIsThrottled_ThenTheLaterCodesRetryDoesNotWait()
    {
        var held = Held();
        var (cut, _, _) = Mount(true, "no", Fails, () => held.Task, Fails);
        cut.WaitForAssertion(() => Assert.NotNull(Retry(cut)));
        Retry(cut)!.Click();
        OpenFromField(cut, "ZZ99ZZ");
        cut.WaitForAssertion(() => Assert.False(Inert(cut)));

        await AnswerAsync(cut, held, new MuninExplorerRateLimitedException(TimeSpan.FromSeconds(20)));

        Assert.False(Inert(cut));
        Assert.Equal("Kunne ikke åpne den delte listen nå. Prøv igjen om litt.", Sentence(cut));
    }

    [Fact]
    public async Task Retry_WhenAnOvertakenRetryEnds_ThenTheLaterCodesRetryIsStillOut()
    {
        var (first, second) = (Held(), Held());
        var (cut, client, _) = Mount(true, "no", Fails, () => first.Task, Fails, () => second.Task);
        cut.WaitForAssertion(() => Assert.NotNull(Retry(cut)));
        Retry(cut)!.Click();
        OpenFromField(cut, "ZZ99ZZ");
        cut.WaitForAssertion(() => Assert.False(Inert(cut)));
        Retry(cut)!.Click();
        cut.WaitForAssertion(() => Assert.True(Inert(cut)));

        await AnswerAsync(cut, first, new HttpRequestException("500"));

        Assert.True(Inert(cut));
        Assert.Equal("Prøver igjen …", Sentence(cut));
        Assert.Equal([Code, Code, "ZZ99ZZ", "ZZ99ZZ"], client.Asked);
    }

    // The field still holds the code while its retry is out, so one code can be asked for twice at once.
    [Fact]
    public async Task Retry_WhenTheSameCodeIsOpenedFromTheFieldMeanwhile_ThenTheOlderFailureDoesNotDropTheNewerAnswer()
    {
        var (older, newer) = (Held(), Held());
        var (cut, _, _) = Mount(true, "no", Fails, () => older.Task, () => newer.Task);
        cut.WaitForAssertion(() => Assert.NotNull(Retry(cut)));
        Retry(cut)!.Click();
        OpenFromField(cut, Code);

        await AnswerAsync(cut, older, new HttpRequestException("500"));
        newer.SetResult(await Opens());

        cut.WaitForAssertion(() => Assert.Contains("Kollegas liste", cut.Markup));
    }

    [Fact]
    public void Retry_WhenTheCodeWasTyped_ThenTheListOpensWithFocusOnItsHeadingAndTheFieldIsEmptied()
    {
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        var (cut, client, announced) = Mount(true, "no", NotFound, Fails, Opens);
        cut.WaitForAssertion(() => Assert.StartsWith("Fant ingen delt liste", Sentence(cut)));
        OpenFromField(cut, "ZZ99ZZ");
        cut.WaitForAssertion(() => Assert.NotNull(Retry(cut)));

        Retry(cut)!.Click();

        cut.WaitForAssertion(() => Assert.Equal([null, "ZZ99ZZ"], announced));
        Assert.Equal([Code, "ZZ99ZZ", "ZZ99ZZ"], client.Asked);

        // The field was open when the list came, and left with the reader's own list.
        cut.WaitForAssertion(() =>
        {
            var asked = Assert.Single(module.Invocations, i => i.Identifier == "focusIfLost");
            Assert.Equal("Kollegas liste", cut.Find($"#{asked.Arguments[0]}").TextContent);
        });

        cut.FindAll("button").Single(b => AccessibleName.Of(b) == "Lukk delt liste").Click();
        cut.WaitForAssertion(() => Assert.Equal("", cut.Find("input[id^=munin-explorer-shared-code]").GetAttribute("value") ?? ""));
    }

    // The button leaves with this answer as well, so focus needs a place: the open field, or else the heading.
    [Theory]
    [InlineData(true, "munin-explorer-shared-code-")]
    [InlineData(false, "munin-explorer-list-heading-")]
    public void Retry_WhenTheCodeNoLongerExists_ThenFocusIsAskedOntoTheFieldOrTheHeading(bool fieldOpen, string id)
    {
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        var (cut, _, _) = Mount(true, "no", Fails, NotFound);
        cut.WaitForAssertion(() => Assert.NotNull(Retry(cut)));

        if (fieldOpen)
        {
            Named(cut, "Åpne delt liste").Click();
        }

        Retry(cut)!.Click();

        cut.WaitForAssertion(() => Assert.StartsWith(id,
            (string)Assert.Single(module.Invocations, i => i.Identifier == "focusIfLost").Arguments[0]!, StringComparison.Ordinal));
        Assert.Equal("-1", cut.Find("[id^=munin-explorer-list-heading-]").GetAttribute("tabindex"));
        Assert.Null(Retry(cut));
    }

    [Fact]
    public async Task Retry_WhenItFailsAgain_ThenFocusIsNotAskedAway()
    {
        var module = PlanExplorerModule();
        module.Setup<bool>("focusIfLost", _ => true).SetResult(true);
        var held = Held();
        var (cut, _, _) = Mount(true, "no", Fails, () => held.Task);
        cut.WaitForAssertion(() => Assert.NotNull(Retry(cut)));
        Retry(cut)!.Click();

        await AnswerAsync(cut, held, new HttpRequestException("500"));

        cut.WaitForAssertion(() => Assert.False(Inert(cut)));
        Assert.DoesNotContain(module.Invocations, i => i.Identifier == "focusIfLost");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Retry_WhenTheHostServesNoModule_ThenFocusIsMovedToTheHeadingWithoutIt(bool signedIn)
    {
        Services.AddSingleton<IJSRuntime>(new NoModule(JSInterop.JSRuntime));
        var (cut, _, _) = Mount(signedIn, "no", Fails, Opens);
        cut.WaitForAssertion(() => Assert.NotNull(Retry(cut)));

        // Signed out it is one heading before and after, and bUnit writes an element's reference on its first render only.
        var before = Reference(cut);

        Retry(cut)!.Click();

        cut.WaitForAssertion(() =>
        {
            var focused = Assert.IsType<ElementReference>(JSInterop.Invocations["Blazor._internal.domWrapper.focus"][^1].Arguments[0]);
            Assert.Equal(signedIn ? Reference(cut) : before, focused.Id);
        });
    }

    private static string? Reference(IRenderedComponent<VariableListView> cut) =>
        cut.FindAll("[id^=munin-explorer-list-heading-]").SingleOrDefault()?.GetAttribute("blazor:elementReference");

    // Two failures at once, and the page says the first: a button for the other beside it would name the wrong one.
    [Fact]
    public async Task Retry_WhenTheReadersOwnListFailedToo_ThenItIsNotOfferedBesideThatSentence()
    {
        var client = new AnsweringClient { OwnListRead = true };
        client.Answers.Add(Fails);
        Register(client);
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true).Add(c => c.Language, "no").Add(c => c.ShareCode, Code));

        cut.WaitForAssertion(() => Assert.NotNull(Retry(cut)));

        client.OwnListRead = false;
        await Assert.ThrowsAsync<HttpRequestException>(() => cut.InvokeAsync(() => Services.GetRequiredService<VariableListState>().RefreshAsync()));

        cut.WaitForAssertion(() => Assert.Equal(Texts.For("no").ListLoadError, Sentence(cut)));
        Assert.DoesNotContain("Prøv å åpne listen på nytt", Alert(cut).TextContent);
    }

    /// <summary>A host that does not serve the package's script: its import is a 404, and everything else goes on to bUnit.</summary>
    private sealed class NoModule(IJSRuntime rest) : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            identifier == "import" ? throw new JSException("404") : rest.InvokeAsync<TValue>(identifier, cancellationToken, args);
    }

    private static TaskCompletionSource<SharedList?> Held() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static IElement Named(IRenderedComponent<VariableListView> cut, string name) =>
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == name);

    private static void OpenFromField(IRenderedComponent<VariableListView> cut, string code)
    {
        Named(cut, "Åpne delt liste").Click();
        cut.Find("input[id^=munin-explorer-shared-code]").Change(code);
        Named(cut, "Åpne listen").Click();
    }

    /// <summary>Fails a held lookup and waits until the view has logged it, so what follows reads the page after the answer.</summary>
    private async Task AnswerAsync(IRenderedComponent<VariableListView> cut, TaskCompletionSource<SharedList?> held, Exception failure)
    {
        held.SetException(failure);
        cut.WaitForAssertion(() => Assert.Contains(_log.Entries, e => ReferenceEquals(e.Exception, failure)));
        await cut.InvokeAsync(() => { });
    }
}
