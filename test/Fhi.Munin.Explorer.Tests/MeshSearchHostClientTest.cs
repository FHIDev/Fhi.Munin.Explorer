using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// The default of GetConditionFieldsAsync(optInFields): every other fake overrides it, so only a client that does not
// can show a host's own client still offers its fields with MeshSearch on (Fhi.Metadata-ipok2.16).
public class MeshSearchHostClientTest : ExplorerTestContext
{
    [Fact]
    public async Task GetConditionFieldsAsync_WhenAHostsClientPredatesTheOptInMember_ThenTheDefaultServesItsOwnFields()
    {
        IMuninExplorerClient client = new FieldsOnlyHostClient();

        var fields = await client.GetConditionFieldsAsync([ConditionField.MeshField]);

        Assert.Equal([FieldsOnlyHostClient.Navn], fields);
        Assert.Empty(await client.SearchMeshTermsAsync("diabetes"));
    }

    [Fact]
    public void Open_WhenMeshSearchIsOnWithAHostsOldClient_ThenItsFieldsAreOfferedAndMeshIsNot()
    {
        Services.AddSingleton<IMuninExplorerClient>(new FieldsOnlyHostClient());
        Services.AddSingleton(new AdvancedSearchSwitch(true));
        Services.AddSingleton(new MeshSearchSwitch(true));
        var cut = Render<VariableSearch>();
        cut.WaitForAssertion(() => Assert.NotNull(cut.FindAll("button[aria-expanded]").FirstOrDefault(b => b.TextContent.StartsWith("Avansert søk", StringComparison.Ordinal))));

        cut.Act(() => cut.FindAll("button[aria-expanded]").First(b => b.TextContent.StartsWith("Avansert søk", StringComparison.Ordinal)).Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("select option")));
        var options = cut.FindAll("fieldset fieldset").First(f => f.QuerySelector("legend")?.TextContent.StartsWith("Betingelse", StringComparison.Ordinal) == true)
            .QuerySelectorAll("select")[0].QuerySelectorAll("option").Select(o => o.GetAttribute("value")).ToList();
        Assert.Equal(["navn"], options);
    }
}

// A host's own client written before MeSH: it serves the default fields through the old member and nothing else
// new, so the opt-in overload runs the interface's own default. Copied from UnupgradedHostClient, which serves none.
internal sealed class FieldsOnlyHostClient(params KildeSummary[] kilder) : IMuninExplorerClient
{
    public static readonly ConditionField Navn = new() { Field = "navn", Type = ConditionField.TextType, Operators = ["inneholder"] };

    public Task<IReadOnlyList<ConditionField>> GetConditionFieldsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ConditionField>>([Navn]);

    public Task<Page<VariableSummary>> SearchVariablesAsync(
        string? search, VariableFilter? filter = null, int page = 1, int pageSize = 25,
        SortField sort = SortField.Default,
        SortDirection direction = SortDirection.Ascending,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new Page<VariableSummary>());

    public Task<FilterOptions> GetFiltersAsync(
        string? search = null,
        VariableFilter? filter = null,
        string? language = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new FilterOptions());

    public Task<IReadOnlyList<KildeSummary>> GetKilderAsync(
        string? search = null, string? kildeType = null, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<KildeSummary>>(kilder);

    public Task<KildeDetail?> GetKildeAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<KildeDetail?>(null);

    public Task<KildeHierarchy?> GetKildeHierarchyAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<KildeHierarchy?>(null);

    public Task<DatasamlingDetail?> GetDatasamlingAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<DatasamlingDetail?>(null);

    public Task<VariableDetail?> GetVariableAsync(
        Guid id, bool includeHistorical = false, CancellationToken cancellationToken = default) =>
        Task.FromResult<VariableDetail?>(null);

    public Task<IReadOnlyList<VariableVersion>> GetVariableTimelineAsync(
        Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VariableVersion>>([]);

    public Task<KodeverkCodes?> GetKodeverkCodesAsync(
        Guid variableId, string kodeverkType, string kodeverkReference,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<KodeverkCodes?>(null);

    public Task<IReadOnlyList<VariableList>> GetMyListsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<VariableList>>([]);

    public Task<VariableList> CreateMyListAsync(string name, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException($"{nameof(FieldsOnlyHostClient)} has no list to create.");

    public Task<bool> RenameMyListAsync(Guid id, string name, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task<bool> DeleteMyListAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task<Page<VariableListItem>?> GetMyListVariablesAsync(
        Guid id, int page = 1, int pageSize = 100, IReadOnlyCollection<Guid>? kildeIds = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Page<VariableListItem>?>(null);

    public Task<bool> AddVariablesToMyListAsync(
        Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task<bool> RemoveVariablesFromMyListAsync(
        Guid id, IReadOnlyCollection<Guid> variableIds, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}
