using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace Fhi.Munin.Explorer.Blazor;

/// <summary>
/// Items keyed by (variable, datasamling): writing a list's items into another, and resolving an item
/// saved before lists named a datasamling ("datasamling ikke valgt") into the datasamlinger the reader picks.
/// </summary>
public sealed partial class VariableListView
{
    // The datasamlinger ticked in the open row's picker; emptied whenever another row opens.
    private readonly HashSet<Guid> _picked = [];
    private bool _resolving;
    private string? _pickFailure;

    /// <summary>An item whose variable is in several datasamlinger and that names none of them.</summary>
    private static bool IsUnresolved(VariableListItem item) =>
        item.DatasamlingId is null && item.CandidateDatasamlinger.Count > 0;

    private string PickerLegendId(VariableListItem item) => $"munin-explorer-list-pick-{_instance}-{ItemSuffix(item)}";

    private string PickerHintId(VariableListItem item) => $"{PickerLegendId(item)}-hint";

    private void ForgetPicker()
    {
        _picked.Clear();
        _pickFailure = null;
    }

    /// <summary>
    /// Writes <paramref name="items"/> into <paramref name="list"/> as they are: a datasamling chosen stays chosen, and
    /// one not chosen goes as an item naming none, which the API keeps unresolved (Fhi.Metadata-d07al.2).
    /// </summary>
    private async Task<bool> AddEveryItemAsync(Guid list, IEnumerable<VariableListItem> items)
    {
        List<VariableDatasamlingKey> keys = [.. items.Select(VariableDatasamlingKey.Of).Distinct()];

        foreach (var chunk in keys.Chunk(IMuninExplorerClient.MaxVariablesPerBatch))
        {
            if (!await State!.AddItemsAsync(list, chunk))
            {
                return false;
            }
        }

        return true;
    }

    // Real checkboxes in a fieldset, with Stiler's own names: one per datasamling the variable is in.
    private RenderFragment DatasamlingPicker(VariableListItem item) => builder =>
    {
        if (!IsUnresolved(item))
        {
            return;
        }

        builder.OpenElement(0, "fieldset");
        builder.AddAttribute(1, "class", "form-fieldset margin-bottom");
        builder.AddAttribute(2, "aria-describedby", PickerHintId(item));

        builder.OpenElement(3, "legend");
        builder.AddAttribute(4, "class", "form-element__label");
        builder.AddAttribute(5, "id", PickerLegendId(item));
        builder.AddContent(6, T.ChooseDatasamlingLegend);
        builder.CloseElement();

        builder.OpenElement(7, "p");
        builder.AddAttribute(8, "class", "caption");
        builder.AddAttribute(9, "id", PickerHintId(item));
        builder.AddContent(10, T.ChooseDatasamlingHint);
        builder.CloseElement();

        foreach (var candidate in item.CandidateDatasamlinger)
        {
            var id = candidate.Id;

            builder.OpenElement(11, "div");
            builder.SetKey(id);
            builder.OpenElement(12, "label");
            builder.AddAttribute(13, "class", "form-control");

            builder.OpenElement(14, "input");
            builder.AddAttribute(15, "type", "checkbox");
            builder.AddAttribute(16, "checked", _picked.Contains(id));
            builder.AddAttribute(17, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(this, e =>
            {
                if (e.Value is true)
                {
                    _picked.Add(id);
                }
                else
                {
                    _picked.Remove(id);
                }
            }));
            builder.SetUpdatesAttributeName("checked");
            builder.CloseElement();

            builder.OpenElement(18, "span");
            builder.AddAttribute(19, "class", "form-control__label");
            builder.AddAttribute(20, "lang", CatalogueLang(candidate.Name));
            builder.AddContent(21, string.IsNullOrWhiteSpace(candidate.Name) ? T.NotSpecified : candidate.Name);
            builder.CloseElement();

            builder.CloseElement();
            builder.CloseElement();
        }

        // aria-disabled rather than disabled, so the pressed button keeps focus: while a choice is saving, and while the
        // row's codes are, since the copy reads what the API holds and would miss them.
        builder.OpenElement(22, "button");
        builder.AddAttribute(23, "class", "hd-button-square button-square--ghost-blue margin-top");
        builder.AddAttribute(24, "type", "button");
        builder.AddAttribute(25, "aria-disabled", _resolving || CodesOnTheWay(item) ? "true" : null);
        builder.AddAttribute(26, "onclick", EventCallback.Factory.Create(this, () => ResolveDatasamlingAsync(item)));
        builder.AddContent(27, T.ChooseDatasamlingSave);
        builder.CloseElement();

        // Always present and empty until needed: an alert inserted and filled at once is announced unreliably.
        builder.OpenElement(28, "p");
        builder.AddAttribute(29, "class", _pickFailure is null ? "caption" : "infobox infobox--bg-yellow");
        builder.AddAttribute(30, "role", "alert");
        builder.AddAttribute(31, "aria-atomic", "true");
        builder.AddContent(32, _pickFailure);
        builder.CloseElement();

        builder.CloseElement();
    };

