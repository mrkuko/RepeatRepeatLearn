using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RepeatRepeatLearn.Core.Notes;
using RepeatRepeatLearn.UI.Services;

namespace RepeatRepeatLearn.UI.Controls;

/// <summary>
/// Shows learning notes (<see cref="NotesDocument"/>) as formatted text: headings, lists, tables, pictures and formulas.
/// Follows the text size setting and the light/dark theme.
/// </summary>
public sealed class NotesView : UserControl
{
    public static readonly StyledProperty<NotesDocument?> DocumentProperty =
        AvaloniaProperty.Register<NotesView, NotesDocument?>(nameof(Document));

    private readonly StackPanel _panel = new() { Spacing = 12 };
    private readonly Dictionary<string, Control> _headings = new(StringComparer.Ordinal);

    public NotesView()
    {
        Content = _panel;
        // Colours come from the theme: draw again when it changes between light and dark.
        ActualThemeVariantChanged += (_, _) => Build();
    }

    public NotesDocument? Document
    {
        get => GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    /// <summary>Opens a picture named in the notes (path relative to the notes file); null when there is none.</summary>
    public Func<string, Task<Stream>?>? OpenImage { get; set; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DocumentProperty)
            Build();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        TextSize.Changed += Build;
        Build(); // now the theme's colours can be looked up
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        TextSize.Changed -= Build;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Scrolls the page so that the heading with this anchor is at the top. False when there is no such heading.</summary>
    public bool ScrollTo(string anchor)
    {
        if (!_headings.TryGetValue(anchor, out var heading))
            return false;

        // After layout, so that the heading's position is known.
        Dispatcher.UIThread.Post(() =>
        {
            var scroller = this.FindAncestorOfType<ScrollViewer>();
            if (scroller?.Content is Visual content && heading.TranslatePoint(default, content) is { } point)
                scroller.Offset = new Vector(scroller.Offset.X, Math.Max(0, point.Y - 12));
            else
                heading.BringIntoView();
        }, DispatcherPriority.Background);
        return true;
    }

    private double BaseSize => TextSize.Reading;

    private void Build()
    {
        _panel.Children.Clear();
        _headings.Clear();
        if (Document is { } document)
            foreach (var block in document.Blocks)
                _panel.Children.Add(BlockControl(block));
    }

    // ---- Blocks ----------------------------------------------------------------------------------

    private Control BlockControl(NotesBlock block) => block switch
    {
        NotesHeading h => Heading(h),
        NotesParagraph p when p.Content.All(i => i is NotesImage || i is NotesText { Text: var t } && string.IsNullOrWhiteSpace(t))
                            && p.Content.Any(i => i is NotesImage) => Pictures(p.Content.OfType<NotesImage>()),
        NotesParagraph p => Text(p.Content, BaseSize),
        NotesList l => List(l),
        NotesQuote q => Quote(q),
        NotesCode c => Code(c.Code),
        NotesMath m => Scrollable(Formulas.Create(m.Latex, display: true, BaseSize * 1.1), center: true),
        NotesTable t => Table(t),
        NotesRule => new Border { Classes = { "divider" }, Margin = new Thickness(0, 4) },
        _ => new Panel(),
    };

    private Control Heading(NotesHeading heading)
    {
        var (factor, top) = heading.Level switch
        {
            1 => (1.6, 8.0),
            2 => (1.35, 14.0),
            3 => (1.15, 10.0),
            _ => (1.0, 6.0),
        };
        var block = Text(heading.Content, BaseSize * factor);
        block.FontWeight = FontWeight.SemiBold;
        block.Margin = new Thickness(0, top, 0, 0);
        _headings[heading.Anchor] = block;
        return block;
    }

    private Control List(NotesList list)
    {
        var panel = new StackPanel { Spacing = 6 };
        for (var i = 0; i < list.Items.Count; i++)
        {
            var marker = new TextBlock
            {
                Text = list.Ordered ? $"{list.Start + i}." : "•",
                FontSize = BaseSize,
                Margin = new Thickness(0, 0, 8, 0),
                MinWidth = list.Ordered ? BaseSize * 1.4 : BaseSize * 0.8,
                Foreground = Brush("TextFillColorSecondaryBrush"),
            };
            var body = new StackPanel { Spacing = 6 };
            foreach (var child in list.Items[i])
                body.Children.Add(BlockControl(child));

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            row.Children.Add(marker);
            Grid.SetColumn(body, 1);
            row.Children.Add(body);
            panel.Children.Add(row);
        }
        panel.Margin = new Thickness(4, 0, 0, 0);
        return panel;
    }

    private Control Quote(NotesQuote quote)
    {
        var body = new StackPanel { Spacing = 8 };
        foreach (var child in quote.Blocks)
            body.Children.Add(BlockControl(child));
        return new Border
        {
            BorderBrush = Brush("BrandStrongBrush"),
            BorderThickness = new Thickness(3, 0, 0, 0),
            Background = Brush("BrandSoftBrush"),
            CornerRadius = new CornerRadius(0, 6, 6, 0),
            Padding = new Thickness(12, 8),
            Child = body,
        };
    }

    private Control Code(string code) => new Border
    {
        Background = Brush("SubtleFillColorSecondaryBrush"),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(12, 10),
        Child = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = new SelectableTextBlock
            {
                Text = code,
                FontFamily = Monospace,
                FontSize = BaseSize * 0.9,
                TextWrapping = TextWrapping.NoWrap,
            },
        },
    };

