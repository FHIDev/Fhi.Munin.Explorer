using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.State;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>The autofit result list behind MuninExplorer:Features:AutofitColumns (Fhi.Metadata-8mscz.3).</summary>
public class AutofitColumnsTest : ExplorerTestContext
{
    private static readonly VariableSummary Row = new()
    {
        Id = Guid.NewGuid(),
        RowKey = "row",
        Code = "V_ABR.ALDER",
        PreferredTerm = "Alder",
        KildeName = "Abortregisteret",
        DatasamlingId = Guid.NewGuid(),
        DatasamlingName = "Utlevering",
    };

    private sealed class OneRowClient : EmptyMuninExplorerClient
    {
        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new Page<VariableSummary> { Items = [Row], TotalCount = 1, PageNumber = 1 });
    }

    private IRenderedComponent<VariableSearch> RenderSearch(bool? on, bool signedIn = false)
    {
        Services.AddSingleton<IMuninExplorerClient>(new OneRowClient());
        Services.AddScoped<VariableListState>();
        if (on is { } value)
        {
            Services.AddSingleton(new AutofitColumnsSwitch(value));
        }

        var cut = Render<VariableSearch>(p => p.Add(c => c.IsAuthenticated, signedIn));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".munin-explorer-dataitem-main")));
        return cut;
    }

    // Criterion 3: a host that has not turned it on gets the markup it had.
    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public void Render_WhenTheFlagIsOff_ThenTheListIsDrawnAsBefore(bool? on)
    {
        var cut = RenderSearch(on);

        cut.Find("button.munin-explorer-dataitem-main__name").Click();

        Assert.Empty(cut.FindAll(".munin-explorer-data-list__scroll, .munin-explorer-data-list__panel"));
        var table = cut.Find(".munin-explorer-data-list__result");
        Assert.Equal("munin-explorer-data-list__result", table.ClassName);
        Assert.False(table.HasAttribute("style"));
        Assert.Equal("munin-explorer-results", table.ParentElement!.ClassName);
        Assert.False(cut.Find(".munin-explorer-detail").ParentElement!.HasAttribute("class"));
    }

    [Fact]
    public void Render_WhenTheFlagIsOn_ThenTheListSitsInANamedPanelTheKeyboardCanScroll()
    {
        var cut = RenderSearch(true);

        var table = cut.Find("[role=table].munin-explorer-data-list__result--autofit");
        var panel = table.ParentElement!;
        Assert.Equal("munin-explorer-data-list__scroll", panel.ClassName);
        Assert.Equal("region", panel.GetAttribute("role"));
        Assert.Equal("0", panel.GetAttribute("tabindex"));
        Assert.Equal(table.GetAttribute("aria-label"), panel.GetAttribute("aria-label"));
        Assert.False(string.IsNullOrWhiteSpace(panel.GetAttribute("aria-label")));
    }

    private sealed class UnansweredClient(bool fails) : EmptyMuninExplorerClient
    {
        private readonly TaskCompletionSource<Page<VariableSummary>> _never = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override Task<Page<VariableSummary>> SearchVariablesAsync(
            string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
            SortField sort = SortField.Default, SortDirection direction = SortDirection.Ascending,
            CancellationToken cancellationToken = default) =>
            fails ? Task.FromException<Page<VariableSummary>>(new HttpRequestException("nede")) : _never.Task;
    }

    // Dropping the panel while it has no name would build the table inside it anew, and a focused header button with it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Render_WhenThereIsNoResult_ThenTheTableStillSitsInThePanel(bool fails)
    {
        Services.AddSingleton<IMuninExplorerClient>(new UnansweredClient(fails));
        Services.AddSingleton(new AutofitColumnsSwitch(true));

        var cut = Render<VariableSearch>();

        if (fails)
        {
            cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("[role=alert]"), a => a.TextContent.Trim().Length > 0));
        }

        Assert.Equal("munin-explorer-data-list__scroll", cut.Find("[role=table]").ParentElement!.ClassName);
    }

    // The grid has one track per header cell; a count that disagrees wraps the last cell onto a row of its own.
    [Fact]
    public void Render_WhenAColumnIsHidden_ThenTheColumnCountFollowsTheHeader()
    {
        var cut = RenderSearch(true);
        AssertCountMatchesHeader(cut);
        var before = cut.FindAll(".munin-explorer-dataitem-header > .sortable-header").Count;

        cut.FindAll("button").First(b => b.TextContent.Contains("Kolonner")).Click();
        cut.FindAll(".munin-explorer-list-menu__check input").First(box => box.HasAttribute("checked")).Change(false);

        cut.WaitForAssertion(() =>
            Assert.Equal(before - 1, cut.FindAll(".munin-explorer-dataitem-header > .sortable-header").Count));
        AssertCountMatchesHeader(cut);
    }

    // Only a signed-in reader is offered the save column, and a count without it puts «Valg» on a line of its own.
    [Fact]
    public void Render_WhenTheSaveColumnIsDrawn_ThenTheColumnCountIncludesIt()
    {
        var cut = RenderSearch(true, signedIn: true);

        Assert.NotEmpty(cut.FindAll(".munin-explorer-dataitem-header > .munin-explorer-dataitem-header__save"));
        AssertCountMatchesHeader(cut);
    }

    private static void AssertCountMatchesHeader(IRenderedComponent<VariableSearch> cut) =>
        Assert.Equal(
            $"--explorer-list-columns: {cut.FindAll(".munin-explorer-dataitem-header > .sortable-header").Count}",
            cut.Find(".munin-explorer-data-list__result").GetAttribute("style"));

    [Fact]
    public void Click_WhenTheFlagIsOn_ThenTheOpenedPanelsCellSpansTheGrid()
    {
        var cut = RenderSearch(true);

        cut.Find("button.munin-explorer-dataitem-main__name").Click();

        var cell = cut.Find(".munin-explorer-detail").ParentElement!;
        Assert.Equal("munin-explorer-data-list__panel", cell.ClassName);
        Assert.Equal("cell", cell.GetAttribute("role"));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    [InlineData("yes", false)]
    public void AddMuninExplorer_WhenTheKeyIsSet_ThenBothOverloadsFollowIt(string? value, bool on)
    {
        var settings = new Dictionary<string, string?> { ["MuninExplorer:ApiBaseUrl"] = "https://explorer.munin.skytest.fhi.no" };
        if (value is not null)
        {
            settings["MuninExplorer:Features:AutofitColumns"] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var fromSection = new ServiceCollection().AddMuninExplorer(configuration).BuildServiceProvider();
        var fromDelegate = new ServiceCollection().AddSingleton<IConfiguration>(configuration)
            .AddMuninExplorer(o => o.ApiBaseUrl = "https://explorer.munin.skytest.fhi.no").BuildServiceProvider();

        Assert.Equal(on, fromSection.GetRequiredService<AutofitColumnsSwitch>().On);
        Assert.Equal(on, fromDelegate.GetRequiredService<AutofitColumnsSwitch>().On);
    }

    [Fact]
    public void AddMuninExplorer_WhenTheDelegateSetsAutofitColumns_ThenItWinsOverTheKey()
    {
        var provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["MuninExplorer:Features:AutofitColumns"] = "true" }).Build())
            .AddMuninExplorer(o =>
            {
                o.ApiBaseUrl = "https://explorer.munin.skytest.fhi.no";
                o.Features.AutofitColumns = false;
            }).BuildServiceProvider();

        Assert.False(provider.GetRequiredService<AutofitColumnsSwitch>().On);
    }
}
