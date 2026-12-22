using Fhi.Munin.Explorer.Blazor;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>Where a kilde's description is cut under its name (Fhi.Metadata-nebok).</summary>
public class DescriptionLeadTest
{
    private static string Sentence(char letter, int length) => char.ToUpperInvariant(letter) + new string(letter, length - 2) + ".";

    [Fact]
    public void Split_WhenTheWholeTextFits_ThenNothingIsFolded()
    {
        var text = Sentence('a', 280) + "\n\n" + Sentence('b', 280);

        Assert.Equal((text, null), DescriptionLead.Split(text));
    }

    [Fact]
    public void Split_WhenParagraphsOverflow_ThenWholeParagraphsAreShownWhileTheyFit()
    {
        var (lead, folded) = DescriptionLead.Split(
            Sentence('a', 200) + "<br><br>" + Sentence('b', 300) + "\n\n" + Sentence('c', 100));

        Assert.Equal(Sentence('a', 200) + "\n\n" + Sentence('b', 300), lead);
        Assert.Equal(Sentence('c', 100), folded);
    }

    [Fact]
    public void Split_WhenTheFirstParagraphIsTooLong_ThenItIsCutAfterTheLastSentenceThatFits()
    {
        var (lead, folded) = DescriptionLead.Split(
            Sentence('a', 300) + " " + Sentence('b', 200) + " " + Sentence('c', 200) + "\n\nNeste.");

        Assert.Equal(Sentence('a', 300) + " " + Sentence('b', 200), lead);
        Assert.Equal(Sentence('c', 200) + "\n\nNeste.", folded);
    }

    [Fact]
    public void Split_WhenAFullStopIsNotASentenceEnd_ThenItIsNotCutThere()
    {
        // «1. januar» and «f.eks. en» are followed by a small letter, so neither ends a sentence.
        var text = "Fra 1. januar " + new string('a', 400) + " f.eks. en " + new string('b', 300) + ".";

        Assert.Equal((text, null), DescriptionLead.Split(text));
    }

    [Fact]
    public void Split_WhenALinkIsLong_ThenItCountsByItsLabel()
    {
        var text = Sentence('a', 500) + " [Lenke](https://example.org/" + new string('x', 200) + ").";

        Assert.Equal((text, null), DescriptionLead.Split(text));
    }

    [Theory]
    [InlineData("bl.a. Statistisk")]
    [InlineData("jf. Lov")]
    [InlineData("Dr. Hansen")]
    [InlineData("O. Hansen")]
    public void Split_WhenAnAbbreviationIsFollowedByACapital_ThenItIsNotASentenceEnd(string abbreviated)
    {
        var (lead, _) = DescriptionLead.Split(
            Sentence('a', 300) + " Mer tekst " + abbreviated + " " + new string('b', 300) + ". Siste.");

        Assert.Equal(Sentence('a', 300), lead);
    }

    [Fact]
    public void Split_WhenALinkLabelHoldsASentenceEnd_ThenTheCutIsNotInsideTheLink()
    {
        var link = "[Se Lov. Om helse](https://example.org)";
        var (lead, folded) = DescriptionLead.Split(Sentence('a', 300) + " B" + new string('b', 200) + " " + link + " " + new string('c', 200) + ". Slutt.");

        Assert.Equal(Sentence('a', 300), lead);
        Assert.Contains(link, folded, StringComparison.Ordinal);
    }

    [Fact]
    public void Split_WhenANestedLinkLabelHoldsASentenceEnd_ThenTheCutIsNotInsideIt()
    {
        var link = "[Se [1]. Om helse](https://example.org)";
        var (lead, folded) = DescriptionLead.Split(Sentence('a', 300) + " B" + new string('b', 200) + " " + link + " " + new string('c', 200) + ". Slutt.");

        Assert.Equal(Sentence('a', 300), lead);
        Assert.Contains(link, folded, StringComparison.Ordinal);
    }

    [Fact]
    public void Split_WhenTheFirstParagraphIsOneSentenceTooLong_ThenTheOtherParagraphsAreFolded()
    {
        var first = new string('a', 700);
        var (lead, folded) = DescriptionLead.Split(first + "\n\nNeste avsnitt.");

        Assert.Equal(first, lead);
        Assert.Equal("Neste avsnitt.", folded);
    }

