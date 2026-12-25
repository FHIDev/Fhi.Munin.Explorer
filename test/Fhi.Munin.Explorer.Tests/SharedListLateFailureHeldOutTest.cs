using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>Held-out test for Fhi.Metadata-l9l2n.270: a lookup that fails after the reader left must not undo what came after.</summary>
public class SharedListLateFailureHeldOutTest : ExplorerTestContext
{
    private const string Code = "AB12CD";
    private const string ReplaceState = "history.replaceState";

    private readonly RecordingLoggerProvider _log = new();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            _log.Dispose();
        }
    }

    private sealed class HeldClient : EmptyMuninExplorerClient
    {
        public List<TaskCompletionSource<SharedList?>> Reads { get; } = [];

        public override Task<SharedList?> GetSharedListAsync(string? code, CancellationToken cancellationToken = default)
        {
            var read = new TaskCompletionSource<SharedList?>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (Reads)
            {
                Reads.Add(read);
            }

            return read.Task;
        }

        public int Asked
        {
            get
            {
                lock (Reads)
                {
                    return Reads.Count;
                }
            }
        }
    }

    private static readonly SharedList Found = new("Kollegas liste",
        [new VariableListItem { VariableId = Guid.NewGuid(), VariableName = "Kjønn", VariableCode = "KJONN" }]);

    private IRenderedComponent<VariableExplorer> Mount(HeldClient client)
    {
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        Services.AddLogging(logging => logging.AddProvider(_log));
        SetRendererInfo(new RendererInfo("Server", true));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/variabler?delekode={Code}");

        return Render<VariableExplorer>(p => p.Add(c => c.IsAuthenticated, true));
    }

    private static IElement Tab(IRenderedComponent<VariableExplorer> cut, bool list) =>
        cut.FindAll("[role=tab]").Single(t => (t.TextContent.Trim() == "Variabelliste") == list);

    private string? Address() =>
        JSInterop.Invocations[ReplaceState] is { Count: > 0 } calls ? calls[^1].Arguments[2] as string : null;

    private async Task FailAndWaitUntilHandled(IRenderedComponent<VariableExplorer> cut, HeldClient client, int read)
    {
        var failure = new HttpRequestException("500");
        await cut.InvokeAsync(() => client.Reads[read].SetException(failure));

        // The view logs the failed lookup before it decides anything, so the log says it has been handled.
        cut.WaitForAssertion(() => Assert.Contains(_log.Entries, e => ReferenceEquals(e.Exception, failure)));
        await cut.InvokeAsync(() => Task.Delay(200));
    }

    [Fact]
    public async Task Open_WhenTheLookupFailsAfterTheReaderLeftForSearch_ThenTheAddressKeepsTheCodeAndTheListTabLooksItUpAgain()
    {
        var client = new HeldClient();
        var cut = Mount(client);
        cut.WaitForAssertion(() => Assert.Equal(1, client.Asked));
        Assert.Equal("true", Tab(cut, list: true).GetAttribute("aria-selected"));

        Tab(cut, list: false).Click();
        Assert.Equal("true", Tab(cut, list: false).GetAttribute("aria-selected"));
        Assert.Equal(1, client.Asked);

        await FailAndWaitUntilHandled(cut, client, 0);

        Assert.True(Address() is null || Address()!.Contains("delekode=" + Code), $"the address lost the code: {Address()}");

        Tab(cut, list: true).Click();
        cut.WaitForAssertion(() => Assert.Equal(2, client.Asked));
    }

    [Fact]
    public async Task Open_WhenTheFirstLookupFailsAfterASecondOpenedTheList_ThenTheOpenListStays()
    {
        var client = new HeldClient();
        var cut = Mount(client);
        cut.WaitForAssertion(() => Assert.Equal(1, client.Asked));

        Tab(cut, list: false).Click();
        Tab(cut, list: true).Click();
        cut.WaitForAssertion(() => Assert.Equal(2, client.Asked));

        await cut.InvokeAsync(() => client.Reads[1].SetResult(Found));
        cut.WaitForAssertion(() => Assert.Contains("Kollegas liste", cut.Markup));

        await FailAndWaitUntilHandled(cut, client, 0);

        Assert.Equal("true", Tab(cut, list: true).GetAttribute("aria-selected"));
        Assert.Contains("Kollegas liste", cut.Markup);
    }
}
