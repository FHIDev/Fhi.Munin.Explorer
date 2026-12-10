using System.Text.Json;
using Bunit;
using Fhi.Munin.Explorer.Blazor;
using Fhi.Munin.Explorer.Client;
using Fhi.Munin.Explorer.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fhi.Munin.Explorer.Tests;

/// <summary>
/// A kilde's places, «Geografisk avgrensning» in Kildeinformasjon, behind MuninExplorer:Features:KildePlaces
/// (Fhi.Metadata-dn74q.33). Munin names each place and never sends its address, so this draws names only.
/// </summary>
public class KildePlacesTest : ExplorerTestContext
{
    public KildePlacesTest() => Services.AddSingleton<IMuninExplorerClient>(new NoCalls());

    private sealed class NoCalls : EmptyMuninExplorerClient;

    private static KildeDetail Kilde(params KildePlace[] places) => new()
    {
        Id = Guid.NewGuid(),
        Code = "K_TEST",
        PreferredTerm = "Testregisteret",
        Places = places,
    };

    private static readonly KildePlace Norway = new() { Name = "Norge", NameEn = "Norway" };
    private static readonly KildePlace Heroy = new() { Name = "Herøy", NameEn = "Herøy", Parent = "Møre og Romsdal" };

    private string? PlacesRow(KildeDetail kilde, string language) => PlacesValue(kilde, language)?.TextContent.Trim();

    private AngleSharp.Dom.IElement? PlacesValue(KildeDetail kilde, string language)
    {
        var cut = Render<KildeView>(b => b.Add(c => c.Kilde, kilde).Add(c => c.Language, language));
        var label = language == "en" ? "Geographic coverage" : "Geografisk avgrensning";
        var term = cut.FindAll("dt").SingleOrDefault(dt => dt.TextContent.Trim() == label);
        return term?.NextElementSibling;
    }

    [Theory]
    [InlineData("no", "Norge, Herøy (Møre og Romsdal)")]
    [InlineData("en", "Norway, Herøy (Møre og Romsdal)")]
    public void KildeView_WhenTheFlagIsOn_ThenEachPlaceIsNamedInTheReadersLanguageWithItsParent(string language, string expected)
    {
        Services.AddSingleton(new KildePlacesSwitch(true));

        Assert.Equal(expected, PlacesRow(Kilde(Norway, Heroy), language));
    }

    [Theory]
    [InlineData("no")]
    [InlineData("en")]
    public void KildeView_WhenTheFlagIsOff_ThenNothingAboutPlacesIsDrawn(string language)
    {
        var cut = Render<KildeView>(b => b.Add(c => c.Kilde, Kilde(Norway, Heroy)).Add(c => c.Language, language));

        Assert.DoesNotContain("Geografisk avgrensning", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Geographic coverage", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Herøy", cut.Markup, StringComparison.Ordinal);
    }

    // WCAG 3.1.2: an English reader hears Norwegian names in a Norwegian voice, unless the list mixes in an English one.
    [Theory]
    [InlineData("en", false, "no")]
    [InlineData("en", true, null)]
    [InlineData("no", false, null)]
    public void KildeView_WhenTheNamesAreAllNorwegianOrMixed_ThenTheRowIsMarkedOnlyWhenAllAreNorwegian(string language, bool withCountry, string? lang)
    {
        Services.AddSingleton(new KildePlacesSwitch(true));
        var kilde = withCountry ? Kilde(Norway, Heroy) : Kilde(Heroy);

        Assert.Equal(lang, PlacesValue(kilde, language)!.GetAttribute("lang"));
    }

    [Fact]
    public void KildeView_WhenAPlaceHasNoName_ThenItIsLeftOutAndAloneItLeavesNoRow()
    {
        Services.AddSingleton(new KildePlacesSwitch(true));
        var blank = new KildePlace { Name = "", NameEn = "", Parent = "Møre og Romsdal" };

        Assert.Equal("Norge", PlacesRow(Kilde(blank, Norway), "no"));
        Assert.Null(PlacesRow(Kilde(blank), "no"));
    }

    [Fact]
    public void KildeView_WhenTheSwitchIsRegisteredOff_ThenNothingAboutPlacesIsDrawn()
    {
        Services.AddSingleton(new KildePlacesSwitch(false));

        Assert.Null(PlacesRow(Kilde(Norway, Heroy), "no"));
    }

    [Fact]
    public void KildeView_WhenTheFlagIsOnAndTheKildeHasNoPlaces_ThenTheRowIsLeftOut()
    {
        Services.AddSingleton(new KildePlacesSwitch(true));

        Assert.Null(PlacesRow(Kilde(), "no"));
    }

    [Fact]
    public void KildeView_WhenAnEnglishNameIsMissing_ThenTheNorwegianNameStandsIn()
    {
        Services.AddSingleton(new KildePlacesSwitch(true));

        Assert.Equal("Norge", PlacesRow(Kilde(new KildePlace { Name = "Norge", NameEn = "" }), "en"));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    public void AddMuninExplorer_WhenTheKeyIsSet_ThenThePlacesFollowItInBothOverloads(string? value, bool on)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MuninExplorer:ApiBaseUrl"] = "https://explorer.munin.skytest.fhi.no",
            ["MuninExplorer:Features:KildePlaces"] = value,
        }).Build();

        var section = new ServiceCollection().AddMuninExplorer(configuration).BuildServiceProvider();
        var code = new ServiceCollection().AddSingleton<IConfiguration>(configuration)
            .AddMuninExplorer(o => o.ApiBaseUrl = "https://explorer.munin.skytest.fhi.no").BuildServiceProvider();

        Assert.Equal(on, section.GetRequiredService<KildePlacesSwitch>().On);
        Assert.Equal(on, code.GetRequiredService<KildePlacesSwitch>().On);
    }

    // The wire shape of Munin's ExplorerPlaceDto (Fhi.Metadata-dn74q.33): a place carries names, never an address.
    [Fact]
    public void Contract_WhenMuninSendsPlaces_ThenEachReadsAsItsNames()
    {
        const string Json = """{"places":[{"name":"Norge","nameEn":"Norway","parent":null},{"name":"Herøy","nameEn":"Herøy","parent":"Møre og Romsdal"}]}""";

        var kilde = JsonSerializer.Deserialize<KildeDetail>(Json, MuninExplorerClient.Json)!;

        Assert.Equal([Norway, Heroy], kilde.Places);
        Assert.Equal(["name", "nameEn", "parent"],
            JsonSerializer.SerializeToElement(Heroy, MuninExplorerClient.Json).EnumerateObject().Select(p => p.Name));
    }
}
