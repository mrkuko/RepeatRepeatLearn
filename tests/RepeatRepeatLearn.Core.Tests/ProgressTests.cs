using RepeatRepeatLearn.Core.Loading;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Progress;

namespace RepeatRepeatLearn.Core.Tests;

public class ProgressTests
{
    private DateTime _now = new(2026, 12, 1, 10, 0, 0);

    private ProgressBook Book() => new(clock: () => _now);

    private static IReadOnlyList<Question> Questions(string file = "pack.yaml") => PackLoader.Parse("""
        questions:
          - {id: a, question: q, answer: x}
          - {id: b, question: q, answer: x}
          - {id: c, question: q, answer: x}
        """, file).Questions;

    [Fact]
    public void Right_answers_move_a_question_up_and_further_away()
    {
        var book = Book();
        var q = Questions()[0];
        Assert.Null(book.Get(q));
        Assert.False(book.IsDue(q)); // a new question is not "due", it is new

        book.Record(q, correct: true);
        Assert.Equal((1, new DateOnly(2026, 12, 2)), (book.Get(q)!.Box, book.Get(q)!.Due));

        _now = _now.AddDays(1);
        Assert.True(book.IsDue(q));
        book.Record(q, correct: true);
        Assert.Equal((2, new DateOnly(2026, 12, 4)), (book.Get(q)!.Box, book.Get(q)!.Due));
        Assert.False(book.IsDue(q));

        _now = _now.AddDays(2);
        book.Record(q, correct: true);
        Assert.Equal(3, book.Get(q)!.Box);
        Assert.True(book.IsMastered(q));

        // The top box stays the top box.
        for (var i = 0; i < 5; i++)
        {
            _now = _now.AddDays(20);
            book.Record(q, correct: true);
        }
        Assert.Equal((ProgressBook.MaxBox, 8, 8, 0), (book.Get(q)!.Box, book.Get(q)!.Seen, book.Get(q)!.Right, book.Get(q)!.Wrong));
    }

    [Fact]
    public void A_wrong_answer_starts_again_from_box_one()
    {
        var book = Book();
        var q = Questions()[0];
        book.Record(q, true);
        _now = _now.AddDays(1);
        book.Record(q, true);

        book.Record(q, correct: false);
        var p = book.Get(q)!;
        Assert.Equal((1, new DateOnly(2026, 12, 3), 1), (p.Box, p.Due, p.Wrong));
        Assert.False(book.IsMastered(q));
    }

    [Fact]
    public void Repeating_on_the_same_day_counts_as_practice_but_does_not_move_up()
    {
        var book = Book();
        var q = Questions()[0];
        book.Record(q, true);
        book.Record(q, true);
        book.Record(q, true);

        var p = book.Get(q)!;
        Assert.Equal((1, 3, 3), (p.Box, p.Seen, p.Right));
        Assert.Equal(new DateOnly(2026, 12, 2), p.Due);
    }

    [Fact]
    public void Summary_due_questions_and_weak_spots()
    {
        var book = Book();
        var (a, b, c) = (Questions()[0], Questions()[1], Questions()[2]);
        book.Record(a, false);           // wrong once
        book.Record(b, true);            // right once
        book.Record(b, false);           // then wrong: 1 of 2 wrong
        _now = _now.AddDays(5);

        var summary = book.Summarize([a, b, c, a]); // "a" twice counts once
        Assert.Equal(new ProgressSummary(Total: 3, Seen: 2, Mastered: 0, Due: 2), summary);
        Assert.Equal(0, summary.MasteredShare);

        Assert.Equal(["a", "b"], book.DueQuestions([c, b, a]).Select(q => q.Id).Order());
        Assert.Equal(["a", "b"], book.WeakSpots([c, b, a], max: 10).Select(q => q.Id)); // a: 100 % wrong, b: 50 %
        Assert.Equal(["a"], book.WeakSpots([a, b, c], max: 1).Select(q => q.Id));
    }

    [Fact]
    public void Reset_forgets_questions_and_topics()
    {
        var book = Book();
        var qs = Questions();
        book.Record(qs[0], true);
        book.Record(qs[1], true);
        Assert.True(book.MarkNotesRead("course/01"));
        Assert.False(book.MarkNotesRead("course/01")); // nothing new to save

        book.Reset([qs[0]], ["course/01"]);
        Assert.Null(book.Get(qs[0]));
        Assert.NotNull(book.Get(qs[1]));
        Assert.False(book.NotesRead("course/01"));
    }

    [Fact]
    public void A_question_keeps_its_key_in_a_merged_pool()
    {
        // The same id in two files: merging renames one, but progress must still find both under their own keys.
        var merged = QuestionPack.Merge([PackLoader.Parse("questions: [{id: a, question: q, answer: x}]", "one.yaml"),
                                         PackLoader.Parse("questions: [{id: a, question: q, answer: x}]", "two.yaml")]);
        Assert.NotEqual(merged.Questions[0].Id, merged.Questions[1].Id);
        Assert.Equal(["one.yaml#a", "two.yaml#a"], merged.Questions.Select(q => q.Key));

        var book = Book();
        book.Record(merged.Questions[1], true);
        Assert.NotNull(book.Get(PackLoader.Parse("questions: [{id: a, question: q, answer: x}]", "two.yaml").Questions[0]));
    }

    [Fact]
    public void Generated_ids_are_marked()
    {
        var pack = PackLoader.Parse("questions: [{id: a, question: q, answer: x}, {question: q, answer: x}]", "p.yaml");
        Assert.Equal([false, true], pack.Questions.Select(q => q.HasGeneratedId));
    }
}