    /// <summary>
    /// Replaces an item whose datasamling is not chosen with one item per datasamling ticked, its
    /// "Ønskede data", chosen codes and notes copied to each, and only then removes it.
    /// </summary>
    /// <remarks>
    /// In that order so a failure part-way leaves the reader's words on the item they started from:
    /// the new items may stand without them, but the old one is not removed until every copy landed.
    /// </remarks>
    private async Task ResolveDatasamlingAsync(VariableListItem item)
    {
        if (State is null || _shownList is not { } list || _resolving || CodesOnTheWay(item) || !IsUnresolved(item))
        {
            return;
        }

        List<Guid> chosen = [.. item.CandidateDatasamlinger.Select(c => c.Id).Where(_picked.Contains)];

        if (chosen.Count == 0)
        {
            _pickFailure = T.ChooseDatasamlingNone;
            return;
        }

        _pickFailure = null;
        _resolving = true;
        var row = VariableDatasamlingKey.Of(item);
        var storedBefore = _codesStored;

        try
        {
            if (!await State.AddItemsAsync(list, [.. chosen.Select(d => new VariableDatasamlingKey(item.VariableId, d))]))
            {
                _pickFailure = T.ChooseDatasamlingError;
                return;
            }

            if (await CopyAnnotationsAsync(list, item, chosen) is { } failure)
            {
                _pickFailure = failure;
                return;
            }

            // Codes saved from the row's open picker meanwhile are not in the copy, and would go with the old item.
            if (State.CodeSaves.Out(list, row) is not null || _codesStored != storedBefore
                || !await State.RemoveItemsAsync(list, [new VariableDatasamlingKey(item.VariableId, null)]))
            {
                _pickFailure = T.ChooseDatasamlingError;
                return;
            }

            ForgetNotesFor(list, row);
            ForgetPicker();
        }
        catch (MuninExplorerListQuotaException ex)
        {
            Log?.LogWarning(ex, "Munin's list quota refused choosing a datasamling for variable {VariableId} in list {ListId}", item.VariableId, list);
            _pickFailure = T.ListQuota(ex);
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused choosing a datasamling for variable {VariableId} in list {ListId}", item.VariableId, list);
            _pickFailure = T.RateLimitError;
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            Log?.LogWarning(ex, "the API refused choosing a datasamling for variable {VariableId} in list {ListId} as unauthorised", item.VariableId, list);
            _pickFailure = T.SignInRequiredError;
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not choose a datasamling for variable {VariableId} in list {ListId}", item.VariableId, list);
            _pickFailure = T.ChooseDatasamlingError;
        }
        finally
        {
            _resolving = false;
        }
    }

    // The new items' ids are read back, since an add answers with none, and the old item's words with them: the
    // page on screen may predate an edit saved since. Narrowed to the variable's kilde to keep the read short.
    // Answers with what to tell the reader when something was not copied, and null when all of it was.
    private async Task<string?> CopyAnnotationsAsync(Guid list, VariableListItem item, IReadOnlyCollection<Guid> chosen)
    {
        var read = new List<VariableListItem>();
        var page = 1;
        IReadOnlyCollection<Guid>? kilder = item.KildeId is { } kilde ? [kilde] : null;

        while (true)
        {
            var slice = await Client.GetMyListVariablesAsync(list, page, 1000, kilder);

            if (slice is null)
            {
                return T.ChooseDatasamlingError;
            }

            read.AddRange(slice.Items.Where(i => i.VariableId == item.VariableId));

            if (slice.Items.Count == 0 || page * 1000 >= slice.TotalCount)
            {
                break;
            }

            page++;
        }

        var source = read.FirstOrDefault(i => i.DatasamlingId is null) ?? item;
        var desired = string.IsNullOrWhiteSpace(source.DesiredDataFreeText) ? null : source.DesiredDataFreeText;
        var notes = string.IsNullOrWhiteSpace(source.Notes) ? null : source.Notes;

        var codes = source.DesiredDataCodes;

        if (desired is null && notes is null && codes.Count == 0)
        {
            return null;
        }

        List<VariableListItem> targets = [.. read
            .Where(i => i.DatasamlingId is { } d && chosen.Contains(d) && i.ItemId is not null)];

        if (targets.Count != chosen.Count)
        {
            return T.ChooseDatasamlingError;
        }

        foreach (var target in targets)
        {
            var id = target.ItemId!.Value;

            if (codes.Count > 0)
            {
                // The write replaces both, and the datasamling may have been in the list already with choices of its own.
                List<DesiredCodeView> all = [.. target.DesiredDataCodes.Concat(codes).DistinctBy(code => code.ToChoice())];
                var result = await Client.SetMyListItemDesiredCodesAsync(
                    list, id, desired ?? target.DesiredDataFreeText, [.. all.Select(code => code.ToChoice())]);
                if (result.Outcome != DesiredDataOutcome.Saved)
                {
                    return CodesNotCopied(result, all);
                }
            }
            else if (desired is not null
                && (await Client.SetMyListItemDesiredDataAsync(list, id, desired)).Outcome != DesiredDataOutcome.Saved)
            {
                return T.ChooseDatasamlingError;
            }

            if (notes is not null
                && (await Client.SetMyListItemNotesAsync(list, id, notes)).Outcome != DesiredDataOutcome.Saved)
            {
                return T.ChooseDatasamlingError;
            }
        }

        return null;
    }

    // The code picker's own words where trying again does not help: the reader must take a code out of the row first.
    private string CodesNotCopied(DesiredDataResult result, IReadOnlyList<DesiredCodeView> sent) => result switch
    {
        { Outcome: DesiredDataOutcome.Refused, InvalidIndex: { } index } when index >= 0 && index < sent.Count =>
            T.PickerInvalid(DesiredCodePicker.Describe(T, sent[index].ToChoice(), sent[index].Name, sent[index].ToName)),
        { Outcome: DesiredDataOutcome.Refused, MaxSelections: { } max } => T.PickerTooMany(max),
        { Outcome: DesiredDataOutcome.ListUnavailable } => T.PickerListUnavailable,
        _ => T.ChooseDatasamlingError,
    };
}
