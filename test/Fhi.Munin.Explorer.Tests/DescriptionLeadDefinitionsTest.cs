using Bunit;
using Fhi.Munin.Explorer.Blazor;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>A «Les mer» cut draws its halves as two texts, so a reference link must find its definition in its own half
/// (Fhi.Metadata-l9l2n.234).</summary>
public class DescriptionLeadDefinitionsTest : ExplorerTestContext
{
    private static string Sentence(char letter, int length) => char.ToUpperInvariant(letter) + new string(letter, length - 2) + ".";

    private static readonly string LongList = $"- {Sentence('p', 300)}\n- {Sentence('q', 300)}";

    private (string[] Hrefs, string Text) Drawn(string half, bool formatted)
    {
        var cut = Render(CatalogueMarkdown.Render(half, formatted));

        return ([.. cut.FindAll("a").Select(a => a.GetAttribute("href")!)], string.Concat(cut.Nodes.Select(node => node.TextContent)));
    }

    public static TheoryData<string, string[], string[]> Shapes() => new()
    {
        // A definition opening the paragraph that is cut, its link after the cut.
        {
            $"[1]: https://a.no\n{Sentence('a', 300)} {Sentence('b', 300)} Se [nettsiden][1]. {Sentence('c', 100)}\n\n- en\n- to",
            [], ["https://a.no"]
        },
        // The same without a list, which takes the paragraph cut formatted too.
        { $"[1]: https://a.no\n{Sentence('a', 300)} {Sentence('b', 300)} Se [nettsiden][1].", [], ["https://a.no"] },
        // Set apart above a long list, its link below it.
        { $"[1]: https://a.no\n\n{LongList}\n\nSe [n][1]. {Sentence('a', 300)}", [], ["https://a.no"] },
        // The reverse: the link shown, the definition written further down.
        { $"Se [a].\n\n[a]: https://a.no\n{Sentence('b', 300)} {Sentence('c', 300)}", ["https://a.no"], [] },
        // One definition for a link in each half, and one of its own for each.
        {
            $"Se [a][1] og [b][2].\n\n{Sentence('c', 400)}\n\n{Sentence('d', 400)} Se [e][1] og [f][3].\n\n[1]: https://a.no\n[2]: https://b.no\n[3]: https://c.no",
            ["https://a.no", "https://b.no"], ["https://a.no", "https://c.no"]
        },
        // Inside a list item, and an item holding nothing else.
        { $"Se [a][1]. {Sentence('b', 500)}\n\n- Punkt\n\n  [1]: https://a.no\n- {Sentence('c', 200)}", ["https://a.no"], [] },
        { $"Se [a][1]. {Sentence('b', 500)}\n\n- Punkt\n- [1]: https://a.no\n- {Sentence('c', 200)}", ["https://a.no"], [] },
        // A fence left open at the end, which would swallow a definition written after it.
        { $"{Sentence('b', 500)}\n\nSe [a][1].\n\n[1]: https://a.no\n\n{Sentence('c', 200)} Se [d][1].\n\n```\nkode", ["https://a.no"], ["https://a.no"] },
        { $"[1]: https://a.no\r\n{Sentence('a', 300)} {Sentence('b', 300)}<br><br>Se [nettsiden][1].", [], ["https://a.no"] },
        // Over several lines, at the top and in an item.
        { $"Se [n][1]. {Sentence('b', 300)}\n\n[1]:\n  https://a.no/side\n  \"Tittel\"\n\n{Sentence('c', 300)}", ["https://a.no/side"], [] },
        { $"Se [n][1]. {Sentence('b', 300)}\n\n- Punkt\n\n  [1]:\n    https://a.no/side\n    \"Tittel\"\n- {Sentence('c', 300)}", ["https://a.no/side"], [] },
        // The first of two with one label wins in both halves; the label's case does not matter.
        { $"{Sentence('b', 500)}\n\nSe [n][A].\n\n[a]: https://a.no\n\n{Sentence('c', 200)} Se [m][a].", ["https://a.no"], ["https://a.no"] },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Split_WhenALinkUsesADefinition_ThenItWorksInItsHalfAndNoHalfShowsTheDefinition(string text, string[] lead, string[] folded)
    {
        foreach (var formatted in new[] { true, false })
        {
            var halves = DescriptionLead.Split(text, formatted);
            Assert.NotNull(halves.Folded);

            var (leadHrefs, leadText) = Drawn(halves.Lead, formatted);
            var (foldedHrefs, foldedText) = Drawn(halves.Folded, formatted);

            Assert.Equal(lead, leadHrefs);
            Assert.Equal(folded, foldedHrefs);
            Assert.DoesNotContain("]: ", leadText + foldedText, StringComparison.Ordinal);
            Assert.DoesNotContain("Tittel", leadText + foldedText, StringComparison.Ordinal);
            Assert.DoesNotContain("][", leadText + foldedText, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Split_WhenTheLinkIsInsideDrawnEmphasis_ThenItWorksFormattedAndUnformattedTextIsAsWritten()
    {
        var text = $"[1]: https://a.no\n{Sentence('a', 300)} {Sentence('b', 300)} Se **[a][1]**.";

        var formatted = DescriptionLead.Split(text, formatted: true);
        var plain = DescriptionLead.Split(text, formatted: false);

        Assert.Equal(["https://a.no"], Drawn(formatted.Folded!, formatted: true).Hrefs);
        Assert.Equal(Sentence('a', 300), formatted.Lead);
        Assert.StartsWith("[1]: https://a.no", plain.Lead, StringComparison.Ordinal);
    }

    // Taken out of these, a definition would leave a list, a link or an address drawn worse than before.
    [Theory]
    // Opening an item that also holds text: the marker would be left alone.
    [InlineData("Se [n][1]:\n- [1]: https://a.no\n  Tekst")]
    [InlineData("- [1]: https://a.no\n\n  Se [n][1].\n- To")]
    // Above an indented line, which alone would be code, or part of the list over it.
    [InlineData("A.\n\n[1]: https://a.no\n    Se [n][1].\n\n- en\n- to")]
    [InlineData("- en\n\n[1]: https://a.no\n  Se [n][1].")]
    // Between two lists, which would become one.
    [InlineData("Se [n][1].\n\n- en\n\n[1]: https://a.no\n\n- to")]
    [InlineData("Se [n][1] og [m][2].\n\n- en\n\n[1]: https://a.no\n[2]: https://b.no\n\n- to")]
    public void Split_WhenADefinitionCannotGoSafely_ThenTheTextIsCutAsItWasWritten(string opening)
    {
        var text = $"{opening}\n\n{Sentence('b', 400)}\n\n{Sentence('c', 400)}";

        var (lead, folded) = DescriptionLead.Split(text, formatted: true);

        Assert.Equal($"{opening}\n\n{Sentence('b', 400)}", lead);
        Assert.Equal(Sentence('c', 400), folded);
    }

    // A quote is drawn as its source, so its definition is copied and never taken out.
    [Fact]
    public void Split_WhenTheDefinitionIsInAQuote_ThenTheQuoteStaysWholeAndTheLinkBehindTheCutWorks()
    {
        var (lead, folded) = DescriptionLead.Split($"> Sitat\n>\n> [1]: https://a.no\n\n{Sentence('b', 500)}\n\n{Sentence('c', 300)} Se [n][1].");

        Assert.Equal($"> Sitat\n>\n> [1]: https://a.no\n\n{Sentence('b', 500)}", lead);
        Assert.Equal(["https://a.no"], Drawn(folded!, formatted: false).Hrefs);
    }

    // The cut leaves the fence open, so the link is code and nothing uses the definition any more.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Split_WhenTheCutBreaksTheOnlyLinkThatUsesADefinition_ThenTheTextIsCutAsItWasWritten(bool formatted)
    {
        var code = Sentence('b', 200) + "\n```\n\nSe [n][1].\n\n[1]: https://a.no";

        var (lead, folded) = DescriptionLead.Split($"```\n{Sentence('a', 500)}\n\n{code}", formatted);

        Assert.Equal($"```\n{Sentence('a', 500)}", lead);
        Assert.Equal(code, folded);
    }

    [Fact]
    public void Split_WhenNoLinkUsesADefinition_ThenItStaysTextWhereItWasWritten()
    {
        var text = $"[1]: https://a.no\n\n{Sentence('a', 400)}\n\n{Sentence('b', 400)}";

        var (lead, folded) = DescriptionLead.Split(text);

        Assert.Equal($"[1]: https://a.no\n\n{Sentence('a', 400)}", lead);
        Assert.Equal(Sentence('b', 400), folded);
    }

    [Fact]
    public void Split_WhenTheTextFitsWithoutItsDefinitions_ThenItIsReturnedAsWritten()
    {
        var text = $"Se [a][1]. {Sentence('b', 535)}\n\n[1]: https://a.no/{new string('x', 100)}";

        Assert.Equal((text, null), DescriptionLead.Split(text));
    }
}
