using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

// The MeSH condition's term picker in avansert søk, behind MuninExplorer:Features:MeshSearch (Fhi.Metadata-ipok2.16).
public partial class VariableSearch
{
    private const int MeshHitLimit = 20;

    // The longest search text Munin's route takes; a longer one would be a 400.
    private const int MeshQueryMaxLength = 200;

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
    private static List<SearchCondition> WithinMeshBudget(IEnumerable<SearchCondition> conditions)
    {
        List<SearchCondition> kept = [];
        foreach (var condition in conditions)
        {
            if (!IsMeshCondition(condition) || FitsMeshBudget(kept, condition.Value))
            {
                kept.Add(condition);
            }
        }

        return kept;
    }

    // By the token, not the listed field: a failed fields call lists none, and the budget must hold even then.
    private static bool IsMeshCondition(SearchCondition condition) =>
        string.Equals(condition.Field, ConditionField.MeshField, StringComparison.OrdinalIgnoreCase);

    private static bool FitsMeshBudget(IEnumerable<SearchCondition> kept, string value) =>
        kept.Where(IsMeshCondition)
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
            .Where(IsMeshCondition)
            .SelectMany(c => MeshIds(c.Value))
            .Where(id => ConditionField.IsDescriptorId(id) && !_meshTerms.ContainsKey(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (unnamed.Count == 0)
        {
            return;
        }

        // One at a time, on the rate-limited route; a failure leaves that chip and the rest reading their ids.
        foreach (var id in unnamed)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                foreach (var term in await Client.SearchMeshTermsAsync(id, 1))
                {
                    _meshTerms.TryAdd(term.DescriptorId, term);
                }
            }
            catch (Exception ex)
            {
                // Warning: a chip still reads, by the term's id.
                Log?.LogWarning(ex, "could not name MeSH term {DescriptorId}", id);
                return;
            }
        }
    }

    /// <summary>List the picked terms the search did not find, then its hits, and keep that list until the next search,
    /// so neither a tick nor an untick moves or removes a box.</summary>
    private static void ListMeshChoices(ConditionDraft draft, IReadOnlyList<MeshTerm> hits)
    {
        var found = hits.Select(hit => hit.DescriptorId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var kept = draft.Terms.Where(id => !found.Contains(id, StringComparer.OrdinalIgnoreCase)).ToList();
        draft.MeshListed.Clear();
        draft.MeshListed.AddRange(kept.Concat(found));
    }

    private async Task SearchMeshAsync(ConditionDraft draft)
    {
        var text = string.Concat(draft.MeshQuery.Select(c => char.IsControl(c) ? ' ' : c)).Trim();
        text = text[..Math.Min(text.Length, MeshQueryMaxLength)];

        // A repeated Enter on the same text while it is out sends nothing more.
        if (draft.MeshInFlight == text)
        {
            return;
        }

        var search = ++draft.MeshSearches;
        draft.Error = null;

        // Emptied and drawn first, so a result that reads as the last one still reaches a screen reader.
        draft.MeshStatus = T.MeshSearching;
        draft.MeshInFlight = text;
        await Task.Yield();
        if (search != draft.MeshSearches)
        {
            return;
        }

        if (text.Length < 2)
        {
            draft.MeshInFlight = null;
            ListMeshChoices(draft, []);
            draft.MeshStatus = T.MeshSearchTooShort;
            return;
        }

        IReadOnlyList<MeshTerm> hits;
        string status;
        try
        {
            // One past what is shown, to tell a cut list from a whole one.
            var answer = await Client.SearchMeshTermsAsync(text, MeshHitLimit + 1);
            var distinct = answer.DistinctBy(hit => hit.DescriptorId, StringComparer.OrdinalIgnoreCase).ToList();
            hits = [.. distinct.Take(MeshHitLimit)];
            status = distinct.Count > MeshHitLimit ? T.MeshSearchCut(MeshHitLimit) : T.MeshSearchHits(hits.Count);
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused a MeSH term search");
            (hits, status) = ([], T.RateLimitError);
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not search the MeSH terms");
            (hits, status) = ([], T.MeshSearchFailed);
        }

        // A later search, or a change of field, has the row now.
        if (search != draft.MeshSearches)
        {
            return;
        }

        draft.MeshInFlight = null;

        foreach (var hit in hits)
        {
            _meshTerms[hit.DescriptorId] = hit;
        }

        ListMeshChoices(draft, hits);
        draft.MeshStatus = status;
    }

    // Set from the box's own state, as SetCode is; past the cap the tick is refused, and the status line says the cap.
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

        if (draft.Terms.Count < SearchCondition.MaxCodes)
        {
            draft.Terms.Add(id);
        }
    }
}
