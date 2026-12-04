using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.Core.Study;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>An exam in progress: one question at a time, with progress and score.</summary>
public sealed partial class QuizViewModel : ViewModelBase
{
    private readonly Exam _exam;
    private readonly StudyOptions _options;
    private readonly Action<Exam> _finished;

    public QuizViewModel(Exam exam, StudyOptions options, string packTitle, Action<Exam> finished)
    {
        _exam = exam;
        _options = options;
        _finished = finished;
        PackTitle = packTitle;
        Current = CreateQuestion(0);
    }

    public string PackTitle { get; }
    public string ExamTitle => _exam.Title;
    public int Total => _exam.Items.Count;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProgressText), nameof(Progress), nameof(IsLast), nameof(NextLabel))]
    public partial int Index { get; set; }

    [ObservableProperty]
    public partial QuestionViewModel Current { get; set; }

    public string ProgressText => $"Question {Index + 1} of {Total}";

    /// <summary>Percent of the exam done, counting the current question once it is answered.</summary>
    public double Progress => 100.0 * (Index + (Current?.IsFinished == true ? 1 : 0)) / Total;

    public string ScoreText => $"{_exam.CorrectCount} correct · {_exam.WrongCount + _exam.RevealedCount} to repeat";

    public bool IsLast => Index == Total - 1;
    public string NextLabel => IsLast ? "See results" : "Next question";

    [RelayCommand]
    private void Next()
    {
        if (!Current.IsFinished)
            return;
        if (IsLast)
        {
            _finished(_exam);
            return;
        }
        Current = CreateQuestion(Index + 1);
        Index++;
    }

    /// <summary>Stops the exam early; unanswered questions count as mistakes.</summary>
    [RelayCommand]
    private void EndExam() => _finished(_exam);

    /// <summary>Enter: check the answer, or go on once it has been checked.</summary>
    [RelayCommand]
    private void Primary()
    {
        if (Current.IsFinished)
            Next();
        else
            Current.PrimaryAction();
    }

    /// <summary>Number keys select options of choice questions.</summary>
    [RelayCommand]
    private void ChooseOption(string? number)
    {
        if (Current is ChoiceQuestionViewModel choice && int.TryParse(number, out var n))
            choice.Toggle(n);
    }

    private QuestionViewModel CreateQuestion(int index)
    {
        var question = QuestionViewModel.Create(_exam.Items[index], _options);
        question.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(QuestionViewModel.State))
                OnPropertyChanged(nameof(Progress));
        };
        question.Answered += (_, _) => OnPropertyChanged(nameof(ScoreText));
        return question;
    }
}
