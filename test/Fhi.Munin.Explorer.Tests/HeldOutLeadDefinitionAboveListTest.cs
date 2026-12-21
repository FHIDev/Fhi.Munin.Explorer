using Bunit;
using Fhi.Munin.Explorer.Blazor;

namespace Fhi.Munin.Explorer.Tests;

public class HeldOutLeadDefinitionAboveListTest : ExplorerTestContext
{
    // Without it, a definition directly above a list is cut away from the lead paragraph that uses it
    // (Fhi.Metadata-eeuey.170).
    [Fact]
    public void Split_WhenADefinitionIsDirectlyAboveALongList_ThenItStaysInTheLeadThatUsesIt()
    {
        var items = string.Join("\n", Enumerable.Range(1, 12).Select(i => $"- Punkt {i} " + new string('x', 60)));
        var text = "Se [nettsiden][1]. " + new string('a', 100) + "\n\n[1]: https://a.no\n" + items;

        var (lead, folded) = DescriptionLead.Split(text, formatted: true);

        Assert.NotNull(folded);
        var leadHtml = Render(CatalogueMarkdown.Render(lead, formatted: true));
        Assert.Equal("https://a.no", leadHtml.Find("a").GetAttribute("href"));
        Assert.DoesNotContain("[1]: https://a.no", folded, StringComparison.Ordinal);
    }
}
