using System.Text;
using System.Text.RegularExpressions;
using RepeatRepeatLearn.Core.Loading;
using RepeatRepeatLearn.Core.Model;

namespace RepeatRepeatLearn.Core.Tests;

public partial class SubjectTests
{
    /// <summary>Files kept in memory, so every test can build exactly the folder it needs.</summary>
    private sealed class MemoryFiles(Dictionary<string, string> files) : ISubjectFiles
    {
        public IReadOnlyList<string> Paths { get; } = files.Keys.ToList();

        public Task<Stream> OpenAsync(string path, CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(files[path])));
    }

    private static string Quiz(string title, params string[] ids) =>
        $"title: {title}\nquestions:\n" + string.Concat(ids.Select(id => $"  - {{id: {id}, question: q {id}, answer: a}}\n"));

    private static Task<Subject> Load(Dictionary<string, string> files) =>
        SubjectLoader.LoadSubjectAsync(new MemoryFiles(files), "", "test", TestContext.Current.CancellationToken);

    private static string Base(string path) => Path.Combine(AppContext.BaseDirectory, path);

    [Fact]
    public async Task Demo_subject_loads_without_warnings()
    {
        var files = new FolderSubjectFiles(Base("samples"));
        var subject = await SubjectLoader.LoadSubjectAsync(files, "demo-subject", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(subject.Warnings);
        Assert.Equal("demo-subject", subject.Id);
        Assert.Equal("Demo subject – Planet Earth", subject.Title);
        Assert.Equal("en", subject.Language);
        Assert.Equal(["The Solar System", "Water and its states"], subject.Topics.Select(t => t.Title));
        Assert.Equal(["01-the-solar-system", "02-water"], subject.Topics.Select(t => t.Id));

        var water = subject.Topics[1];
        Assert.Equal("Ice, water and steam.", water.Description);
        Assert.Equal("02-water/notes.md", water.Notes?.Path);
        Assert.StartsWith("# Water", water.Notes?.Markdown);
        Assert.Equal(["Flashcards", "Quick check"], water.Quizzes.Select(q => q.Title));
        Assert.Equal(["flashcards", "check"], water.Quizzes.Select(q => q.Id));

        // Progress keys name the subject, also when it is loaded from its own folder.
        Assert.Equal("demo-subject/02-water/flashcards.yaml#boiling", water.Quizzes[0].Pack.Questions[0].Key);
        var alone = await SubjectLoader.LoadSubjectAsync(new FolderSubjectFiles(Base(Path.Combine("samples", "demo-subject"))),
            id: "demo-subject", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(subject.Questions.Select(q => q.Key), alone.Questions.Select(q => q.Key));

        Assert.True(subject.OffersFinalExam);
        var final = subject.BuildFinalExam();
        Assert.NotNull(final);
        Assert.Equal(7, final.Questions.Count);
        Assert.Equal(7, final.Questions.Select(q => q.Id).Distinct().Count());
    }

    [Fact]
    public async Task Without_settings_files_everything_comes_from_names()
    {
        var subject = await Load(new()
        {
            ["10-last/quiz.yaml"] = Quiz("Last", "x"),
            ["2-second/notes.md"] = "# Only notes",
            ["1-first/notes.md"] = "# First",
            ["1-first/b-quiz.yaml"] = Quiz("B", "b"),
            ["1-first/a-quiz.json"] = """{ "questions": [ { "question": "q", "answer": "a" } ] }""",
            ["1-first/img/picture.png"] = "",
            ["images/logo.png"] = "",
            ["extra.yaml"] = Quiz("Extra questions", "e"),
            ["readme.txt"] = "not content",
        });

        // The only problem: a question without an id, whose progress could not be kept reliably.
        Assert.Equal(["1-first/a-quiz.json: 1 question has no 'id'; give every question one so its progress is kept when questions are added or moved."],
            subject.Warnings);
        Assert.Equal("Test", subject.Title);
        // "2" before "10"; "images" has no notes or quizzes, so it is not a topic.
        Assert.Equal(["1-first", "2-second", "10-last", "extra"], subject.Topics.Select(t => t.Id));
        Assert.Equal(["First", "Second", "Last", "Extra questions"], subject.Topics.Select(t => t.Title));

        var first = subject.Topics[0];
        Assert.Equal("# First", first.Notes?.Markdown);
        Assert.Equal(["a-quiz", "b-quiz"], first.Quizzes.Select(q => q.Id));
        Assert.Equal(["A Quiz", "B"], first.Quizzes.Select(q => q.Title)); // a pack without a title is named after its file

        Assert.Empty(subject.Topics[1].Quizzes);
        Assert.Null(subject.Topics[2].Notes);
        Assert.True(subject.OffersFinalExam);
        Assert.Equal(4, subject.BuildFinalExam()!.Questions.Count);
    }

    [Fact]
    public async Task A_broken_quiz_is_skipped_and_the_rest_still_loads()
    {
        var subject = await Load(new()
        {
            ["01-a/notes.md"] = "notes",
            ["01-a/good.yaml"] = Quiz("Good", "g"),
            ["01-a/broken.yaml"] = "title: [unclosed",
            ["01-a/typo.yaml"] = "questions:\n  - {question: q, answer: a, hnit: typo}\n",
        });

        var topic = Assert.Single(subject.Topics);
        Assert.Equal(["good", "typo"], topic.Quizzes.Select(q => q.Id));
        Assert.Contains(subject.Warnings, w => w.StartsWith("01-a/broken.yaml: Invalid YAML", StringComparison.Ordinal) && w.EndsWith("The quiz was skipped.", StringComparison.Ordinal));
        Assert.Contains(subject.Warnings, w => w.StartsWith("01-a/typo.yaml:", StringComparison.Ordinal) && w.Contains("'hnit'"));
    }

    [Fact]
    public async Task Subject_yaml_sets_the_order_and_reports_what_does_not_match()
    {
        var subject = await Load(new()
        {
            ["subject.yaml"] = """
                title: Ordered
                topics:
                  - b
                  - folder: a
                    title: Topic A
                  - missing
                  - b
                  - extra
                finalExam: false
                colour: red
                """,
            ["a/quiz.yaml"] = Quiz("A", "a"),
            ["b/quiz.yaml"] = Quiz("B", "b"),
            ["c/quiz.yaml"] = Quiz("C", "c"),
            ["extra.yaml"] = Quiz("Extra", "e"),
        });

        Assert.Equal("Ordered", subject.Title);
        Assert.Equal(["b", "a", "extra", "c"], subject.Topics.Select(t => t.Id));
        Assert.Equal("Topic A", subject.Topics[1].Title);
        Assert.False(subject.OffersFinalExam);
        Assert.Equal(3, subject.Warnings.Count);
        Assert.Contains("subject.yaml: unknown field 'colour' was ignored.", subject.Warnings);
        Assert.Contains("subject.yaml: 'missing' is listed in 'topics' but was not found.", subject.Warnings);
        Assert.Contains("subject.yaml: 'c' is not listed in 'topics'; it was added at the end.", subject.Warnings);
    }

    [Fact]
    public async Task Topic_yaml_picks_the_notes_and_the_order_of_quizzes()
    {
        var subject = await Load(new()
        {
            ["01-a/topic.yaml"] = "title: Custom\nnotes: lecture.md\nquizzes: [second, first.yaml]\n",
            ["01-a/lecture.md"] = "the lecture",
            ["01-a/other.md"] = "something else",
            ["01-a/first.yaml"] = Quiz("First", "f"),
            ["01-a/second.yaml"] = Quiz("Second", "s"),
        });

        Assert.Empty(subject.Warnings);
        var topic = Assert.Single(subject.Topics);
        Assert.Equal("Custom", topic.Title);
        Assert.Equal("the lecture", topic.Notes?.Markdown);
        Assert.Equal(["second", "first"], topic.Quizzes.Select(q => q.Id)); // topic.yaml itself is not a quiz
    }

    [Fact]
    public async Task Several_markdown_files_without_notes_md_use_the_first_and_say_so()
    {
        var subject = await Load(new()
        {
            ["01-a/b.md"] = "B",
            ["01-a/a.md"] = "A",
        });

        Assert.Equal("A", subject.Topics[0].Notes?.Markdown);
        Assert.Contains(subject.Warnings, w => w.StartsWith("01-a: several .md files", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_broken_or_missing_settings_file_falls_back_to_the_defaults()
    {
        var subject = await Load(new()
        {
            ["subject.yaml"] = "title: [unclosed",
            ["01-a/topic.yaml"] = "notes: nowhere.md",
            ["01-a/notes.md"] = "default notes",
            ["01-a/quiz.yaml"] = Quiz("Q", "q"),
        });

        Assert.Equal("Test", subject.Title);
        Assert.Equal("default notes", subject.Topics[0].Notes?.Markdown);
        Assert.Contains(subject.Warnings, w => w.StartsWith("subject.yaml: Invalid YAML", StringComparison.Ordinal));
        Assert.Contains("01-a/topic.yaml: the notes file 'nowhere.md' was not found.", subject.Warnings);
    }

    [Theory]
    [InlineData("subject.json", """{ "title": "From JSON", "topics": ["b", { "folder": "a" }] }""")]
    [InlineData("subject.xml", """<subject title="From XML"><topic>b</topic><topic folder="a" /></subject>""")]
    public async Task Settings_files_can_be_json_or_xml(string name, string content)
    {
        var subject = await Load(new()
        {
            [name] = content,
            ["a/quiz.yaml"] = Quiz("A", "a"),
            ["b/quiz.yaml"] = Quiz("B", "b"),
        });

        Assert.Empty(subject.Warnings);
        Assert.StartsWith("From ", subject.Title);
        Assert.Equal(["b", "a"], subject.Topics.Select(t => t.Id));
    }

    [Fact]
    public async Task A_library_has_subject_folders_and_loose_question_files()
    {
        var library = await SubjectLoader.LoadLibraryAsync(new MemoryFiles(new()
        {
            ["pack-10.yaml"] = Quiz("Pack ten", "x"),
            ["pack-2.yaml"] = "questions:\n  - {question: q, answer: a}\n",
            ["course/01-a/quiz.yaml"] = Quiz("A", "a"),
            ["empty-folder/picture.png"] = "",
            ["broken.yaml"] = "questions: [",
            ["notes.txt"] = "",
        }), TestContext.Current.CancellationToken);

        Assert.Equal(["course", "pack-2", "pack-10"], library.Subjects.Select(s => s.Id));
        Assert.Equal(["Course", "Pack 2", "Pack ten"], library.Subjects.Select(s => s.Title));

        var loose = library.Subjects[2];
        var topic = Assert.Single(loose.Topics);
        Assert.Equal("Pack ten", Assert.Single(topic.Quizzes).Title);
        Assert.False(loose.OffersFinalExam);

        Assert.Equal(2, library.Warnings.Count);
        Assert.Contains(library.Warnings, w => w.StartsWith("broken.yaml: Invalid YAML", StringComparison.Ordinal));
        Assert.Contains(library.Warnings, w => w.StartsWith("empty-folder: no topics found", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Subjects_in_a_library_get_unique_ids()
    {
        var library = await SubjectLoader.LoadLibraryAsync(new MemoryFiles(new()
        {
            ["demo/01-a/quiz.yaml"] = Quiz("Folder", "a"),
            ["demo.yaml"] = Quiz("Yaml", "y"),
            ["demo.json"] = """{ "questions": [ { "question": "q", "answer": "a" } ] }""",
            ["other.yaml"] = Quiz("Other", "o"),
        }), TestContext.Current.CancellationToken);

        Assert.Equal(["demo", "demo.json", "demo.yaml", "other"], library.Subjects.Select(s => s.Id).Order());
        Assert.Equal("Demo", library.Subjects.Single(s => s.Id == "demo").Title); // the folder keeps its name as id
    }

    [Fact]
    public void A_folder_on_disk_leaves_out_hidden_files()
    {
        var root = Directory.CreateTempSubdirectory("rrl-subject-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, ".git"));
            Directory.CreateDirectory(Path.Combine(root, "01-a"));
            File.WriteAllText(Path.Combine(root, ".git", "config"), "");
            File.WriteAllText(Path.Combine(root, ".hidden.yaml"), "");
            File.WriteAllText(Path.Combine(root, "01-a", "quiz.yaml"), "");

            Assert.Equal(["01-a/quiz.yaml"], new FolderSubjectFiles(root).Paths);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Your_subjects_folder_loads_as_a_library_without_warnings()
    {
        // subjects/ is git-ignored (your own packs), so a fresh clone has nothing to check here.
        var folder = Base("subjects");
        if (!Directory.Exists(folder))
            return;

        var library = await SubjectLoader.LoadLibraryAsync(new FolderSubjectFiles(folder), TestContext.Current.CancellationToken);
        Assert.Empty(library.Warnings);
        Assert.All(library.Subjects, s => Assert.True(s.Warnings.Count == 0, $"{s.Id}: {string.Join("; ", s.Warnings)}"));
        Assert.NotEmpty(library.Subjects);
    }

    [Theory]
    [InlineData("analytic-math-1.yaml", false, "Analytic Math 1")]
    [InlineData("01-basic-terms", true, "Basic Terms")]
    [InlineData("01-basic-terms", false, "01 Basic Terms")]
    [InlineData("2024", true, "2024")]
    [InlineData("lecture.1", false, "Lecture.1")]
    public void Names_are_made_readable(string name, bool dropNumber, string expected) =>
        Assert.Equal(expected, Names.Readable(name, dropNumber));

    // ---- docs/SUBJECTS.md ------------------------------------------------------------------

    [GeneratedRegex(@"```(yaml|xml)\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    public static TheoryData<string, string> DocExamples()
    {
        var text = File.ReadAllText(Base(Path.Combine("docs", "SUBJECTS.md"))).Replace("\r\n", "\n");
        var data = new TheoryData<string, string>();
        foreach (Match m in CodeBlock().Matches(text))
        {
            var body = m.Groups[2].Value;
            var kind = body.StartsWith("# topic.yaml", StringComparison.Ordinal) ? "topic" : "subject";
            data.Add(kind + "." + m.Groups[1].Value, body);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(DocExamples))]
    public void The_guide_examples_have_no_unknown_fields(string fileName, string content)
    {
        var warnings = new List<string>();
        if (fileName.StartsWith("topic", StringComparison.Ordinal))
            Assert.NotNull(SubjectManifests.ReadTopic(content, fileName, warnings).Title);
        else
            Assert.NotNull(SubjectManifests.ReadSubject(content, fileName, warnings).Title);
        Assert.Empty(warnings);
    }

    [Fact]
    public void The_guide_has_subject_and_topic_examples() =>
        Assert.Equal(["subject.xml", "subject.yaml", "topic.yaml"], DocExamples().Select(row => row.Data.Item1).Order());
}
