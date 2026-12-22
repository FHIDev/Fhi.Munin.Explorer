using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

// A removal clears the import's refusal, whose count it makes stale; a run that removes nothing leaves it (Fhi.Metadata-9huq2.46).
public class DesiredCodePickerOverCapRefusalClearTest : ExplorerTestContext
{
    private static readonly Guid Variable = new("bc8a6515-af36-44d0-aa10-b498813327b4");

    private static readonly KodeverkLink Icd10 =
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", DisplayName = "ICD-10", HasCodeValues = true };

    private static KodeverkCodeHit Hit(string code, string name, int? count = null, bool group = false, params string[] above) =>
        new() { Value = code, Name = name, HasChildren = count is not null, Count = count, IsGroup = group, Ancestors = above };

    private static readonly KodeverkCodeHit E10To14 = Hit("E10-E14", "Diabetes mellitus", 10, true, "IV");
    private static readonly KodeverkCodeHit E15To16 = Hit("E15-E16", "Annen glukoseregulering", 5, true, "IV");
    private static readonly KodeverkCodeHit E10 = Hit("E10", "Diabetes mellitus type 1", 3, false, "IV", "E10-E14");
    private static readonly KodeverkCodeHit E11 = Hit("E11", "Diabetes mellitus type 2", 3, false, "IV", "E10-E14");
    private static readonly KodeverkCodeHit E14 = Hit("E14", "Uspesifisert diabetes", null, false, "IV", "E10-E14");

    private static readonly Dictionary<string, KodeverkCodeHit[]> Icd10Tree = new()
    {
        [""] = [Hit("IV", "Endokrine sykdommer", 15, true)],
        ["IV"] = [E10To14, E15To16],
        ["E10-E14"] = [E10, E11, E14],
        ["E10"] = [Hit("E100", "Med koma", null, false, "IV", "E10-E14", "E10")],
        ["E11"] = [Hit("E110", "Med koma", null, false, "IV", "E10-E14", "E11")],
        ["E15-E16"] = [Hit("E150", "Annen", null, false, "IV", "E15-E16")],
    };

    private sealed class TreeClient(KodeverkCodeHit[] hits, Task? blockCount = null) : EmptyMuninExplorerClient
    {
        public override Task<KodeverkCodes?> GetKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodes?>(null);

