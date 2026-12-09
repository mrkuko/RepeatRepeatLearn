using RepeatRepeatLearn.Core.Loading;
using RepeatRepeatLearn.Core.Model;

namespace RepeatRepeatLearn.Core.Tests;

public class LoadingTests
{
    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    [Theory]
    [InlineData("demo.yaml")]
    [InlineData("demo.json")]
    [InlineData("demo.xml")]
    public void Demo_pack_loads_without_warnings(string file)
    {
        var pack = PackLoader.LoadFile(Sample(file));

        Assert.Equal("Demo – a bit of everything", pack.Title);
        Assert.Equal(10, pack.Questions.Count);
        Assert.Empty(pack.Warnings);
    }

    [Fact]
    public void Bundled_subjects_load_without_warnings()
    {
        // subjects/ is git-ignored (your own packs), so a fresh clone has nothing to check here.
        var folder = Path.Combine(AppContext.BaseDirectory, "subjects");
        if (!Directory.Exists(folder))
            return;

        foreach (var file in Directory.GetFiles(folder).Where(f => PackLoader.FormatFromFileName(f) is not null))
        {
            var pack = PackLoader.LoadFile(file);
            var name = Path.GetFileName(file);
            Assert.True(pack.Warnings.Count == 0, $"{name}: {string.Join("; ", pack.Warnings)}");
            Assert.NotEmpty(pack.Questions);
            Assert.Equal(pack.Questions.Count, pack.Questions.Select(q => q.Id).Distinct().Count());
            Assert.All(pack.Questions, q => Assert.False(string.IsNullOrWhiteSpace(q.Hint), $"{name} {q.Id} has no hint"));
            Assert.All(pack.Questions, q => Assert.False(string.IsNullOrWhiteSpace(q.Explanation), $"{name} {q.Id} has no explanation"));
        }
    }

    [Fact]
    public void All_three_formats_give_the_same_questions()
    {
        var yaml = PackLoader.LoadFile(Sample("demo.yaml")).Questions;
        var json = PackLoader.LoadFile(Sample("demo.json")).Questions;
        var xml = PackLoader.LoadFile(Sample("demo.xml")).Questions;

        for (var i = 0; i < yaml.Count; i++)
        {
            Assert.Equal(Describe(yaml[i]), Describe(json[i]));
            Assert.Equal(Describe(yaml[i]), Describe(xml[i]));
        }
    }

    private static string Describe(Question q) => string.Join(" | ",
        q.Id, q.Type, q.Text, string.Join(",", q.Options), string.Join(",", q.CorrectOptions.Order()),
        string.Join(",", q.Answers), string.Join(",", q.Pairs), q.Hint, q.Explanation, q.CaseSensitive, q.ShuffleOptions);

    [Fact]
    public void Xaml_extension_is_read_as_xml()
    {
        const string xaml = """
            <Pack Title="Tiny">
              <Question Type="text"><Text>2 + 2 =</Text><Answer>4</Answer></Question>
            </Pack>
            """;
        var pack = PackLoader.Parse(xaml, "tiny.xaml");
        Assert.Equal("Tiny", pack.Title);
        Assert.Equal(QuestionType.Text, pack.Questions[0].Type);
        Assert.Equal(["4"], pack.Questions[0].Answers);
    }

    [Fact]
    public void Types_are_inferred_when_missing()
    {
        const string yaml = """
            questions:
              - question: one
                options: [a, b]
                answer: a
              - question: many
                options: [a, b, c]
                answers: [a, c]
              - question: typed
                answer: x
              - question: pairs
                pairs: { a: 1, b: 2 }
            """;
        var types = PackLoader.Parse(yaml, "t.yaml").Questions.Select(q => q.Type);
        Assert.Equal([QuestionType.Single, QuestionType.Multiple, QuestionType.Text, QuestionType.Match], types);
    }

