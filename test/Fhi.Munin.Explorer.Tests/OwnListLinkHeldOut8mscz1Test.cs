using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public partial class VariableListViewTest
{
    private sealed class HeldPagesClient : ListClient
    {
        private readonly object _gate = new();
        private readonly Dictionary<Guid, List<TaskCompletionSource>> _held = [];

        public bool Holding { get; set; }

        public Guid Deleted { get; init; }

        public int HeldReads(Guid id)
        {
            lock (_gate)
            {
                return _held.TryGetValue(id, out var reads) ? reads.Count : 0;
            }
        }

        public void ReleaseLast(Guid id)
        {
            lock (_gate)
            {
                _held[id][^1].TrySetResult();
            }
        }

        public void ReleaseAll(Guid id)
        {
            lock (_gate)
            {
                foreach (var read in _held[id])
                {
                    read.TrySetResult();
                }
            }
        }

        public override async Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default)
        {
            // The membership walk asks with 1000 and must go through at once.
            if (Holding && pageSize != 1000)
            {
                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

                lock (_gate)
                {
                    if (!_held.TryGetValue(id, out var reads))
                    {
                        _held[id] = reads = [];
                    }

                    reads.Add(gate);
                }

                await gate.Task;
            }

            return id == Deleted
                ? null
                : await base.GetMyListVariablesAsync(id, page, pageSize, kildeIds, cancellationToken);
        }
    }

    [Fact]
    public async Task OwnListId_WhenAStaleDeletedMarkerOutlivesTheReadersSwitches_ThenTheListTheyLastChoseStays()
    {
        // The lists are read again while the link's page read is out. That later read's answer leaves the marker, and the
        // reader moves on before the link's own is answered.
        var deleted = ListClient.SecondListId;
        var client = new HeldPagesClient { ListCount = 3, Deleted = deleted };
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        var cut = Render<VariableListView>(p => p
            .Add(c => c.IsAuthenticated, true)
            .Add(c => c.OwnListIdChanged, EventCallback.Factory.Create<Guid?>(this, id => _ownListReported.Add(id))));
        cut.WaitForAssertion(() => Assert.Equal("Mine hjertevariabler", ShownHeading(cut)));
        client.Holding = true;

        cut.Render(p => p.Add(c => c.OwnListId, deleted));
        cut.WaitForAssertion(() => Assert.True(client.HeldReads(deleted) >= 1));
        var asked = client.HeldReads(deleted);
        await cut.InvokeAsync(() => Services.GetRequiredService<VariableListState>().RefreshAsync());
        cut.WaitForAssertion(() => Assert.True(client.HeldReads(deleted) > asked));
        var renders = cut.RenderCount;
        client.ReleaseLast(deleted);
        cut.WaitForState(() => cut.RenderCount > renders);

        cut.Find("select").Change(ListId.ToString());
        cut.WaitForAssertion(() => Assert.True(client.HeldReads(ListId) >= 1));

        // The link's own answer comes after the reader has moved on: it is dropped, and names no list as gone.
        client.ReleaseAll(deleted);
        cut.WaitForAssertion(() => Assert.Equal([null], _ownListReported));

        cut.Find("select").Change(ListClient.ThirdListId.ToString());
        cut.WaitForAssertion(() => Assert.True(client.HeldReads(ListClient.ThirdListId) >= 1));

        // Both outcomes end by reporting the id used; a switch back must not wait on a read nothing will release.
        client.Holding = false;
        client.ReleaseAll(deleted);
        client.ReleaseAll(ListId);
        client.ReleaseAll(ListClient.ThirdListId);

        cut.WaitForAssertion(() => Assert.Equal([null], _ownListReported));
        cut.WaitForAssertion(() => Assert.Equal("Kreft og svulster", ShownHeading(cut)));
    }
}
