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

    // Android knows no type for .rrl and shows it as a plain binary file.
    private static readonly FilePickerFileType SubjectArchives = new("Subjects (.rrl, .zip)")
    {
        Patterns = ["*" + SubjectStore.ArchiveExtension, "*.zip"],
        MimeTypes = ["application/zip", "application/x-zip-compressed", "application/octet-stream"],
        AppleUniformTypeIdentifiers = ["public.zip-archive", "public.data"],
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
        _imported.CleanUp();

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

        await OpenAsync(files.Select(PackSource.FromStorageFile).ToList());
    }

    /// <summary>Whatever the learner opened: question files are loaded, .rrl files imported.</summary>
    public async Task OpenAsync(IReadOnlyList<PackSource> sources)
    {
        if (sources.Count == 0)
            return;
        LibraryRequested?.Invoke();
        await LoadAsync(sources.Where(s => !s.IsArchive).ToList());
        await ImportAsync(sources.Where(s => s.IsArchive).ToList());
    }

    [RelayCommand]
    private Task OpenDemoAsync() => LoadAsync([PackSource.Demo]);

    /// <summary>
    /// What comes with the app from subjects/ and what was imported: loose packs right away, subject folders once
    /// <see cref="LoadSubjectsAsync"/> has read them. Sorted by file or folder name, "2" before "10".
    /// </summary>
    public ObservableCollection<LibraryEntry> Subjects { get; } = new(PackSource.Subjects.Select(LibraryEntry.For));

    public bool HasSubjects => Subjects.Count > 0;

    /// <summary>Raised when a subject is chosen; the main view model opens its page.</summary>
    public event Action<Subject>? SubjectRequested;

    /// <summary>
    /// Reads the subject folders, bundled from subjects/ and imported, and adds them to <see cref="Subjects"/>.
    /// An imported subject takes the place of a bundled one with the same id, so it can be updated without a new build.
    /// </summary>
    /// <param name="files">Where the bundled subject folders are; default: the ones bundled with the app.</param>
    public async Task LoadSubjectsAsync(ISubjectFiles? files = null)
    {
        // An import can start another round while this one is still reading: only the latest may fill the list.
        var round = ++_loadRound;
        var entries = PackSource.Subjects.Select(p => (Key: p.Source.Name, Entry: LibraryEntry.For(p))).ToList();
        var imported = _imported.Ids;

        files ??= AssetSubjectFiles.Subjects;
        var bundled = files.Paths.Where(p => p.Contains('/')).Select(p => p[..p.IndexOf('/')]).Distinct().Except(imported).ToList();
        foreach (var id in bundled.Concat(imported))
        {
            try
            {
                var subject = imported.Contains(id) ? await _imported.LoadAsync(id) : await SubjectLoader.LoadSubjectAsync(files, id);
                if (subject.Topics.Count > 0)
                    entries.Add((id, LibraryEntry.For(subject, _progress)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // One subject that cannot be read must not cost the others.
                ErrorMessage = $"The subject '{id}' could not be read ({ex.Message}).";
            }
        }

        if (round != _loadRound)
            return;
        Subjects.Clear();
        foreach (var (_, entry) in entries.OrderBy(e => Names.NaturalKey(e.Key), StringComparer.OrdinalIgnoreCase))
            Subjects.Add(entry);
        OnPropertyChanged(nameof(HasSubjects));
    }

    private int _loadRound;

    // ---- Importing subjects ------------------------------------------------------------------

    /// <summary>The learner's own subjects, in the app's data next to the settings.</summary>
    private readonly SubjectStore _imported = new(Path.Combine(Path.GetDirectoryName(SettingsStore.FilePath)!, "subjects"));

    /// <summary>Picking a folder makes sense where people see folders; on a phone a .rrl file does the job.</summary>
    public bool CanImportFolder => OperatingSystem.IsLinux() || OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    /// <summary>Something is being opened, maybe from outside ("Open with…"): the main view model shows the Library page.</summary>
    public event Action? LibraryRequested;

    /// <summary>The subject with this id was replaced or removed: pages that still show the old one have to go.</summary>
    public event Action<string>? SubjectChanged;

    public bool IsImported(Subject subject) => subject.Files is FolderSubjectFiles && _imported.Contains(subject.Id);

    [RelayCommand]
    private async Task ImportSubjectAsync()
    {
        if (StorageProvider is not { CanOpen: true } provider)
        {
            ErrorMessage = "This platform cannot open files.";
            return;
        }

        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import subjects",
            AllowMultiple = true,
            FileTypeFilter = [SubjectArchives, FilePickerFileTypes.All],
        });
        await ImportAsync(files.Select(PackSource.FromStorageFile).ToList());
    }

    [RelayCommand]
    private async Task ImportFolderAsync()
    {
        if (StorageProvider is not { CanPickFolder: true } provider)
        {
            ErrorMessage = "This platform cannot open folders.";
            return;
        }

        var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Import a subject folder" });
        if (folders.Count == 0)
            return;
        if (folders[0].TryGetLocalPath() is { } path)
            await ImportFolderAsync(path);
        else
            ErrorMessage = "Only folders on this computer can be imported.";
    }

    /// <summary>Copies a subject folder into the app and opens it.</summary>
    public Task ImportFolderAsync(string path) =>
        ImportAsync([(Path.GetFileName(Path.TrimEndingDirectorySeparator(path)), () => _imported.StageFolderAsync(path))]);

    /// <summary>Unpacks .rrl or .zip files into the app. A single subject is opened right away.</summary>
    public Task ImportAsync(IReadOnlyList<PackSource> archives) =>
        ImportAsync(archives.Select(archive => (archive.Name, (Func<Task<StagedSubject>>)(async () =>
        {
            await using var stream = await archive.OpenAsync();
            return await _imported.StageArchiveAsync(stream, archive.Name);
        }))).ToList());

    private async Task ImportAsync(IReadOnlyList<(string Name, Func<Task<StagedSubject>> Stage)> sources)
    {
        if (sources.Count == 0)
            return;

        _replaceAnswer?.TrySetResult(false); // a question still open from an earlier import: the learner moved on
        LibraryRequested?.Invoke();
        ErrorMessage = null;
        var errors = new List<string>();
        Subject? last = null;
        foreach (var (name, stage) in sources)
        {
            StagedSubject? staged = null;
            try
            {
                IsBusy = true;
                // On another thread: unpacking a course with many pictures must not freeze the app.
                staged = await Task.Run(stage);
                IsBusy = false;
                if (_imported.Contains(staged.Subject.Id) && !await AskReplaceAsync(staged.Subject))
                {
                    SubjectStore.Discard(staged);
                    continue;
                }

                IsBusy = true;
                last = await _imported.CommitAsync(staged);
                SubjectChanged?.Invoke(last.Id);
            }
            catch (Exception ex) when (ex is SubjectImportException or IOException or UnauthorizedAccessException)
            {
                if (staged is not null)
                    SubjectStore.Discard(staged);
                errors.Add($"{name}: {ex.Message}");
            }
            finally
            {
                IsBusy = false;
            }
        }

        if (last is not null)
            await LoadSubjectsAsync();
        if (errors.Count > 0)
            ErrorMessage = string.Join("\n\n", errors);
        else if (last is not null && sources.Count == 1)
            SubjectRequested?.Invoke(last);
    }

    /// <summary>Deletes an imported subject from the app; its progress stays for when it is imported again.</summary>
    public async Task RemoveImportedAsync(Subject subject)
    {
        ErrorMessage = null;
        try
        {
            _imported.Remove(subject.Id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorMessage = $"'{subject.Title}' could not be removed completely ({ex.Message}).";
        }
        SubjectChanged?.Invoke(subject.Id);
        await LoadSubjectsAsync();
    }

    // "…is already in your library. Replace it?" is asked on the Library page.
    private TaskCompletionSource<bool>? _replaceAnswer;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAskingReplace))]
    public partial string? ReplaceQuestion { get; set; }

    public bool IsAskingReplace => ReplaceQuestion is not null;

    private async Task<bool> AskReplaceAsync(Subject subject)
    {
        var current = (await _imported.LoadAsync(subject.Id)).Title;
        _replaceAnswer?.TrySetResult(false); // only one question at a time
        var answer = _replaceAnswer = new TaskCompletionSource<bool>();
        ReplaceQuestion = current == subject.Title
            ? $"'{subject.Title}' is already in your library. Replace it with this version? Your progress is kept."
            : $"'{subject.Title}' has the same folder name ('{subject.Id}') as '{current}' in your library. Replace '{current}' with it?";
        try
        {
            return await answer.Task;
        }
        finally
        {
            if (_replaceAnswer == answer)
            {
                _replaceAnswer = null;
                ReplaceQuestion = null;
            }
        }
    }

    [RelayCommand]
    private void Replace() => _replaceAnswer?.TrySetResult(true);

    [RelayCommand]
    private void KeepCurrent() => _replaceAnswer?.TrySetResult(false);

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
