using Fhi.Munin.Explorer.Contracts;
using Fhi.Munin.Explorer.Display;
using Microsoft.AspNetCore.Components;
namespace Fhi.Munin.Explorer.Blazor;

/// <summary>The trail over the results: where in the hierarchy the selection stands, and the way back up.</summary>
/// <remarks>
/// Runa's <c>HierarchyBreadcrumb</c>, in this component's vocabulary. It exists because the filter
/// panel cannot answer the question it answers: a kilde chosen three disclosures down, a delkilde
/// under it and a variabelgruppe under that are three pressed buttons in three collapsed
/// <c>&lt;details&gt;</c>, and the only sign of them on screen is the facet counts on the summary
/// lines. The trail puts the same selection above the results as a path, and gives the one way
/// back up it that no single chip can offer: a press clears every level below the step.
/// </remarks>
public partial class VariableSearch
{
    /// <summary>The catalogue's word for a level: the facet it is drawn in, and its keys' prefix.</summary>
    /// <remarks>
    /// The one spelling of it. The chip row asks whether a chosen value already has a chip by
    /// looking its key up among the ones the facets drew, so a prefix written out twice would let
    /// the two answer differently — every hierarchy value drawing a second chip, and nothing
    /// failing to build. <see cref="KildeValue(KildeFacet)"/> states the same rule for the label
    /// beside it.
    /// </remarks>
    private static string FacetName(HierarchyLevel level) => level switch
    {
        HierarchyLevel.Kilde => "kilde",
        HierarchyLevel.Delkilde => "delkilde",
        HierarchyLevel.Datasamling => "datasamling",
        HierarchyLevel.Variabelgruppe => "variabelgruppe",
        _ => throw new ArgumentOutOfRangeException(nameof(level))
    };

    private static string FacetValueKey(HierarchyLevel level, Guid id) => $"{FacetName(level)}:{id}";

    /// <summary>Which facet in the panel holds a level's checkboxes.</summary>
    /// <remarks>
    /// Delkilde and datasamling have no facet of their own: both hang inside the kilde tree, so a
    /// chip for one belongs in the kilde facet's place in the row rather than in a facet of its
    /// own that the reader would look for and not find.
    /// </remarks>
    private static string FacetGroupOf(HierarchyLevel level) =>
        FacetName(level == HierarchyLevel.Variabelgruppe ? level : HierarchyLevel.Kilde);

    /// <summary>
    /// One level of the hierarchy: what is chosen in it, how a value of it reads, and what taking
    /// values off it leaves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The one table, read by the trail here and by the chip row in the panel. The trail may
    /// safely remove nothing only because every step it draws has a chip, and a level added to one
    /// reading and not the other is a chosen value with no control at all — the defect
    /// Fhi.Metadata-oj286 fixed. One list is what makes that structural rather than remembered in
    /// two files.
    /// </para>
    /// <para>
    /// <c>Chosen</c> is a function and <c>Apply</c> closes over <c>_filter</c>, so both read the
    /// filter in force when a chip is pressed rather than the one it was built from — the same
    /// arrangement every facet toggle uses.
    /// </para>
    /// </remarks>
    private sealed record HierarchyReading(
        HierarchyLevel Level,
        Func<IReadOnlyList<Guid>> Chosen,
        Func<Guid, (string Text, bool Norwegian)?> Name,
        string Fallback,
        Func<IReadOnlyList<Guid>, VariableFilter> Apply);

    /// <summary>The four levels, outermost first, as the panel shows them: a held press included (Fhi.Metadata-7v7ki).</summary>
    private IReadOnlyList<HierarchyReading> HierarchyLevels => HierarchyLevelsOf(() => Pending);

