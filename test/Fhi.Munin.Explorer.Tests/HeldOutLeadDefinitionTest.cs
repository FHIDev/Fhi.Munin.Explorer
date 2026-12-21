using Bunit;
using Fhi.Munin.Explorer.Blazor;

namespace Fhi.Munin.Explorer.Tests;

public class HeldOutLeadDefinitionTest : ExplorerTestContext
{
    // Without it, a cut between blocks can leave a definition in the lead as text while its reference
    // link in the folded part no longer resolves (Fhi.Metadata-eeuey.170).
    [Fact]
    public void Split_WhenADefinitionIsDirectlyAboveItsParagraph_ThenItGoesWithTheParagraphInTheCut()
    {
        var text = "- Første " + new string('x', 300) + "\n- Andre " + new string('y', 300)
                   + "\n\n[1]: https://a.no\nSe [nettsiden][1]. " + new string('z', 200);

        var (lead, folded) = DescriptionLead.Split(text, formatted: true);

        Assert.NotNull(folded);
        Assert.DoesNotContain("[1]: https://a.no", lead, StringComparison.Ordinal);
        var cut = Render(CatalogueMarkdown.Render(folded, formatted: true));
        Assert.Equal("https://a.no", cut.Find("a").GetAttribute("href"));
    }
}
