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
    // The variable whose row is being replaced by one per datasamling, and the list it is in; null when none is.
    private (Guid List, Guid Variable)? _resolving;
    private string? _pickFailure;

    /// <summary>An item whose variable is in several datasamlinger and that names none of them.</summary>
    private static bool IsUnresolved(VariableListItem item) =>
        item.DatasamlingId is null && item.CandidateDatasamlinger.Count > 0;

    private string PickerLegendId(VariableListItem item) => $"munin-explorer-list-pick-{_instance}-{ItemSuffix(item)}";

    private string PickerHintId(VariableListItem item) => $"{PickerLegendId(item)}-hint";

    // The datasamling chosen can be in the list already, so any of the variable's rows counts.
    private bool VariableCodesOnTheWay(VariableListItem item) =>
        _shownList is { } list && State?.CodeSaves.AnyOut(list, item.VariableId) == true;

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

        // aria-disabled rather than disabled, so the pressed button keeps focus: while a choice is saving, and while
        // codes are on one of the variable's rows, since the copy reads and replaces what the API holds.
        builder.OpenElement(22, "button");
        builder.AddAttribute(23, "class", "hd-button-square button-square--ghost-blue margin-top");
        builder.AddAttribute(24, "type", "button");
        builder.AddAttribute(25, "aria-disabled", _resolving is not null || VariableCodesOnTheWay(item) ? "true" : null);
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
        if (State is null || _shownList is not { } list || _resolving is not null || VariableCodesOnTheWay(item) || !IsUnresolved(item))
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
        _resolving = (list, item.VariableId);
        var row = VariableDatasamlingKey.Of(item);

        // The API refuses every code on a variable whose versions have ended, so there it is not the code that is wrong.
        var pickable = _openDetail is { } detail && CanPickCodes(item, detail) && !VersionStatusRule.IsHistorical(item.VersionStatus);
        var begun = State.CodeSaves.Begun(list, item.VariableId);

        // The answer is about this row, and the reader may have opened another meanwhile.
        bool StillOpen() => _openId == row && _shownList == list;

        void Say(string failure)
        {
            if (StillOpen())
            {
                _pickFailure = failure;
            }
        }

        // Codes saved on one of the variable's rows since the press: the copy has not read them.
        bool CodesSavedSince() => State.CodeSaves.Begun(list, item.VariableId) != begun;

        try
        {
            if (!await State.AddItemsAsync(list, [.. chosen.Select(d => new VariableDatasamlingKey(item.VariableId, d))]))
            {
                Say(T.ChooseDatasamlingError);
                return;
            }

            if (await CopyAnnotationsAsync(list, item, chosen, pickable, CodesSavedSince) is { } failure)
            {
                Say(failure);
                return;
            }

            if (CodesSavedSince())
            {
                Say(T.ChooseDatasamlingError);
                return;
            }

            if (_picker is { } open && open.List == list && open.Row.VariableId == item.VariableId)
            {
                // Its «Lagre» would store codes on the row being removed, or the old ones over the copied ones on another.
                _picker = null;
                StateHasChanged();
            }

            State.CodeSaves.BeginLeaving(list, row, new VariableDatasamlingKey(item.VariableId, chosen[0]));
            if (!await State.RemoveItemsAsync(list, [row]))
            {
                Say(T.ChooseDatasamlingError);
                return;
            }

            ForgetNotesFor(list, row);

            if (StillOpen() || _openId is null)
            {
                ForgetPicker();
            }
        }
        catch (MuninExplorerListQuotaException ex)
        {
            Log?.LogWarning(ex, "Munin's list quota refused choosing a datasamling for variable {VariableId} in list {ListId}", item.VariableId, list);
            Say(T.ListQuota(ex));
        }
        catch (MuninExplorerRateLimitedException ex)
        {
            Log?.LogWarning(ex, "the rate limiter refused choosing a datasamling for variable {VariableId} in list {ListId}", item.VariableId, list);
            Say(T.RateLimitError);
        }
        catch (MuninExplorerUnauthorizedException ex)
        {
            Log?.LogWarning(ex, "the API refused choosing a datasamling for variable {VariableId} in list {ListId} as unauthorised", item.VariableId, list);
            Say(T.SignInRequiredError);
        }
        catch (Exception ex)
        {
            Log?.LogError(ex, "could not choose a datasamling for variable {VariableId} in list {ListId}", item.VariableId, list);
            Say(T.ChooseDatasamlingError);
        }
        finally
        {
            State.CodeSaves.EndLeaving();
            _resolving = null;
        }
    }

    // The new items' ids are read back, since an add answers with none, and the old item's words with them: the
    // page on screen may predate an edit saved since. Narrowed to the variable's kilde to keep the read short.
    // Answers with what to tell the reader when something was not copied, and null when all of it was.
    private async Task<string?> CopyAnnotationsAsync(
        Guid list, VariableListItem item, IReadOnlyCollection<Guid> chosen, bool pickable, Func<bool> codesSavedSince)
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

        // Rows with something of their own first: only they can be refused for being too much together, and then no empty
        // row has got words the reader is about to shorten.
        List<VariableListItem> targets = [.. read
            .Where(i => i.DatasamlingId is { } d && chosen.Contains(d) && i.ItemId is not null)
            .OrderBy(i => string.IsNullOrWhiteSpace(i.DesiredDataFreeText) && string.IsNullOrWhiteSpace(i.Notes) && i.DesiredDataCodes.Count == 0)];

        if (targets.Count != chosen.Count)
        {
            return T.ChooseDatasamlingError;
        }

        foreach (var target in targets)
        {
            if (codesSavedSince())
            {
                return T.ChooseDatasamlingError;
            }

            // The datasamling may have been in the list already, with choices and words of its own, and a write replaces them.
            var id = target.ItemId!.Value;
            var text = Both(target.DesiredDataFreeText, desired, ", ");

            if (codes.Count > 0)
            {
                List<DesiredCodeView> all = [.. target.DesiredDataCodes.Concat(codes).DistinctBy(code => code.ToChoice())];
                var result = await Client.SetMyListItemDesiredCodesAsync(list, id, text, [.. all.Select(code => code.ToChoice())]);
                if (result.Outcome != DesiredDataOutcome.Saved)
                {
                    return CodesNotCopied(result, all, pickable ? codes : []);
                }
            }
            else if (desired is not null
                && await Client.SetMyListItemDesiredDataAsync(list, id, text) is { Outcome: not DesiredDataOutcome.Saved } refused)
            {
                return TextNotCopied(refused);
            }

            if (notes is not null
                && await Client.SetMyListItemNotesAsync(list, id, Both(target.Notes, notes, "\n")) is { Outcome: not DesiredDataOutcome.Saved } unsaved)
            {
                return TextNotCopied(unsaved);
            }
        }

        return null;
    }

    // A try after one that stopped half way finds its own words last there, and does not add them again. Words that
    // are only a part of the row's own say something else: «C34» is not «C341».
    private static string? Both(string? own, string? copied, string between) =>
        string.IsNullOrWhiteSpace(own) ? copied
        : copied is null || own == copied || own.EndsWith(between + copied, StringComparison.Ordinal) ? own
        : own + between + copied;

    private string TextNotCopied(DesiredDataResult result) => result switch
    {
        { Outcome: DesiredDataOutcome.Refused, MaxLength: { } max } => T.ChooseDatasamlingTooLong(max),
        { Outcome: DesiredDataOutcome.Refused } => T.ChooseDatasamlingNotCopied,
        _ => T.ChooseDatasamlingError,
    };

    // The code picker's own words say what to take out, so only about codes the reader can take out in this row's picker.
    private string CodesNotCopied(
        DesiredDataResult result, IReadOnlyList<DesiredCodeView> sent, IReadOnlyList<DesiredCodeView> inPicker) => result switch
        {
            { Outcome: DesiredDataOutcome.Refused, InvalidIndex: { } index }
                when index >= 0 && index < sent.Count && inPicker.Any(code => code.ToChoice() == sent[index].ToChoice()) =>
                T.PickerInvalid(DesiredCodePicker.Describe(T, sent[index].ToChoice(), sent[index].Name, sent[index].ToName)),
            { Outcome: DesiredDataOutcome.Refused, MaxSelections: { } max } when inPicker.Count > max => T.PickerTooMany(max),
            { Outcome: DesiredDataOutcome.ListUnavailable } => T.PickerListUnavailable,
            _ => TextNotCopied(result),
        };
}
