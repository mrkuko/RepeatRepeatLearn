using System.Globalization;
using System.Text;
using RepeatRepeatLearn.Core.Model;

namespace RepeatRepeatLearn.Core.Study;

/// <summary>Decides whether an answer is right. Pure functions, no state.</summary>
public static class AnswerChecker
{
    /// <summary>
    /// Text used for comparing answers: trimmed, inner whitespace collapsed to single spaces,
    /// Unicode-normalized and, unless <paramref name="caseSensitive"/>, lower-cased.
    /// </summary>
    public static string Normalize(string? text, bool caseSensitive)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";

        var sb = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var c in text.Normalize(NormalizationForm.FormC).Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = true;
                continue;
            }
            if (pendingSpace)
            {
                sb.Append(' ');
                pendingSpace = false;
            }
            sb.Append(caseSensitive ? c : char.ToLower(c, CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    /// <summary>Right when exactly the correct options (indexes into <see cref="Question.Options"/>) are selected.</summary>
    public static bool CheckChoice(Question question, IEnumerable<int> selectedOptions) =>
        question.CorrectOptions.SetEquals(selectedOptions);

    /// <summary>Right when the typed text matches one of the accepted answers.</summary>
    public static bool CheckText(Question question, string? typed)
    {
        var given = Normalize(typed, question.CaseSensitive);
        return given.Length > 0 && question.Answers.Any(a => Normalize(a, question.CaseSensitive) == given);
    }

    /// <summary>
    /// For each pair (in <see cref="Question.Pairs"/> order), whether the chosen right side is correct.
    /// Compared by text, so two pairs may share the same right side.
    /// </summary>
    public static bool[] CheckMatch(Question question, IReadOnlyList<string?> chosenRights)
    {
        if (chosenRights.Count != question.Pairs.Count)
            throw new ArgumentException("One choice per pair is expected.", nameof(chosenRights));

        return question.Pairs
            .Select((pair, i) => chosenRights[i] is { } chosen && Normalize(chosen, false) == Normalize(pair.Right, false))
            .ToArray();
    }
}
