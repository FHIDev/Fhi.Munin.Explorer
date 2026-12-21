using System.Text.RegularExpressions;

namespace Fhi.Munin.Explorer.Tests;

// On a Blazor Server circuit, value="@x" with @oninput lets the render after each key write an older value back while the
// reader is still typing, and letters are lost (Fhi.Metadata-l9l2n.235). bUnit has no latency, so the .razor source is read.
public partial class TypedFieldGuardTest
{
    // A quoted attribute value is taken whole, so a `=>` or a `>` inside one does not end the element.
    [GeneratedRegex(@"<(?:input|textarea)\b(?:""[^""]*""|'[^']*'|[^>""'])*>", RegexOptions.Singleline)]
    private static partial Regex Field();

    [GeneratedRegex(@"(?<![\w:@-])value\s*=\s*[""']?@")]
    private static partial Regex ServerValue();

    internal static IEnumerable<string> WritesValueBackWhileTyped(string razor) =>
        Field().Matches(razor).Select(field => field.Value)
            .Where(field => field.Contains("@oninput", StringComparison.Ordinal) && ServerValue().IsMatch(field));

    [Theory]
    [InlineData("""<input value="@q" @oninput="e => Typed(e)" />""")]
    [InlineData("""<input @onkeydown="e => Key(e)" value="@q" @oninput="Typed" />""")]
    [InlineData("""<input @oninput="e => Typed(e)" value="@q" />""")]
    [InlineData("""<input value="@q" aria-invalid="@(n > 3)" @oninput="Typed" />""")]
    [InlineData("""<input value='@q' @oninput="Typed" />""")]
    [InlineData("""<input value=@q @oninput="Typed" />""")]
    [InlineData("""<input value="@(q)" @oninput="Typed" />""")]
    [InlineData("<textarea id=\"n\"\n          value=\"@note\"\n          @oninput=\"Typed\"></textarea>")]
    public void WritesValueBackWhileTyped_WhenAFieldPairsAServerValueWithOninput_ThenItIsFound(string razor) =>
        Assert.Single(WritesValueBackWhileTyped(razor));

    [Theory]
    [InlineData("""<input @bind="q" @bind:event="oninput" @bind:after="() => Typed()" />""")]
    [InlineData("""<input @bind-value="q" @bind-value:event="oninput" />""")]
    [InlineData("""<input value="@q" @onchange="Changed" />""")]
    [InlineData("""<input readonly value="@link" />""")]
    [InlineData("""<input @oninput="e => Typed(e)" />""")]
    public void WritesValueBackWhileTyped_WhenTheServerDoesNotWriteATypedValue_ThenNothingIsFound(string razor) =>
        Assert.Empty(WritesValueBackWhileTyped(razor));

    [Fact]
    public void Razor_WhenAFieldTheReaderTypesInFiltersAsTheyType_ThenTheServerDoesNotWriteItsValueBack()
    {
        var offenders = Directory.EnumerateFiles(Repo.In("src"), "*.razor", SearchOption.AllDirectories)
            .SelectMany(file => WritesValueBackWhileTyped(File.ReadAllText(file))
                .Select(field => $"{Path.GetRelativePath(Repo.In(), file)}: {Regex.Replace(field, @"\s+", " ")}"))
            .ToList();

        Assert.True(offenders.Count == 0,
            "A field with value=\"@…\" and @oninput loses letters on a slow circuit; use @bind with @bind:event, or no value:\n"
            + string.Join('\n', offenders));
    }
}
