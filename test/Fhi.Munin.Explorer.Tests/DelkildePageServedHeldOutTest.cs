using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class DelkildePageServedHeldOutTest : ExplorerTestContext
{
    private static readonly Guid Kilde = Guid.NewGuid();
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Opened = Guid.NewGuid();

    private sealed class CountingClient : EmptyMuninExplorerClient
    {
        internal List<Guid> Asked { get; } = [];

        public override Task<DelkildeDetail?> GetDelkildeAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Asked.Add(id);
            return Task.FromResult<DelkildeDetail?>(new() { Id = id, Code = "K_X.D", PreferredTerm = "Delkilde", ParentKildeId = Kilde, ParentKildeName = "Kilde" });
        }

        public override Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeDetail?>(new() { Id = id, Code = "K_X", PreferredTerm = "Kilde" });

        public override Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<KildeHierarchy?>(new()
            {
                KildeId = id,
                Delkilder = [new() { Id = First, Name = "Forste" }, new() { Id = Opened, Name = "Apnet" }],
            });
    }

    [Fact]
    public void Tree_WhenADelkildePageWasServedAndTheReaderGoesBackToTheKilde_ThenNoFurtherDelkildeRequestIsMade()
    {
        // One served delkilde is enough for the circuit, also when it was opened by the address.
        var client = new CountingClient();
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<DelkildePageProbe>();
        Services.AddSingleton(new DelkildePageSwitch(true));
        SetRendererInfo(new RendererInfo("Server", true));
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"http://localhost/kilder?kilde={Kilde}&delkilde={Opened}");

        var cut = Render<KildeExplorer>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<DelkildeView>()));
        Assert.Equal([Opened], client.Asked);

        navigation.NavigateTo($"http://localhost/kilder?kilde={Kilde}");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a[href*='delkilde=']")));
        Assert.Equal([Opened], client.Asked);
    }
}
