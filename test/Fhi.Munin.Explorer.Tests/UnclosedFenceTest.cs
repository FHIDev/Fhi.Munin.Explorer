using Bunit;
using Fhi.Munin.Explorer.Blazor;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>Markdig ends a code fence that is never closed on its opening line, so what it held was not drawn; a «Les mer»
/// cut inside a closed one leaves both halves that way (Fhi.Metadata-l9l2n.240).</summary>
public class UnclosedFenceTest : ExplorerTestContext
{
    private const string Ul = "<ul class=\"munin-explorer-text__list\">";

    private string Drawn(string text, bool formatted) => Render(CatalogueMarkdown.Render(text, formatted)).Markup;

    [Theory]
    [InlineData("A.\n\n```\nkode", "A.<br /><br />```<br />kode")]
    [InlineData("~~~ sql\nkode\n\n  mer\n\n", "~~~ sql<br />kode<br /><br />  mer")]
    [InlineData("```\r\nkode<br>mer", "```<br />kode<br />mer")]
    [InlineData("```", "```")]
    [InlineData("```\nkode\n``` x\nmer", "```<br />kode<br />``` x<br />mer")]
    // Closed, as before.
    [InlineData("```\nkode\n```\n\nmer", "```<br />kode<br />```<br /><br />mer")]
    public void Render_WhenAFenceIsNeverClosed_ThenAllItsTextIsDrawn(string text, string expected)
    {
        Assert.Equal(expected, Drawn(text, formatted: false));
        Assert.Equal(expected, Drawn(text, formatted: true));
    }

    [Theory]
    [InlineData("- a\n\n  ```\n  kode\n- b", "- a<br /><br />```<br />  kode<br /><br />- b", Ul + "<li>a<br /><br />```<br />  kode</li><li>b</li></ul>")]
    [InlineData("- ```\n  kode\n\nUt", "- ```<br />  kode<br /><br />Ut", Ul + "<li>```<br />  kode</li></ul>Ut")]
    public void Render_WhenTheFenceIsInAListItem_ThenAllItsTextIsDrawnInTheItem(string text, string plain, string formatted)
    {
        Assert.Equal(plain, Drawn(text, formatted: false));
        Assert.Equal(formatted, Drawn(text, formatted: true));
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "")]
    // With a list, which formatted text is cut around, block by block.
    [InlineData(true, "- en\n- to\n\n")]
    public void Split_WhenTheTextHasAClosedCodeBlock_ThenTheHalvesDrawEveryWordOfIt(bool formatted, string opening)
    {
        var words = Enumerable.Range(0, 160).Select(i => $"ord{i:000}").ToArray();
        var code = $"{string.Join(' ', words[..70])}\n\n{string.Join(' ', words[70..140])}";
        var text = $"{opening}Før.\n\n```\n{code}\n```\n\n{string.Join(' ', words[140..])}";

        var (lead, folded) = DescriptionLead.Split(text, formatted);

        Assert.NotNull(folded);
        var drawn = Drawn(lead, formatted) + Drawn(folded, formatted);
        Assert.All(words, word => Assert.Contains(word, drawn, StringComparison.Ordinal));
    }

    [Fact]
    public void Split_WhenTheTextEndsInABareFence_ThenItIsCutWithoutThrowing()
    {
        var text = $"- en\n- to\n\n{new string('a', 400)}.\n\n{new string('b', 400)}.\n\n```";

        var (_, folded) = DescriptionLead.Split(text, formatted: true);

        Assert.EndsWith("```", folded, StringComparison.Ordinal);
    }
}
