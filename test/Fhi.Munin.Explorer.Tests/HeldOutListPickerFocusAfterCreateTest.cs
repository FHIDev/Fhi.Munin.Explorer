using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Tests;

public class HeldOutListPickerFocusAfterCreateTest : ExplorerTestContext
{
    private sealed class CreatingClient : EmptyMuninExplorerClient
    {
        private readonly List<VariableList> _lists =
        [
            .. Enumerable.Range(1, 8).Select(i => new VariableList { Id = new Guid(i, 0, 0, new byte[8]), Name = $"Liste {i}" }),
        ];

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([.. _lists]);

        public override Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default)
        {
            var list = new VariableList { Id = Guid.NewGuid(), Name = name };
            _lists.Add(list);

            return Task.FromResult(list);
        }

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem> { PageNumber = 1, Size = pageSize });
    }

    [Fact]
    public void CreateList_WhenThePickerIsDrawn_ThenMovingFocusAfterwardsDoesNotFail()
    {
        // Focus aimed at the undrawn select has no element to reach and throws; the view then logs a Warning.
        var recorder = new RecordingLoggerProvider();
        Services.AddLogging(b => b.AddProvider(recorder).SetMinimumLevel(LogLevel.Trace));
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton(new ListPickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(new CreatingClient());
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForElement("button[id^='munin-explorer-create-toggle-']").Click();
        cut.WaitForElement("input[id^='munin-explorer-new-list-']").Change("Ny liste");

        cut.Find("form.munin-explorer-list-create").Submit();
        cut.WaitForAssertion(() => Assert.Contains("Ny liste", cut.Find(".munin-explorer-list-picker__button").TextContent));
        // Whichever way it ends, the focus move has run once the create form is gone.
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("form.munin-explorer-list-create")));

        Assert.DoesNotContain(recorder.Entries, e => e.Message.Contains("could not move focus"));
    }
}
