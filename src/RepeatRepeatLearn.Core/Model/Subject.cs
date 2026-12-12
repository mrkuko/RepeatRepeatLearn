using RepeatRepeatLearn.Core.Loading;
using RepeatRepeatLearn.Core.Notes;

namespace RepeatRepeatLearn.Core.Model;

/// <summary>
/// A course, e.g. one university subject: a list of topics, each with notes to read and quizzes to practise.
/// Loaded from a folder (see docs/SUBJECTS.md) or made from a single question pack.
/// </summary>
public sealed class Subject
{
    /// <summary>The folder name (or pack file name without extension). Stable, so progress can be keyed by it.</summary>
    public required string Id { get; init; }

    public required string Title { get; init; }

    public string? Description { get; init; }

    /// <summary>Language of the content as written in subject.yaml (e.g. "sk"), if given.</summary>
    public string? Language { get; init; }

    public required IReadOnlyList<Topic> Topics { get; init; }

    /// <summary>Whether to offer an exam that mixes the questions of every topic. Default true.</summary>
    public bool OffersFinalExam { get; init; } = true;

    /// <summary>
    /// Problems that did not stop loading: a missing file, a broken quiz that was skipped, an unknown field…
    /// Each starts with the file it is about.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    public IEnumerable<Quiz> AllQuizzes => Topics.SelectMany(t => t.Quizzes);

    /// <summary>Every question of every topic.</summary>
    public IEnumerable<Question> Questions => Topics.SelectMany(t => t.Questions);

    /// <summary>"subjectId/topicId": identifies a topic for its progress.</summary>
    public string KeyOf(Topic topic) => $"{Id}/{topic.Id}";

    /// <summary>Where the subject's files are (for pictures in the notes); null for a subject made from a single pack.</summary>
    public ISubjectFiles? Files { get; init; }

    /// <summary>The subject's folder within <see cref="Files"/> ("" = the root).</summary>
    public string Folder { get; init; } = "";

    /// <summary>
    /// Opens a file next to a topic's notes, e.g. a picture: <paramref name="relativePath"/> as written in the notes
    /// ("graf.png", "../shared/graf.png"). Null when the subject has no files, the path is a web address or leaves the subject.
    /// </summary>
    public Task<Stream>? OpenNotesFile(TopicNotes notes, string relativePath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notes);
        if (Files is null || relativePath.Contains("://", StringComparison.Ordinal) || relativePath.StartsWith('/'))
            return null;

        var parts = new List<string>(notes.Path.Split('/')[..^1]);
        foreach (var part in Uri.UnescapeDataString(relativePath).Split('/'))
        {
            if (part is "" or ".")
                continue;
            if (part == "..")
            {
                if (parts.Count == 0)
                    return null;
                parts.RemoveAt(parts.Count - 1);
            }
            else
            {
                parts.Add(part);
            }
        }

        var path = (Folder.Length == 0 ? "" : Folder + "/") + string.Join('/', parts);
        return Files.Paths.Contains(path) ? Files.OpenAsync(path, cancellationToken) : null;
    }

    /// <summary>The topic a question belongs to (also for questions of the final exam), or null.</summary>
    public Topic? TopicOf(Question question)
    {
        ArgumentNullException.ThrowIfNull(question);
        return Topics.FirstOrDefault(t => t.Quizzes.Any(q => q.Pack.Questions.Count > 0 && q.Pack.Questions[0].Source == question.Source));
    }

    /// <summary>
    /// Where to read about a question: the place its <see cref="Question.See"/> points to, otherwise the start of the notes
    /// of its own topic. Null when there are no notes to read.
    /// </summary>
    public NotesTarget? NotesFor(Question question)
    {
        var from = TopicOf(question);
        var target = NotesTarget.Resolve(Topics, from, question.See);
        return target ?? (from?.Notes is null ? null : new NotesTarget(from, null));
    }

    /// <summary>All quizzes of all topics as one pool, or null when the subject has no questions.</summary>
    public QuestionPack? BuildFinalExam()
    {
        var packs = AllQuizzes.Select(q => q.Pack).ToList();
        if (packs.Count == 0)
            return null;

        var merged = QuestionPack.Merge(packs);
        return new QuestionPack
        {
            Title = $"{Title} – final exam",
            Description = Description,
            Questions = merged.Questions,
            KeepOrder = merged.KeepOrder,
        };
    }
}

