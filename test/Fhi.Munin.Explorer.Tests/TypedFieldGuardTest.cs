using System.Text.RegularExpressions;

namespace Fhi.Munin.Explorer.Tests;

// On a Blazor Server circuit, value="@x" with @oninput or @onchange lets the render after a key, or after Enter, write an
// older value back while the reader types on, and letters are lost (Fhi.Metadata-l9l2n.235, Fhi.Metadata-l9l2n.255).
// bUnit has no latency, so the .razor source is read.
public partial class TypedFieldGuardTest
{
    // A quoted attribute value is taken whole, so a `=>` or a `>` inside one does not end the element.
    [GeneratedRegex(@"<(?:input|textarea)\b(?:""[^""]*""|'[^']*'|[^>""'])*>", RegexOptions.Singleline)]
    private static partial Regex Field();

    [GeneratedRegex(@"(?<![\w:@-])value\s*=\s*[""']?@")]
    private static partial Regex ServerValue();

    [GeneratedRegex(@"(?<![\w:@-])type\s*=\s*[""']?(?:radio|checkbox)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Ticked();

    // In a <textarea> Enter is a new line and sends nothing, so its @onchange comes only as the reader leaves it. Nobody
    // types in a radio button or a checkbox.
    internal static IEnumerable<string> WritesValueBackWhileTyped(string razor) =>
        Field().Matches(razor).Select(field => field.Value)
            .Where(field => (field.Contains("@oninput", StringComparison.Ordinal)
                    || (field.StartsWith("<input", StringComparison.Ordinal) && field.Contains("@onchange", StringComparison.Ordinal)))
                && ServerValue().IsMatch(field) && !Ticked().IsMatch(field));

    [Theory]
    [InlineData("""<input value="@q" @oninput="e => Typed(e)" />""")]
    [InlineData("""<input @onkeydown="e => Key(e)" value="@q" @oninput="Typed" />""")]
    [InlineData("""<input @oninput="e => Typed(e)" value="@q" />""")]
    [InlineData("""<input value="@q" aria-invalid="@(n > 3)" @oninput="Typed" />""")]
    [InlineData("""<input value='@q' @oninput="Typed" />""")]
    [InlineData("""<input value=@q @oninput="Typed" />""")]
    [InlineData("""<input value="@(q)" @oninput="Typed" />""")]
    [InlineData("""<input value="@q" @onchange="Changed" />""")]
    [InlineData("<textarea id=\"n\"\n          value=\"@note\"\n          @oninput=\"Typed\"></textarea>")]
    public void WritesValueBackWhileTyped_WhenAFieldPairsAServerValueWithOninputOrOnchange_ThenItIsFound(string razor) =>
        Assert.Single(WritesValueBackWhileTyped(razor));

    [Theory]
    [InlineData("""<input @bind="q" @bind:event="oninput" @bind:after="() => Typed()" />""")]
    [InlineData("""<input @bind-value="q" @bind-value:event="oninput" />""")]
    [InlineData("""<input @bind:get="q" @bind:set="Changed" @bind:event="onchange" />""")]
    [InlineData("""<textarea value="@note" @onchange="Changed"></textarea>""")]
    [InlineData("""<input type="radio" value="@option" @onchange="Chosen" />""")]
    [InlineData("""<input value="@code" type="checkbox" @onchange="Ticked" />""")]
    [InlineData("""<input readonly value="@link" />""")]
    [InlineData("""<input @oninput="e => Typed(e)" />""")]
    public void WritesValueBackWhileTyped_WhenTheServerDoesNotWriteATypedValue_ThenNothingIsFound(string razor) =>
        Assert.Empty(WritesValueBackWhileTyped(razor));

    [Fact]
    public void Razor_WhenAReaderCanTypeOnAfterAFieldIsSent_ThenTheServerDoesNotWriteItsValueBack()
    {
        var offenders = Directory.EnumerateFiles(Repo.In("src"), "*.razor", SearchOption.AllDirectories)
            .SelectMany(file => WritesValueBackWhileTyped(File.ReadAllText(file))
                .Select(field => $"{Path.GetRelativePath(Repo.In(), file)}: {Regex.Replace(field, @"\s+", " ")}"))
            .ToList();

        Assert.True(offenders.Count == 0,
            "A field with value=\"@…\" and @oninput or @onchange loses letters typed before the answer; use @bind with @bind:event, or no value:\n"
            + string.Join('\n', offenders));
    }
}
