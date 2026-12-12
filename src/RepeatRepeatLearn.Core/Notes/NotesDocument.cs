namespace RepeatRepeatLearn.Core.Notes;

// A topic's notes after reading the Markdown: a small, UI-free model that the app turns into controls.
// Only what learning notes need is kept; anything else Markdown can express ends up as plain text.

/// <summary>Learning notes: blocks in reading order, plus the headings for a table of contents and links.</summary>
public sealed class NotesDocument
{
    internal NotesDocument(IReadOnlyList<NotesBlock> blocks)
    {
        Blocks = blocks;
        Headings = Flatten(blocks).OfType<NotesHeading>().ToList();
    }

    public static NotesDocument Empty { get; } = new([]);

    public IReadOnlyList<NotesBlock> Blocks { get; }

    /// <summary>Every heading in order, each with a unique <see cref="NotesHeading.Anchor"/>.</summary>
    public IReadOnlyList<NotesHeading> Headings { get; }

    /// <summary>
    /// The heading a link points to: its anchor ("median", "#median") or its text ("Medián").
    /// Letter case, accents and punctuation do not matter. Null when there is no such heading.
    /// </summary>
    public NotesHeading? FindHeading(string anchorOrText)
    {
        var slug = Anchors.Slug(anchorOrText.TrimStart('#'));
        return slug.Length == 0 ? null : Headings.FirstOrDefault(h => h.Anchor == slug);
    }

    private static IEnumerable<NotesBlock> Flatten(IEnumerable<NotesBlock> blocks)
    {
        foreach (var block in blocks)
        {
            yield return block;
            var children = block switch
            {
                NotesQuote q => q.Blocks,
                NotesList l => l.Items.SelectMany(i => i),
                _ => [],
            };
            foreach (var child in Flatten(children))
                yield return child;
        }
    }
}

public abstract record NotesBlock;

/// <param name="Level">1 for "#", 2 for "##", …</param>
/// <param name="Anchor">Unique within the notes, e.g. "median" for "## Medián"; links and the table of contents use it.</param>
public sealed record NotesHeading(int Level, IReadOnlyList<NotesInline> Content, string Anchor) : NotesBlock
{
    public string Text => NotesInline.PlainText(Content);
}

public sealed record NotesParagraph(IReadOnlyList<NotesInline> Content) : NotesBlock;

/// <param name="Start">The first number of an ordered list.</param>
/// <param name="Items">Each item is a list of blocks (usually one paragraph, maybe a nested list).</param>
public sealed record NotesList(bool Ordered, int Start, IReadOnlyList<IReadOnlyList<NotesBlock>> Items) : NotesBlock;

public sealed record NotesQuote(IReadOnlyList<NotesBlock> Blocks) : NotesBlock;

public sealed record NotesCode(string Code) : NotesBlock;

/// <summary>A formula on its own line: <c>$$ … $$</c>.</summary>
public sealed record NotesMath(string Latex) : NotesBlock;

public enum NotesAlignment { Default, Left, Center, Right }

/// <param name="Rows">Rows of cells; with <paramref name="HasHeader"/> the first row is the header.</param>
public sealed record NotesTable(
    IReadOnlyList<IReadOnlyList<IReadOnlyList<NotesInline>>> Rows,
    IReadOnlyList<NotesAlignment> Alignments,
    bool HasHeader) : NotesBlock;

/// <summary>A horizontal line (<c>---</c>).</summary>
public sealed record NotesRule : NotesBlock;

[Flags]
public enum NotesTextStyle
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Code = 4,
    Strike = 8,
    Superscript = 16,
    Subscript = 32,
}

public abstract record NotesInline
{
    /// <summary>The text without formatting (formulas as their LaTeX).</summary>
    public static string PlainText(IEnumerable<NotesInline> inlines) => string.Concat(inlines.Select(i => i switch
    {
        NotesText t => t.Text,
        NotesFormula f => f.Latex,
        NotesLink l => PlainText(l.Content),
        NotesImage im => im.Alt,
        NotesLineBreak => " ",
        _ => "",
    }));
}

public sealed record NotesText(string Text, NotesTextStyle Style = NotesTextStyle.None) : NotesInline;

/// <summary>A formula inside text: <c>$ … $</c> (or <c>$$ … $$</c> with <paramref name="Display"/>).</summary>
public sealed record NotesFormula(string Latex, bool Display = false) : NotesInline;

/// <param name="Url">A web address, or "#anchor" for a heading of the same notes.</param>
public sealed record NotesLink(string Url, IReadOnlyList<NotesInline> Content) : NotesInline;

/// <param name="Source">The picture's path, relative to the notes file (or a web address).</param>
public sealed record NotesImage(string Source, string Alt) : NotesInline;

public sealed record NotesLineBreak : NotesInline;

/// <summary>Heading anchors: "## Medián a modus" → "median-a-modus".</summary>
public static class Anchors
{
    /// <summary>Lower case, accents removed, every run of other characters turned into one "-".</summary>
    public static string Slug(string text)
    {
        var plain = new System.Text.StringBuilder();
        foreach (var c in text.Normalize(System.Text.NormalizationForm.FormD))
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark)
                continue;
            plain.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        }
        return System.Text.RegularExpressions.Regex.Replace(plain.ToString(), "-+", "-").Trim('-');
    }
}
