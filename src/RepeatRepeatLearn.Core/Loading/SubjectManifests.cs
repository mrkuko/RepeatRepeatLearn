namespace RepeatRepeatLearn.Core.Loading;

/// <summary>A topic as listed in subject.yaml: the folder (or pack file) and optional overrides.</summary>
internal sealed record TopicEntry(string Path, string? Title, string? Description);

/// <summary>The optional subject.yaml (or .json / .xml) at the top of a subject folder.</summary>
internal sealed record SubjectManifest(
    string? Title = null, string? Description = null, string? Language = null,
    bool? FinalExam = null, IReadOnlyList<TopicEntry>? Topics = null);

/// <summary>The optional topic.yaml (or .json / .xml) inside a topic folder.</summary>
internal sealed record TopicManifest(
    string? Title = null, string? Description = null, string? Notes = null, IReadOnlyList<string>? Quizzes = null);

/// <summary>
/// Reads subject and topic manifests from the same plain tree as question packs, so JSON, YAML and XML all work.
/// Nothing here throws: problems become warnings and the defaults are used.
/// </summary>
internal static class SubjectManifests
{
    public const string SubjectFileStem = "subject";
    public const string TopicFileStem = "topic";

    /// <summary>Whether a file name is "subject.yaml", "topic.json" etc. for the given stem.</summary>
    public static bool IsManifest(string fileName, string stem) =>
        PackLoader.FormatFromFileName(fileName) is not null
        && Path.GetFileNameWithoutExtension(fileName).Equals(stem, StringComparison.OrdinalIgnoreCase);

    public static SubjectManifest ReadSubject(string content, string sourceName, List<string> warnings)
    {
        if (Read(content, sourceName, warnings) is not { } f)
            return new SubjectManifest();

        var manifest = new SubjectManifest(
            Title: f.Text("title", "name"),
            Description: f.Text("description", "about"),
            Language: f.Text("language", "lang"),
            FinalExam: f.Flag("finalExam", "final"),
            Topics: f.List("topics", "topic")?.Select(f.TopicEntry).OfType<TopicEntry>().ToList());
        f.WarnAboutUnknownFields();
        return manifest;
    }

    public static TopicManifest ReadTopic(string content, string sourceName, List<string> warnings)
    {
        if (Read(content, sourceName, warnings) is not { } f)
            return new TopicManifest();

        var manifest = new TopicManifest(
            Title: f.Text("title", "name"),
            Description: f.Text("description", "about"),
            Notes: f.Text("notes"),
            Quizzes: f.List("quizzes", "quiz")?.Select(item => f.FileName(item, "quizzes")).OfType<string>().ToList());
        f.WarnAboutUnknownFields();
        return manifest;
    }

    private static Fields? Read(string content, string sourceName, List<string> warnings)
    {
        object? tree;
        try
        {
            tree = PackLoader.ReadTree(content, PackLoader.DetectFormat(sourceName, content));
        }
        catch (FormatException ex)
        {
            warnings.Add($"{sourceName}: {ex.Message} The file was ignored.");
            return null;
        }

        switch (tree)
        {
            case null:
                return null; // An empty manifest is the same as none.
            case Dictionary<string, object?> obj:
                return new Fields(obj, sourceName, warnings);
            default:
                warnings.Add($"{sourceName}: must contain fields such as 'title'. The file was ignored.");
                return null;
        }
    }

    /// <summary>Reads fields of one object and remembers which ones were asked for, to report the rest as typos.</summary>
    private sealed class Fields(Dictionary<string, object?> obj, string sourceName, List<string> warnings)
    {
        private readonly HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);

        public string? Text(params string[] keys) => Text(obj, keys);

        public bool? Flag(params string[] keys)
        {
            if (Get(obj, keys) is not { } value)
                return null;
            if (value is string s && PackMapper.ParseBool(s) is { } flag)
                return flag;
            warnings.Add($"{sourceName}: '{keys[0]}' must be true or false; it was ignored.");
            return null;
        }

        /// <summary>A list; a single value counts as a list of one (XML gives a single child element that way).</summary>
        public List<object?>? List(params string[] keys) => Get(obj, keys) switch
        {
            null => null,
            List<object?> list => list,
            var single => [single],
        };

        /// <summary>"01-intro" or { folder: 01-intro, title: …, description: … }.</summary>
        public TopicEntry? TopicEntry(object? item)
        {
            switch (item)
            {
                case string path when path.Trim().Length > 0:
                    return new TopicEntry(path.Trim(), null, null);
                case Dictionary<string, object?> entry:
                    var path2 = Text(entry, ["folder", "file", "path"]);
                    var title = Text(entry, ["title", "name"]);
                    var description = Text(entry, ["description", "about"]);
                    foreach (var key in entry.Keys.Where(k => k is not ("folder" or "file" or "path" or "title" or "name" or "description" or "about")))
                        warnings.Add($"{sourceName}: unknown field '{key}' in a topic was ignored.");
                    if (path2 is not null)
                        return new TopicEntry(path2, title, description);
                    warnings.Add($"{sourceName}: a topic without 'folder' was ignored.");
                    return null;
                default:
                    warnings.Add($"{sourceName}: every topic must be a folder name or have a 'folder' field; one was ignored.");
                    return null;
            }
        }

        public string? FileName(object? item, string listName)
        {
            if (item is string s && s.Trim().Length > 0)
                return s.Trim();
            warnings.Add($"{sourceName}: every entry of '{listName}' must be a file name; one was ignored.");
            return null;
        }

        public void WarnAboutUnknownFields()
        {
            foreach (var key in obj.Keys.Where(k => !_known.Contains(k)))
                warnings.Add($"{sourceName}: unknown field '{key}' was ignored.");
        }

        private object? Get(Dictionary<string, object?> from, string[] keys)
        {
            if (ReferenceEquals(from, obj))
                _known.UnionWith(keys);
            foreach (var key in keys)
                if (from.TryGetValue(key, out var value) && value is not null)
                    return value;
            return null;
        }

        private string? Text(Dictionary<string, object?> from, string[] keys)
        {
            switch (Get(from, keys))
            {
                case null:
                    return null;
                case string s:
                    return s.Trim() is { Length: > 0 } t ? t : null;
                default:
                    warnings.Add($"{sourceName}: '{keys[0]}' must be plain text; it was ignored.");
                    return null;
            }
        }
    }
}
