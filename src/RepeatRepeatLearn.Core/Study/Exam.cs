using RepeatRepeatLearn.Core.Model;

namespace RepeatRepeatLearn.Core.Study;

/// <summary>How a question in an exam ended up.</summary>
public enum Outcome
{
    /// <summary>Not answered (the exam was ended early).</summary>
    Unanswered,

    /// <summary>Right on the first attempt.</summary>
    Correct,

    /// <summary>Wrong on the first attempt (it may have been solved on a later try).</summary>
    Wrong,

    /// <summary>The learner chose "I don't know" and the answer was shown.</summary>
    Revealed,
}

/// <summary>Which settings control how questions are presented.</summary>
public sealed record StudyOptions
{
    /// <summary>Mix the question pool instead of going through it in file order.</summary>
    public bool ShuffleQuestions { get; init; } = true;

    /// <summary>Show the options of choice questions in random order.</summary>
    public bool ShuffleOptions { get; init; } = true;

    /// <summary>How many questions one exam has; 0 means the whole pool.</summary>
    public int QuestionsPerExam { get; init; } = 10;

    /// <summary>After answering, show the correct answer right away (otherwise you may try again).</summary>
    public bool ShowCorrectAnswer { get; init; } = true;

    /// <summary>Offer the question's hint before answering.</summary>
    public bool HintsEnabled { get; init; } = true;

    /// <summary>
    /// Size of questions and notes compared with normal (1). A display setting rather than an exam one, kept here so it is
    /// saved with the other settings.
    /// </summary>
    public double TextScale { get; init; } = 1.0;
}

/// <summary>A question as it appears in one exam: display order and the learner's result.</summary>
public sealed class ExamItem
{
    internal ExamItem(Question question, IReadOnlyList<int> optionOrder, IReadOnlyList<int> rightOrder)
    {
        Question = question;
        OptionOrder = optionOrder;
        RightOrder = rightOrder;
    }

    public Question Question { get; }

    /// <summary>Display position → index into <see cref="Question.Options"/>.</summary>
    public IReadOnlyList<int> OptionOrder { get; }

    /// <summary>Display position → index into <see cref="Question.Pairs"/>, for the right-hand column of a match question.</summary>
    public IReadOnlyList<int> RightOrder { get; }

    /// <summary>Result of the first attempt; later tries do not change it.</summary>
    public Outcome Outcome { get; private set; }

    /// <summary>What the learner answered on the first attempt, for the results list.</summary>
    public string? GivenAnswer { get; private set; }

    public int Attempts { get; private set; }

    /// <summary>A later attempt was right after a wrong first one.</summary>
    public bool SolvedLater { get; private set; }

    public bool HintUsed { get; set; }

    public bool IsAnswered => Outcome != Outcome.Unanswered;

    /// <summary>Records an attempt. Only the first one decides <see cref="Outcome"/>.</summary>
    public void RecordAttempt(bool correct, string givenAnswer)
    {
        Attempts++;
        if (Outcome == Outcome.Unanswered)
        {
            Outcome = correct ? Outcome.Correct : Outcome.Wrong;
            GivenAnswer = givenAnswer;
        }
        else if (correct)
        {
            SolvedLater = true;
        }
    }

    /// <summary>"I don't know": counts as not known unless already answered.</summary>
    public void Reveal()
    {
        if (Outcome == Outcome.Unanswered)
            Outcome = Outcome.Revealed;
    }
}

/// <summary>One run through a list of questions.</summary>
public sealed class Exam
{
    internal Exam(string title, IReadOnlyList<ExamItem> items)
    {
        Title = title;
        Items = items;
    }

    /// <summary>For display, e.g. "Exam 2 of 5" or "Mistakes from exam 2".</summary>
    public string Title { get; }

    public IReadOnlyList<ExamItem> Items { get; }

    public int CorrectCount => Items.Count(i => i.Outcome == Outcome.Correct);
    public int WrongCount => Items.Count(i => i.Outcome == Outcome.Wrong);
    public int RevealedCount => Items.Count(i => i.Outcome == Outcome.Revealed);
    public int UnansweredCount => Items.Count(i => i.Outcome == Outcome.Unanswered);

    /// <summary>Correct answers as a percentage of all questions in the exam.</summary>
    public double ScorePercent => Items.Count == 0 ? 0 : CorrectCount * 100.0 / Items.Count;

    /// <summary>Questions that were not answered right on the first attempt.</summary>
    public IReadOnlyList<Question> Mistakes =>
        Items.Where(i => i.Outcome != Outcome.Correct).Select(i => i.Question).ToList();
}
