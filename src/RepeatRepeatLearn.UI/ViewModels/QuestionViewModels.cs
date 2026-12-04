using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Study;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>Where the learner is with the question on screen.</summary>
public enum AnswerState { Answering, Correct, Wrong, Revealed }

/// <summary>
/// One question on screen. The shared part (question text, hint, check / reveal, feedback,
/// explanation) lives here; each question type adds its own way of answering.
/// </summary>
public abstract partial class QuestionViewModel : ViewModelBase
{
    protected QuestionViewModel(ExamItem item, StudyOptions options)
    {
        Item = item;
        Options = options;
    }

    public ExamItem Item { get; }
    protected StudyOptions Options { get; }
    public Question Question => Item.Question;

    /// <summary>Raised when the question gets its (first or later) result, so the exam can update its counters.</summary>
    public event EventHandler? Answered;

    public string Text => Question.Text;
    public abstract string Instruction { get; }

    /// <summary>False for flashcards, which use "Show answer" / "I knew it" instead of "Check".</summary>
    public virtual bool UsesCheckButton => true;

    // ---- State ---------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAnswering), nameof(IsFinished), nameof(IsCorrect), nameof(IsWrong),
        nameof(IsRevealed), nameof(FeedbackTitle), nameof(FeedbackDetail), nameof(CanTryAgain), nameof(ShowCheckButtons),
        nameof(ShowHintButton))]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand), nameof(RevealCommand), nameof(TryAgainCommand), nameof(ShowSolutionCommand))]
    public partial AnswerState State { get; set; }

    /// <summary>The correct answer is visible (always after "I don't know"; after answering when the setting says so).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowExplanation), nameof(ShowCorrectAnswerText), nameof(CanTryAgain), nameof(FeedbackDetail))]
    [NotifyCanExecuteChangedFor(nameof(TryAgainCommand), nameof(ShowSolutionCommand))]
    public partial bool IsSolutionShown { get; set; }

    public bool IsAnswering => State == AnswerState.Answering;
    public bool IsFinished => !IsAnswering;
    public bool IsCorrect => State == AnswerState.Correct;
    public bool IsWrong => State == AnswerState.Wrong;
    public bool IsRevealed => State == AnswerState.Revealed;
    public bool ShowCheckButtons => IsAnswering && UsesCheckButton;

    /// <summary>Only offered while the correct answer is still hidden.</summary>
    public bool CanTryAgain => IsWrong && !IsSolutionShown;

    // ---- Hint ------------------------------------------------------------------------

    public bool HasHint => Options.HintsEnabled && !string.IsNullOrWhiteSpace(Question.Hint);
    public string? Hint => Question.Hint;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowHintButton))]
    public partial bool IsHintVisible { get; set; }

    public virtual bool ShowHintButton => HasHint && !IsHintVisible && IsAnswering;

    [RelayCommand]
    private void ShowHint()
    {
        IsHintVisible = true;
        Item.HintUsed = true;
    }

    // ---- Feedback --------------------------------------------------------------------

    public string FeedbackTitle => State switch
    {
        AnswerState.Correct => Item.Attempts > 1 ? "Correct this time!" : "Correct!",
        AnswerState.Wrong => "Not quite.",
        AnswerState.Revealed => "Here is the answer.",
        _ => "",
    };

    public virtual string? FeedbackDetail => State switch
    {
        AnswerState.Wrong when !IsSolutionShown => "Try again, or show the correct answer.",
        AnswerState.Revealed => "It counts as not known, so it will come back when you repeat your mistakes.",
        _ => null,
    };

    public bool HasExplanation => !string.IsNullOrWhiteSpace(Question.Explanation);
    public string? Explanation => Question.Explanation;
    public bool ShowExplanation => IsSolutionShown && HasExplanation;

    /// <summary>The correct answer as text, for types whose input does not already show it.</summary>
    public virtual bool ShowCorrectAnswerText => false;
    public string CorrectAnswerText => Question.CorrectAnswerText;

    /// <summary>Small print under the correct answer, e.g. other accepted spellings.</summary>
    public virtual string? CorrectAnswerNote => null;

    // ---- Actions ---------------------------------------------------------------------

    /// <summary>Something has been entered, so "Check" makes sense.</summary>
    protected abstract bool HasInput { get; }

    private bool CanSubmit() => IsAnswering && HasInput;

    [RelayCommand(CanExecute = nameof(CanSubmit))]
    public void Submit()
    {
        var correct = Check(out var given);
        Item.RecordAttempt(correct, given);
        IsSolutionShown = correct || AlwaysShowsSolution || Options.ShowCorrectAnswer;
        State = correct ? AnswerState.Correct : AnswerState.Wrong;
        ShowMarks();
        Answered?.Invoke(this, EventArgs.Empty);
    }

    private bool CanReveal() => IsAnswering;

    /// <summary>"I don't know": shows the answer and counts the question as not known.</summary>
    [RelayCommand(CanExecute = nameof(CanReveal))]
    public void Reveal()
    {
        Item.Reveal();
        IsSolutionShown = true;
        State = AnswerState.Revealed;
        ShowMarks();
        Answered?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand(CanExecute = nameof(CanTryAgain))]
    private void TryAgain()
    {
        ClearMarks();
        State = AnswerState.Answering;
    }

    [RelayCommand(CanExecute = nameof(CanTryAgain))]
    private void ShowSolution()
    {
        IsSolutionShown = true;
        ShowMarks();
    }

    /// <summary>The answer is already on screen once graded (flashcards), so there is nothing to try again.</summary>
    protected virtual bool AlwaysShowsSolution => false;

    /// <summary>What Enter does while answering: check, or show the flashcard's answer.</summary>
    public virtual void PrimaryAction()
    {
        if (SubmitCommand.CanExecute(null))
            Submit();
    }

    /// <summary>Called by inputs when what has been entered changes.</summary>
    protected void InputChanged() => SubmitCommand.NotifyCanExecuteChanged();

    /// <param name="given">The answer in words, for the results page.</param>
    protected abstract bool Check(out string given);

    /// <summary>Colours the inputs after checking (respecting <see cref="IsSolutionShown"/>).</summary>
    protected virtual void ShowMarks() { }

    protected virtual void ClearMarks() { }

    public static QuestionViewModel Create(ExamItem item, StudyOptions options) => item.Question.Type switch
    {
        QuestionType.Single or QuestionType.Multiple => new ChoiceQuestionViewModel(item, options),
        QuestionType.Text => new TextQuestionViewModel(item, options),
        QuestionType.Match => new MatchQuestionViewModel(item, options),
        QuestionType.Flashcard => new FlashcardQuestionViewModel(item, options),
        _ => throw new NotSupportedException(item.Question.Type.ToString()),
    };
}

