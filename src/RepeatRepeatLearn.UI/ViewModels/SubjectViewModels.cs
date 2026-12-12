using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Notes;
using RepeatRepeatLearn.UI.Services;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>
/// One entry of Library → Subjects: a subject folder (opens the subject page) or a loose pack file
/// (loads it into the Library card, as before subjects existed).
/// </summary>
public sealed class LibraryEntry
{
    private LibraryEntry(string name, string? detail, Subject? subject, BundledPack? pack)
    {
        Name = name;
        Detail = detail;
        Subject = subject;
        Pack = pack;
    }

    public static LibraryEntry For(Subject subject) => new(subject.Title, Texts.SubjectSummary(subject), subject, null);

    public static LibraryEntry For(BundledPack pack) => new(pack.Name, null, null, pack);

    public string Name { get; }

    /// <summary>E.g. "11 topics · 520 questions" for a subject; nothing for a single file.</summary>
    public string? Detail { get; }

    public bool HasDetail => Detail is not null;

    public Subject? Subject { get; }

    public BundledPack? Pack { get; }
}

/// <summary>A subject: its topics in order, and the final exam.</summary>
public sealed partial class SubjectViewModel : ViewModelBase
{
    private readonly Action<int> _openTopic;
    private readonly Action _startFinalExam;
    private readonly Action _back;

    public SubjectViewModel(Subject subject, Action<int> openTopic, Action startFinalExam, Action back)
    {
        Subject = subject;
        _openTopic = openTopic;
        _startFinalExam = startFinalExam;
        _back = back;
        Topics = subject.Topics.Select((topic, i) => new TopicRowViewModel(topic, i)).ToList();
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

    [RelayCommand]
    private void OpenTopic(TopicRowViewModel row) => _openTopic(row.Index);

    [RelayCommand]
    private void StartFinalExam() => _startFinalExam();

    [RelayCommand]
    private void Back() => _back();
}

/// <summary>A topic in the subject's list: number, title and what it holds.</summary>
public sealed class TopicRowViewModel(Topic topic, int index)
{
    public int Index { get; } = index;
    public int Number => Index + 1;
    public string Title => topic.Title;
    public string? Description => topic.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(topic.Description);

    /// <summary>E.g. "Notes · 2 quizzes · 45 questions".</summary>
    public string Detail => Texts.TopicSummary(topic);
}

/// <summary>A topic: its notes and quizzes, and the way to the topics around it.</summary>
public sealed partial class TopicViewModel : ViewModelBase
{
    private readonly Action<int> _openTopic;
    private readonly Action<Quiz> _startQuiz;
    private readonly Action _back;

    /// <param name="anchor">A heading of the notes to show first (from "Read in notes"); null = where the learner was last time.</param>
    public TopicViewModel(Subject subject, int index, Action<int> openTopic, Action<Quiz> startQuiz, Action back, string? anchor = null)
    {
        Subject = subject;
        Index = index;
        Topic = subject.Topics[index];
        _openTopic = openTopic;
        _startQuiz = startQuiz;
        _back = back;
        Anchor = anchor;
        Quizzes = Topic.Quizzes.Select(q => new QuizRowViewModel(q)).ToList();
        Contents = Topic.Notes is { } notes ? ContentsOf(notes.Document) : [];
    }

    /// <summary>Identifies the topic, e.g. for remembering how far the notes were read.</summary>
    public string Key => $"{Subject.Id}/{Topic.Id}";

    /// <summary>The heading to scroll to when the page opens, or null.</summary>
    public string? Anchor { get; }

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

    public Subject Subject { get; }
    public Topic Topic { get; }
    public int Index { get; }

    public string SubjectTitle => Subject.Title;
    public string Position => $"Topic {Index + 1} of {Subject.Topics.Count}";
    public string Title => Topic.Title;
    public string? Description => Topic.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Topic.Description);

    /// <summary>The notes as written (Markdown). Shown as plain text until notes get proper formatting.</summary>
    public string? Notes => Topic.Notes?.Markdown;
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    public IReadOnlyList<QuizRowViewModel> Quizzes { get; }
    public bool HasQuizzes => Quizzes.Count > 0;
    public bool IsEmpty => !HasNotes && !HasQuizzes;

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

    public static string TopicSummary(Topic topic)
    {
        var parts = new List<string>();
        if (topic.Notes is not null)
            parts.Add("Notes");
        if (topic.Quizzes.Count > 0)
        {
            parts.Add(topic.Quizzes.Count == 1 ? "1 quiz" : $"{topic.Quizzes.Count} quizzes");
            parts.Add(Count(topic.Quizzes.Sum(q => q.Pack.Questions.Count), "question"));
        }
        return parts.Count == 0 ? "Empty" : string.Join(" · ", parts);
    }
}
