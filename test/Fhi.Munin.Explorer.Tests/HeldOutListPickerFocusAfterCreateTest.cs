using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

public class HeldOutListPickerFocusAfterCreateTest : ExplorerTestContext
{
    private sealed class Client : EmptyMuninExplorerClient
    {
        public List<VariableList> Lists { get; } =
            [.. Enumerable.Range(1, 8).Select(i => new VariableList { Id = new Guid(i, 0, 0, new byte[8]), Name = $"Liste {i}" })];

        public override Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<VariableList>>([.. Lists]);

        public override Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default)
        {
            var list = new VariableList { Id = Guid.NewGuid(), Name = name };
            Lists.Add(list);
            return Task.FromResult(list);
        }

        public override Task<Page<VariableListItem>?> GetMyListVariablesAsync(
            Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<Page<VariableListItem>?>(new Page<VariableListItem> { PageNumber = 1, Size = pageSize });
    }

    // The create moves focus to the control naming the list; with the picker drawn that is its button, not the hidden select.
    [Fact]
    public void Create_WhenTheListPickerIsDrawn_ThenFocusGoesToThePickerButton()
    {
        var client = new Client();
        Services.AddSingleton(new CodePickerSwitch(false));
        Services.AddSingleton(new ListPickerSwitch(true));
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddScoped<VariableListState>();
        var cut = Render<VariableListView>(p => p.Add(c => c.IsAuthenticated, true));
        cut.WaitForState(() => cut.FindAll(".munin-explorer-list-picker__button").Count > 0);

        cut.Find("button[aria-expanded][id$='create-toggle'], button.button-square--primary[aria-expanded]").Click();
        cut.Find("input.munin-explorer-list-create__field").Change("Ny liste");
        cut.Find("form.munin-explorer-list-create").Submit();

        cut.WaitForAssertion(() => Assert.Equal(9, client.Lists.Count));
        cut.WaitForAssertion(() =>
        {
            var focused = JSInterop.Invocations
                .Where(i => i.Identifier == "Blazor._internal.domWrapper.focus")
                .Select(i => ((ElementReference)i.Arguments[0]!).Id)
                .ToList();
            var button = cut.Find(".munin-explorer-list-picker__button");
            Assert.Contains(focused, id => button.OuterHtml.Contains(id, StringComparison.Ordinal));
        });
    }
}
