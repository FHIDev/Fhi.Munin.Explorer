using System.Text.RegularExpressions;

namespace Fhi.Munin.Explorer.Tests;

// On a Blazor Server circuit, value="@x" with @oninput lets the render after each key put an older value back while the
// reader is still typing, and letters are lost («svelging» arrived as «sng»). bUnit has no latency, so the markup is read.
public partial class TypedFieldGuardTest
{
    [GeneratedRegex(@"<(?:input|textarea)\b[^>]*>", RegexOptions.Singleline)]
    private static partial Regex Field();

    [Fact]
    public void Razor_WhenAFieldTheReaderTypesInFiltersAsTheyType_ThenTheServerDoesNotWriteItsValueBack()
    {
        var offenders = Directory.EnumerateFiles(Repo.In("src"), "*.razor", SearchOption.AllDirectories)
            .SelectMany(file => Field().Matches(File.ReadAllText(file))
                .Where(field => field.Value.Contains("@oninput", StringComparison.Ordinal)
                    && Regex.IsMatch(field.Value, @"(?<![\w:-])value\s*=\s*""@"))
                .Select(field => $"{Path.GetRelativePath(Repo.In(), file)}: {Regex.Replace(field.Value, @"\s+", " ")}"))
            .ToList();

        Assert.True(offenders.Count == 0,
            "A field with value=\"@…\" and @oninput loses letters on a slow circuit; use @bind with @bind:event, or no value:\n"
            + string.Join('\n', offenders));
    }
}