/// <summary>One chapter of a subject: notes and quizzes.</summary>
public sealed class Topic
{
    /// <summary>The folder name (or pack file name without extension), unique within the subject.</summary>
    public required string Id { get; init; }

    public required string Title { get; init; }

    public string? Description { get; init; }

    /// <summary>The learning notes, if the topic has any.</summary>
    public TopicNotes? Notes { get; init; }

    public IReadOnlyList<Quiz> Quizzes { get; init; } = [];

    /// <summary>Every question of the topic's quizzes.</summary>
    public IEnumerable<Question> Questions => Quizzes.SelectMany(q => q.Pack.Questions);
}

/// <summary>A topic's notes as Markdown.</summary>
/// <param name="Path">Where the notes file is, relative to the subject; images in the notes are relative to it.</param>
public sealed record TopicNotes(string Path, string Markdown)
{
    private NotesDocument? _document;

    /// <summary>The notes read into headings, paragraphs, lists… (done once, when first needed).</summary>
    public NotesDocument Document => _document ??= NotesParser.Parse(Markdown);
}

/// <summary>A place in the notes: a topic and one of its headings (null = the start of the notes).</summary>
public sealed record NotesTarget(Topic Topic, NotesHeading? Heading)
{
    /// <summary>
    /// What a question's "see" points to: "median" or "#median" (a heading in <paramref name="from"/>'s notes, by anchor or text),
    /// "02-water#boiling" (a heading of another topic; "notes#…" means the same topic) or "02-water" (another topic).
    /// Topics can be named by folder or by title. Null when it does not lead to any notes.
    /// </summary>
    public static NotesTarget? Resolve(IReadOnlyList<Topic> topics, Topic? from, string? see)
    {
        if (string.IsNullOrWhiteSpace(see))
            return null;

        see = see.Trim();
        string topicName, anchor;
        var hash = see.IndexOf('#');
        if (hash >= 0)
        {
            topicName = see[..hash].Trim();
            anchor = see[(hash + 1)..].Trim();
        }
        else if (from?.Notes?.Document.FindHeading(see) is null && FindTopic(topics, see) is not null)
        {
            // A heading of the question's own topic wins over a topic with the same name.
            topicName = see;
            anchor = "";
        }
        else
        {
            topicName = "";
            anchor = see;
        }

        var topic = topicName is "" || topicName.Equals("notes", StringComparison.OrdinalIgnoreCase) ? from : FindTopic(topics, topicName);
        if (topic?.Notes is not { } notes)
            return null;
        if (anchor.Length == 0)
            return new NotesTarget(topic, null);
        return notes.Document.FindHeading(anchor) is { } heading ? new NotesTarget(topic, heading) : null;
    }

    private static Topic? FindTopic(IReadOnlyList<Topic> topics, string name)
    {
        var slug = Anchors.Slug(name);
        return topics.FirstOrDefault(t => t.Id.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? topics.FirstOrDefault(t => slug.Length > 0 && (Anchors.Slug(t.Id) == slug || Anchors.Slug(t.Title) == slug));
    }
}

/// <summary>One question pack of a topic.</summary>
public sealed class Quiz
{
    /// <summary>The file name without extension, unique within the topic.</summary>
    public required string Id { get; init; }

    public required string Title { get; init; }

    public required QuestionPack Pack { get; init; }
}

/// <summary>Every subject found in a folder such as subjects/, plus what could not be loaded.</summary>
public sealed record SubjectLibrary(IReadOnlyList<Subject> Subjects, IReadOnlyList<string> Warnings);
