using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class KildeSearchRestoreAfterRefusalHeldOutTest : ExplorerTestContext
{
    [Fact]
    public async Task Render_WhenTheFirstImportIsRefusedWithARestoreDue_ThenALaterRenderRestoresTheScroll()
    {
        // A refused import must leave the restore due, or the render that gets the module never restores.
        var module = new RecordingModule();
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(new RefusingFirstJsRuntime(1, module));
        var kilde = new KildeSummary
        {
            Id = Guid.NewGuid(),
            Code = "K_ALS",
            Name = "Als registeret",
            Kildetype = "sentraltHelseregister",
            IsActive = true,
            DataProcessor = "Folkehelseinstituttet",
            DatasamlingCount = 3,
            TotalVariables = 42,
            AdditionalProperties = new Dictionary<string, string?>(StringComparer.Ordinal),
        };
        Services.AddSingleton<IMuninExplorerClient>(new OneKildeClient(kilde));
        var cut = Render<KildeSearch>(p => p.Add(c => c.ExpandedKildeIds, [kilde.Id]));
        await cut.InvokeAsync(() => { });

        cut.Render();
        await cut.InvokeAsync(() => { });
        cut.Render();

        Assert.True(await module.ReachedAsync("restoreScroll"));
    }

    private sealed class OneKildeClient(KildeSummary kilde) : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
            string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<KildeSummary>>([kilde]);
    }
}
