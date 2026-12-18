using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Notes;
using RepeatRepeatLearn.Core.Progress;
using RepeatRepeatLearn.UI.Services;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>
/// One entry of Library → Subjects: a subject folder (opens the subject page) or a loose pack file
/// (loads it into the Library card, as before subjects existed).
/// </summary>
public sealed class LibraryEntry : ObservableObject
{
    private readonly ProgressStore? _progress;

    private LibraryEntry(string name, Subject? subject, BundledPack? pack, ProgressStore? progress)
    {
        Name = name;
        Subject = subject;
        Pack = pack;
        _progress = progress;
    }

    public static LibraryEntry For(Subject subject, ProgressStore? progress = null) => new(subject.Title, subject, null, progress);

    public static LibraryEntry For(BundledPack pack) => new(pack.Name, null, pack, null);

    public string Name { get; }

    /// <summary>E.g. "11 topics · 520 questions · 35 % mastered · 14 due" for a subject; nothing for a single file.</summary>
    public string? Detail => Subject is null ? null
        : _progress is null ? Texts.SubjectSummary(Subject)
        : Texts.SubjectSummary(Subject) + Texts.ProgressSuffix(_progress.Book.Summarize(Subject.Questions));

    public bool HasDetail => Subject is not null;

    public Subject? Subject { get; }

    public BundledPack? Pack { get; }

    public void RefreshProgress() => OnPropertyChanged(nameof(Detail));
}

/// <summary>A subject: its topics in order, progress, review, weak spots and the final exam.</summary>
public sealed partial class SubjectViewModel : ViewModelBase, IProgressPage
{
    /// <summary>The most questions a "weak spots" exam takes.</summary>
    public const int WeakSpotsSize = 20;

    private readonly ProgressStore _progress;
    private readonly Action<int> _openTopic;
    private readonly Action _startFinalExam;
    private readonly Action<IReadOnlyList<Question>, string> _startSelection;
    private readonly Action _back;
    private readonly Func<Task>? _remove;

    /// <param name="startSelection">Starts an exam of some of the subject's questions, named e.g. "Review".</param>
    /// <param name="remove">Deletes the subject from the app; null when it was not imported but comes with the app.</param>
    public SubjectViewModel(Subject subject, ProgressStore progress, Action<int> openTopic, Action startFinalExam,
        Action<IReadOnlyList<Question>, string> startSelection, Action back, Func<Task>? remove = null)
    {
        Subject = subject;
        _progress = progress;
        _openTopic = openTopic;
        _startFinalExam = startFinalExam;
        _startSelection = startSelection;
        _back = back;
        _remove = remove;
        Topics = subject.Topics.Select((topic, i) => new TopicRowViewModel(subject, topic, i, progress)).ToList();
    }

    public Subject Subject { get; }

