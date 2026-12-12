using RepeatRepeatLearn.Core.Model;

namespace RepeatRepeatLearn.Core.Loading;

/// <summary>
/// Reads subjects (docs/SUBJECTS.md): a folder per subject, a folder per topic with notes.md and quiz files.
/// A single pack file counts as a subject with one topic, so loose packs keep working.
/// Only a missing root folder is an error; everything else that is wrong becomes a warning and the rest still loads.
/// </summary>
public static class SubjectLoader
{
    private const string NotesFileName = "notes.md";

    /// <summary>
    /// Every subject in a library folder such as subjects/: each subfolder is a subject and each pack file on the
    /// top level is a one-topic subject. Sorted by name, "2" before "10".
    /// </summary>
    public static async Task<SubjectLibrary> LoadLibraryAsync(ISubjectFiles files, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        var subjects = new List<Subject>();
        var warnings = new List<string>();
        var (folders, topFiles) = Split(files.Paths);
        // Ids must be unique, as progress is kept by them: a folder keeps its name, and a pack file whose name
        // without extension is already taken (demo.yaml next to demo.json) is known by its full file name.
        var ids = new HashSet<string>(folders, StringComparer.OrdinalIgnoreCase);

        var entries = folders.Select(name => (Name: name, IsFolder: true))
            .Concat(topFiles.Where(IsPackFile).Select(name => (Name: name, IsFolder: false)))
            .OrderBy(e => Names.NaturalKey(e.Name), StringComparer.OrdinalIgnoreCase);

        foreach (var (name, isFolder) in entries)
        {
            if (isFolder)
            {
                var subject = await LoadSubjectAsync(files, name, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (subject.Topics.Count > 0)
                    subjects.Add(subject);
                else
                    warnings.Add($"{name}: no topics found (a topic is a folder with notes.md or quiz files); the folder was ignored.");
                continue;
            }

            try
            {
                var text = await ReadAsync(files, name, cancellationToken).ConfigureAwait(false);
                var stem = Path.GetFileNameWithoutExtension(name);
                subjects.Add(FromPack(PackLoader.Parse(text, name), name, ids.Add(stem) ? stem : name));
            }
            catch (PackLoadException ex)
            {
                warnings.Add(ex.Message);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"{name}: could not be read ({ex.Message}).");
            }
        }

        return new SubjectLibrary(subjects, warnings);
    }

    /// <summary>One subject from <paramref name="folder"/> ("" = the root of <paramref name="files"/>).</summary>
    /// <param name="id">The subject's id; default: the folder's name.</param>
    public static async Task<Subject> LoadSubjectAsync(ISubjectFiles files, string folder = "", string? id = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        folder = folder.Trim('/');
        var prefix = folder.Length == 0 ? "" : folder + "/";
        id ??= folder.Length == 0 ? "subject" : folder.Split('/')[^1];

        var context = new Context(files, prefix, id, cancellationToken);
        var paths = files.Paths.Where(p => p.StartsWith(prefix, StringComparison.Ordinal)).Select(p => p[prefix.Length..]).ToList();
        var (subfolders, topFiles) = Split(paths);

        var manifest = new SubjectManifest();
        var manifestFile = context.FindManifest(topFiles, SubjectManifests.SubjectFileStem);
        if (manifestFile is not null && await context.TryReadAsync(manifestFile).ConfigureAwait(false) is { } subjectText)
            manifest = SubjectManifests.ReadSubject(subjectText, context.Source(manifestFile), context.Warnings);

        // A topic is a folder with notes or quizzes directly inside it, or a quiz file on the subject's top level.
        // Other folders (e.g. shared images) are not topics.
        var topicFolders = subfolders.Where(name => paths.Any(p =>
            p.StartsWith(name + "/", StringComparison.Ordinal) && p.Count(c => c == '/') == 1 && IsContentFile(p)));
        var topicFiles = topFiles.Where(name => IsPackFile(name) && name != manifestFile);
        var candidates = topicFolders.Concat(topicFiles).ToList();

        var order = context.Order(candidates, manifest.Topics?.Select(e => e.Path).ToList(), "topics", manifestFile);

        var topics = new List<Topic>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in order)
        {
            var entry = manifest.Topics?.FirstOrDefault(e => Matches(name, e.Path));
            var isFolder = subfolders.Contains(name);
            var topic = isFolder
                ? await LoadTopicFolderAsync(context, name, paths, entry).ConfigureAwait(false)
                : await LoadTopicFileAsync(context, name, entry).ConfigureAwait(false);
            if (topic is null)
                continue;
            if (!ids.Add(topic.Id))
            {
                topic = new Topic { Id = name, Title = topic.Title, Description = topic.Description, Notes = topic.Notes, Quizzes = topic.Quizzes };
                ids.Add(name);
            }
            topics.Add(topic);
        }

