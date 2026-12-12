using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reflection;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepeatRepeatLearn.Core.Loading;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Progress;
using RepeatRepeatLearn.Core.Study;
using RepeatRepeatLearn.UI.Services;

namespace RepeatRepeatLearn.UI.ViewModels;

/// <summary>Start page: pick question files, see what is in them and choose how to study.</summary>
public sealed partial class HomeViewModel : ViewModelBase
{
    private static readonly FilePickerFileType QuestionFiles = new("Question files")
    {
        Patterns = PackLoader.SupportedExtensions.Select(e => "*" + e).ToList(),
        MimeTypes = ["application/json", "application/yaml", "text/yaml", "application/x-yaml", "application/xml", "text/xml", "text/plain"],
        AppleUniformTypeIdentifiers = ["public.json", "public.yaml", "public.xml", "public.plain-text"],
    };

    private IReadOnlyList<PackSource> _sources = [];

    private readonly bool _loaded;

    private readonly UserSession _session;

    /// <summary>Learning progress; null in the designer (no progress shown).</summary>
    private readonly ProgressStore? _progress;

    public HomeViewModel() : this(new UserSession()) { }

    public HomeViewModel(UserSession session, ProgressStore? progress = null)
    {
        _session = session;
        _progress = progress;
        _session.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Greeting));

        var saved = SettingsStore.Load();
        ShuffleQuestions = saved.ShuffleQuestions;
        ShuffleOptions = saved.ShuffleOptions;
        QuestionsPerExam = saved.QuestionsPerExam;
        ShowCorrectAnswer = saved.ShowCorrectAnswer;
        HintsEnabled = saved.HintsEnabled;
        var sizeIndex = TextSize.Scales.ToList().IndexOf(saved.TextScale);
        TextSizeIndex = sizeIndex >= 0 ? sizeIndex : 1; // 1 = Normal, also for settings saved before text sizes existed
        TextSize.Apply(TextSize.Scales[TextSizeIndex]);
        _loaded = true;
    }

    private static readonly string Version =
        (typeof(HomeViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "")
        .Split('+')[0];

    public string VersionText => Version.Length > 0 ? $"Version {Version}" : "";

    private static readonly HashSet<string> SettingNames =
        [nameof(ShuffleQuestions), nameof(ShuffleOptions), nameof(QuestionsPerExam), nameof(ShowCorrectAnswer), nameof(HintsEnabled),
         nameof(TextSizeIndex)];

    /// <summary>Settings are saved as soon as they change, so they are there next time without pressing anything.</summary>
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loaded || e.PropertyName is null || !SettingNames.Contains(e.PropertyName))
            return;
        OnPropertyChanged(nameof(SettingsSummary));
        SettingsStore.Save(CurrentOptions);
    }

    /// <summary>One line for the Library page, e.g. "Mixed order · 10 questions per exam · hints on".</summary>
    public string SettingsSummary => string.Join(" · ",
        Pack?.KeepOrder == true ? "In file order (set by this pack)" : ShuffleQuestions ? "Mixed order" : "In file order",
        PerExam <= 0 ? "all questions in one exam" : $"{Count(PerExam, "question")} per exam",
        HintsEnabled ? "hints on" : "hints off",
        ShowCorrectAnswer ? "answer shown after checking" : "try again before the answer");

    /// <summary>"Good evening, Jane" (just "Good evening" for a guest), shown above the Library.</summary>
    public string Greeting
    {
        get
        {
            var hour = DateTime.Now.Hour;
            var part = hour is >= 5 and < 12 ? "Good morning" : hour is >= 12 and < 18 ? "Good afternoon" : "Good evening";
            return _session.FirstName is { } name ? $"{part}, {name}" : part;
        }
    }

    /// <summary>Raised by "Change settings"; the main view model opens the Settings page.</summary>
    public event Action? SettingsRequested;

    [RelayCommand]
    private void OpenSettings() => SettingsRequested?.Invoke();

    /// <summary>Raised by "Start"; the main view model opens the exam.</summary>
    public event Action<QuestionPack, StudyOptions>? StartRequested;

    /// <summary>Set by the view once it is on screen; the file picker comes from it.</summary>
    public IStorageProvider? StorageProvider { get; set; }

    // ---- Loaded pack ---------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPack), nameof(PackTitle), nameof(PackDescription), nameof(HasDescription),
        nameof(QuestionSummary), nameof(TypeSummary), nameof(SourceNames), nameof(ExamPlan),
        nameof(QuestionCount), nameof(QuestionCountLabel), nameof(TypeCounts), nameof(TypeCount), nameof(TypeCountLabel),
        nameof(ExamCount), nameof(ExamCountLabel), nameof(SettingsSummary))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(ReloadCommand))]
    public partial QuestionPack? Pack { get; set; }

    partial void OnPackChanged(QuestionPack? value) => RefreshProgress();

    // ---- Progress of the loaded pack ----------------------------------------------------------

    private ProgressSummary PackProgress => _progress is not null && Pack is not null
        ? _progress.Book.Summarize(Pack.Questions)
        : default;

    public bool HasPackProgress => _progress is not null && Pack is not null;

    /// <summary>E.g. "35 % mastered · 20 of 43 answered · 5 due today".</summary>
    public string PackProgressText => Texts.ProgressLine(PackProgress);

    public double PackMasteredPercent => PackProgress.MasteredShare * 100;

    public bool CanReviewPack => PackProgress.Due > 0;
    public string ReviewPackLabel => PackProgress.Due == 1 ? "Review 1 due question" : $"Review {PackProgress.Due} due questions";

    private IReadOnlyList<Question> PackWeakSpotQuestions => _progress is not null && Pack is not null
        ? _progress.Book.WeakSpots(Pack.Questions, SubjectViewModel.WeakSpotsSize)
        : [];

    public bool CanStudyPackWeakSpots => PackWeakSpotQuestions.Count > 0;
    public string PackWeakSpotsLabel => $"Weak spots ({PackWeakSpotQuestions.Count})";

    /// <summary>The numbers in the Library follow the progress (called after every recorded answer).</summary>
    public void RefreshProgress()
    {
        foreach (var name in new[] { nameof(HasPackProgress), nameof(PackProgressText), nameof(PackMasteredPercent), nameof(CanReviewPack),
                     nameof(ReviewPackLabel), nameof(CanStudyPackWeakSpots), nameof(PackWeakSpotsLabel) })
            OnPropertyChanged(name);
        ReviewPackCommand.NotifyCanExecuteChanged();
        PackWeakSpotsCommand.NotifyCanExecuteChanged();
        foreach (var entry in Subjects)
            entry.RefreshProgress();
    }

    /// <summary>The loaded pack's questions that are due today, as an exam.</summary>
    [RelayCommand(CanExecute = nameof(CanReviewPack))]
    private void ReviewPack()
    {
        if (_progress is not null && Pack is not null)
            StartSelection(_progress.Book.DueQuestions(Pack.Questions), "Review");
    }

    /// <summary>The loaded pack's questions answered wrong most often, as an exam.</summary>
    [RelayCommand(CanExecute = nameof(CanStudyPackWeakSpots))]
    private void PackWeakSpots() => StartSelection(PackWeakSpotQuestions, "Weak spots");

    private void StartSelection(IReadOnlyList<Question> questions, string what)
    {
        if (Pack is null || questions.Count == 0)
            return;
        StartRequested?.Invoke(new QuestionPack { Title = $"{Pack.Title} › {what}", Questions = questions }, CurrentOptions);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    public ObservableCollection<string> Warnings { get; } = [];

    public bool HasPack => Pack is not null;
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    public bool HasWarnings => Warnings.Count > 0;
    public string WarningsTitle => Warnings.Count == 1 ? "1 problem in the file" : $"{Warnings.Count} problems in the file";

    public string PackTitle => Pack?.Title ?? "";
    public string? PackDescription => Pack?.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Pack?.Description);
    public string SourceNames => string.Join(", ", _sources.Select(s => s.Name));

    public string QuestionSummary => Pack is null ? "" : Count(Pack.Questions.Count, "question");

    public string TypeSummary => string.Join(" · ", TypeCounts);

    /// <summary>E.g. ["4 single choice", "2 flashcard"], one entry per question type in the pack.</summary>
    public IReadOnlyList<string> TypeCounts => Pack is null ? [] :
        Pack.Questions.GroupBy(q => q.Type).OrderBy(g => g.Key).Select(g => $"{g.Count()} {TypeName(g.Key)}").ToList();

    // The three numbers on the Library page.
    public int QuestionCount => Pack?.Questions.Count ?? 0;
    public string QuestionCountLabel => QuestionCount == 1 ? "question" : "questions";
    public int TypeCount => Pack?.Questions.Select(q => q.Type).Distinct().Count() ?? 0;
    public string TypeCountLabel => TypeCount == 1 ? "question type" : "question types";
    public int ExamCount => QuestionCount == 0 ? 0 : PerExam <= 0 ? 1 : (QuestionCount + PerExam - 1) / PerExam;
    public string ExamCountLabel => ExamCount == 1 ? "exam" : "exams";

    // ---- Study settings ------------------------------------------------------------

    /// <summary>Mixed order; off = the order of the file.</summary>
    [ObservableProperty]
    public partial bool ShuffleQuestions { get; set; }

    [ObservableProperty]
    public partial bool ShuffleOptions { get; set; }

    /// <summary>0 = all questions in one exam. Nullable because the number box may be cleared.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExamPlan), nameof(ExamCount), nameof(ExamCountLabel))]
    public partial decimal? QuestionsPerExam { get; set; }

    [ObservableProperty]
    public partial bool ShowCorrectAnswer { get; set; }

    [ObservableProperty]
    public partial bool HintsEnabled { get; set; }

    /// <summary>Settings → Text size: an index into <see cref="TextSizeNames"/> (1 = Normal).</summary>
    [ObservableProperty]
    public partial int TextSizeIndex { get; set; } = 1;

    public IReadOnlyList<string> TextSizeNames => TextSize.Names;

    partial void OnTextSizeIndexChanged(int value)
    {
        if (_loaded)
            TextSize.Apply(TextSizeScale);
    }

    private double TextSizeScale => TextSize.Scales[Math.Clamp(TextSizeIndex, 0, TextSize.Scales.Count - 1)];

    /// <summary>E.g. "45 questions → 5 exams (the last one has 5)".</summary>
    public string ExamPlan
    {
        get
        {
            if (Pack is null) return "";
            var total = Pack.Questions.Count;
            var size = PerExam;
            if (size <= 0 || size >= total) return $"All {Count(total, "question")} in one exam.";
            var exams = (total + size - 1) / size;
            var last = total - (exams - 1) * size;
            var tail = last == size ? "" : $" (the last one has {last})";
            return $"{Count(total, "question")} → {exams} exams of {size}{tail}.";
        }
    }

    private int PerExam => (int)Math.Clamp(QuestionsPerExam ?? 0, 0, 100_000);

    public StudyOptions CurrentOptions => new()
    {
        ShuffleQuestions = ShuffleQuestions,
        ShuffleOptions = ShuffleOptions,
        QuestionsPerExam = PerExam,
        ShowCorrectAnswer = ShowCorrectAnswer,
        HintsEnabled = HintsEnabled,
        TextScale = TextSizeScale,
    };

    // ---- Commands --------------------------------------------------------------------

    [RelayCommand]
    private async Task OpenFilesAsync()
    {
        if (StorageProvider is not { CanOpen: true } provider)
        {
            ErrorMessage = "This platform cannot open files.";
            return;
        }

        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open question files",
            AllowMultiple = true,
            FileTypeFilter = [QuestionFiles, FilePickerFileTypes.All],
        });

        if (files.Count > 0)
            await LoadAsync(files.Select(PackSource.FromStorageFile).ToList());
    }

    [RelayCommand]
    private Task OpenDemoAsync() => LoadAsync([PackSource.Demo]);

    /// <summary>
    /// What comes with the app from subjects/: loose packs right away, subject folders once
    /// <see cref="LoadSubjectsAsync"/> has read them. Sorted by file or folder name, "2" before "10".
    /// </summary>
    public ObservableCollection<LibraryEntry> Subjects { get; } = new(PackSource.Subjects.Select(LibraryEntry.For));

    public bool HasSubjects => Subjects.Count > 0;

    /// <summary>Raised when a subject is chosen; the main view model opens its page.</summary>
    public event Action<Subject>? SubjectRequested;

    /// <summary>Reads the subject folders bundled from subjects/ and adds them to <see cref="Subjects"/>.</summary>
    /// <param name="files">Where the subject folders are; default: the ones bundled with the app.</param>
    public async Task LoadSubjectsAsync(ISubjectFiles? files = null)
    {
        try
        {
            files ??= AssetSubjectFiles.Subjects;
            var folders = files.Paths.Where(p => p.Contains('/')).Select(p => p[..p.IndexOf('/')]).Distinct().ToList();
            if (folders.Count == 0)
                return;

            var entries = new List<(string Key, LibraryEntry Entry)>();
            foreach (var folder in folders)
            {
                var subject = await SubjectLoader.LoadSubjectAsync(files, folder);
                if (subject.Topics.Count > 0)
                    entries.Add((folder, LibraryEntry.For(subject, _progress?.Book)));
            }
            entries.AddRange(PackSource.Subjects.Select(p => (p.Source.Name, LibraryEntry.For(p))));

            Subjects.Clear();
            foreach (var (_, entry) in entries.OrderBy(e => Names.NaturalKey(e.Key), StringComparer.OrdinalIgnoreCase))
                Subjects.Add(entry);
            OnPropertyChanged(nameof(HasSubjects));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A bundled subject that cannot be read must not cost the loose packs: they stay listed.
        }
    }

    /// <summary>A subject folder opens its page; a loose pack is loaded into the Library card as before.</summary>
    [RelayCommand]
    private Task OpenSubjectAsync(LibraryEntry entry)
    {
        if (entry.Subject is { } subject)
        {
            SubjectRequested?.Invoke(subject);
            return Task.CompletedTask;
        }
        return entry.Pack is { } pack ? LoadAsync([pack.Source]) : Task.CompletedTask;
    }

    /// <summary>The demo subject: shows what a subject with topics, notes and quizzes looks like.</summary>
    [RelayCommand]
    private async Task OpenDemoSubjectAsync()
    {
        ErrorMessage = null;
        try
        {
            SubjectRequested?.Invoke(await SubjectLoader.LoadSubjectAsync(AssetSubjectFiles.Demo, id: "demo-subject"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorMessage = $"The demo subject could not be read ({ex.Message}).";
        }
    }

    [RelayCommand(CanExecute = nameof(HasPack))]
    private Task ReloadAsync() => LoadAsync(_sources);

    [RelayCommand(CanExecute = nameof(HasPack))]
    private void Start()
    {
        if (Pack is null) return;
        StartRequested?.Invoke(Pack, CurrentOptions);
    }

    /// <summary>Reads the files; several files are merged into one question pool.</summary>
    public async Task LoadAsync(IReadOnlyList<PackSource> sources)
    {
        if (sources.Count == 0) return;

        IsBusy = true;
        ErrorMessage = null;
        try
        {
            var packs = new List<QuestionPack>();
            var errors = new List<string>();
            foreach (var source in sources)
            {
                try
                {
                    packs.Add(await source.LoadAsync());
                }
                catch (PackLoadException ex)
                {
                    errors.Add(ex.Message);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    errors.Add($"{source.Name}: the file could not be read ({ex.Message}).");
                }
            }

            if (packs.Count == 0)
            {
                ErrorMessage = string.Join("\n\n", errors);
                return;
            }

            _sources = sources;
            Warnings.Clear();
            foreach (var w in errors.Concat(packs.SelectMany(p => p.Warnings)))
                Warnings.Add(w);
            OnPropertyChanged(nameof(HasWarnings));
            OnPropertyChanged(nameof(WarningsTitle));

            Pack = QuestionPack.Merge(packs);
            OnPropertyChanged(nameof(SourceNames));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static string TypeName(QuestionType type) => type switch
    {
        QuestionType.Single => "single choice",
        QuestionType.Multiple => "multiple choice",
        QuestionType.Text => "typed answer",
        QuestionType.Match => "matching",
        QuestionType.Flashcard => "flashcard",
        _ => type.ToString(),
    };

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";
}
