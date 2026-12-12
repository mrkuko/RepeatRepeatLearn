using System.Diagnostics;
using RepeatRepeatLearn.Core.Model;
using RepeatRepeatLearn.Core.Study;

namespace RepeatRepeatLearn.Core.Loading;

/// <summary>Turns the plain tree read from a file into a <see cref="QuestionPack"/>.</summary>
internal sealed class PackMapper(string sourceName)
{
    private static readonly string[] TitleKeys = ["title", "name"];
    private static readonly string[] DescriptionKeys = ["description", "about"];
    private static readonly string[] QuestionListKeys = ["questions", "items", "cards"];

    private static readonly string[] IdKeys = ["id"];
    private static readonly string[] TypeKeys = ["type", "kind"];
    private static readonly string[] TextKeys = ["question", "text", "prompt", "front"];
    private static readonly string[] OptionKeys = ["options", "choices"];
    private static readonly string[] AnswerKeys = ["answer", "answers", "correct", "back"];
    private static readonly string[] PairKeys = ["pairs", "match", "connect"];
    private static readonly string[] HintKeys = ["hint"];
    private static readonly string[] ExplanationKeys = ["explanation", "explain", "why"];
    private static readonly string[] CaseKeys = ["caseSensitive"];
    private static readonly string[] ShuffleKeys = ["shuffle", "shuffleOptions"];
    private static readonly string[] SeeKeys = ["see", "notes"];

    private static readonly HashSet<string> KnownQuestionKeys = new(
        IdKeys.Concat(TypeKeys).Concat(TextKeys).Concat(OptionKeys).Concat(AnswerKeys)
              .Concat(PairKeys).Concat(HintKeys).Concat(ExplanationKeys).Concat(CaseKeys).Concat(ShuffleKeys).Concat(SeeKeys)
              .Append("tags"),
        StringComparer.OrdinalIgnoreCase);

    private readonly List<string> _warnings = [];

    public QuestionPack Map(object? root)
    {
        var fallbackTitle = Path.GetFileNameWithoutExtension(sourceName);
        string title = fallbackTitle;
        string? description = null;
        var keepOrder = false;
        object? questionsNode;

        switch (root)
        {
            case List<object?> list:
                questionsNode = list;
                break;
            case Dictionary<string, object?> obj:
                title = Str(obj, TitleKeys, "the pack") ?? fallbackTitle;
                description = Str(obj, DescriptionKeys, "the pack");
                keepOrder = Bool(obj, ShuffleKeys) == false;
                questionsNode = Get(obj, QuestionListKeys);
                if (questionsNode is null)
                    throw new FormatException("No questions found: the file needs a 'questions' list.");
                break;
            case null:
                throw new FormatException("The file is empty.");
            default:
                throw new FormatException("The file must contain a pack (title + questions) or a list of questions.");
        }

        if (questionsNode is not List<object?> items)
            throw new FormatException("'questions' must be a list.");

        var questions = new List<Question>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < items.Count; i++)
        {
            var label = $"Question {i + 1}";
            try
            {
                if (items[i] is not Dictionary<string, object?> qObj)
                    throw new FormatException("must be an object with at least 'question' and an answer.");

                var id = Str(qObj, IdKeys, label);
                if (id is not null)
                    label = $"Question {i + 1} (id '{id}')";

                var q = MapQuestion(qObj, id ?? $"{fallbackTitle}#{i + 1}", label);
                if (!ids.Add(q.Id))
                {
                    _warnings.Add($"{label}: the id is used more than once.");
                    var unique = $"{q.Id}#{i + 1}";
                    ids.Add(unique);
                    q = q with { Id = unique };
                }
                questions.Add(q with { Key = $"{sourceName}#{q.Id}", HasGeneratedId = id is null });
            }
            catch (FormatException ex)
            {
                _warnings.Add($"{label} was skipped: {ex.Message}");
            }
        }

        if (questions.Count == 0)
        {
            var reason = _warnings.Count > 0 ? "\n" + string.Join("\n", _warnings) : "";
            throw new FormatException("The file has no usable questions." + reason);
        }

