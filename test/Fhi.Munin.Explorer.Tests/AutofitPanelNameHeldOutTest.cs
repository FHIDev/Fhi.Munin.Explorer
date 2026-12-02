using AngleSharp.Dom;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>Held-out: the autofit scroll panel is named, or not a Tab stop, in every state (Fhi.Metadata-8mscz.3).</summary>
public class AutofitPanelNameHeldOutTest : ExplorerTestContext
{
    private enum Mode { Hang, Fail, Empty, Rows }

    private sealed class ModeClient(Mode mode) : EmptyMuninExplorerClient
    {
        private readonly TaskCompletionSource<Page<VariableSummary>> _never = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Called { get; private set; }

        public bool Returned { get; private set; }

        public bool Threw { get; private set; }

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default)
        {
            Called = true;
            switch (mode)
            {
                case Mode.Hang:
                    return _never.Task;
                case Mode.Fail:
                    Threw = true;
                    return Task.FromException<Page<VariableSummary>>(new HttpRequestException("nede"));
                case Mode.Empty:
                    Returned = true;
                    return Task.FromResult(new Page<VariableSummary> { Items = [], TotalCount = 0, PageNumber = 1 });
                default:
                    Returned = true;
                    return Task.FromResult(new Page<VariableSummary>
                    {
                        Items =
                        [
                            new VariableSummary
                            {
                                Id = Guid.NewGuid(),
                                RowKey = "row",
                                Code = "V_ABR.ALDER",
                                PreferredTerm = "Alder",
                                KildeName = "Abortregisteret",
                                DatasamlingId = Guid.NewGuid(),
                                DatasamlingName = "Utlevering",
                            },
                        ],
                        TotalCount = 1,
                        PageNumber = 1,
                    });
            }
        }
    }

    private (IRenderedComponent<VariableSearch> Cut, ModeClient Client) RenderSearch(Mode mode)
    {
        var client = new ModeClient(mode);
        Services.AddSingleton<IMuninExplorerClient>(client);
        Services.AddSingleton(new AutofitColumnsSwitch(true));
        var cut = Render<VariableSearch>();
        cut.WaitForState(() => client.Called);
        return (cut, client);
    }

    private static string AccessibleName(IRenderedComponent<VariableSearch> cut, IElement panel)
    {
        var label = panel.GetAttribute("aria-label");
        if (!string.IsNullOrWhiteSpace(label))
        {
            return label.Trim();
        }

        var ids = (panel.GetAttribute("aria-labelledby") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", ids.SelectMany(id => cut.FindAll("[id]").Where(e => e.Id == id)).Select(e => e.TextContent.Trim())).Trim();
    }

    private static void AssertPanelIsNamedOrNotATabStop(IRenderedComponent<VariableSearch> cut)
    {
        foreach (var panel in cut.FindAll(".munin-explorer-data-list__scroll"))
        {
            if (panel.GetAttribute("role") == "region")
            {
                Assert.False(string.IsNullOrWhiteSpace(AccessibleName(cut, panel)), "A region with an empty name.");
            }
            else
            {
                var tabIndex = panel.GetAttribute("tabindex");
                Assert.False(int.TryParse(tabIndex, out var value) && value >= 0, $"A Tab stop that is not a region: tabindex={tabIndex}.");
            }
        }
    }

    [Fact]
    public void Render_WhenTheFirstSearchHasNotAnswered_ThenThePanelIsNamedOrNotATabStop()
    {
        var (cut, client) = RenderSearch(Mode.Hang);

        Assert.True(client.Called);
        AssertPanelIsNamedOrNotATabStop(cut);
    }

    [Fact]
    public void Render_WhenTheSearchFailed_ThenThePanelIsNamedOrNotATabStop()
    {
        var (cut, client) = RenderSearch(Mode.Fail);

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("[role=alert]"), a => a.TextContent.Trim().Length > 0));
        Assert.True(client.Threw);
        AssertPanelIsNamedOrNotATabStop(cut);
    }

    [Fact]
    public void Render_WhenTheSearchFoundNothing_ThenThePanelIsNamedOrNotATabStop()
    {
        var (cut, client) = RenderSearch(Mode.Empty);

        cut.WaitForAssertion(() =>
        {
            Assert.True(client.Returned);
            Assert.Empty(cut.FindAll("[aria-busy=true]"));
            Assert.False(string.IsNullOrWhiteSpace(cut.Find(".munin-explorer-results__toolbar p.caption").TextContent));
        });
        AssertPanelIsNamedOrNotATabStop(cut);
    }

    [Fact]
    public void Render_WhenTheSearchReturnedRows_ThenThePanelIsNamedOrNotATabStop()
    {
        var (cut, _) = RenderSearch(Mode.Rows);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-dataitem-main")));
        AssertPanelIsNamedOrNotATabStop(cut);
    }
}