// ===== Single / multiple choice ========================================================

public sealed partial class ChoiceQuestionViewModel : QuestionViewModel
{
    public ChoiceQuestionViewModel(ExamItem item, StudyOptions options) : base(item, options)
    {
        Choices = new(item.OptionOrder.Select((optionIndex, position) =>
            new OptionViewModel(this, optionIndex, position + 1, Question.Options[optionIndex])));
    }

    public bool IsMultiple => Question.Type == QuestionType.Multiple;

    public override string Instruction => IsMultiple
        ? $"Choose all correct answers ({Question.CorrectOptions.Count})."
        : "Choose one answer.";

    public ObservableCollection<OptionViewModel> Choices { get; }

    protected override bool HasInput => Choices.Any(c => c.IsSelected);

    /// <summary>Keyboard shortcut: the option with this number (1-based, as displayed).</summary>
    public void Toggle(int number)
    {
        if (!IsAnswering || number < 1 || number > Choices.Count) return;
        var choice = Choices[number - 1];
        choice.IsSelected = IsMultiple ? !choice.IsSelected : true;
    }

    internal void OnSelectionChanged(OptionViewModel changed)
    {
        if (!IsMultiple && changed.IsSelected)
            foreach (var other in Choices.Where(c => c != changed))
                other.IsSelected = false;
        InputChanged();
    }