        public override Task<KodeverkCodePage?> GetKodeverkCodeChildrenAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string? node, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default)
        {
            var codes = Icd10Tree.GetValueOrDefault(node ?? "") ?? [];
            return Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage
            {
                Total = codes.Length,
                CodeCount = 22141,
                Codes = [.. codes.Skip(skip).Take(take)],
            });
        }

        public override Task<KodeverkCodePage?> SearchKodeverkCodesAsync(
            Guid variableId, string kodeverkType, string kodeverkReference, string query, int skip = 0, int take = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<KodeverkCodePage?>(new KodeverkCodePage { Total = hits.Length, Codes = hits });

        public override async Task<int?> CountKodeverkCodesAsync(
            Guid variableId, DesiredCodeChoice choice, CancellationToken cancellationToken = default)
        {
            if (blockCount is not null && choice.Kind == DesiredCodeKinds.Node && choice.Code == "E10-E14")
            {
                await blockCount;
            }

            return Icd10Tree.Values.SelectMany(level => level).FirstOrDefault(hit => hit.Value == choice.Code)?.Count;
        }

        public override Task<int?> CountKodeverkCodesUnionAsync(
            Guid variableId, IReadOnlyList<DesiredCodeChoice> choices, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(choices.Count * 7);
    }

    private sealed class Saves
    {
        public List<IReadOnlyList<DesiredCodeView>> Calls { get; } = [];

        public Task<DesiredDataResult> SaveAsync(IReadOnlyList<DesiredCodeView> views)
        {
            Calls.Add(views);
            return Task.FromResult(new DesiredDataResult(DesiredDataOutcome.Saved));
        }
    }

    private IRenderedComponent<DesiredCodePicker> Picker(
        Saves saves, KodeverkCodeHit[] hits, IReadOnlyList<DesiredCodeView> chosen, Task? blockCount = null)
    {
        Services.AddSingleton<IMuninExplorerClient>(new TreeClient(hits, blockCount));
        Services.AddSingleton<TimeProvider>(new ManualClock());
        return Render<DesiredCodePicker>(b => b
            .Add(c => c.VariableId, Variable)
            .Add(c => c.Links, [Icd10])
            .Add(c => c.Chosen, chosen)
            .Add(c => c.Save, saves.SaveAsync)
            .Add(c => c.Closed, () => { }));
    }

    private static DesiredCodeView Saved(string kind, string code, params string[] above) =>
        new() { KodeverkType = "HelsefagligKodeverk", KodeverkReference = "ICD-10", Kind = kind, Code = code, Count = null, Ancestors = above };

    private static DesiredCodeView SavedRange(string code, string to, int count, params string[] above) =>
        new()
        {
            KodeverkType = "HelsefagligKodeverk",
            KodeverkReference = "ICD-10",
            Kind = DesiredCodeKinds.Range,
            Code = code,
            To = to,
            Count = count,
            Ancestors = above,
        };

    private static IReadOnlyList<DesiredCodeView> Fillers(int count) =>
        [.. Enumerable.Range(1, count).Select(i => Saved(DesiredCodeKinds.Code, $"C{i:000}"))];

    private static string Text(IRenderedComponent<DesiredCodePicker> cut) =>
        System.Text.RegularExpressions.Regex.Replace(cut.Find("[role=group]").TextContent, @"\s+", " ");

    private static void Press(IRenderedComponent<DesiredCodePicker> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click();

    private static void Search(IRenderedComponent<DesiredCodePicker> cut)
    {
        cut.Find("input[type=search]").Input("e1");
        cut.Find("input[type=search]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        cut.WaitForAssertion(() => Assert.Contains("Fjern treffene", cut.Markup));
    }

    private static string ImportSentence(int count) =>
        $"Velg høyst 200 kodevalg; dette elementet har {count} fra importen. Fjern noen før du lagrer.";

    private static string Alert(IRenderedComponent<DesiredCodePicker> cut) =>
        cut.Find("[role=alert]").TextContent;

    [Fact]
    public void ClearHits_WhenAHitLaterInTheRunIsRefused_ThenTheRefusalStatesTheLiveCount()
    {
        var saves = new Saves();
        var cut = Picker(saves, [E15To16, E11],
            [Saved(DesiredCodeKinds.Node, "E15-E16", "IV"), Saved(DesiredCodeKinds.Node, "E10-E14", "IV"), .. Fillers(200)]);
        Search(cut);

        Press(cut, "Fjern treffene");

        Assert.Contains("201 av 200 valg", Text(cut));
        Assert.Contains(ImportSentence(201), Alert(cut));
        Assert.Empty(saves.Calls);
    }

    [Fact]
    public void ClearHits_WhenNoHitIsChosen_ThenTheOldRefusalGoesAtThePress()
    {
        var saves = new Saves();
        var cut = Picker(saves, [E10, E11, E14], Fillers(201));
        Search(cut);
        Press(cut, "Lagre");
        Assert.Contains(ImportSentence(201), Alert(cut));

        Press(cut, "Fjern treffene");

        Assert.Contains("201 av 200 valg", Text(cut));
        Assert.DoesNotContain(ImportSentence(201), Alert(cut));
        Assert.Empty(saves.Calls);
    }

    [Theory]
    [InlineData(DesiredCodeKinds.Code)]
    [InlineData(DesiredCodeKinds.Node)]
    public async Task Open_WhenTheBlockCountDropsAPickAfterARefusal_ThenNoAlertStatesTheOldCount(string kind)
    {
        var saves = new Saves();
        var count = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = Picker(saves, [E10To14],
            [SavedRange("E10", "E14", 10, "IV", "E10-E14"), Saved(kind, "E10-E14", "IV"), .. Fillers(200)], count.Task);
        Press(cut, "Lagre");
        Assert.Contains(ImportSentence(202), Alert(cut));

        await cut.InvokeAsync(count.SetResult);

        cut.WaitForAssertion(() => Assert.Contains("201 av 200 valg", Text(cut)));
        Assert.Equal("", Alert(cut).Trim());
        Assert.Empty(saves.Calls);
    }

    [Fact]
    public async Task ChooseHits_WhenTheBlockCountDropsAPickAfterItWasRefused_ThenTheRefusalStatesTheLiveCount()
    {
        var count = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cut = Picker(new Saves(), [E15To16],
            [SavedRange("E10", "E14", 10, "IV", "E10-E14"), Saved(DesiredCodeKinds.Code, "E10-E14", "IV"), .. Fillers(200)], count.Task);
        Search(cut);
        Press(cut, "Velg treffene");
        Assert.Contains(ImportSentence(202), Alert(cut));

        await cut.InvokeAsync(count.SetResult);

        cut.WaitForAssertion(() => Assert.Contains("201 av 200 valg", Text(cut)));
        Assert.Contains(ImportSentence(201), Alert(cut));
    }
}
