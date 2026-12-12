using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Study;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>An exam in progress: one question at a time, with progress and score.</summary>
public sealed partial class QuizViewModel : ViewModelBase
{
    private readonly Exam _exam;
    private readonly StudyOptions _options;
    private readonly Action<Exam> _finished;
    private readonly Func<Question, NotesTarget?>? _notesFor;
    private readonly Action<NotesTarget>? _readNotes;
    private readonly Action<ExamItem>? _answered;
    private readonly HashSet<ExamItem> _reported = [];

    /// <param name="notesFor">Where the notes explain a question (exams started from a subject); null: no "Read in notes".</param>
    /// <param name="readNotes">Opens the notes at that place.</param>
    /// <param name="answered">Called once per question, when its first answer decided the outcome (for learning progress).</param>
    public QuizViewModel(Exam exam, StudyOptions options, string packTitle, Action<Exam> finished,
        Func<Question, NotesTarget?>? notesFor = null, Action<NotesTarget>? readNotes = null, Action<ExamItem>? answered = null)
    {
        _answered = answered;
        _exam = exam;
        _options = options;
        _finished = finished;
        _notesFor = notesFor;
        _readNotes = readNotes;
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
    [NotifyPropertyChangedFor(nameof(CanReadNotes))]
    public partial QuestionViewModel Current { get; set; }

    /// <summary>After answering: the question's topic has notes to read about it.</summary>
    public bool CanReadNotes => Current.IsFinished && _readNotes is not null && _notesFor?.Invoke(Current.Question) is not null;

    /// <summary>"Read in notes": opens the topic's notes where they explain the current question; the exam waits on the Study page.</summary>
    [RelayCommand]
    private void ReadNotes()
    {
        if (_notesFor?.Invoke(Current.Question) is { } target)
            _readNotes?.Invoke(target);
    }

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
            {
                OnPropertyChanged(nameof(Progress));
                OnPropertyChanged(nameof(CanReadNotes));
            }
        };
        question.Answered += (_, _) =>
        {
            OnPropertyChanged(nameof(ScoreText));
            // Only the first answer counts: "Try again" after a wrong one does not make the question known.
            if (question.Item.IsAnswered && _reported.Add(question.Item))
                _answered?.Invoke(question.Item);
        };
        return question;
    }
}
