using System.Globalization;
using Markdig;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace RepeatRepeatLearn.Core.Notes;

/// <summary>Reads Markdown notes (with tables and <c>$…$</c> formulas) into a <see cref="NotesDocument"/>.</summary>
public static class NotesParser
{
    // HTML is shown as text: notes are content, not a web page.
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseMathematics()
        .UseEmphasisExtras()
        .UseAutoLinks()
        .DisableHtml()
        .Build();

    public static NotesDocument Parse(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var anchors = new HashSet<string>(StringComparer.Ordinal);
        return new NotesDocument(Blocks(Markdown.Parse(markdown, Pipeline), anchors));
    }

    private static List<NotesBlock> Blocks(ContainerBlock container, HashSet<string> anchors)
    {
        var blocks = new List<NotesBlock>();
        foreach (var block in container)
        {
            switch (block)
            {
                case HeadingBlock h:
                    var content = Inlines(h.Inline);
                    blocks.Add(new NotesHeading(h.Level, content, UniqueAnchor(NotesInline.PlainText(content), anchors)));
                    break;
                case MathBlock math: // before CodeBlock: a math block is a kind of fenced block
                    blocks.Add(new NotesMath(math.Lines.ToString().Trim()));
                    break;
                case CodeBlock code:
                    blocks.Add(new NotesCode(code.Lines.ToString().TrimEnd()));
                    break;
                case ParagraphBlock p:
                    blocks.Add(new NotesParagraph(Inlines(p.Inline)));
                    break;
                case ListBlock list:
                    var start = int.TryParse(list.OrderedStart, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 1;
                    blocks.Add(new NotesList(list.IsOrdered, start,
                        list.OfType<ListItemBlock>().Select(item => (IReadOnlyList<NotesBlock>)Blocks(item, anchors)).ToList()));
                    break;
                case QuoteBlock quote:
                    blocks.Add(new NotesQuote(Blocks(quote, anchors)));
                    break;
                case Table table:
                    blocks.Add(TableOf(table));
                    break;
                case ThematicBreakBlock:
                    blocks.Add(new NotesRule());
                    break;
                case ContainerBlock other:
                    blocks.AddRange(Blocks(other, anchors));
                    break;
                case LeafBlock leaf when leaf.Lines.Count > 0:
                    blocks.Add(new NotesParagraph([new NotesText(leaf.Lines.ToString())]));
                    break;
            }
        }
        return blocks;
    }

    private static NotesTable TableOf(Table table)
    {
        var rows = table.OfType<TableRow>()
            .Select(row => (IReadOnlyList<IReadOnlyList<NotesInline>>)row.OfType<TableCell>()
                .Select(cell => (IReadOnlyList<NotesInline>)cell.OfType<ParagraphBlock>().SelectMany(p => Inlines(p.Inline)).ToList())
                .ToList())
            .ToList();
        var alignments = table.ColumnDefinitions.Select(c => c.Alignment switch
        {
            TableColumnAlign.Left => NotesAlignment.Left,
            TableColumnAlign.Center => NotesAlignment.Center,
            TableColumnAlign.Right => NotesAlignment.Right,
            _ => NotesAlignment.Default,
        }).ToList();
        var hasHeader = table.OfType<TableRow>().FirstOrDefault()?.IsHeader == true;
        return new NotesTable(rows, alignments, hasHeader);
    }

    private static List<NotesInline> Inlines(ContainerInline? container, NotesTextStyle style = NotesTextStyle.None)
    {
        var result = new List<NotesInline>();
        if (container is null)
            return result;

        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    AddText(result, literal.Content.ToString(), style);
                    break;
                case HtmlEntityInline entity:
                    AddText(result, entity.Transcoded.ToString(), style);
                    break;
                case HtmlInline html:
                    AddText(result, html.Tag, style);
                    break;
                case CodeInline code:
                    AddText(result, code.Content, style | NotesTextStyle.Code);
                    break;
                case MathInline math:
                    result.Add(new NotesFormula(math.Content.ToString().Trim(), math.DelimiterCount > 1));
                    break;
                case LineBreakInline lineBreak:
                    if (lineBreak.IsHard)
                        result.Add(new NotesLineBreak());
                    else
                        AddText(result, " ", style);
                    break;
                case AutolinkInline auto:
                    result.Add(new NotesLink(auto.IsEmail ? "mailto:" + auto.Url : auto.Url, [new NotesText(auto.Url, style)]));
                    break;
                case LinkInline { IsImage: true } image:
                    result.Add(new NotesImage(image.Url ?? "", NotesInline.PlainText(Inlines(image))));
                    break;
                case LinkInline link:
                    result.Add(new NotesLink(link.Url ?? "", Inlines(link, style)));
                    break;
                case EmphasisInline emphasis:
                    result.AddRange(Inlines(emphasis, style | StyleOf(emphasis)));
                    break;
                case ContainerInline other:
                    result.AddRange(Inlines(other, style));
                    break;
            }
        }
        return result;
    }

    private static NotesTextStyle StyleOf(EmphasisInline emphasis) => (emphasis.DelimiterChar, emphasis.DelimiterCount) switch
    {
        ('*' or '_', 1) => NotesTextStyle.Italic,
        ('*' or '_', 2) => NotesTextStyle.Bold,
        ('*' or '_', _) => NotesTextStyle.Bold | NotesTextStyle.Italic,
        ('~', 1) => NotesTextStyle.Subscript,
        ('~', _) => NotesTextStyle.Strike,
        ('^', _) => NotesTextStyle.Superscript,
        _ => NotesTextStyle.None,
    };

    /// <summary>Adds text, joining it to the previous piece when the style is the same (fewer runs to draw).</summary>
    private static void AddText(List<NotesInline> result, string text, NotesTextStyle style)
    {
        if (text.Length == 0)
            return;
        if (result.Count > 0 && result[^1] is NotesText last && last.Style == style)
            result[^1] = last with { Text = last.Text + text };
        else
            result.Add(new NotesText(text, style));
    }

    private static string UniqueAnchor(string text, HashSet<string> taken)
    {
        var slug = Anchors.Slug(text);
        if (slug.Length == 0)
            slug = "section";
        var anchor = slug;
        for (var n = 2; !taken.Add(anchor); n++)
            anchor = $"{slug}-{n}";
        return anchor;
    }
}

