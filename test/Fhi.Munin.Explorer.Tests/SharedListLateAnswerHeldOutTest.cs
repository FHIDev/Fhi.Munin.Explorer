using AngleSharp.Dom;
using Bunit;
using Bunit.Extensions.WaitForHelpers;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>Held-out test for Fhi.Metadata-l9l2n.270: a late answer to a shared list must not pull a reader back.</summary>
public class SharedListLateAnswerHeldOutTest : ExplorerTestContext
{
    private const string Code = "AB12CD";
    private const string ReplaceState = "history.replaceState";

    private sealed class LateClient : EmptyMuninExplorerClient
    {
        public TaskCompletionSource<SharedList?> Held { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Set once the held read has been handed to the component, so a press is known to be out.</summary>
        public int Asked { get; private set; }

        public bool FailFirst { get; init; }

        public override Task<SharedList?> GetSharedListAsync(string? code, CancellationToken cancellationToken = default)
        {
            Asked++;
            if (FailFirst && Asked == 1)
            {
                throw new HttpRequestException("500");
            }

            return Held.Task;
        }
    }

    private static readonly SharedList Found = new("Kollegas liste",
        [new VariableListItem { VariableId = Guid.NewGuid(), VariableName = "Kjønn", VariableCode = "KJONN" }]);

    private IRenderedComponent<VariableExplorer> Mount(LateClient client, string url)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);

        return Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true));
    }

    private static IElement Tab(IRenderedComponent<VariableExplorer> cut, bool list) =>
        cut.FindAll("[role=tab]").Single(t => (t.TextContent.Trim() == "Variabelliste") == list);

    private static IElement Button(IRenderedComponent<VariableExplorer> cut, string name) =>
        cut.FindAll("button").Single(b => AccessibleName.Of(b) == name);

    private string? Address() =>
        JSInterop.Invocations[ReplaceState] is { Count: > 0 } calls ? calls[^1].Arguments[2] as string : null;

    private async Task AnswerLate(IRenderedComponent<VariableExplorer> cut, LateClient client)
    {
        var renders = cut.RenderCount;
        await cut.InvokeAsync(() => client.Held.SetResult(Found));

        // The answer is handled once the explorer has rendered again after it; on the defect that render moves the tab.
        // Fixed, nothing may render, so a settle on the dispatcher stands in for it.
        try
        {
            cut.WaitForState(() => cut.RenderCount > renders, TimeSpan.FromSeconds(2));
        }
        catch (WaitForFailedException)
        {
        }

        await cut.InvokeAsync(() => Task.Delay(200));
    }

    [Fact]
    public async Task Retry_WhenTheReaderLeavesForSearchWhileItIsOut_ThenTheLateAnswerKeepsThemThereAndTheAddressClean()
    {
        var client = new LateClient { FailFirst = true };
        var cut = Mount(client, $"/variabler?delekode={Code}");
        cut.WaitForAssertion(() => Assert.Contains("Prøv å åpne listen på nytt", cut.Markup));
        Button(cut, "Prøv å åpne listen på nytt").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, client.Asked));

        Tab(cut, list: false).Click();
        Assert.Equal("true", Tab(cut, list: false).GetAttribute("aria-selected"));
        Assert.Equal(2, client.Asked);

        await AnswerLate(cut, client);

        Assert.Equal("true", Tab(cut, list: false).GetAttribute("aria-selected"));
        Assert.DoesNotContain("delekode", Address() ?? "");
    }

    [Fact]
    public async Task Open_WhenTheReaderLeavesForSearchWhileTheTypedCodeIsOut_ThenTheLateAnswerKeepsThemThereAndTheAddressClean()
    {
        var client = new LateClient();
        var cut = Mount(client, "/variabler");
        cut.FindAll("[role=tab]").Single(t => t.TextContent.Trim() == "Variabelliste").Click();
        Button(cut, "Åpne delt liste").Click();
        cut.Find("input[id^=munin-explorer-shared-code]").Change(Code);
        Button(cut, "Åpne listen").Click();
        cut.WaitForAssertion(() => Assert.Equal(1, client.Asked));

        Tab(cut, list: false).Click();
        Assert.Equal("true", Tab(cut, list: false).GetAttribute("aria-selected"));

        await AnswerLate(cut, client);

        Assert.Equal("true", Tab(cut, list: false).GetAttribute("aria-selected"));
        Assert.DoesNotContain("delekode", Address() ?? "");
    }
}
