using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A shared list that could not be opened is tried again from the sentence that says so, with the same code
/// (Fhi.Metadata-l9l2n.270). Without the button a reader has to find the link once more.
/// </summary>
public class SharedListRetryTest : ExplorerTestContext
{
    private const string Code = "AB12CD";

    private readonly ManualClock _clock = new();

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

        cut.FindAll("button").Single(b => AccessibleName.Of(b) == "Åpne delt liste").Click();
        cut.Find("input[id^=munin-explorer-shared-code]").Change("ZZ99ZZ");
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == "Åpne listen").Click();
        cut.WaitForAssertion(() => Assert.Contains("Kollegas liste", cut.Markup));

        await cut.InvokeAsync(() => held.SetException(new HttpRequestException("500")));

        Assert.Contains("Kollegas liste", cut.Markup);
        Assert.Equal("", Alert(cut).TextContent.Trim());
    }
}
