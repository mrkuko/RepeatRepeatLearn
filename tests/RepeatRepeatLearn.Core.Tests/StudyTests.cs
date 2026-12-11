using RepeatRepeatLearn.Core.Loading;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Study;

namespace RepeatRepeatLearn.Core.Tests;

public class StudyTests
{
    private static QuestionPack Numbers(int count) => new()
    {
        Title = "numbers",
        Questions = Enumerable.Range(1, count)
            .Select(i => new Question { Id = $"q{i}", Type = QuestionType.Text, Text = $"{i}?", Answers = [$"{i}"] })
            .ToList(),
    };

    private static IEnumerable<string> Ids(Exam exam) => exam.Items.Select(i => i.Question.Id);

    [Fact]
    public void In_order_exams_are_consecutive_slices_then_a_new_round_starts()
    {
        var course = new StudyCourse(Numbers(5), new StudyOptions { ShuffleQuestions = false, QuestionsPerExam = 2 });

        Assert.Equal(3, course.ExamCount);
        Assert.Equal(["q1", "q2"], Ids(course.Current));
        Assert.Equal(["q3", "q4"], Ids(course.NextExam()));
        Assert.Equal(["q5"], Ids(course.NextExam()));
        Assert.False(course.HasNextExam);

        Assert.Equal(["q1", "q2"], Ids(course.NextExam()));
        Assert.Equal(2, course.Round);
    }

    [Fact]
    public void A_pack_with_shuffle_false_keeps_its_order_even_when_mixing_is_on()
    {
        var pack = PackLoader.Parse("""
            title: Glossary
            shuffle: false
            questions:
              - {id: a, question: first, answer: "1"}
              - {id: b, question: second, answer: "2"}
              - {id: c, question: third, answer: "3"}
            """, "glossary.yaml");
        Assert.True(pack.KeepOrder);
        Assert.False(PackLoader.Parse("questions: [{question: q, answer: a}]", "t.yaml").KeepOrder);

        var options = new StudyOptions { ShuffleQuestions = true, QuestionsPerExam = 0 };
        for (var seed = 0; seed < 20; seed++)
        {
            var course = new StudyCourse(pack, options, new Random(seed));
            Assert.Equal(["a", "b", "c"], Ids(course.Current));
            Assert.Equal(["a", "b", "c"], Ids(course.RepeatExam()));
        }
    }

    [Fact]
    public void Zero_questions_per_exam_means_the_whole_pool()
    {
        var course = new StudyCourse(Numbers(7), new StudyOptions { QuestionsPerExam = 0 });
        Assert.Equal(1, course.ExamCount);
        Assert.Equal(7, course.Current.Items.Count);
        Assert.Equal("All questions", course.Current.Title);
    }

    [Fact]
    public void Shuffled_round_still_covers_every_question_once()
    {
        var course = new StudyCourse(Numbers(20), new StudyOptions { QuestionsPerExam = 6 }, new Random(1));
        var seen = new List<string>(Ids(course.Current));
        while (course.HasNextExam)
            seen.AddRange(Ids(course.NextExam()));

        Assert.Equal(20, seen.Count);
        Assert.Equal(20, seen.Distinct().Count());
        Assert.NotEqual(Enumerable.Range(1, 20).Select(i => $"q{i}"), seen);
    }

    [Fact]
    public void Repeat_mistakes_keeps_only_wrong_revealed_and_unanswered()
    {
        var course = new StudyCourse(Numbers(4), new StudyOptions { ShuffleQuestions = false, QuestionsPerExam = 0 });
        var items = course.Current.Items;
        items[0].RecordAttempt(true, "1");
        items[1].RecordAttempt(false, "x");
        items[2].Reveal();
        // items[3] left unanswered

        Assert.Equal(25, course.Current.ScorePercent);
        var repeat = course.RepeatMistakes();
        Assert.Equal(["q2", "q3", "q4"], Ids(repeat));

        // "Repeat" after "repeat mistakes" repeats the same reduced set.
        Assert.Equal(["q2", "q3", "q4"], Ids(course.RepeatExam()));
    }

    [Fact]
    public void Only_the_first_attempt_counts()
    {
        var course = new StudyCourse(Numbers(1), new StudyOptions());
        var item = course.Current.Items[0];
        item.RecordAttempt(false, "wrong");
        item.RecordAttempt(true, "1");

        Assert.Equal(Outcome.Wrong, item.Outcome);
        Assert.Equal("wrong", item.GivenAnswer);
        Assert.True(item.SolvedLater);
        Assert.Equal(2, item.Attempts);
    }

    [Fact]
    public void Match_columns_are_always_mixed_but_true_false_options_are_not()
    {
        var pack = PackLoader.Parse("""
            questions:
              - { question: m, pairs: { a: 1, b: 2, c: 3 } }
              - { type: truefalse, question: t, answer: true }
            """, "t.yaml");
        for (var seed = 0; seed < 20; seed++)
        {
            var course = new StudyCourse(pack, new StudyOptions { ShuffleQuestions = false, ShuffleOptions = true }, new Random(seed));
            Assert.NotEqual([0, 1, 2], course.Current.Items[0].RightOrder);
            Assert.Equal([0, 1], course.Current.Items[1].OptionOrder);
        }
    }

    [Theory]
    [InlineData("Bratislava", true)]
    [InlineData("  bratislava ", true)]
    [InlineData("BRATISLAVA", true)]
    [InlineData("Bratislav", false)]
    [InlineData("", false)]
    public void Text_answers_ignore_case_and_outer_spaces(string typed, bool expected)
    {
        var q = new Question { Id = "c", Type = QuestionType.Text, Text = "?", Answers = ["Bratislava"] };
        Assert.Equal(expected, AnswerChecker.CheckText(q, typed));
    }

    [Fact]
    public void Case_sensitive_answers_compare_case_and_collapse_inner_spaces()
    {
        var q = new Question { Id = "c", Type = QuestionType.Text, Text = "?", Answers = ["H2O", "New  York"], CaseSensitive = true };
        Assert.True(AnswerChecker.CheckText(q, "H2O"));
        Assert.False(AnswerChecker.CheckText(q, "h2o"));
        Assert.True(AnswerChecker.CheckText(q, "New York"));
    }

    [Fact]
    public void Choice_needs_exactly_the_correct_set()
    {
        var q = new Question { Id = "c", Type = QuestionType.Multiple, Text = "?", Options = ["a", "b", "c"], CorrectOptions = new HashSet<int> { 0, 2 } };
        Assert.True(AnswerChecker.CheckChoice(q, [2, 0]));
        Assert.False(AnswerChecker.CheckChoice(q, [0]));
        Assert.False(AnswerChecker.CheckChoice(q, [0, 1, 2]));
    }

    [Fact]
    public void Match_is_checked_per_pair_by_text()
    {
        var q = new Question
        {
            Id = "m", Type = QuestionType.Match, Text = "?",
            Pairs = [new("cat", "animal"), new("dog", "animal"), new("rose", "plant")],
        };
        Assert.Equal([true, true, false], AnswerChecker.CheckMatch(q, ["animal", "animal", null]));
    }
}