    public string Title => Subject.Title;
    public string? Description => Subject.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Subject.Description);
    public string Summary => Texts.SubjectSummary(Subject);

    public IReadOnlyList<TopicRowViewModel> Topics { get; }

    public bool HasFinalExam => Subject.OffersFinalExam && Subject.AllQuizzes.Any();

    public string FinalExamDetail => $"All {Texts.Count(Texts.QuestionCount(Subject), "question")} from every topic, mixed.";

    public IReadOnlyList<string> Warnings => Subject.Warnings;
    public bool HasWarnings => Warnings.Count > 0;
    public string WarningsTitle => Warnings.Count == 1 ? "1 problem in the subject" : $"{Warnings.Count} problems in the subject";

    // ---- Progress ---------------------------------------------------------------------------

    private ProgressSummary Progress => _progress.Book.Summarize(Subject.Questions);

    public bool HasQuestions => Progress.Total > 0;

    /// <summary>E.g. "35 % mastered · 120 of 520 answered · 14 due today".</summary>
    public string ProgressText => Texts.ProgressLine(Progress);

    public double MasteredPercent => Progress.MasteredShare * 100;

    public int DueCount => Progress.Due;
    public bool CanReview => DueCount > 0;
    public string ReviewLabel => DueCount == 1 ? "Review 1 due question" : $"Review {DueCount} due questions";

    /// <summary>What the review card says when nothing is due.</summary>
    public string ReviewNote => Progress.Seen == 0
        ? "Answer questions in the topics first. Each one then comes back for review on the right day: soon after a mistake, later and later when you know it."
        : CanReview
            ? "Questions whose day has come: the ones you got wrong come back soon, the ones you know later and later."
            : "Nothing to review today. Practise a topic or come back tomorrow.";

    private IReadOnlyList<Question> WeakSpotQuestions => _progress.Book.WeakSpots(Subject.Questions, WeakSpotsSize);
    public int WeakSpotCount => WeakSpotQuestions.Count;
    public bool CanStudyWeakSpots => WeakSpotCount > 0;
    public string WeakSpotsLabel => $"Weak spots ({WeakSpotCount})";

    public void RefreshProgress()
    {
        foreach (var name in new[] { nameof(ProgressText), nameof(MasteredPercent), nameof(DueCount), nameof(CanReview), nameof(ReviewLabel),
                     nameof(ReviewNote), nameof(WeakSpotCount), nameof(CanStudyWeakSpots), nameof(WeakSpotsLabel) })
            OnPropertyChanged(name);
        ReviewCommand.NotifyCanExecuteChanged();
        WeakSpotsCommand.NotifyCanExecuteChanged();
        foreach (var row in Topics)
            row.RefreshProgress();
    }

    [RelayCommand(CanExecute = nameof(CanReview))]
    private void Review() => _startSelection(_progress.Book.DueQuestions(Subject.Questions), "Review");

    [RelayCommand(CanExecute = nameof(CanStudyWeakSpots))]
    private void WeakSpots() => _startSelection(WeakSpotQuestions, "Weak spots");

    /// <summary>"Reset progress…" asks first; the reset happens only after confirming.</summary>
    [ObservableProperty]
    public partial bool IsConfirmingReset { get; set; }

    [RelayCommand]
    private void AskReset() => IsConfirmingReset = true;

    [RelayCommand]
    private void CancelReset() => IsConfirmingReset = false;

    [RelayCommand]
    private void ConfirmReset()
    {
        IsConfirmingReset = false;
        _progress.Book.Reset(Subject.Questions, Subject.Topics.Select(Subject.KeyOf));
        _progress.Save();
    }

    // ---- Removing an imported subject --------------------------------------------------------

    public bool CanRemove => _remove is not null;

    /// <summary>"Remove this subject…" asks first, like the reset.</summary>
    [ObservableProperty]
    public partial bool IsConfirmingRemove { get; set; }

    [RelayCommand]
    private void AskRemove() => IsConfirmingRemove = true;

    [RelayCommand]
    private void CancelRemove() => IsConfirmingRemove = false;

    [RelayCommand]
    private Task ConfirmRemoveAsync() => _remove?.Invoke() ?? Task.CompletedTask;

    // ---- Navigation -------------------------------------------------------------------------

    [RelayCommand]
    private void OpenTopic(TopicRowViewModel row) => _openTopic(row.Index);

    [RelayCommand]
    private void StartFinalExam() => _startFinalExam();

    [RelayCommand]
    private void Back() => _back();
}

/// <summary>A topic in the subject's list: number, title, what it holds and how far the learner got.</summary>
public sealed class TopicRowViewModel(Subject subject, Topic topic, int index, ProgressStore progress) : ObservableObject
{
    public int Index { get; } = index;
    public int Number => Index + 1;
    public string Title => topic.Title;
    public string? Description => topic.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(topic.Description);

    /// <summary>E.g. "Notes (read) · 2 quizzes · 45 questions".</summary>
    public string Detail => Texts.TopicSummary(topic, progress.Book.NotesRead(subject.KeyOf(topic)));

    private ProgressSummary Progress => progress.Book.Summarize(topic.Questions);

    public bool HasProgress => Progress.Seen > 0;
    public string ProgressText => Texts.ProgressShort(Progress);
    public double MasteredPercent => Progress.MasteredShare * 100;

    public void RefreshProgress()
    {
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(HasProgress));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(MasteredPercent));
    }
}

/// <summary>A topic: its notes and quizzes, progress, and the way to the topics around it.</summary>
public sealed partial class TopicViewModel : ViewModelBase, IProgressPage
{
    private readonly ProgressStore _progress;
    private readonly Action<int> _openTopic;
    private readonly Action<Quiz> _startQuiz;
    private readonly Action _back;