    private Control Table(NotesTable table)
    {
        var columns = table.Rows.Count == 0 ? 0 : table.Rows.Max(r => r.Count);
        var grid = new Grid();
        for (var c = 0; c < columns; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        for (var r = 0; r < table.Rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var header = table.HasHeader && r == 0;
            for (var c = 0; c < columns; c++)
            {
                var content = c < table.Rows[r].Count ? table.Rows[r][c] : [];
                var text = Text(content, BaseSize * 0.95);
                text.TextWrapping = TextWrapping.NoWrap;
                if (header)
                    text.FontWeight = FontWeight.SemiBold;
                text.TextAlignment = (c < table.Alignments.Count ? table.Alignments[c] : NotesAlignment.Default) switch
                {
                    NotesAlignment.Center => TextAlignment.Center,
                    NotesAlignment.Right => TextAlignment.Right,
                    _ => TextAlignment.Left,
                };
                var cell = new Border
                {
                    Padding = new Thickness(12, 6),
                    BorderBrush = Brush("DividerStrokeColorDefaultBrush"),
                    BorderThickness = new Thickness(0, 0, 0, header ? 2 : 1),
                    Background = header ? Brush("SubtleFillColorSecondaryBrush") : null,
                    Child = text,
                };
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }
        return Scrollable(grid, center: false);
    }

    /// <summary>Wide content (tables, long formulas) scrolls sideways on a phone instead of being cut off.</summary>
    private static Control Scrollable(Control content, bool center)
    {
        content.HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Content = content,
        };
    }

    private Control Pictures(IEnumerable<NotesImage> images)
    {
        var panel = new StackPanel { Spacing = 8 };
        foreach (var image in images)
            panel.Children.Add(Picture(image));
        return panel;
    }

    private Control Picture(NotesImage image)
    {
        var caption = new TextBlock
        {
            Text = image.Alt,
            Classes = { "caption" },
            HorizontalAlignment = HorizontalAlignment.Center,
            IsVisible = image.Alt.Length > 0,
        };
        var picture = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxHeight = 480 };
        var panel = new StackPanel { Spacing = 4, Children = { picture, caption } };
        _ = LoadPicture(image, picture, caption);
        return panel;
    }