    [Fact]
    public void Split_WhenTheFirstParagraphHasNoSentenceEnd_ThenNothingIsFolded()
    {
        var text = new string('a', 900);

        Assert.Equal((text, null), DescriptionLead.Split(text));
    }

    [Fact]
    public void Split_WhenTheTextIsPastTheParseCap_ThenItIsLeftWhole()
    {
        var text = string.Concat(Enumerable.Repeat(Sentence('a', 100) + "\n\n", 250));

        Assert.Equal((text, null), DescriptionLead.Split(text));
    }

    /// <summary>A tight list of items that each hold two sentences, the shape a sentence cut would split.</summary>
    private static string Items(int count) =>
        string.Join("\n", Enumerable.Range(1, count).Select(i => $"- {Sentence('p', 40)} {Sentence('q', 30)}"));

    [Fact]
    public void Split_WhenFormattedAndALongListFollowsItsLeadIn_ThenTheCutFallsBeforeTheListNotInsideIt()
    {
        var list = Items(12);

        // No blank line: unformatted, the lead-in and the list are one paragraph and the cut falls inside it.
        var (lead, folded) = DescriptionLead.Split("Liste:\n" + list + "\n\n" + Sentence('b', 50), formatted: true);

        Assert.Equal("Liste:", lead);
        Assert.StartsWith(list, folded, StringComparison.Ordinal);
    }

    [Fact]
    public void Split_WhenFormattedAndTheFirstBlockIsALongList_ThenTheWholeListIsTheLead()
    {
        var list = Items(12);

        var (lead, folded) = DescriptionLead.Split(list + "\n\n" + Sentence('b', 50), formatted: true);

        Assert.Equal(list, lead);
        Assert.Equal(Sentence('b', 50), folded);
    }

    [Fact]
    public void Split_WhenNotFormatted_ThenAListIsCutAsBeforeAfterASentence()
    {
        // The flag-off path is unchanged: the same text is cut after a sentence inside an item.
        var (lead, folded) = DescriptionLead.Split(Items(12) + "\n\n" + Sentence('b', 50));

        Assert.EndsWith(Sentence('p', 40), lead, StringComparison.Ordinal);
        Assert.StartsWith(Sentence('q', 30), folded, StringComparison.Ordinal);
    }

    [Fact]
    public void Split_WhenFormattedAndALongFirstParagraphComesBeforeAList_ThenThatParagraphIsCutAfterASentence()
    {
        var (lead, folded) = DescriptionLead.Split(
            Sentence('a', 300) + " " + Sentence('b', 200) + " " + Sentence('c', 200) + "\n\n" + Items(2), formatted: true);

        Assert.Equal(Sentence('a', 300) + " " + Sentence('b', 200), lead);
        Assert.Equal(Sentence('c', 200) + "\n\n" + Items(2), folded);
    }

    [Fact]
    public void Split_WhenFormattedAndASentenceEndsInsideBold_ThenTheCutIsNotThere()
    {
        // Unformatted, the cut falls after «Viktig.», leaving «**» on each side as text.
        var (lead, _) = DescriptionLead.Split(
            Sentence('a', 300) + " **Viktig. Les dette.** " + new string('b', 300) + ". Slutt.", formatted: true);

        Assert.EndsWith(new string('b', 300) + ".", lead, StringComparison.Ordinal);
    }

    [Fact]
    public void Split_WhenFormattedAndADefinitionSitsBetweenTheCutBlocks_ThenItGoesWithTheLeadThatUsesIt()
    {
        var (lead, folded) = DescriptionLead.Split(
            "Se [nettsiden][1].\n\n[1]: https://a.no\n\n" + Items(12), formatted: true);

        Assert.Equal("[1]: https://a.no\n\nSe [nettsiden][1].", lead);
        Assert.Equal(Items(12), folded);
    }

    [Fact]
    public void Split_WhenFormattedAndAShortFirstParagraphWithTwoSentencesComesBeforeAList_ThenItIsShownWhole()
    {
        var (lead, folded) = DescriptionLead.Split("Første setning. Andre setning.\n\n" + Items(12), formatted: true);

        Assert.Equal("Første setning. Andre setning.", lead);
        Assert.Equal(Items(12), folded);
    }

