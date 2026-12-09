using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Study;
using RepeatRepeatLearn.UI.Services;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>The pages the sidebar switches between.</summary>
public enum AppSection { Library, Study, Settings, Account }

/// <summary>The app shell: sidebar selection, plus the exam (or results) shown on the Study page.</summary>
public sealed partial class MainViewModel : ViewModelBase
{
    private StudyCourse? _course;

    public MainViewModel()
    {
        Home = new HomeViewModel(Session);
        Home.StartRequested += StartCourse;
        Home.SettingsRequested += () => Navigate(AppSection.Settings);
        Auth = new AuthService(Session, Path.Combine(Path.GetDirectoryName(SettingsStore.FilePath)!, "session.json"));
        Account = new AccountViewModel(Session, Auth);
    }

    /// <summary>Signing in and out (Supabase).</summary>
    public AuthService Auth { get; }

    /// <summary>At start-up: sign back in whoever was signed in last time.</summary>
    public Task StartAsync() => Auth.RestoreAsync();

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

    /// <summary>A sidebar item was chosen (also when it is the page already shown: the open overlay still closes).</summary>
    [RelayCommand]
    private void Navigate(AppSection section)
    {
        Section = section;
        if (IsPaneOverlay)
            IsPaneOpen = false;
    }

    [RelayCommand]
    private void ShowLibrary() => Section = AppSection.Library;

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

        return false;
    }

    private void StartCourse(QuestionPack pack, StudyOptions options)
    {
        _course = new StudyCourse(pack, options);
        ShowExam(_course.Current);
        Section = AppSection.Study;
    }

    private void ShowExam(Exam exam) =>
        StudyPage = new QuizViewModel(exam, _course!.Options, _course.Pack.Title, ShowResults);

    private void ShowResults(Exam exam) =>
        StudyPage = new ResultsViewModel(_course!, exam, ShowExam, LeaveStudy);

    /// <summary>Done studying for now: drop the finished exam and go back to choosing questions.</summary>
    private void LeaveStudy()
    {
        StudyPage = null;
        Section = AppSection.Library;
    }
}
