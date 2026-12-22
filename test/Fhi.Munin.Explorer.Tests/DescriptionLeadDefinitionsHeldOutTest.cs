using Bunit;
using AngleSharp.Dom;
using Fhi.Munin.Explorer.Blazor;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>Held-out checks for Fhi.Metadata-l9l2n.234: what a «Les mer» cut draws, judged on the render and not on the halves' source.</summary>
public class DescriptionLeadDefinitionsHeldOutTest : ExplorerTestContext
{
    private static string Sentence(char letter, int length) => char.ToUpperInvariant(letter) + new string(letter, length - 2) + ".";

    private (string Html, string Text) Drawn(string text, bool formatted)
    {
        var cut = Render(CatalogueMarkdown.Render(text, formatted));

        return (cut.Markup, string.Concat(cut.Nodes.Select(node => node.TextContent)));
    }

    // The nearest block around a word: its tag, and whether a list item holds it.
    private string Home(IEnumerable<string> drawn, string word)
    {
        foreach (var html in drawn)
        {
            var root = Render(builder => builder.AddMarkupContent(0, "<div>" + html + "</div>"));
            var holder = root.FindAll("*").Where(e => e.ChildNodes.Any(n => n.NodeType == NodeType.Text && n.TextContent.Contains(word))).LastOrDefault();

            if (holder is not null)
            {
                var block = holder.Closest("li, p, pre, h1, h2, h3, h4, h5, h6, blockquote");

                return $"{(block?.LocalName ?? "none")} inList={holder.Closest("li") is not null}";
            }
        }

        return "absent";
    }

    public static TheoryData<string> LostAddresses() => new()
    {
        // The cut falls at a blank line inside a fence that stands above the only link.
        { $"```\n{Sentence('a', 300)}\n\n{Sentence('b', 300)}\n```\n\nSe [n][1].\n\n[1]: https://a.no" },
        { $"~~~\n{Sentence('a', 300)}\n\n{Sentence('b', 300)}\n~~~\n\nSe [n][1].\n\n[1]: https://a.no" },
        { $"[1]: https://a.no\n\n```\n{Sentence('a', 300)}\n\n{Sentence('b', 300)}\n```\n\nSe [n][1]." },
    };

    [Theory]
    [MemberData(nameof(LostAddresses))]
    public void Split_WhenTheCutBreaksTheOnlyLinkOfADefinition_ThenItsAddressIsStillOnThePage(string text)
    {
        foreach (var formatted in new[] { true, false })
        {
            var (lead, folded) = DescriptionLead.Split(text, formatted);
            var halves = new[] { lead }.Concat(folded is null ? [] : [folded]).Select(half => Drawn(half, formatted)).ToList();
            var hrefs = halves.SelectMany(half => Render(builder => builder.AddMarkupContent(0, half.Html)).FindAll("a"))
                .Select(a => a.GetAttribute("href"));

            Assert.True(
                hrefs.Contains("https://a.no") || halves.Any(half => half.Text.Contains("https://a.no", StringComparison.Ordinal)),
                $"formatted={formatted}: the address of the definition is in neither half, as a link or as text");
        }
    }

    public static TheoryData<string, string> ChangedParsing() => new()
    {
        // A definition directly above an indented line, which taking it out leaves to join the list above.
        { $"- punkt\n\n[1]: https://a.no\n    Innrykkord\n\nSe [a][1]. {Sentence('b', 400)}\n\n{Sentence('c', 400)}", "Innrykkord" },
        { $"1. punkt\n\n[1]: https://a.no\n    Innrykkord\n\nSe [a][1]. {Sentence('b', 400)}\n\n{Sentence('c', 400)}", "Innrykkord" },
    };

    [Theory]
    [MemberData(nameof(ChangedParsing))]
    public void Split_WhenADefinitionIsTakenOut_ThenTheWordsAroundItStayInTheSameKindOfElement(string text, string word)
    {
        foreach (var formatted in new[] { true, false })
        {
            var whole = Home([Drawn(text, formatted).Html], word);
            var (lead, folded) = DescriptionLead.Split(text, formatted);
            var halves = new[] { lead }.Concat(folded is null ? [] : [folded]).Select(half => Drawn(half, formatted).Html);

            Assert.Equal($"formatted={formatted}: {whole}", $"formatted={formatted}: {Home(halves, word)}");
        }
    }
}