    /// <summary>The four levels of the filter <paramref name="filter"/> gives, read when a delegate runs, not when drawn.</summary>
    /// <remarks>Read late because a chip's removal awaits focus first, and a press can land meanwhile.</remarks>
    private IReadOnlyList<HierarchyReading> HierarchyLevelsOf(Func<VariableFilter> filter) =>
    [
        new(HierarchyLevel.Kilde, () => filter().KildeIds, KildeName, T.FieldSource,
            ids => filter() with { KildeIds = ids }),
        new(HierarchyLevel.Delkilde, () => filter().DelkildeIds, DelkildeName, T.FieldDelkilde,
            ids => filter() with { DelkildeIds = ids }),
        new(HierarchyLevel.Datasamling, () => filter().DatasamlingIds, DatasamlingName, T.FieldDataCollection,
            ids => filter() with { DatasamlingIds = ids }),
        new(HierarchyLevel.Variabelgruppe, () => ChosenVariabelgruppeIds(filter()), VariabelgruppeName,
            T.FieldVariableGroup, ids => KeepVariabelgrupper(filter(), ids))
    ];

    /// <summary>Every chosen group once, whether ticked everywhere or under one placement: a chip
    /// and a trail step name a group, not where it was pressed. (Fhi.Metadata-59dh0)</summary>
    private IReadOnlyList<Guid> ChosenVariabelgruppeIds(VariableFilter filter) =>
    [
        .. filter.VariabelgruppeIds
            .Concat(filter.VariabelgruppeScopes.Select(scope => scope.VariabelgruppeId))
            .Distinct()
    ];

    /// <summary>The variabelgruppe selection cut down to <paramref name="ids"/>: a group left out goes
    /// from both lists, and one new to them is chosen everywhere, as the flat facet chooses it.</summary>
    private static VariableFilter KeepVariabelgrupper(VariableFilter filter, IReadOnlyList<Guid> ids) => filter with
    {
        VariabelgruppeIds =
        [
            .. ids.Where(id => filter.VariabelgruppeIds.Contains(id)
                               || filter.VariabelgruppeScopes.All(scope => scope.VariabelgruppeId != id))
        ],
        VariabelgruppeScopes = [.. filter.VariabelgruppeScopes.Where(scope => ids.Contains(scope.VariabelgruppeId))]
    };

    /// <summary>
    /// One step of the trail: which level it stands for, and how it reads.
    /// </summary>
    /// <remarks>
    /// <c>Norwegian</c> says whether <c>Text</c> is a name out of the catalogue or this component's
    /// own prose, exactly as the panel's <c>Crumb</c> does — a fallback label follows
    /// <see cref="Language"/> and must not be handed to a synthesiser as Norwegian.
    /// </remarks>
    private sealed record HierarchyCrumb(HierarchyLevel Level, string Text, bool Norwegian);

    /// <summary>
    /// The selected hierarchy as a path, outermost first, with the levels that have no selection
    /// left out.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A level with nothing chosen is skipped rather than drawn empty, the same rule the variable
    /// panel's kilde trail follows: a trail is read as a path, and a step saying nothing is worse
    /// than a shorter path. A selection can legitimately skip a level — a kilde and a
    /// variabelgruppe with no delkilde between them is an ordinary thing to pick — so the trail is
    /// the levels that are set and not the first N of them.
    /// </para>
    /// <para>
    /// Several values on one level collapse to the first name and a count of the rest, which is
    /// what Runa does: "Dødsårsaksregisteret (+2)". The alternative is a step whose width grows
    /// with the selection, and the number is the part a reader needs — the names are all still in
    /// the panel, one press away.
    /// </para>
    /// <para>
    /// Built per render rather than cached, for the reason <see cref="FacetGroups"/> is: it is at
    /// most four records, and a cached trail could describe a selection the rows on screen no
    /// longer came from.
    /// </para>
    /// </remarks>
    private IReadOnlyList<HierarchyCrumb> HierarchyCrumbs
    {
        get
        {
            List<HierarchyCrumb> crumbs = new(4);

            foreach (var level in HierarchyLevelsOf(() => _filter))
            {
                var chosen = level.Chosen();

                if (chosen.Count == 0)
                {
                    continue;
                }

                // The first id's name, and the level's own word when nothing on screen knows it —
                // see the name lookups below for when that happens. Never the id: a guid in a
                // trail is not information, and the step still has to be pressable to clear what
                // is under it.
                var known = level.Name(chosen[0]);
                var text = known?.Text ?? level.Fallback;

                crumbs.Add(new HierarchyCrumb(
                    level.Level,
                    chosen.Count > 1 ? T.CrumbMore(text, chosen.Count - 1) : text,
                    Norwegian: known is { Norwegian: true }));
            }

            return crumbs;
        }
    }

