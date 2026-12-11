using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class HeldOutListPickerFocusLeavesTest : ExplorerTestContext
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

    // A reader who tabs or clicks away leaves the panel hanging open over the page unless focus leaving closes it.
    [Fact]
    public void Panel_WhenFocusLeavesThePickerAndNoneComesBack_ThenItCloses()
    {
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton(new ListPickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(new Client());
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForState(() => cut.FindAll(".munin-explorer-list-picker__button").Count > 0);
        cut.Find(".munin-explorer-list-picker__button").Click();
        Assert.Single(cut.FindAll("[role=dialog]"));

        try
        {
            cut.Find("input[type=search]").FocusOut();
        }
        catch (MissingEventHandlerException)
        {
            // No handler yet is the defect: the assertion below then reports the panel left open.
        }

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll("[role=dialog]"));
            Assert.Equal("false", cut.Find(".munin-explorer-list-picker__button").GetAttribute("aria-expanded"));
        }, TimeSpan.FromSeconds(3));
    }
}
