namespace RepeatRepeatLearn.Core.Model;

/// <summary>How a question is answered.</summary>
public enum QuestionType
{
    /// <summary>Pick exactly one option (true/false questions are loaded as this type).</summary>
    Single,

    /// <summary>Pick every correct option.</summary>
    Multiple,

    /// <summary>Type the answer; it is compared with the accepted answers.</summary>
    Text,

    /// <summary>Connect every left item with its right item.</summary>
    Match,

    /// <summary>Think of the answer, reveal it, then say whether you knew it.</summary>
    Flashcard,
}

/// <summary>One left/right pair of a <see cref="QuestionType.Match"/> question.</summary>
public sealed record MatchPair(string Left, string Right);

/// <summary>A question as loaded from a question file. Immutable.</summary>
public sealed record Question
{
    /// <summary>Unique within a pack. Taken from the file, or generated as "file#n".</summary>
    public required string Id { get; init; }

    public required QuestionType Type { get; init; }

    /// <summary>The question itself (may contain line breaks).</summary>
    public required string Text { get; init; }

    /// <summary>Choices for <see cref="QuestionType.Single"/> and <see cref="QuestionType.Multiple"/>.</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>Indexes into <see cref="Options"/> of the correct choices.</summary>
    public IReadOnlySet<int> CorrectOptions { get; init; } = new HashSet<int>();

    /// <summary>
    /// Accepted answers for <see cref="QuestionType.Text"/>; the answer shown for
    /// <see cref="QuestionType.Flashcard"/>. The first one is the one displayed as "the" answer.
    /// </summary>
    public IReadOnlyList<string> Answers { get; init; } = [];

    /// <summary>
    /// Whether options may be shown in random order. Null follows the study setting;
    /// false keeps the file's order (used for true/false and "all of the above" style lists).
    /// </summary>
    public bool? ShuffleOptions { get; init; }

    /// <summary>Text answers only: compare letter case too.</summary>
    public bool CaseSensitive { get; init; }

    /// <summary>Pairs for <see cref="QuestionType.Match"/>, in the file's order.</summary>
    public IReadOnlyList<MatchPair> Pairs { get; init; } = [];

    /// <summary>Optional nudge shown before answering, when hints are enabled.</summary>
    public string? Hint { get; init; }

    /// <summary>Optional explanation shown after answering.</summary>
    public string? Explanation { get; init; }

    /// <summary>
    /// Where the topic's notes explain this question, e.g. "median" (a heading of the same topic's notes) or
    /// "02-water#boiling" (another topic). Used for "Read in notes" after answering.
    /// </summary>
    public string? See { get; init; }

    /// <summary>Name of the file the question came from.</summary>
    public string Source { get; init; } = "";

    /// <summary>True when the file gave no <c>id</c> and one was made up from the question's position.</summary>
    public bool HasGeneratedId { get; init; }

    /// <summary>
    /// Identifies the question for learning progress: its file and its id as loaded ("course/01-intro/quiz.yaml#q3").
    /// Stays the same when packs are merged (a final exam) even if <see cref="Id"/> has to change there.
    /// </summary>
    public string Key
    {
        get => field ?? $"{Source}#{Id}";
        init;
    }

    /// <summary>The correct answer as one human-readable string.</summary>
    public string CorrectAnswerText => Type switch
    {
        QuestionType.Single or QuestionType.Multiple =>
            string.Join(", ", CorrectOptions.Order().Select(i => Options[i])),
        QuestionType.Match => string.Join("\n", Pairs.Select(p => $"{p.Left} → {p.Right}")),
        _ => Answers.Count > 0 ? Answers[0] : "",
    };
}