    [Fact]
    public void A_list_of_questions_without_pack_fields_is_accepted_and_titled_after_the_file()
    {
        var pack = PackLoader.Parse("""[{"question": "q", "answer": "a"}]""", "my-notes.json");
        Assert.Equal("my-notes", pack.Title);
        Assert.Single(pack.Questions);
    }

    [Fact]
    public void True_false_becomes_a_single_choice_in_fixed_order()
    {
        var q = PackLoader.Parse("questions: [{type: truefalse, question: q, answer: no}]", "t.yaml").Questions[0];
        Assert.Equal(QuestionType.Single, q.Type);
        Assert.Equal(["True", "False"], q.Options);
        Assert.Equal([1], q.CorrectOptions);
        Assert.False(q.ShuffleOptions);
    }

    [Fact]
    public void Broken_questions_are_skipped_with_a_warning()
    {
        const string yaml = """
            questions:
              - question: fine
                answer: ok
              - question: no answer here
              - question: bad answer
                options: [a, b]
                answer: c
              - question: typo
                answer: x
                explanaton: oops
            """;
        var pack = PackLoader.Parse(yaml, "t.yaml");

        Assert.Equal(["fine", "typo"], pack.Questions.Select(q => q.Text));
        Assert.Contains(pack.Warnings, w => w.Contains("Question 2 was skipped"));
        Assert.Contains(pack.Warnings, w => w.Contains("'c' is not one of the options"));
        Assert.Contains(pack.Warnings, w => w.Contains("unknown field 'explanaton'"));
    }

    [Theory]
    [InlineData("{ \"questions\": [ }", "t.json", "Invalid JSON (line 1")]
    [InlineData("questions:\n  - question: [unclosed", "t.yaml", "Invalid YAML")]
    [InlineData("<pack><question></pack>", "t.xml", "Invalid XML (line 1")]
    [InlineData("title: nothing", "t.yaml", "needs a 'questions' list")]
    [InlineData("questions: [{question: q}]", "t.yaml", "no usable questions")]
    public void Unreadable_files_give_a_clear_error(string content, string file, string expected)
    {
        var ex = Assert.Throws<PackLoadException>(() => PackLoader.Parse(content, file));
        Assert.Contains(expected, ex.Message);
        Assert.StartsWith(file, ex.Message);
    }

    [Fact]
    public void Single_type_with_two_correct_options_is_rejected()
    {
        var pack = PackLoader.Parse("""
            questions:
              - { question: ok, answer: x }
              - { type: single, question: q, options: [a, b], answers: [a, b] }
            """, "t.yaml");
        Assert.Contains(pack.Warnings, w => w.Contains("use type 'multiple'"));
    }

    [Fact]
    public void Format_is_sniffed_when_the_extension_is_unknown()
    {
        Assert.Equal(PackFormat.Json, PackLoader.DetectFormat("notes.txt", "  {\"a\":1}"));
        Assert.Equal(PackFormat.Xml, PackLoader.DetectFormat("notes.txt", "<pack/>"));
        Assert.Equal(PackFormat.Yaml, PackLoader.DetectFormat("notes.txt", "title: x"));
    }

    [Fact]
    public void Merging_packs_keeps_ids_unique()
    {
        var a = PackLoader.Parse("questions: [{id: q1, question: a, answer: a}]", "a.yaml");
        var b = PackLoader.Parse("questions: [{id: q1, question: b, answer: b}]", "b.yaml");

        var merged = QuestionPack.Merge([a, b]);

        Assert.Equal(2, merged.Questions.Count);
        Assert.Equal(2, merged.Questions.Select(q => q.Id).Distinct().Count());
        Assert.Equal("a + b", merged.Title);
    }

    [Fact]
    public void Xml_doctype_is_refused()
    {
        const string evil = """<?xml version="1.0"?><!DOCTYPE x [<!ENTITY e "boom">]><pack><question><text>&e;</text><answer>a</answer></question></pack>""";
        Assert.Throws<PackLoadException>(() => PackLoader.Parse(evil, "x.xml"));
    }
}