    protected override bool Check(out string given)
    {
        var selected = Choices.Where(c => c.IsSelected).ToList();
        given = string.Join(", ", selected.Select(c => c.Text));
        return AnswerChecker.CheckChoice(Question, selected.Select(c => c.OptionIndex));
    }

    protected override void ShowMarks()
    {
        foreach (var c in Choices)
        {
            var isRight = Question.CorrectOptions.Contains(c.OptionIndex);
            c.Mark = (IsSolutionShown, isRight, c.IsSelected) switch
            {
                (true, true, true) => OptionMark.Correct,
                (true, true, false) => OptionMark.Missed,
                (true, false, true) => OptionMark.Wrong,
                _ => OptionMark.None,
            };
        }
    }

    protected override void ClearMarks()
    {
        foreach (var c in Choices)
            c.Mark = OptionMark.None;
    }
}

public enum OptionMark { None, Correct, Missed, Wrong }

public sealed partial class OptionViewModel(ChoiceQuestionViewModel owner, int optionIndex, int number, string text)
    : ViewModelBase
{
    /// <summary>Index into the question's options (the file order).</summary>
    public int OptionIndex { get; } = optionIndex;

    /// <summary>Position on screen, 1-based; also the keyboard shortcut.</summary>
    public int Number { get; } = number;

    public string Text { get; } = text;
    public bool IsMultiple => owner.IsMultiple;
    public bool IsSingle => !owner.IsMultiple;

    /// <summary>
    /// Selected by the learner. Radio buttons are not grouped in the view: the question
    /// keeps a single choice exclusive itself (see ChoiceQuestionViewModel.OnSelectionChanged).
    /// </summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value) => owner.OnSelectionChanged(this);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMarkedCorrect), nameof(IsMarkedMissed), nameof(IsMarkedWrong), nameof(MarkText))]
    public partial OptionMark Mark { get; set; }

    public bool IsMarkedCorrect => Mark == OptionMark.Correct;
    public bool IsMarkedMissed => Mark == OptionMark.Missed;
    public bool IsMarkedWrong => Mark == OptionMark.Wrong;

    public string? MarkText => Mark switch
    {
        OptionMark.Correct => "correct",
        OptionMark.Missed => "correct answer",
        OptionMark.Wrong => "wrong",
        _ => null,
    };
}

// ===== Typed answer ===================================================================

public sealed partial class TextQuestionViewModel(ExamItem item, StudyOptions options) : QuestionViewModel(item, options)
{
    public override string Instruction => Question.CaseSensitive
        ? "Type your answer (capital letters matter)."
        : "Type your answer.";

    [ObservableProperty]
    public partial string? Answer { get; set; }

    partial void OnAnswerChanged(string? value) => InputChanged();

    protected override bool HasInput => !string.IsNullOrWhiteSpace(Answer);

    public override bool ShowCorrectAnswerText => IsSolutionShown && !IsCorrect;

    /// <summary>Other spellings that are also accepted.</summary>
    public override string? CorrectAnswerNote => Question.Answers.Count > 1
        ? "Also accepted: " + string.Join(", ", Question.Answers.Skip(1))
        : null;

    protected override bool Check(out string given)
    {
        given = Answer?.Trim() ?? "";
        return AnswerChecker.CheckText(Question, Answer);
    }

    protected override void ShowMarks() => OnPropertyChanged(nameof(ShowCorrectAnswerText));
}

// ===== Matching pairs ("connect") =====================================================