    [Fact]
    public void Split_WhenFormattedAndADefinitionOpensTheText_ThenTheLongParagraphAfterItIsCutAtItsOwnSentence()
    {
        // The cut is found in the paragraph and placed in the whole text, so its offset there must count.
        var (lead, folded) = DescriptionLead.Split(
            "[1]: https://a.no\n\n" + Sentence('a', 300) + " " + Sentence('b', 200) + " " + Sentence('c', 200) + "\n\n" + Items(2),
            formatted: true);

        Assert.Equal("[1]: https://a.no\n\n" + Sentence('a', 300) + " " + Sentence('b', 200), lead);
        Assert.Equal(Sentence('c', 200) + "\n\n" + Items(2), folded);
    }

    [Fact]
    public void Split_WhenFormattedAndASentenceEndsInsideBoldBeforeAList_ThenTheCutIsNotThere()
    {
        var (lead, _) = DescriptionLead.Split(
            Sentence('a', 300) + " **Viktig. Les dette.** " + new string('b', 300) + ". Slutt.\n\n- en\n- to", formatted: true);

        Assert.EndsWith(new string('b', 300) + ".", lead, StringComparison.Ordinal);
    }

    [Fact]
    public void Split_WhenFormattedAndADefinitionSitsRightAboveTheBlockTheCutFallsAt_ThenItGoesWithThatBlock()
    {
        var rest = "Se [nettsiden][1]. " + Sentence('a', 300) + " " + Sentence('b', 300);

        var (lead, folded) = DescriptionLead.Split(Items(2) + "\n\n[1]: https://a.no\n" + rest, formatted: true);

        Assert.Equal(Items(2), lead);
        Assert.Equal("[1]: https://a.no\n\n" + rest, folded);
    }

    [Fact]
    public void Split_WhenFormattedAndADefinitionSitsRightAboveTheListTheCutFallsAt_ThenItGoesWithTheLeadThatUsesIt()
    {
        var list = string.Join("\n", Enumerable.Range(1, 6).Select(_ => $"- {Sentence('p', 120)} {Sentence('q', 30)}"));

        var (cutLead, folded) = DescriptionLead.Split("Se [nettsiden][1].\n\n[1]: https://a.no\n" + list, formatted: true);

        Assert.Equal("[1]: https://a.no\n\nSe [nettsiden][1].", cutLead);
        Assert.Equal(list, folded);
    }

    /// <summary>A list over the limit on its own, so the cut falls right after it, at whatever comes next.</summary>
    private static string LongList() => $"- {Sentence('p', 300)}\n- {Sentence('q', 300)}";

    // No link in these uses the definition (a heading draws as its source), so it stays text where it was written.
    [Theory]
    [InlineData("[1]: https://a.no\nTittel [n][1]\n===")]
    [InlineData("[1]: https://a.no\n[2]: https://b.no\nSe a og b.")]
    public void Split_WhenUnusedDefinitionsSitRightAboveTheParagraphOrSetextHeadingTheCutFallsAt_ThenAllGoWithIt(string block)
    {
        var rest = block + "\n\n" + Sentence('a', 200);

        var (lead, folded) = DescriptionLead.Split(LongList() + "\n\n" + rest, formatted: true);

        Assert.Equal(LongList(), lead);
        Assert.Equal(rest, folded);
    }

    [Theory]
    [InlineData("[1]: https://a.no\n# Tittel [n][1]", "# Tittel [n][1]")]
    [InlineData("[1]: https://a.no\n\nSe n.", "Se n.")]
    public void Split_WhenAnUnusedDefinitionIsAboveAnAtxHeadingOrSetApartByABlankLine_ThenItStaysInTheLead(string block, string next)
    {
        var (lead, folded) = DescriptionLead.Split(LongList() + "\n\n" + block + "\n\n" + Sentence('a', 200), formatted: true);

        Assert.Equal(LongList() + "\n\n[1]: https://a.no", lead);
        Assert.Equal(next + "\n\n" + Sentence('a', 200), folded);
    }
}