    /// <summary>The trail: where the selection stands, and the way back up it.</summary>
    /// <remarks>
    /// <para>
    /// Navigation and nothing else. It removes no filter — the chip row over it is the only place
    /// a single value is taken off — so the trail's own × is gone: two controls a screen reader
    /// announced one after the other as "Fjern filteret Vestland 2022" and "Fjern
    /// hierarkifilteret" were two ways to undo one tick, which is what read as the selection being
    /// drawn twice. What is left is the thing chips cannot do, clearing every level under a step
    /// in one press. (Fhi.Metadata-oj286)
    /// </para>
    /// <para>
    /// That rests on the chip row covering every step drawn here, which the facets alone cannot
    /// promise: they are cross-filtered and can arrive without a value the reader chose — the gap
    /// <see cref="KildeName"/> has a fallback label for — and a step whose value had no chip would
    /// have no removal at all short of "Fjern alle filtre". <see cref="UnfacetedHierarchyChips"/>
    /// is what closes that, and it is what this paragraph depends on rather than the payload.
    /// </para>
    /// <para>
    /// A named <c>role="navigation"</c> rather than a bare <c>&lt;nav&gt;</c>, the pager's
    /// arrangement for the pager's reason: the landmark is worth having, and it is named so that
    /// it does not sit anonymously among the host page's own. The name is on the region rather
    /// than on the <c>&lt;ol&gt;</c>, which would otherwise be announced with the same words one
    /// breath later. No class on the list, and none on the panel's kilde trail: neither trail's
    /// steps navigate — these narrow the filter, and that one's lone button discloses a kilde in
    /// place — so Stiler's <c>.breadcrumbs</c> names, worn by <see cref="DetailTrail"/>, do not fit.
    /// </para>
    /// <para>
    /// Two explorers on one page do put two landmarks named "Valgt hierarki" in the list, and
    /// naming the region after this instance's title the way the search form does would not part
    /// them: <see cref="Texts.Title"/> is one constant word, so that reading gives two landmarks
    /// called "Variabelutforsker" instead. Between two ambiguous names the descriptive one is
    /// worth more, and the pager already puts a second "Paginering" on such a page — telling two
    /// mounted explorers apart is the host's job, through whatever it wraps each of them in.
    /// </para>
    /// <para>
    /// Every step is a button, including the last one, which has nothing under it to clear. That
    /// is not an oversight: pressing a step makes it the last step, so a last step drawn as plain
    /// text would take the control the reader just pressed out of the document and drop focus to
    /// <c>&lt;body&gt;</c> — the failure the pager's <c>aria-disabled</c> exists to avoid. It is
    /// inert rather than absent, and says so with <c>aria-current</c>;
    /// <see cref="ApplyFilterAsync"/> returns without a request when the filter it is handed is
    /// the one already in force.
    /// </para>
    /// </remarks>
    private RenderFragment Breadcrumb(IReadOnlyList<HierarchyCrumb> crumbs) => builder =>
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "munin-explorer-breadcrumb");
        builder.AddAttribute(2, "role", "navigation");
        builder.AddAttribute(3, "aria-label", T.HierarchyTrail);

        builder.OpenElement(4, "ol");

        for (var index = 0; index < crumbs.Count; index++)
        {
            var crumb = crumbs[index];
            var current = index == crumbs.Count - 1;

            builder.OpenElement(5, "li");
            // Keyed by the level rather than by position. Not for a press on a step, which only
            // ever drops steps off the end and patches the same either way — for a level
            // appearing in the middle, which the trail allows: a selection may skip a level, so
            // choosing a delkilde under a kilde and variabelgruppe already picked inserts a step
            // at index 1 and shifts the rest along. Positionally that patches the button under
            // the reader's finger into the step that took its place; by level it moves instead.
            builder.SetKey(crumb.Level);

            builder.OpenElement(6, "button");
            builder.AddAttribute(7, "class", "hd-button-reset munin-explorer-crumb");
            builder.AddAttribute(8, "type", "button");

            // Null on every step but the last, so the attribute is left out rather than spelled
            // "false" — the same treatment the sort headers' aria-current gets.
            builder.AddAttribute(9, "aria-current", current ? "true" : null);

            // What pressing it does, which the name on its own does not say. It starts with the
            // visible text so a speech-input user saying what they can see still hits the button
            // (WCAG 2.5.3), and the last step has none because pressing it does nothing.
            builder.AddAttribute(10, "aria-label", current ? null : T.CrumbLabel(crumb.Text));

            builder.AddAttribute(11, "onclick",
                EventCallback.Factory.Create(this, () => NarrowToAsync(crumb.Level)));

            if (crumb.Norwegian)
            {
                // The lang goes on a span around the catalogue's words alone, never on the
                // button — the result row's name does the same. The button owns the aria-label
                // above, which is this component's prose in the UI's language, and an accessible
                // name is announced in the computed language of the element that owns it: a
                // langed button would have an English reader hear "Tromsøundersøkelsen – narrow
                // to this level" in a Norwegian voice, which is lang="no" applied backwards.
                builder.OpenElement(12, "span");
                builder.AddAttribute(13, "lang", "no");
                builder.AddContent(14, crumb.Text);
                builder.CloseElement();
            }
            else
            {
                builder.AddContent(15, crumb.Text);
            }

            builder.CloseElement();

            builder.CloseElement();
        }

        builder.CloseElement();

        builder.CloseElement();
    };

    /// <summary>
    /// Narrow back to <paramref name="level"/>: keep it and everything above it, drop everything
    /// under it.
    /// </summary>
    /// <remarks>
    /// The level pressed keeps its own selection — a press on the kilde step means "show me this
    /// kilde", not "forget it" — so <see cref="VariableFilter.KildeIds"/> is never cleared here at
    /// all: nothing sits above the outermost level for a press on it to keep.
    /// <para>
    /// Every other facet is untouched, deliberately. A datatype or a kodeverk is not part of the
    /// path, and taking it out because a reader stepped back up the hierarchy would be a filter
    /// disappearing with no control having said so.
    /// </para>
    /// </remarks>
    private Task NarrowToAsync(HierarchyLevel level)
    {
        // Dropped while busy, as before: built on the filter in force, it would replace a held press.
        if (FilterPressInFlight)
        {
            return Task.CompletedTask;
        }

        return ApplyFilterAsync(_filter with
        {
            DelkildeIds = Keep(HierarchyLevel.Delkilde, _filter.DelkildeIds),
            DatasamlingIds = Keep(HierarchyLevel.Datasamling, _filter.DatasamlingIds),
            VariabelgruppeIds = Keep(HierarchyLevel.Variabelgruppe, _filter.VariabelgruppeIds),
            VariabelgruppeScopes = HierarchyLevel.Variabelgruppe <= level ? _filter.VariabelgruppeScopes : []
        });

        IReadOnlyList<Guid> Keep(HierarchyLevel of, IReadOnlyList<Guid> ids) => of <= level ? ids : [];
    }

    /// <summary>
    /// A kilde's name, or null when nothing on screen knows it.
    /// </summary>
    /// <remarks>
    /// The facets first, because they are the whole selectable list and are refreshed with every
    /// filter change; the rows second, for the moment before the first facet answer arrives and for
    /// a refresh that failed. Both can miss — the facets are cross-filtered, so a value the reader
    /// selected can be absent from the payload describing what that selection leaves — which is why
    /// the trail has a fallback label rather than assuming a name.
    /// </remarks>
    private (string Text, bool Norwegian)? KildeName(Guid id) =>
        (_facets?.Kilder.FirstOrDefault(kilde => kilde.Id == id) is { } facet ? FacetShown(facet.Name, facet.NameNo) : null)
        ?? RowName(row => row.KildeId == id ? Shown(row.KildeName, row.KildeNameEn) : null);

    /// <summary>
    /// A delkilde's name, or null when the facets do not carry it.
    /// </summary>
    /// <remarks>
    /// The facets are the only source: <see cref="VariableSummary"/> names a variable's kilde, its
    /// datasamling and its variabelgruppe, but not the delkilde in between, so there is no row to
    /// fall back to.
    /// </remarks>
    private (string Text, bool Norwegian)? DelkildeName(Guid id) =>
        _facets?.Delkilder.FirstOrDefault(delkilde => delkilde.Id == id) is { } facet ? FacetShown(facet.Name, facet.NameNo) : null;

    /// <summary>
    /// A datasamling's name, or null when neither the facets nor the rows carry it.
    /// </summary>
    /// <remarks>
    /// The facets first and the rows second, as the kilde's is. The rows are worth keeping as the
    /// second source rather than dropping: every row a datasamling filter leaves belongs to it and
    /// says so, and against an API predating <see cref="FilterOptions.Datasamlinger"/> they are
    /// still the only source there is.
    /// </remarks>
    private (string Text, bool Norwegian)? DatasamlingName(Guid id) =>
        (_facets?.Datasamlinger.FirstOrDefault(datasamling => datasamling.Id == id) is { } facet
            ? FacetShown(facet.Name, facet.NameNo)
            : null)
        ?? RowName(row => row.DatasamlingId == id ? Shown(row.DatasamlingName, row.DatasamlingNameEn) : null);

    /// <summary>A variabelgruppe's name — the facets, then the rows, as the kilde's is.</summary>
    /// <remarks><see cref="ListedVariabelgrupper"/> and not either collection raw: the kilde tree
    /// ticks groups the facet withholds, and one id gets one name. (Fhi.Metadata-km3zb)</remarks>
    private (string Text, bool Norwegian)? VariabelgruppeName(Guid id) =>
        (_facets is { } facets && ListedVariabelgrupper(facets).FirstOrDefault(gruppe => gruppe.Id == id) is { } facet
            ? FacetShown(facet.Name, facet.NameNo)
            : null)
        ?? RowName(row => row.VariabelgruppeId == id ? Shown(row.VariabelgruppeName, row.VariabelgruppeNameEn) : null);

    /// <summary>The first name the visible rows can supply for a value, or null if none can.</summary>
    private (string Text, bool Norwegian)? RowName(Func<VariableSummary, (string Text, bool Norwegian)?> name) =>
        _result?.Items.Select(name).FirstOrDefault(found => found is not null);

    /// <summary>A facet's name as the API resolved it, flagged Norwegian on <see cref="FacetNorwegian"/>'s terms.</summary>
    private static (string Text, bool Norwegian)? FacetShown(string? name, string? nameNo) =>
        DisplayText.Trimmed(name) is { } text ? (text, FacetNorwegian(text, nameNo)) : null;

    /// <summary>A row's name in the reader's language by <see cref="ReaderLanguage.Pick"/>, or null where it is blank in both.</summary>
    private (string Text, bool Norwegian)? Shown(string? name, string? nameEn) =>
        ReaderLanguage.Pick(DisplayText.Trimmed(name), DisplayText.Trimmed(nameEn), Reader) is ({ } text, var norwegian)
            ? (text, norwegian)
            : null;
}
