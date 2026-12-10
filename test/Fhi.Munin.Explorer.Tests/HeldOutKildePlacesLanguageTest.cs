using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// WCAG 3.1.2: Munin gives Norwegian places no English name, so an English reader's places row is Norwegian text
/// and must say so (Fhi.Metadata-dn74q.33).
/// </summary>
public class HeldOutKildePlacesLanguageTest : ExplorerTestContext
{
    public HeldOutKildePlacesLanguageTest() => Services.AddSingleton<IMuninExplorerClient>(new NoCalls());

    private sealed class NoCalls : EmptyMuninExplorerClient;

    [Fact]
    public void KildeView_WhenAnEnglishReaderSeesOnlyNorwegianPlaces_ThenThePlacesValueIsMarkedNorwegian()
    {
        Services.AddSingleton(new KildePlacesSwitch(true));
        var kilde = new KildeDetail
        {
            Id = Guid.NewGuid(),
            Code = "K_TEST",
            PreferredTerm = "Testregisteret",
            Places = [new KildePlace { Name = "Herøy", NameEn = "Herøy", Parent = "Møre og Romsdal" }],
        };

        var cut = Render<KildeView>(b => b.Add(c => c.Kilde, kilde).Add(c => c.Language, "en"));

        var term = Assert.Single(cut.FindAll("dt"), dt => dt.TextContent.Trim() == "Geographic coverage");
        var value = Assert.IsAssignableFrom<AngleSharp.Dom.IElement>(term.NextElementSibling);
        Assert.Equal("dd", value.LocalName);
        Assert.Equal("no", value.GetAttribute("lang"));
    }
}