    /// <param name="anchor">A heading of the notes to show first (from "Read in notes"); null = where the learner was last time.</param>
    public TopicViewModel(Subject subject, int index, ProgressStore progress, Action<int> openTopic, Action<Quiz> startQuiz,
        Action back, string? anchor = null)
    {
        Subject = subject;
        Index = index;
        Topic = subject.Topics[index];
        _progress = progress;
        _openTopic = openTopic;
        _startQuiz = startQuiz;
        _back = back;
        Anchor = anchor;
        Quizzes = Topic.Quizzes.Select(q => new QuizRowViewModel(q)).ToList();
        Contents = Topic.Notes is { } notes ? ContentsOf(notes.Document) : [];
    }

    public Subject Subject { get; }
    public Topic Topic { get; }
    public int Index { get; }

    /// <summary>Identifies the topic, for its progress and for remembering how far the notes were scrolled.</summary>
    public string Key => Subject.KeyOf(Topic);

    public string SubjectTitle => Subject.Title;
    public string Position => $"Topic {Index + 1} of {Subject.Topics.Count}";
    public string Title => Topic.Title;
    public string? Description => Topic.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Topic.Description);

    // ---- Notes ------------------------------------------------------------------------------

    /// <summary>The heading to scroll to when the page opens, or null.</summary>
    public string? Anchor { get; }

    public bool HasNotes => !string.IsNullOrWhiteSpace(Topic.Notes?.Markdown);

    /// <summary>The notes, formatted; empty when the topic has none.</summary>
    public NotesDocument NotesDocument => Topic.Notes?.Document ?? NotesDocument.Empty;

    /// <summary>Opens a picture of the notes (path as written in them).</summary>
    public Task<Stream>? OpenNotesFile(string path) => Topic.Notes is { } notes ? Subject.OpenNotesFile(notes, path) : null;

    /// <summary>The notes' table of contents; shown when there are at least two entries.</summary>
    public IReadOnlyList<ContentsEntry> Contents { get; }
    public bool HasContents => Contents.Count >= 2;

    /// <summary>
    /// Headings for the table of contents: the top two levels in use. A single top heading (usually the topic's title)
    /// is left out, its subheadings are the contents.
    /// </summary>
    private static List<ContentsEntry> ContentsOf(NotesDocument document)
    {
        var headings = document.Headings.ToList();
        if (headings.Count == 0)
            return [];
        var top = headings.Min(h => h.Level);
        if (headings.Count > 1 && headings[0].Level == top && headings.Count(h => h.Level == top) == 1)
        {
            headings.RemoveAt(0);
            top = headings.Min(h => h.Level);
        }
        return headings.Where(h => h.Level <= top + 1).Select(h => new ContentsEntry(h.Text, h.Anchor, h.Level > top)).ToList();
    }

    public bool NotesRead => _progress.Book.NotesRead(Key);

    /// <summary>Called by the view when the end of the notes has been on screen.</summary>
    public void MarkNotesRead()
    {
        if (HasNotes && _progress.Book.MarkNotesRead(Key))
            _progress.Save();
    }

    // ---- Quizzes and progress ---------------------------------------------------------------

    public IReadOnlyList<QuizRowViewModel> Quizzes { get; }
    public bool HasQuizzes => Quizzes.Count > 0;
    public bool IsEmpty => !HasNotes && !HasQuizzes;

    private ProgressSummary Progress => _progress.Book.Summarize(Topic.Questions);

    /// <summary>E.g. "8 of 12 mastered · 3 due today · notes read".</summary>
    public string ProgressText
    {
        get
        {
            var parts = new List<string>();
            if (Progress.Total > 0)
                parts.Add(Progress.Seen == 0 ? "Not practised yet" : Texts.ProgressShort(Progress));
            if (NotesRead)
                parts.Add("notes read");
            return string.Join(" · ", parts);
        }
    }

    public bool HasProgressText => ProgressText.Length > 0;
    public double MasteredPercent => Progress.MasteredShare * 100;
    public bool HasAnyProgress => Progress.Seen > 0 || NotesRead;

    public void RefreshProgress()
    {
        foreach (var name in new[] { nameof(ProgressText), nameof(HasProgressText), nameof(MasteredPercent), nameof(HasAnyProgress), nameof(NotesRead) })
            OnPropertyChanged(name);
    }

    [ObservableProperty]
    public partial bool IsConfirmingReset { get; set; }

    [RelayCommand]
    private void AskReset() => IsConfirmingReset = true;

    [RelayCommand]
    private void CancelReset() => IsConfirmingReset = false;

    [RelayCommand]
    private void ConfirmReset()
    {
        IsConfirmingReset = false;
        _progress.Book.Reset(Topic.Questions, [Key]);
        _progress.Save();
    }

    /// <summary>Raised by "Practise this topic" when the topic has several quizzes: the view scrolls up to them.</summary>
    public event Action? ShowQuizzesRequested;

    /// <summary>"Practise this topic" at the end of the notes: the only quiz starts, or the list of quizzes is shown.</summary>
    [RelayCommand]
    private void Practise()
    {
        if (Quizzes.Count == 1)
            _startQuiz(Quizzes[0].Quiz);
        else
            ShowQuizzesRequested?.Invoke();
    }

    // ---- Navigation -------------------------------------------------------------------------

    public bool HasPrevious => Index > 0;
    public bool HasNext => Index < Subject.Topics.Count - 1;
    public string? PreviousTitle => HasPrevious ? Subject.Topics[Index - 1].Title : null;
    public string? NextTitle => HasNext ? Subject.Topics[Index + 1].Title : null;

    [RelayCommand]
    private void StartQuiz(QuizRowViewModel row) => _startQuiz(row.Quiz);

    [RelayCommand(CanExecute = nameof(HasPrevious))]
    private void Previous() => _openTopic(Index - 1);

    [RelayCommand(CanExecute = nameof(HasNext))]
    private void Next() => _openTopic(Index + 1);

    [RelayCommand]
    private void Back() => _back();
}

