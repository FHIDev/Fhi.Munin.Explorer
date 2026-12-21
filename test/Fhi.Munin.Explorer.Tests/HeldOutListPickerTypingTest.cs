using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class HeldOutListPickerTypingTest : ExplorerTestContext
{
    private sealed class Client : EmptyMuninExplorerClient
    {
        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>(
                [.. Enumerable.Range(1, 8).Select(i => new VariableList { Id = new Guid(i, 0, 0, new byte[8]), Name = $"Liste {i}" })]);

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem> { PageNumber = 1, Size = pageSize });
    }

    private IRenderedComponent<VariableListView> OpenPicker()
    {
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton(new ListPickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(new Client());
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForState(() => cut.FindAll(".munin-explorer-list-picker__button").Count > 0);
        cut.Find(".munin-explorer-list-picker__button").Click();

        return cut;
    }

    // A value the server writes back on each keystroke's render overwrites letters the reader typed meanwhile on a circuit.
    [Fact]
    public void Search_WhenTheReaderTypes_ThenTheServerDoesNotWriteTheFieldBack()
    {
        var cut = OpenPicker();
        var search = cut.Find("input[role=combobox]");

        search.Input("Liste 3");

        Assert.NotEqual("Liste 3", cut.Find("input[role=combobox]").GetAttribute("value"));
        Assert.Equal(["Liste 3"], cut.FindAll("[role=option] > span:first-child").Select(e => e.TextContent).ToArray());
    }
}
