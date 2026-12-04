using System.Text.RegularExpressions;
using RepeatRepeatLearn.Core.Loading;

namespace RepeatRepeatLearn.Core.Tests;

/// <summary>Every complete example in docs/FORMAT.md and README.md must load cleanly, so the docs stay true.</summary>
public partial class DocsTests
{
    [GeneratedRegex(@"```(yaml|json|xml)\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    public static TheoryData<string, string> Examples()
    {
        var text = string.Concat(new[] { "FORMAT.md", "README.md" }
            .Select(f => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "docs", f)))).Replace("\r\n", "\n");
        var data = new TheoryData<string, string>();
        foreach (Match m in CodeBlock().Matches(text))
        {
            var body = m.Groups[2].Value;
            // Indented snippets are fragments of a larger example, not whole files.
            if (body.StartsWith(' '))
                continue;
            data.Add(m.Groups[1].Value, body);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void Example_loads_without_warnings(string language, string content)
    {
        var pack = PackLoader.Parse(content, "example." + language);
        Assert.NotEmpty(pack.Questions);
        Assert.Empty(pack.Warnings);
    }

    [Fact]
    public void The_guide_has_examples_in_every_format()
    {
        var languages = Examples().Select(row => row.Data.Item1).Distinct().ToList();
        Assert.Equal(["json", "xml", "yaml"], languages.Order());
    }
}
