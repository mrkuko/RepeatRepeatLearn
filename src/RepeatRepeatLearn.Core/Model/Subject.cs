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
}

/// <summary>A topic's notes as Markdown.</summary>
/// <param name="Path">Where the notes file is, relative to the subject; images in the notes are relative to it.</param>
public sealed record TopicNotes(string Path, string Markdown);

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