/// <summary>
/// Formulas in question texts, hints and explanations: <c>$x^2$</c> and <c>$$\frac{a}{b}$$</c>.
/// Text without a formula is left exactly as it is, so existing questions look the same.
/// </summary>
public static class MathText
{
    /// <summary>
    /// The text split into plain pieces and formulas, or null when it has no formula. Like Pandoc, "$" only opens a formula
    /// when followed by a non-space and only closes one after a non-space and not before a digit, so "$5 and $10" stays text.
    /// "\$" is a literal dollar sign.
    /// </summary>
    public static IReadOnlyList<NotesInline>? Split(string? text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains('$'))
            return null;

        var result = new List<NotesInline>();
        var plain = new System.Text.StringBuilder();
        var found = false;
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\\' && i + 1 < text.Length && text[i + 1] == '$')
            {
                plain.Append('$');
                i += 2;
                continue;
            }
            if (c == '$' && TryFormula(text, i, out var latex, out var display, out var end))
            {
                if (plain.Length > 0)
                    result.Add(new NotesText(plain.ToString()));
                plain.Clear();
                result.Add(new NotesFormula(latex, display));
                found = true;
                i = end;
                continue;
            }
            plain.Append(c);
            i++;
        }

        if (!found)
            return null;
        if (plain.Length > 0)
            result.Add(new NotesText(plain.ToString()));
        return result;
    }

    private static bool TryFormula(string text, int start, out string latex, out bool display, out int end)
    {
        latex = "";
        end = start;
        display = start + 1 < text.Length && text[start + 1] == '$';
        var open = display ? 2 : 1;
        var from = start + open;
        if (from >= text.Length || char.IsWhiteSpace(text[from]) && !display)
            return false;

        for (var j = from; j < text.Length; j++)
        {
            if (text[j] == '\\')
            {
                j++; // skip the escaped character, e.g. \$ or \{
                continue;
            }
            if (text[j] != '$')
                continue;
            if (display)
            {
                if (j + 1 < text.Length && text[j + 1] == '$' && j > from)
                {
                    latex = text[from..j].Trim();
                    end = j + 2;
                    return latex.Length > 0;
                }
                continue;
            }
            if (char.IsWhiteSpace(text[j - 1]) || j + 1 < text.Length && char.IsDigit(text[j + 1]))
                continue;
            latex = text[from..j];
            end = j + 1;
            return latex.Length > 0;
        }
        return false;
    }
}
