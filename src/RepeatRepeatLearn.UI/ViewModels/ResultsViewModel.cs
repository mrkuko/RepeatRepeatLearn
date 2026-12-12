using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.Core.Study;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>The end of an exam: score, every question with its answer, and what to do next.</summary>
public sealed partial class ResultsViewModel : ViewModelBase
{
    private readonly StudyCourse _course;
    private readonly Exam _exam;
    private readonly Action<Exam> _startExam;
    private readonly Action _home;
    private readonly string? _title;

    /// <param name="title">Shown above the score; default: the pack's title.</param>
    /// <param name="homeLabel">The button that leaves the results, e.g. "Back to topic" when the exam was started there.</param>
    public ResultsViewModel(StudyCourse course, Exam exam, Action<Exam> startExam, Action home,
        string? title = null, string homeLabel = "Back to Library")
    {
        _course = course;
        _exam = exam;
        _startExam = startExam;
        _home = home;
        _title = title;
        HomeLabel = homeLabel;
        Items = exam.Items.Select((item, i) => new ResultItemViewModel(item, i + 1)).ToList();
    }

    public string PackTitle => _title ?? _course.Pack.Title;

    public string HomeLabel { get; }
    public string ExamTitle => _exam.Title;

    public IReadOnlyList<ResultItemViewModel> Items { get; }

    public int CorrectCount => _exam.CorrectCount;
    public int WrongCount => _exam.WrongCount;
    public int RevealedCount => _exam.RevealedCount;
    public int UnansweredCount => _exam.UnansweredCount;
    public bool HasWrong => WrongCount > 0;
    public bool HasRevealed => RevealedCount > 0;
    public bool HasUnanswered => UnansweredCount > 0;

    public string ScoreText => $"{Math.Round(_exam.ScorePercent)} %";
    public string ScoreDetail => $"{CorrectCount} of {_exam.Items.Count} right on the first try";
    public double ScorePercent => _exam.ScorePercent;

    public string Verdict => _exam.ScorePercent switch
    {
        100 => "Perfect! Everything right.",
        >= 90 => "Excellent work.",
        >= 70 => "Good. Repeat the mistakes to make it stick.",
        >= 50 => "Getting there. Another round will help.",
        _ => "Keep going: repetition is how it sticks.",
    };

    public int MistakeCount => _exam.Items.Count - CorrectCount;
    public bool HasMistakes => MistakeCount > 0;
    public string RepeatMistakesLabel => $"Repeat mistakes ({MistakeCount})";

    public string NextExamLabel => _course.HasNextExam
        ? $"Next exam ({_course.ExamIndex + 2} of {_course.ExamCount})"
        : _course.ExamCount > 1 ? "Start a new round" : "New exam (new order)";

    [RelayCommand]
    private void Repeat() => _startExam(_course.RepeatExam());

    [RelayCommand(CanExecute = nameof(HasMistakes))]
    private void RepeatMistakes() => _startExam(_course.RepeatMistakes());

    [RelayCommand]
    private void NextExam() => _startExam(_course.NextExam());

    [RelayCommand]
    private void Home() => _home();
}

public sealed class ResultItemViewModel(ExamItem item, int number)
{
    public int Number { get; } = number;
    public string Question => item.Question.Text;
    public Outcome Outcome => item.Outcome;

    public bool IsCorrect => Outcome == Outcome.Correct;
    public bool IsWrong => Outcome == Outcome.Wrong;
    public bool IsRevealed => Outcome == Outcome.Revealed;
    public bool IsUnanswered => Outcome == Outcome.Unanswered;

    public string OutcomeText => Outcome switch
    {
        Outcome.Correct => item.HintUsed ? "Correct (with a hint)" : "Correct",
        Outcome.Wrong => (item.SolvedLater ? "Wrong at first, then solved" : "Wrong") + (item.HintUsed ? " · hint used" : ""),
        Outcome.Revealed => "Didn't know – answer shown",
        _ => "Not answered",
    };

    public string? GivenAnswer => string.IsNullOrEmpty(item.GivenAnswer) ? null : item.GivenAnswer;
    public bool HasGivenAnswer => GivenAnswer is not null && !IsCorrect && item.Question.Type != Core.Model.QuestionType.Flashcard;
    public string CorrectAnswer => item.Question.CorrectAnswerText;
    public bool ShowCorrectAnswer => !IsCorrect;
    public string? Explanation => item.Question.Explanation;
    public bool HasExplanation => !IsCorrect && !string.IsNullOrWhiteSpace(item.Question.Explanation);
}