        return new QuestionPack
        {
            Title = title,
            Description = description,
            Questions = questions,
            KeepOrder = keepOrder,
            Warnings = _warnings.Select(w => $"{sourceName}: {w}").ToList(),
        };
    }

    private Question MapQuestion(Dictionary<string, object?> obj, string id, string label)
    {
        foreach (var key in obj.Keys.Where(k => !KnownQuestionKeys.Contains(k)))
            _warnings.Add($"{label}: unknown field '{key}' was ignored.");

        var text = Str(obj, TextKeys, label);
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException("the question text is missing (field 'question').");

        var options = ReadOptions(obj, out var flagged);
        var answers = StrList(obj, AnswerKeys);
        var pairs = ReadPairs(obj);
        var typeName = Str(obj, TypeKeys, label);

        var type = typeName is null
            ? InferType(options, flagged, answers, pairs)
            : ParseType(typeName);

        var question = new Question
        {
            Id = id,
            Type = QuestionType.Single,
            Text = text,
            Hint = Str(obj, HintKeys, label),
            Explanation = Str(obj, ExplanationKeys, label),
            See = Str(obj, SeeKeys, label),
            CaseSensitive = Bool(obj, CaseKeys) ?? false,
            ShuffleOptions = Bool(obj, ShuffleKeys),
            Source = sourceName,
        };

        return type switch
        {
            ParsedType.Single or ParsedType.Multiple => BuildChoice(question, type, options, flagged, answers),
            ParsedType.TrueFalse => BuildTrueFalse(question, options, answers),
            ParsedType.Text => BuildText(question, answers, QuestionType.Text),
            ParsedType.Flashcard => BuildText(question, answers, QuestionType.Flashcard),
            ParsedType.Match => BuildMatch(question, pairs),
            _ => throw new UnreachableException(),
        };
    }

    private enum ParsedType { Single, Multiple, TrueFalse, Text, Match, Flashcard }

    private static ParsedType ParseType(string name)
    {
        var key = new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return key switch
        {
            "single" or "singlechoice" or "choice" or "radio" or "one" => ParsedType.Single,
            "multiple" or "multi" or "multiplechoice" or "checkbox" or "many" => ParsedType.Multiple,
            "truefalse" or "tf" or "bool" or "boolean" or "yesno" => ParsedType.TrueFalse,
            "text" or "open" or "input" or "typed" or "write" or "fillin" => ParsedType.Text,
            "match" or "matching" or "connect" or "pairs" => ParsedType.Match,
            "flashcard" or "card" or "reveal" or "selfcheck" => ParsedType.Flashcard,
            _ => throw new FormatException(
                $"unknown type '{name}'. Use single, multiple, truefalse, text, match or flashcard."),
        };
    }

    private static ParsedType InferType(List<string> options, HashSet<int> flagged, List<string> answers, List<MatchPair> pairs)
    {
        if (pairs.Count > 0) return ParsedType.Match;
        if (options.Count > 0) return flagged.Count + answers.Count > 1 ? ParsedType.Multiple : ParsedType.Single;
        if (answers.Count > 0) return ParsedType.Text;
        throw new FormatException("no answer given: add 'options' with a correct one, an 'answer', or 'pairs'.");
    }

    private static Question BuildChoice(Question q, ParsedType type, List<string> options, HashSet<int> flagged, List<string> answers)
    {
        if (options.Count < 2)
            throw new FormatException("a choice question needs at least 2 options.");

        var normalized = options.Select(o => AnswerChecker.Normalize(o, caseSensitive: false)).ToList();
        if (normalized.Distinct().Count() != normalized.Count)
            throw new FormatException("two options have the same text.");

        var correct = new HashSet<int>(flagged);
        foreach (var answer in answers)
        {
            var index = normalized.IndexOf(AnswerChecker.Normalize(answer, caseSensitive: false));
            if (index < 0)
                throw new FormatException($"the answer '{answer}' is not one of the options.");
            correct.Add(index);
        }

        if (correct.Count == 0)
            throw new FormatException("no option is marked correct (use 'answer', or 'correct: true' on an option).");
        if (type == ParsedType.Single && correct.Count > 1)
            throw new FormatException($"type is 'single' but {correct.Count} options are correct; use type 'multiple'.");

        return With(q, type == ParsedType.Multiple ? QuestionType.Multiple : QuestionType.Single, options: options, correct: correct);
    }

    private static Question BuildTrueFalse(Question q, List<string> options, List<string> answers)
    {
        if (answers.Count != 1 || ParseBool(answers[0]) is not { } value)
            throw new FormatException("a true/false question needs 'answer: true' or 'answer: false'.");
        if (options.Count is not (0 or 2))
            throw new FormatException("a true/false question takes either no options or exactly 2 labels (true first).");

        var labels = options.Count == 2 ? options : ["True", "False"];
        return With(q, QuestionType.Single, options: labels, correct: [value ? 0 : 1]) with { ShuffleOptions = false };
    }

    private static Question BuildText(Question q, List<string> answers, QuestionType type)
    {
        answers = answers.Where(a => !string.IsNullOrWhiteSpace(a)).ToList();
        if (answers.Count == 0)
            throw new FormatException("the 'answer' is missing.");
        return With(q, type, answers: answers);
    }

    private static Question BuildMatch(Question q, List<MatchPair> pairs)
    {
        if (pairs.Count < 2)
            throw new FormatException("a match question needs at least 2 pairs.");
        if (pairs.Select(p => AnswerChecker.Normalize(p.Left, false)).Distinct().Count() != pairs.Count)
            throw new FormatException("two pairs have the same left side.");
        return With(q, QuestionType.Match, pairs: pairs);
    }

    private static Question With(Question q, QuestionType type, List<string>? options = null, HashSet<int>? correct = null,
                                 List<string>? answers = null, List<MatchPair>? pairs = null) => q with
    {
        Type = type,
        Options = options ?? [],
        CorrectOptions = correct ?? [],
        Answers = answers ?? [],
        Pairs = pairs ?? [],
    };

    private static List<string> ReadOptions(Dictionary<string, object?> obj, out HashSet<int> flagged)
    {
        flagged = [];
        var node = Get(obj, OptionKeys);
        if (node is null)
            return [];
        if (node is not List<object?> list)
            throw new FormatException("'options' must be a list.");

        var options = new List<string>();
        foreach (var item in list)
        {
            switch (item)
            {
                case string s:
                    options.Add(s.Trim());
                    break;
                case Dictionary<string, object?> o:
                    var text = Str(o, ["text", "option", "value", "label"], "an option")
                        ?? throw new FormatException("an option has no 'text'.");
                    if (Bool(o, ["correct", "isCorrect", "right"]) == true)
                        flagged.Add(options.Count);
                    options.Add(text);
                    break;
                default:
                    throw new FormatException("an option is empty.");
            }
        }
        return options;
    }

    private static List<MatchPair> ReadPairs(Dictionary<string, object?> obj)
    {
        var node = Get(obj, PairKeys);
        switch (node)
        {
            case null:
                return [];
            // pairs: { ls: list files, cd: change directory }
            case Dictionary<string, object?> map:
                return map.Select(kv => new MatchPair(kv.Key.Trim(), (kv.Value as string)?.Trim()
                    ?? throw new FormatException($"pair '{kv.Key}' needs a text on its right side."))).ToList();
            case List<object?> list:
                return list.Select(ReadPair).ToList();
            default:
                throw new FormatException("'pairs' must be a list of { left, right }.");
        }
    }

    private static MatchPair ReadPair(object? item)
    {
        switch (item)
        {
            case Dictionary<string, object?> o:
                var left = Str(o, ["left", "term", "key"], "a pair");
                var right = Str(o, ["right", "definition", "value"], "a pair");
                if (left is null || right is null)
                    throw new FormatException("every pair needs 'left' and 'right'.");
                return new MatchPair(left, right);
            case List<object?> { Count: 2 } two when two[0] is string l && two[1] is string r:
                return new MatchPair(l.Trim(), r.Trim());
            default:
                throw new FormatException("every pair needs 'left' and 'right'.");
        }
    }

    private static object? Get(Dictionary<string, object?> obj, string[] keys)
    {
        foreach (var key in keys)
            if (obj.TryGetValue(key, out var value) && value is not null)
                return value;
        return null;
    }

    private static string? Str(Dictionary<string, object?> obj, string[] keys, string owner)
    {
        return Get(obj, keys) switch
        {
            null => null,
            string s => s.Trim() is { Length: > 0 } t ? t : null,
            _ => throw new FormatException($"'{keys[0]}' of {owner} must be plain text."),
        };
    }

    private static List<string> StrList(Dictionary<string, object?> obj, string[] keys)
    {
        var result = new List<string>();
        foreach (var key in keys)
        {
            if (!obj.TryGetValue(key, out var value))
                continue;
            switch (value)
            {
                case string s: result.Add(s.Trim()); break;
                case List<object?> list: result.AddRange(list.OfType<string>().Select(x => x.Trim())); break;
                case null: break;
                default: throw new FormatException($"'{key}' must be text or a list of texts.");
            }
        }
        return result;
    }

    private static bool? Bool(Dictionary<string, object?> obj, string[] keys) =>
        Get(obj, keys) is string s ? ParseBool(s) : null;

    internal static bool? ParseBool(string s) => s.Trim().ToLowerInvariant() switch
    {
        "true" or "yes" or "y" or "1" or "on" => true,
        "false" or "no" or "n" or "0" or "off" => false,
        _ => null,
    };
}
