using System.Text;
using RepeatRepeatLearn.Core.Loading;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Notes;

namespace RepeatRepeatLearn.Core.Tests;

public class NotesTests
{
    [Fact]
    public void Markdown_becomes_blocks()
    {
        var doc = NotesParser.Parse("""
            # Štatistika

            Text with **bold**, *italic*, `code`, ~~gone~~, H~2~O and x^2^ and a [link](https://example.com).
            A soft break.\
            A hard break.

            - one
            - two
              1. nested

            3. three
            4. four

            > quoted

            ```
            code block
            ```

            ---

            ![Graf](graf.png)
            """);

        Assert.Collection(doc.Blocks,
            b => Assert.Equal("Štatistika", Assert.IsType<NotesHeading>(b).Text),
            b =>
            {
                var p = Assert.IsType<NotesParagraph>(b);
                Assert.Contains(new NotesText("bold", NotesTextStyle.Bold), p.Content);
                Assert.Contains(new NotesText("italic", NotesTextStyle.Italic), p.Content);
                Assert.Contains(new NotesText("code", NotesTextStyle.Code), p.Content);
                Assert.Contains(new NotesText("gone", NotesTextStyle.Strike), p.Content);
                Assert.Contains(new NotesText("2", NotesTextStyle.Subscript), p.Content);
                Assert.Contains(new NotesText("2", NotesTextStyle.Superscript), p.Content);
                Assert.Equal("https://example.com", p.Content.OfType<NotesLink>().Single().Url);
                Assert.Single(p.Content.OfType<NotesLineBreak>());
                Assert.Contains("A soft break.", NotesInline.PlainText(p.Content));
            },
            b =>
            {
                var list = Assert.IsType<NotesList>(b);
                Assert.False(list.Ordered);
                Assert.Equal(2, list.Items.Count);
                Assert.IsType<NotesList>(list.Items[1][1]); // the nested list belongs to "two"
            },
            b => Assert.Equal((true, 3), (Assert.IsType<NotesList>(b).Ordered, ((NotesList)b).Start)),
            b => Assert.IsType<NotesQuote>(b),
            b => Assert.Equal("code block", Assert.IsType<NotesCode>(b).Code),
            b => Assert.IsType<NotesRule>(b),
            b => Assert.Equal(new NotesImage("graf.png", "Graf"), Assert.Single(Assert.IsType<NotesParagraph>(b).Content)));
    }

    [Fact]
    public void Tables_and_formulas_are_read()
    {
        var doc = NotesParser.Parse("""
            Mean: $\bar{x} = \frac{1}{n}\sum x_i$.

            $$
            s^2 = \frac{1}{n}\sum (x_i - \bar{x})^2
            $$

            | Value | Count |
            | ----- | ----: |
            | **a** | 2     |
            """);

        var formula = Assert.IsType<NotesParagraph>(doc.Blocks[0]).Content.OfType<NotesFormula>().Single();
        Assert.Equal(@"\bar{x} = \frac{1}{n}\sum x_i", formula.Latex);
        Assert.Equal(@"s^2 = \frac{1}{n}\sum (x_i - \bar{x})^2", Assert.IsType<NotesMath>(doc.Blocks[1]).Latex);

        var table = Assert.IsType<NotesTable>(doc.Blocks[2]);
        Assert.True(table.HasHeader);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal([NotesAlignment.Default, NotesAlignment.Right], table.Alignments);
        Assert.Equal(new NotesText("a", NotesTextStyle.Bold), Assert.Single(table.Rows[1][0]));
    }

    [Fact]
    public void Html_is_shown_as_text()
    {
        var doc = NotesParser.Parse("<b>not bold</b> & <script>x</script>");
        Assert.Equal("<b>not bold</b> & <script>x</script>", NotesInline.PlainText(Assert.IsType<NotesParagraph>(Assert.Single(doc.Blocks)).Content));
    }

    [Fact]
    public void Headings_get_unique_anchors_and_can_be_found_by_anchor_or_text()
    {
        var doc = NotesParser.Parse("# Medián a modus\n\n## Príklad\n\n## Príklad\n\n## ???\n");

        Assert.Equal(["median-a-modus", "priklad", "priklad-2", "section"], doc.Headings.Select(h => h.Anchor));
        Assert.Same(doc.Headings[0], doc.FindHeading("median-a-modus"));
        Assert.Same(doc.Headings[0], doc.FindHeading("#Medián a modus"));
        Assert.Same(doc.Headings[2], doc.FindHeading("priklad-2"));
        Assert.Null(doc.FindHeading("nowhere"));
    }

