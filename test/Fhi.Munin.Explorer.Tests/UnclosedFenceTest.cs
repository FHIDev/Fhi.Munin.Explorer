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
    // Nothing but the opening line, with and without a language and blank lines after it.
    [InlineData("```\n", "```")]
    [InlineData("```sql", "```sql")]
    [InlineData("~~~ sql\n\n", "~~~ sql")]
    // A tab the fence's own indent takes a part of.
    [InlineData("Før.\n\n ```\n\tkode", "Før.<br /><br />```<br />\tkode")]
    // In a quote, which is drawn by its own span.
    [InlineData("> Sitat\n> ```", "&gt; Sitat<br />&gt; ```")]
    [InlineData("> ```\n> kode\n\nUt", "&gt; ```<br />&gt; kode<br /><br />Ut")]
    public void Render_WhenAFenceIsNeverClosed_ThenAllItsTextIsDrawn(string text, string expected)
    {
        Assert.Equal(expected, Drawn(text, formatted: false));
        Assert.Equal(expected, Drawn(text, formatted: true));
    }

    [Fact]
    public void Render_WhenAFenceIsClosed_ThenItIsDrawnAsWritten()
    {
        Assert.Equal("```<br />kode<br />```<br /><br />mer", Drawn("```\nkode\n```\n\nmer", formatted: false));
        Assert.Equal("```<br />kode<br />```<br /><br />mer", Drawn("```\nkode\n```\n\nmer", formatted: true));
    }

    [Theory]
    [InlineData("- ```\n- b", "- ```<br />- b", Ul + "<li>```</li><li>b</li></ul>")]
    [InlineData("- ```\n\tkode", "- ```<br />\tkode", Ul + "<li>```<br />\tkode</li></ul>")]
    // A lone carriage return ends a line in Markdig, and what follows the item must not be drawn twice.
    [InlineData("- ```\r  kode\rUt", "- ```\r  kode<br /><br />Ut", Ul + "<li>```\r  kode</li></ul>Ut")]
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

    // Markdig ends each one past the text, in the block or in what holds it (the last is a comment, not a fence); but the
    // tab row's last line is a copy, whose own end is no place in the text.
    [Theory]
    [InlineData("```")]
    [InlineData(" ```\n\tkode")]
    [InlineData("- en\n- ```")]
    [InlineData("> ```")]
    [InlineData("- en\n\n  <!-- a\n  b -->")]
    public void Split_WhenTheTextEndsInABlockWithAnEndOfItsOwn_ThenItIsCutWithoutThrowing(string ending)
    {
        var text = $"- en\n- to\n\n{new string('a', 400)}.\n\n{new string('b', 400)}.\n\n{ending}";

        var (_, folded) = DescriptionLead.Split(text, formatted: true);

        Assert.EndsWith(ending, folded, StringComparison.Ordinal);
    }
}
