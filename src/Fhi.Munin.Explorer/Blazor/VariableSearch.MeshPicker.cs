using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

// The MeSH condition's term picker in avansert søk, behind MuninExplorer:Features:MeshSearch (Fhi.Metadata-ipok2.16).
public partial class VariableSearch
{
    private const int MeshHitLimit = 20;

    // Lives inside avansert søk, so its own switch alone shows nothing.
    private bool MeshSearchOffered =>
        AdvancedSearchOffered && ServiceProvider.GetService<MeshSearchSwitch>()?.On == true;

    // Every term a search or a lookup has named, so a chip and a picked box read the term and not its id.
    private readonly Dictionary<string, MeshTerm> _meshTerms = new(StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<string> MeshIds(string value) =>
        ConditionField.Codes(value).Select(id => id.ToUpperInvariant()).Distinct(StringComparer.Ordinal);

    /// <summary>The term's name in the reader's language, and that language where it is not the reader's.</summary>
    private (string Text, string? Language) MeshTermName(string id)
    {
        if (!_meshTerms.TryGetValue(id, out var term))
        {
            return (id, null);
        }

        if (Reader == ReaderLanguage.English && term.EnglishName.Length > 0)
        {
            return (term.EnglishName, null);
        }

        return term.HasNorwegianName ? (term.Name, null) : (term.Name, Foreign(ReaderLanguage.English));
    }

    /// <summary>Drop the mesh conditions past the API's cap on distinct ids per search, which would refuse the whole search.</summary>
    private static List<SearchCondition> WithinMeshBudget(IEnumerable<SearchCondition> conditions, IReadOnlyList<ConditionField> fields)
    {
        List<SearchCondition> kept = [];
        foreach (var condition in conditions)
        {
            var mesh = FieldOf(fields, condition.Field)?.IsMesh == true;
            if (!mesh || FitsMeshBudget(kept, condition.Value))
            {
                kept.Add(condition);
            }
        }

        return kept;
    }

    private static bool FitsMeshBudget(IEnumerable<SearchCondition> kept, string value) =>
        kept.Where(c => string.Equals(c.Field, ConditionField.MeshField, StringComparison.OrdinalIgnoreCase))
            .SelectMany(c => MeshIds(c.Value))
            .Concat(MeshIds(value))
            .Distinct(StringComparer.Ordinal)
            .Count() <= SearchCondition.MaxCodes;

    /// <summary>Look up the terms of mesh conditions a link or the filter carries, so their chips read as names.</summary>
    private async Task NameMeshTermsAsync(IEnumerable<SearchCondition> conditions)
    {
        if (!MeshSearchOffered)
        {
            return;
        }

        var unnamed = conditions
            .Where(c => string.Equals(c.Field, ConditionField.MeshField, StringComparison.OrdinalIgnoreCase))
            .SelectMany(c => MeshIds(c.Value))
            .Where(id => ConditionField.IsDescriptorId(id) && !_meshTerms.ContainsKey(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (unnamed.Count == 0)
        {
            return;
        }

        try
        {
            var found = await Task.WhenAll(unnamed.Select(id => Client.SearchMeshTermsAsync(id, 1)));
            foreach (var term in found.SelectMany(terms => terms))
            {
                _meshTerms.TryAdd(term.DescriptorId, term);
            }
        }
        catch (Exception ex)
        {
            // Warning: a chip still reads, by the term's id.
            Log?.LogWarning(ex, "could not name the MeSH terms of a search");
        }
    }

    /// <summary>The picked terms the last search did not find, then its hits in place, so a tick never moves a box.</summary>
    private IEnumerable<string> MeshChoices(ConditionDraft draft)
    {
        var hits = draft.MeshHits.Select(hit => hit.DescriptorId).ToList();
        return draft.Terms.Where(id => !hits.Contains(id, StringComparer.OrdinalIgnoreCase)).Concat(hits);
    }

    private async Task SearchMeshAsync(ConditionDraft draft)
    {
        var text = string.Concat(draft.MeshQuery.Select(c => char.IsControl(c) ? ' ' : c)).Trim();
        var search = ++draft.MeshSearches;
        draft.Error = null;

        if (text.Length < 2)
        {
            (draft.MeshHits, draft.MeshStatus) = ([], T.MeshSearchTooShort);
            return;
        }

        IReadOnlyList<MeshTerm> hits;
        string status;
        try
        {
            hits = await Client.SearchMeshTermsAsync(text, MeshHitLimit);
            status = T.MeshSearchHits(hits.Count);
        }
        catch (Exception ex)
        {
            Log?.LogWarning(ex, "could not search the MeSH terms");
            (hits, status) = ([], T.MeshSearchFailed);
        }

        // A later search, or a change of field, has the row now.
        if (search != draft.MeshSearches)
        {
            return;
        }

        foreach (var hit in hits)
        {
            _meshTerms[hit.DescriptorId] = hit;
        }

        (draft.MeshHits, draft.MeshStatus) = (hits, status);
    }

    // Set from the box's own state, as SetCode is; past the cap the tick is refused and said.
    private void SetMeshTerm(ConditionDraft draft, string id, bool ticked)
    {
        draft.Error = null;
        if (!ticked)
        {
            draft.Terms.RemoveAll(term => string.Equals(term, id, StringComparison.OrdinalIgnoreCase));
            return;
        }

        if (draft.Terms.Contains(id, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        if (draft.Terms.Count >= SearchCondition.MaxCodes)
        {
            draft.MeshStatus = T.MeshTermLimit(SearchCondition.MaxCodes);
            return;
        }

        draft.Terms.Add(id);
    }
}