    private async Task LoadPicture(NotesImage image, Image picture, TextBlock caption)
    {
        try
        {
            if (OpenImage?.Invoke(image.Source) is { } open)
            {
                await using var stream = await open;
                var memory = new MemoryStream();
                await stream.CopyToAsync(memory);
                memory.Position = 0;
                picture.Source = new Bitmap(memory);
                return;
            }
        }
        catch (Exception)
        {
            // A missing or unreadable picture is shown as its description below.
        }
        caption.Text = $"[Picture: {(image.Alt.Length > 0 ? image.Alt : image.Source)}]";
        caption.IsVisible = true;
    }

    // ---- Text ------------------------------------------------------------------------------------

    private static readonly FontFamily Monospace = new("Cascadia Mono, Consolas, DejaVu Sans Mono, Menlo, monospace");

    private SelectableTextBlock Text(IReadOnlyList<NotesInline> content, double size)
    {
        var block = new SelectableTextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap, LineHeight = size * 1.45 };
        var inlines = new InlineCollection();
        foreach (var inline in content)
            AddInline(inlines, inline, size);
        block.Inlines = inlines;
        return block;
    }

    private void AddInline(InlineCollection inlines, NotesInline inline, double size)
    {
        switch (inline)
        {
            case NotesText text:
                inlines.Add(StyledRun(text, size));
                break;
            case NotesFormula formula:
                inlines.Add(new InlineUIContainer(Formulas.Create(formula.Latex, formula.Display, size))
                {
                    BaselineAlignment = BaselineAlignment.Center,
                });
                break;
            case NotesLineBreak:
                inlines.Add(new LineBreak());
                break;
            case NotesImage image:
                inlines.Add(new InlineUIContainer(Picture(image)));
                break;
            case NotesLink link:
                inlines.Add(new InlineUIContainer(Link(link, size)) { BaselineAlignment = BaselineAlignment.TextBottom });
                break;
        }
    }

    private Run StyledRun(NotesText text, double size)
    {
        var run = new Run(text.Text);
        var style = text.Style;
        if (style.HasFlag(NotesTextStyle.Bold))
            run.FontWeight = FontWeight.SemiBold;
        if (style.HasFlag(NotesTextStyle.Italic))
            run.FontStyle = FontStyle.Italic;
        if (style.HasFlag(NotesTextStyle.Strike))
            run.TextDecorations = TextDecorations.Strikethrough;
        if (style.HasFlag(NotesTextStyle.Code))
        {
            run.FontFamily = Monospace;
            run.Background = Brush("SubtleFillColorSecondaryBrush");
        }
        if (style.HasFlag(NotesTextStyle.Superscript) || style.HasFlag(NotesTextStyle.Subscript))
        {
            run.FontSize = size * 0.75;
            run.BaselineAlignment = style.HasFlag(NotesTextStyle.Superscript) ? BaselineAlignment.Superscript : BaselineAlignment.Subscript;
        }
        return run;
    }

    /// <summary>A link: "#anchor" scrolls to a heading of these notes, anything else opens in the browser.</summary>
    private Control Link(NotesLink link, double size)
    {
        var text = new TextBlock
        {
            Text = NotesInline.PlainText(link.Content),
            FontSize = size,
            Foreground = Brush("BrandStrongBrush"),
            TextDecorations = TextDecorations.Underline,
            Cursor = new Cursor(StandardCursorType.Hand),
            TextWrapping = TextWrapping.Wrap,
        };
        ToolTip.SetTip(text, link.Url);
        text.Tapped += async (_, e) =>
        {
            e.Handled = true;
            if (link.Url.StartsWith('#'))
            {
                ScrollTo(Anchors.Slug(link.Url[1..]));
            }
            else if (Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) && TopLevel.GetTopLevel(this)?.Launcher is { } launcher)
            {
                await launcher.LaunchUriAsync(uri);
            }
        };
        return text;
    }

    private IBrush? Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;
}