public sealed partial class MatchQuestionViewModel : QuestionViewModel
{
    public MatchQuestionViewModel(ExamItem item, StudyOptions options) : base(item, options)
    {
        var rights = item.RightOrder.Select(i => Question.Pairs[i].Right)
                                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Rows = new(Question.Pairs.Select(p => new MatchRowViewModel(this, p, rights)));
    }

    public override string Instruction => "Connect each item on the left with the right answer.";

    public ObservableCollection<MatchRowViewModel> Rows { get; }

    protected override bool HasInput => Rows.All(r => r.Selected is not null);

    internal void OnRowChanged() => InputChanged();

    protected override bool Check(out string given)
    {
        given = string.Join("\n", Rows.Select(r => $"{r.Left} → {r.Selected ?? "?"}"));
        var results = AnswerChecker.CheckMatch(Question, Rows.Select(r => r.Selected).ToList());
        for (var i = 0; i < Rows.Count; i++)
            Rows[i].IsRight = results[i];
        return results.All(r => r);
    }

    protected override void ShowMarks()
    {
        foreach (var row in Rows)
        {
            // Without the solution, only say which rows are right; the right side of wrong rows stays hidden.
            row.Mark = row.IsRight ? OptionMark.Correct : OptionMark.Wrong;
            row.ShowCorrect = IsSolutionShown && !row.IsRight;
        }
    }

    protected override void ClearMarks()
    {
        foreach (var row in Rows)
        {
            row.Mark = OptionMark.None;
            row.ShowCorrect = false;
        }
    }
}

public sealed partial class MatchRowViewModel(MatchQuestionViewModel owner, MatchPair pair, IReadOnlyList<string> choices)
    : ViewModelBase
{
    public string Left => pair.Left;
    public string CorrectRight => pair.Right;
    public IReadOnlyList<string> Choices { get; } = choices;

    [ObservableProperty]
    public partial string? Selected { get; set; }

    partial void OnSelectedChanged(string? value) => owner.OnRowChanged();

    internal bool IsRight { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMarkedCorrect), nameof(IsMarkedWrong))]
    public partial OptionMark Mark { get; set; }

    public bool IsMarkedCorrect => Mark == OptionMark.Correct;
    public bool IsMarkedWrong => Mark == OptionMark.Wrong;

    [ObservableProperty]
    public partial bool ShowCorrect { get; set; }
}

// ===== Flashcard ======================================================================

public sealed partial class FlashcardQuestionViewModel(ExamItem item, StudyOptions options) : QuestionViewModel(item, options)
{
    public override string Instruction => "Think of the answer, then show it and say honestly whether you knew it.";

    public override bool UsesCheckButton => false;

    protected override bool AlwaysShowsSolution => true;

    public override void PrimaryAction()
    {
        if (!IsAnswerVisible)
            IsAnswerVisible = true;
    }

    public string Answer => Question.CorrectAnswerText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRevealButton), nameof(ShowSelfCheck), nameof(ShowHintButton))]
    public partial bool IsAnswerVisible { get; set; }

    /// <summary>A hint is pointless once the answer is on screen.</summary>
    public override bool ShowHintButton => base.ShowHintButton && !IsAnswerVisible;

    public bool ShowRevealButton => !IsAnswerVisible;
    public bool ShowSelfCheck => IsAnswerVisible && IsAnswering;

    protected override bool HasInput => IsAnswerVisible;

    private bool _knewIt;

    [RelayCommand]
    private void ShowAnswer() => IsAnswerVisible = true;

    [RelayCommand]
    private void KnewIt() => Grade(true);

    [RelayCommand]
    private void DidNotKnow() => Grade(false);

    private void Grade(bool knew)
    {
        _knewIt = knew;
        IsAnswerVisible = true;
        Submit();
        OnPropertyChanged(nameof(ShowSelfCheck));
    }

    public override string? FeedbackDetail => IsWrong ? "It will come back when you repeat your mistakes." : base.FeedbackDetail;

    protected override bool Check(out string given)
    {
        given = _knewIt ? "knew it" : "did not know";
        return _knewIt;
    }
}
