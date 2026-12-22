using Fhi.Munin.Explorer.Blazor;

namespace Fhi.Munin.Explorer.Tests;

public class UnclosedFenceHeldOutTest : ExplorerTestContext
{
    private string Drawn(string text, bool formatted) => Render(CatalogueMarkdown.Render(text, formatted)).Markup;

    // Every word must survive Render on the whole text and on each half of a Split, in both modes.
    private void AssertEveryWordDrawn(string text, string[] words, bool withList)
    {
        foreach (var formatted in new[] { false, true })
        {
            var whole = Drawn(text, formatted);
            Assert.All(words, w => Assert.Contains(w, whole, StringComparison.Ordinal));

            var cut = $"{(withList ? "- en\n- to\n\n" : "")}{new string('a', 400)}.\n\n{new string('b', 400)}.\n\n{text}";
            var (lead, folded) = DescriptionLead.Split(cut, formatted);
            var drawn = Drawn(lead, formatted) + (folded is null ? "" : Drawn(folded, formatted));
            Assert.All(words, w => Assert.Contains(w, drawn, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(" ```\n\tkodeord\n\tmerord", false)]
    [InlineData(" ```\n\tkodeord\n\tmerord", true)]
    [InlineData("- ```\n\tkodeord\n\tmerord", false)]
    [InlineData("- ```\n\tkodeord\n\tmerord", true)]
    [InlineData("- liste\n\n  ```\n\tkodeord\n\tmerord", true)]
    public void Render_WhenATabLineFollowsAPartlyIndentedFence_ThenItsWordsAreDrawn(string text, bool withList) =>
        AssertEveryWordDrawn(text, ["kodeord", "merord"], withList);

    [Theory]
    [InlineData("```sql", false)]
    [InlineData("```sql", true)]
    [InlineData("~~~ python", true)]
    [InlineData("Før.\n\n```sql", true)]
    public void Render_WhenAFenceHasOnlyItsOpeningLine_ThenTheLanguageIsDrawn(string text, bool withList) =>
        AssertEveryWordDrawn(text, [text.Contains("python") ? "python" : "sql"], withList);

    [Theory]
    [InlineData("> Førord\n> ```", "Førord", false)]
    [InlineData("> Førord\n> ```", "Førord", true)]
    [InlineData("- Førord\n- ```", "Førord", true)]
    public void Render_WhenABareFenceEndsTheTextInAQuoteOrItem_ThenTheTextIsDrawnWithoutThrowing(string text, string word, bool withList) =>
        AssertEveryWordDrawn(text, [word], withList);
}