        foreach (var topic in topics)
            foreach (var question in topic.Quizzes.SelectMany(q => q.Pack.Questions))
                if (!string.IsNullOrWhiteSpace(question.See) && NotesTarget.Resolve(topics, topic, question.See) is null)
                    context.Warnings.Add($"{question.Source}: question '{question.Id}': 'see: {question.See}' does not lead to any notes " +
                        "(no topic with notes or heading of that name).");

        return new Subject
        {
            Id = id,
            Files = files,
            Folder = folder,
            Title = manifest.Title ?? Names.Readable(id),
            Description = manifest.Description,
            Language = manifest.Language,
            Topics = topics,
            OffersFinalExam = manifest.FinalExam ?? topics.Count(t => t.Quizzes.Count > 0) > 1,
            Warnings = context.Warnings,
        };
    }

    /// <summary>A single question pack as a subject with one topic and one quiz (how loose pack files are shown).</summary>
    /// <param name="id">The subject's id; default: the file name without extension.</param>
    public static Subject FromPack(QuestionPack pack, string fileName, string? id = null)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var quiz = QuizFrom(pack, fileName);
        return new Subject
        {
            Id = id ?? quiz.Id,
            Title = quiz.Title,
            Description = pack.Description,
            Topics = [new Topic { Id = quiz.Id, Title = quiz.Title, Description = pack.Description, Quizzes = [quiz] }],
            OffersFinalExam = false,
            Warnings = pack.Warnings,
        };
    }

    private static async Task<Topic?> LoadTopicFileAsync(Context context, string fileName, TopicEntry? entry)
    {
        var quiz = await context.LoadQuizAsync(fileName).ConfigureAwait(false);
        if (quiz is null)
            return null;
        return new Topic
        {
            Id = quiz.Id,
            Title = entry?.Title ?? quiz.Title,
            Description = entry?.Description ?? quiz.Pack.Description,
            Quizzes = [quiz],
        };
    }

    private static async Task<Topic> LoadTopicFolderAsync(Context context, string folder, List<string> subjectPaths, TopicEntry? entry)
    {
        var files = subjectPaths
            .Where(p => p.StartsWith(folder + "/", StringComparison.Ordinal))
            .Select(p => p[(folder.Length + 1)..])
            .Where(p => !p.Contains('/'))
            .ToList();
        string Path(string file) => $"{folder}/{file}";

        var manifest = new TopicManifest();
        var manifestFile = context.FindManifest(files, SubjectManifests.TopicFileStem, folder);
        if (manifestFile is not null && await context.TryReadAsync(Path(manifestFile)).ConfigureAwait(false) is { } topicText)
            manifest = SubjectManifests.ReadTopic(topicText, context.Source(Path(manifestFile)), context.Warnings);

        TopicNotes? notes = null;
        if (PickNotes(context, files, manifest, folder, manifestFile) is { } notesFile
            && await context.TryReadAsync(Path(notesFile)).ConfigureAwait(false) is { } markdown)
            notes = new TopicNotes(Path(notesFile), markdown);

        var quizFiles = files.Where(f => IsPackFile(f) && f != manifestFile).ToList();
        var quizzes = new List<Quiz>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var manifestPath = manifestFile is null ? null : Path(manifestFile);
        foreach (var file in context.Order(quizFiles, manifest.Quizzes, "quizzes", manifestPath))
        {
            if (await context.LoadQuizAsync(Path(file)).ConfigureAwait(false) is not { } quiz)
                continue;
            if (!ids.Add(quiz.Id))
            {
                quiz = new Quiz { Id = file, Title = quiz.Title, Pack = quiz.Pack };
                ids.Add(file);
            }
            quizzes.Add(quiz);
        }

        return new Topic
        {
            Id = folder,
            Title = entry?.Title ?? manifest.Title ?? Names.Readable(folder, dropNumber: true),
            Description = entry?.Description ?? manifest.Description,
            Notes = notes,
            Quizzes = quizzes,
        };
    }

    /// <summary>The notes named in topic.yaml, else notes.md, else the only .md file.</summary>
    private static string? PickNotes(Context context, List<string> files, TopicManifest manifest, string folder, string? manifestFile)
    {
        var markdown = files.Where(IsMarkdown).OrderBy(f => Names.NaturalKey(f), StringComparer.OrdinalIgnoreCase).ToList();
        if (manifest.Notes is { } named)
        {
            var found = files.FirstOrDefault(f => f.Equals(named, StringComparison.OrdinalIgnoreCase));
            if (found is not null)
                return found;
            context.Warnings.Add($"{context.Source($"{folder}/{manifestFile}")}: the notes file '{named}' was not found.");
        }

        var notes = markdown.FirstOrDefault(f => f.Equals(NotesFileName, StringComparison.OrdinalIgnoreCase));
        if (notes is not null || markdown.Count == 0)
            return notes;
        if (markdown.Count > 1)
            context.Warnings.Add($"{context.Source(folder)}: several .md files and no notes.md; '{markdown[0]}' is used as the notes " +
                "(name the notes file notes.md or set 'notes' in topic.yaml).");
        return markdown[0];
    }

    private static Quiz QuizFrom(QuestionPack pack, string path)
    {
        var fileName = path.Split('/')[^1];
        var stem = System.IO.Path.GetFileNameWithoutExtension(fileName);
        // A pack without its own title is called after its file name: show that name readably.
        var title = pack.Title == stem ? Names.Readable(fileName) : pack.Title;
        return new Quiz { Id = stem, Title = title, Pack = pack };
    }

    /// <summary>The folders and the files directly in the root of a list of relative paths.</summary>
    private static (HashSet<string> Folders, List<string> Files) Split(IEnumerable<string> paths)
    {
        var folders = new HashSet<string>(StringComparer.Ordinal);
        var files = new List<string>();
        foreach (var path in paths)
        {
            var slash = path.IndexOf('/');
            if (slash < 0)
                files.Add(path);
            else if (slash > 0)
                folders.Add(path[..slash]);
        }
        return (folders, files);
    }

    /// <summary>Whether a name in a manifest list means this file or folder: the exact name, or a quiz file without its extension.</summary>
    private static bool Matches(string name, string wanted)
    {
        wanted = wanted.Trim().TrimEnd('/');
        return name.Equals(wanted, StringComparison.OrdinalIgnoreCase)
            || IsPackFile(name) && System.IO.Path.GetFileNameWithoutExtension(name).Equals(wanted, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPackFile(string path) => PackLoader.FormatFromFileName(path) is not null;

    private static bool IsMarkdown(string path) => path.EndsWith(".md", StringComparison.OrdinalIgnoreCase);

    private static bool IsContentFile(string path) => IsPackFile(path) || IsMarkdown(path);

    private static async Task<string> ReadAsync(ISubjectFiles files, string path, CancellationToken cancellationToken)
    {
        await using var stream = await files.OpenAsync(path, cancellationToken).ConfigureAwait(false);
        return await PackLoader.ReadTextAsync(stream, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>What loading one subject needs everywhere: the files, where the subject is, and its warnings.</summary>
    private sealed class Context(ISubjectFiles files, string prefix, string subjectId, CancellationToken cancellationToken)
    {
        public List<string> Warnings { get; } = [];

        /// <summary>
        /// Progress keys that name the subject and the path inside it ("analytic-math/01-intro/quiz.yaml#q3"), whether the
        /// subject is a folder among others or opened on its own, so two subjects never share a key.
        /// </summary>
        private QuestionPack WithProgressKeys(QuestionPack pack, string path) => new()
        {
            Title = pack.Title,
            Description = pack.Description,
            KeepOrder = pack.KeepOrder,
            Warnings = pack.Warnings,
            Questions = pack.Questions.Select(q => q with { Key = $"{subjectId}/{path}#{q.Id}" }).ToList(),
        };

        /// <summary>A path inside the subject as shown in warnings, e.g. "analytic-math/01-intro/quiz.yaml".</summary>
        public string Source(string path) => prefix + path;

        public Task<string> ReadAsync(string path) => SubjectLoader.ReadAsync(files, prefix + path, cancellationToken);

        /// <summary>The file's text, or null (and a warning) when it cannot be read.</summary>
        public async Task<string?> TryReadAsync(string path)
        {
            try
            {
                return await ReadAsync(path).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Warnings.Add($"{Source(path)}: could not be read ({ex.Message}).");
                return null;
            }
        }

        public string? FindManifest(List<string> names, string stem, string? folder = null)
        {
            var found = names.Where(n => SubjectManifests.IsManifest(n, stem))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
            if (found.Count > 1)
            {
                var where = folder is null ? "" : folder + "/";
                Warnings.Add($"{Source(where + found[0])}: there are several {stem} files ({string.Join(", ", found)}); only this one is used.");
            }
            return found.FirstOrDefault();
        }

        public async Task<Quiz?> LoadQuizAsync(string path)
        {
            try
            {
                var pack = PackLoader.Parse(await ReadAsync(path).ConfigureAwait(false), Source(path));
                Warnings.AddRange(pack.Warnings);
                // Progress is kept by id: a made-up id ("quiz#3") moves to another question when questions are added.
                if (pack.Questions.Count(q => q.HasGeneratedId) is var missing and > 0)
                    Warnings.Add($"{Source(path)}: {(missing == 1 ? "1 question has" : $"{missing} questions have")} no 'id'; " +
                        "give every question one so its progress is kept when questions are added or moved.");
                return QuizFrom(WithProgressKeys(pack, path), path);
            }
            catch (PackLoadException ex)
            {
                Warnings.Add(ex.Message + " The quiz was skipped.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Warnings.Add($"{Source(path)}: could not be read ({ex.Message}). The quiz was skipped.");
            }
            return null;
        }

        /// <summary>
        /// The names in the order a manifest lists them (with or without the file extension), then the ones it does not
        /// list, sorted by name. Without a list: sorted by name, "2" before "10".
        /// </summary>
        public List<string> Order(List<string> available, IReadOnlyList<string>? listed, string listName, string? manifestPath)
        {
            var natural = available.OrderBy(n => Names.NaturalKey(n), StringComparer.OrdinalIgnoreCase).ToList();
            if (listed is null)
                return natural;

            var manifest = Source(manifestPath ?? "");
            var result = new List<string>();
            foreach (var wanted in listed)
            {
                var match = natural.FirstOrDefault(n => n.Equals(wanted.Trim().TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                    ?? natural.FirstOrDefault(n => Matches(n, wanted));
                if (match is null)
                    Warnings.Add($"{manifest}: '{wanted}' is listed in '{listName}' but was not found.");
                else if (!result.Contains(match))
                    result.Add(match);
            }

            foreach (var name in natural.Where(n => !result.Contains(n)))
            {
                Warnings.Add($"{manifest}: '{name}' is not listed in '{listName}'; it was added at the end.");
                result.Add(name);
            }
            return result;
        }
    }
}
