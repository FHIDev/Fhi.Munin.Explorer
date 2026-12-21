using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class HeldOutListPickerWindowSwitchTest : ExplorerTestContext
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

    // Alt+Tab blurs the field with no focusin; coming back must find the panel and the typed text where they were.
    [Fact]
    public async Task Panel_WhenTheWindowLosesFocus_ThenItStaysOpenWithTheTypedText()
    {
        var module = PlanExplorerModule();
        module.Setup<bool>("focusStays", _ => true).SetResult(true);
        var cut = OpenPicker();
        cut.Find("input[role=combobox]").Input("Liste 3");

        cut.Find(".munin-explorer-list-picker").FocusOut();
        await Task.Delay(ListPicker.FocusLeaveGrace * 3);

        Assert.Single(cut.FindAll("[role=dialog]"));
        Assert.Single(cut.FindAll("[role=option]"));
    }
}