/// <summary>An entry of the notes' table of contents.</summary>
/// <param name="Indented">A subheading (shown indented).</param>
public sealed record ContentsEntry(string Text, string Anchor, bool Indented);

/// <summary>A quiz of a topic: its title, size and Start.</summary>
public sealed class QuizRowViewModel(Quiz quiz)
{
    public Quiz Quiz { get; } = quiz;
    public string Title => Quiz.Title;
    public string Detail => Texts.Count(Quiz.Pack.Questions.Count, "question");
}

/// <summary>Counting words shared by the subject pages and the Library.</summary>
internal static class Texts
{
    public static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    public static int QuestionCount(Subject subject) => subject.AllQuizzes.Sum(q => q.Pack.Questions.Count);

    public static string SubjectSummary(Subject subject) => string.Join(" · ",
        Count(subject.Topics.Count, "topic"), Count(QuestionCount(subject), "question"));

    public static string TopicSummary(Topic topic, bool notesRead = false)
    {
        var parts = new List<string>();
        if (topic.Notes is not null)
            parts.Add(notesRead ? "Notes (read)" : "Notes");
        if (topic.Quizzes.Count > 0)
        {
            parts.Add(topic.Quizzes.Count == 1 ? "1 quiz" : $"{topic.Quizzes.Count} quizzes");
            parts.Add(Count(topic.Quizzes.Sum(q => q.Pack.Questions.Count), "question"));
        }
        return parts.Count == 0 ? "Empty" : string.Join(" · ", parts);
    }

    /// <summary>" · 35 % mastered · 14 due" after a summary, or nothing before the first answer.</summary>
    public static string ProgressSuffix(ProgressSummary p) => p.Seen == 0 ? "" : " · " + ProgressShort(p, percent: true);

    /// <summary>"8 of 12 mastered · 3 due", or with <paramref name="percent"/> "67 % mastered · 3 due".</summary>
    public static string ProgressShort(ProgressSummary p, bool percent = false)
    {
        var mastered = percent ? $"{Math.Round(p.MasteredShare * 100)} % mastered" : $"{p.Mastered} of {p.Total} mastered";
        return p.Due > 0 ? $"{mastered} · {p.Due} due" : mastered;
    }

    /// <summary>"35 % mastered · 120 of 520 answered · 14 due today", or "Not started yet".</summary>
    public static string ProgressLine(ProgressSummary p) => p.Seen == 0 ? "Not started yet" : string.Join(" · ",
        new[]
        {
            $"{Math.Round(p.MasteredShare * 100)} % mastered",
            $"{p.Seen} of {p.Total} answered",
            p.Due > 0 ? $"{p.Due} due today" : null,
        }.OfType<string>());
}
