using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Progress;
using RepeatRepeatLearn.Core.Study;
using RepeatRepeatLearn.UI.Services;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>The pages the sidebar switches between.</summary>
public enum AppSection { Library, Study, Settings, Account }

/// <summary>The app shell: sidebar selection, plus the exam (or results) shown on the Study page.</summary>
public sealed partial class MainViewModel : ViewModelBase
{
    private StudyCourse? _course;

    /// <summary>How the Study page refers to the exam in progress, and where "back" from its results leads.</summary>
    private string? _studyTitle;
    private string _studyHomeLabel = "Back to Library";
    private ViewModelBase? _studyReturnPage;
    private Subject? _studySubject;

    public MainViewModel()
    {
        Progress = ProgressStore.Load();
        Progress.Changed += RefreshProgress;
        Home = new HomeViewModel(Session, Progress);
        Home.StartRequested += (pack, options) => StartCourse(pack, options);
        Home.SettingsRequested += () => Navigate(AppSection.Settings);
        Home.SubjectRequested += OpenSubject;
        Home.LibraryRequested += () =>
        {
            LibraryPage = null;
            Section = AppSection.Library;
        };
        Home.SubjectChanged += ForgetPagesOf;
        Auth = new AuthService(Session, Path.Combine(Path.GetDirectoryName(SettingsStore.FilePath)!, "session.json"));
        Sync = new ProgressSync(Progress, Auth);
        Account = new AccountViewModel(Session, Auth, Sync);
        Session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(UserSession.User))
                OnAccountChanged();
        };
    }

    /// <summary>Keeps the signed-in learner's progress in their account, across devices.</summary>
    public ProgressSync Sync { get; }

    /// <summary>Someone signed in or out (also when the saved sign-in is restored at start-up): show their progress, then sync it.</summary>
    private void OnAccountChanged()
    {
        Progress.SwitchAccount(Session.User?.Id);
        _ = Sync.SyncAsync();
    }

    /// <summary>Signing in and out (Supabase).</summary>
    public AuthService Auth { get; }

    /// <summary>What the learner knows: answers are recorded as they are given, and saved.</summary>
    public ProgressStore Progress { get; }

    /// <summary>The numbers on the Library and on an open subject or topic follow the progress.</summary>
    private void RefreshProgress()
    {
        Home.RefreshProgress();
        (LibraryPage as IProgressPage)?.RefreshProgress();
    }

    /// <summary>Records the first answer of a question in the progress (spaced repetition).</summary>
    private void Record(ExamItem item)
    {
        if (item.Outcome is Outcome.Unanswered)
            return;
        Progress.Book.Record(item.Question, correct: item.Outcome == Outcome.Correct);
        Progress.Save();
    }

    /// <summary>At start-up: sign back in whoever was signed in last time, and read the bundled subjects.</summary>
    public Task StartAsync() => Task.WhenAll(Auth.RestoreAsync(), Home.LoadSubjectsAsync());

    /// <summary>Who is studying (a guest until someone signs in).</summary>
    public UserSession Session { get; } = new();

    /// <summary>Question files and study settings (shown by the Library and Settings pages).</summary>
    public HomeViewModel Home { get; }

    /// <summary>The Account page, opened from the account card at the bottom of the sidebar.</summary>
    public AccountViewModel Account { get; }

    // ---- Sidebar ---------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLibrary), nameof(IsStudy), nameof(IsSettings), nameof(IsAccount))]
    public partial AppSection Section { get; set; }

    public bool IsLibrary => Section == AppSection.Library;
    public bool IsStudy => Section == AppSection.Study;
    public bool IsSettings => Section == AppSection.Settings;
    public bool IsAccount => Section == AppSection.Account;

    [ObservableProperty]
    public partial bool IsPaneOpen { get; set; } = true;

    /// <summary>
    /// Set by the view: on narrow windows (phones) the sidebar is hidden until swiped in, covers the page when open,
    /// and closes after a choice.
    /// </summary>
    public bool IsPaneOverlay { get; set; }

    partial void OnSectionChanged(AppSection value)
    {
        if (IsPaneOverlay)
            IsPaneOpen = false;
    }

    [RelayCommand]
    private void TogglePane() => IsPaneOpen = !IsPaneOpen;

    /// <summary>
    /// A sidebar item was chosen (also when it is the page already shown: the open overlay still closes).
    /// Library while already in the Library goes back to the Library page from a subject or topic.
    /// </summary>
    [RelayCommand]
    private void Navigate(AppSection section)
    {
        if (section == AppSection.Library && Section == AppSection.Library)
            LibraryPage = null;
        Section = section;
        if (IsPaneOverlay)
            IsPaneOpen = false;
    }

    [RelayCommand]
    private void ShowLibrary() => Section = AppSection.Library;

    // ---- Library: subject and topic pages ------------------------------------------------

    /// <summary>A subject or topic opened from the Library; null shows the Library page itself.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLibraryHome))]
    public partial ViewModelBase? LibraryPage { get; set; }

    public bool IsLibraryHome => LibraryPage is null;

    /// <summary>A page shown again (e.g. after an exam) shows the current progress.</summary>
    partial void OnLibraryPageChanged(ViewModelBase? value) => (value as IProgressPage)?.RefreshProgress();

    private void OpenSubject(Subject subject)
    {
        LibraryPage = new SubjectViewModel(subject, Progress,
            openTopic: index => OpenTopic(subject, index),
            startFinalExam: () => StartFinalExam(subject),
            startSelection: (questions, what) => StartSelection(subject, questions, what),
            back: () => LibraryPage = null,
            remove: Home.IsImported(subject) ? () => Home.RemoveImportedAsync(subject) : null);
        Section = AppSection.Library;
    }

    /// <summary>A subject was replaced or removed: pages of the old version would lead to files that are gone.</summary>
    private void ForgetPagesOf(string subjectId)
    {
        bool IsOfSubject(ViewModelBase? page) => page switch
        {
            SubjectViewModel s => s.Subject.Id == subjectId,
            TopicViewModel t => t.Subject.Id == subjectId,
            _ => false,
        };
        if (IsOfSubject(LibraryPage))
            LibraryPage = null;
        if (IsOfSubject(_studyReturnPage))
        {
            _studyReturnPage = null;
            _studyHomeLabel = "Back to Library";
        }
    }

    /// <summary>Review or weak spots of a subject: an exam of just these questions.</summary>
    private void StartSelection(Subject subject, IReadOnlyList<Question> questions, string what)
    {
        if (questions.Count == 0)
            return;
        var pack = new QuestionPack { Title = $"{subject.Title} › {what}", Questions = questions };
        StartCourse(pack, Home.CurrentOptions, pack.Title, "Back to subject", subject);
    }

    /// <param name="anchor">A heading of the notes to scroll to.</param>
    private void OpenTopic(Subject subject, int index, string? anchor = null)
    {
        var topic = subject.Topics[index];
        LibraryPage = new TopicViewModel(subject, index, Progress,
            openTopic: i => OpenTopic(subject, i),
            startQuiz: quiz => StartCourse(quiz.Pack, Home.CurrentOptions, $"{topic.Title} › {quiz.Title}", "Back to topic", subject),
            back: () => OpenSubject(subject),
            anchor);
    }

    private void StartFinalExam(Subject subject)
    {
        if (subject.BuildFinalExam() is { } pack)
            StartCourse(pack, Home.CurrentOptions, $"{subject.Title} › Final exam", "Back to subject", subject);
    }

    /// <summary>"Read in notes" during an exam: the topic opens in the Library; the exam waits on the Study page.</summary>
    private void ReadNotes(NotesTarget target)
    {
        if (_studySubject is not { } subject || subject.Topics.ToList().IndexOf(target.Topic) is not (>= 0 and var index))
            return;
        OpenTopic(subject, index, target.Heading?.Anchor);
        Section = AppSection.Library;
    }

    // ---- Study page ---------------------------------------------------------------------

    /// <summary>The exam in progress or its results; null when nothing was started.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStudyPage), nameof(HasNoStudyPage), nameof(IsExamInProgress))]
    public partial ViewModelBase? StudyPage { get; set; }

    public bool HasStudyPage => StudyPage is not null;
    public bool HasNoStudyPage => StudyPage is null;

    /// <summary>An exam is open and not finished: the sidebar marks the Study item.</summary>
    public bool IsExamInProgress => StudyPage is QuizViewModel;

    /// <summary>System "back" (Android back button, browser back): one step towards the Library.</summary>
    public bool GoBack()
    {
        if (IsPaneOverlay && IsPaneOpen)
        {
            IsPaneOpen = false;
            return true;
        }

        if (Section == AppSection.Study && StudyPage is QuizViewModel quiz)
        {
            quiz.EndExamCommand.Execute(null);
            return true;
        }

        if (Section == AppSection.Study && StudyPage is ResultsViewModel)
        {
            LeaveStudy();
            return true;
        }

        if (Section != AppSection.Library)
        {
            Section = AppSection.Library;
            return true;
        }

        // Topic → its subject → the Library page.
        switch (LibraryPage)
        {
            case TopicViewModel topic:
                topic.BackCommand.Execute(null);
                return true;
            case SubjectViewModel:
                LibraryPage = null;
                return true;
        }

        return false;
    }

    /// <param name="title">How the exam is named on the Study page; default: the pack's title.</param>
    /// <param name="homeLabel">The results' button back to where the exam was started.</param>
    /// <param name="subject">The subject the questions come from, for "Read in notes"; null for loose packs.</param>
    private void StartCourse(QuestionPack pack, StudyOptions options, string? title = null, string homeLabel = "Back to Library",
        Subject? subject = null)
    {
        _studySubject = subject;
        _studyTitle = title;
        _studyHomeLabel = homeLabel;
        _studyReturnPage = LibraryPage;
        _course = new StudyCourse(pack, options);
        ShowExam(_course.Current);
        Section = AppSection.Study;
    }

    private void ShowExam(Exam exam) =>
        StudyPage = new QuizViewModel(exam, _course!.Options, _studyTitle ?? _course.Pack.Title, ShowResults,
            _studySubject is { } subject ? subject.NotesFor : null, ReadNotes, Record);

    private void ShowResults(Exam exam)
    {
        StudyPage = new ResultsViewModel(_course!, exam, ShowExam, LeaveStudy, _studyTitle, _studyHomeLabel);
        _ = Sync.SyncAsync(); // an exam is a good moment to share progress and take in the other devices'
    }

    /// <summary>Done studying for now: drop the finished exam and go back to where it was started (Library, topic or subject).</summary>
    private void LeaveStudy()
    {
        StudyPage = null;
        LibraryPage = _studyReturnPage;
        Section = AppSection.Library;
    }
}
