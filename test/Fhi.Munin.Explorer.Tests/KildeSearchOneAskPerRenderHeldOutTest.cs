using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Fhi.Munin.Explorer.Tests;

public class KildeSearchOneAskPerRenderHeldOutTest : ExplorerTestContext
{
    // A refused import counts toward giving up, so one render asking four times burns the allowance. A reconnecting
    // runtime never gives up, so the count is not capped by the allowance and a second ask per render shows.
    [Fact]
    public async Task OnAfterRenderAsync_WhenTheCircuitKeepsReconnecting_ThenAsksAtMostOncePerRender()
    {
        var runtime = new ReconnectingJsRuntime();
        Services.AddSingleton<IJSRuntime>(runtime);
        Services.AddSingleton<IMuninExplorerClient>(new OneKildeClient());

        var cut = Render<KildeSearch>(p => p.Add(c => c.TitleTemplate, "{0} – Kildeutforsker"));
        await cut.InvokeAsync(() => Task.Delay(500));

        Assert.True(
            runtime.Imports <= cut.RenderCount,
            $"{runtime.Imports} imports in {cut.RenderCount} renders; each render may ask once.");
    }

    private sealed class OneKildeClient : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
            string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KildeSummary>>(
            [
                new KildeSummary
                {
                    Id = Guid.NewGuid(),
                    Code = "K_ALS",
                    Name = "Als registeret",
                    Kildetype = "sentraltHelseregister",
                    IsActive = true,
                },
            ]);
    }
}
