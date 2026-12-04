using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Study;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>The pages the sidebar switches between. The order is the order of the sidebar items.</summary>
public enum AppSection { Library, Study, Settings }

/// <summary>The app shell: sidebar selection, plus the exam (or results) shown on the Study page.</summary>
public sealed partial class MainViewModel : ViewModelBase
{
    private StudyCourse? _course;

    public MainViewModel()
    {
        Home = new HomeViewModel();
        Home.StartRequested += StartCourse;
    }

    /// <summary>Question files and study settings (shown by the Library and Settings pages).</summary>
    public HomeViewModel Home { get; }

    // ---- Sidebar ---------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SectionIndex), nameof(IsLibrary), nameof(IsStudy), nameof(IsSettings))]
    public partial AppSection Section { get; set; }

    /// <summary>For the sidebar list; -1 (nothing selected) is ignored.</summary>
    public int SectionIndex
    {
        get => (int)Section;
        set
        {
            if (Enum.IsDefined(typeof(AppSection), value))
                Section = (AppSection)value;
        }
    }

    public bool IsLibrary => Section == AppSection.Library;
    public bool IsStudy => Section == AppSection.Study;
    public bool IsSettings => Section == AppSection.Settings;

    [ObservableProperty]
    public partial bool IsPaneOpen { get; set; } = true;

    /// <summary>Set by the view: on narrow windows the open sidebar covers the page, so it closes after a choice.</summary>
    public bool IsPaneOverlay { get; set; }

    partial void OnSectionChanged(AppSection value)
    {
        if (IsPaneOverlay)
            IsPaneOpen = false;
    }

    [RelayCommand]
    private void TogglePane() => IsPaneOpen = !IsPaneOpen;

    [RelayCommand]
    private void ShowLibrary() => Section = AppSection.Library;

    // ---- Study page ---------------------------------------------------------------------

    /// <summary>The exam in progress or its results; null when nothing was started.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStudyPage), nameof(HasNoStudyPage))]
    public partial ViewModelBase? StudyPage { get; set; }

    public bool HasStudyPage => StudyPage is not null;
    public bool HasNoStudyPage => StudyPage is null;

    /// <summary>System "back" (Android back button, browser back): one step towards the Library.</summary>
    public bool GoBack()
    {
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