    [Theory]
    [InlineData("No formula here.", null)]
    [InlineData("It costs $5 and $10.", null)]
    [InlineData("A lone $ sign.", null)]
    [InlineData("Square: $x^2$!", "Square: |[x^2]|!")]
    [InlineData("$$\\frac{a}{b}$$", "[[\\frac{a}{b}]]")]
    [InlineData("Price \\$5, area $\\pi r^2$", "Price $5, area |[\\pi r^2]")]
    [InlineData("Not $ x$ but $y$", "Not $ x$ but |[y]")]
    public void Formulas_in_question_texts(string text, string? expected)
    {
        var parts = MathText.Split(text);
        if (expected is null)
        {
            Assert.Null(parts);
            return;
        }

        var shown = string.Join("|", parts!.Select(p => p switch
        {
            NotesText t => t.Text,
            NotesFormula { Display: true } f => $"[[{f.Latex}]]",
            NotesFormula f => $"[{f.Latex}]",
            _ => "?",
        }));
        Assert.Equal(expected, shown);
    }

    // ---- Links from questions to notes, pictures ------------------------------------------------

    private sealed class MemoryFiles(Dictionary<string, string> files) : ISubjectFiles
    {
        public IReadOnlyList<string> Paths { get; } = files.Keys.ToList();

        public Task<Stream> OpenAsync(string path, CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(files[path])));
    }

    private static Task<Subject> LoadCourse() => SubjectLoader.LoadSubjectAsync(new MemoryFiles(new()
    {
        ["course/01-stats/notes.md"] = "# Stats\n\n## Medián\n\ntext\n\n![graf](img/graf.png)\n",
        ["course/01-stats/img/graf.png"] = "png",
        ["course/01-stats/quiz.yaml"] = """
            questions:
              - {id: a, question: q, answer: a, see: median}
              - {id: b, question: q, answer: a, see: "02-water#boiling"}
              - {id: c, question: q, answer: a}
              - {id: d, question: q, answer: a, see: "nowhere"}
              - {id: e, question: q, answer: a, see: "Water"}
            """,
        ["course/02-water/notes.md"] = "# Water\n\n## Boiling\n",
        ["course/03-no-notes/quiz.yaml"] = "questions:\n  - {id: z, question: q, answer: a}\n",
        ["shared.png"] = "outside",
    }), "course", cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_question_leads_to_the_notes_that_explain_it()
    {
        var subject = await LoadCourse();
        var questions = subject.Topics[0].Quizzes[0].Pack.Questions.ToDictionary(q => q.Id);
        var water = subject.Topics[1];

        Assert.Equal(("01-stats", "median"), Where(subject.NotesFor(questions["a"])));
        Assert.Equal(("02-water", "boiling"), Where(subject.NotesFor(questions["b"])));
        Assert.Equal(("01-stats", null), Where(subject.NotesFor(questions["c"])));   // no "see": its own topic's notes
        Assert.Equal(("01-stats", null), Where(subject.NotesFor(questions["d"])));   // a broken "see" falls back the same way
        Assert.Equal(("02-water", null), Where(subject.NotesFor(questions["e"])));   // a topic by its title
        Assert.Null(subject.NotesFor(subject.Topics[2].Quizzes[0].Pack.Questions[0])); // that topic has no notes

        // A broken link is reported to the author.
        Assert.Equal(["course/01-stats/quiz.yaml: question 'd': 'see: nowhere' does not lead to any notes (no topic with notes or heading of that name)."],
            subject.Warnings);

        // The final exam's questions still know their topic.
        var final = subject.BuildFinalExam()!;
        Assert.Equal(("02-water", "boiling"), Where(subject.NotesFor(final.Questions.Single(q => q.Id == "b"))));
        _ = water;
    }

    private static (string, string?) Where(NotesTarget? target) => (target!.Topic.Id, target.Heading?.Anchor);

    [Fact]
    public async Task Pictures_are_found_next_to_the_notes()
    {
        var subject = await LoadCourse();
        var notes = subject.Topics[0].Notes!;

        var open = subject.OpenNotesFile(notes, "img/graf.png");
        Assert.NotNull(open);
        using (var reader = new StreamReader(await open))
            Assert.Equal("png", await reader.ReadToEndAsync(TestContext.Current.CancellationToken));

        Assert.NotNull(subject.OpenNotesFile(notes, "./img/../img/graf.png"));
        Assert.Null(subject.OpenNotesFile(notes, "missing.png"));
        Assert.Null(subject.OpenNotesFile(notes, "../../shared.png"));          // outside the subject
        Assert.Null(subject.OpenNotesFile(notes, "https://example.com/a.png")); // web pictures are not fetched
        Assert.Null(SubjectLoader.FromPack(subject.Topics[2].Quizzes[0].Pack, "x.yaml").OpenNotesFile(notes, "img/graf.png"));
    }

    [Fact]
    public void The_see_field_is_read_from_question_files()
    {
        var pack = PackLoader.Parse("questions:\n  - {question: q, options: [a, b], answer: a, see: 'notes#median'}\n", "t.yaml");
        Assert.Empty(pack.Warnings);
        Assert.Equal("notes#median", pack.Questions[0].See);
    }
}
