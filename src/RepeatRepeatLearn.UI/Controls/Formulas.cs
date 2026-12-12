using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using RepeatRepeatLearn.Core.Notes;

namespace RepeatRepeatLearn.UI.Controls;

/// <summary>
/// <c>controls:Formulas.Text="{Binding …}"</c> on a TextBlock: shows the text with its <c>$…$</c> formulas drawn.
/// A text without formulas is set as plain Text, exactly as a normal binding would.
/// </summary>
public static class Formulas
{
    public static readonly AttachedProperty<string?> TextProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, string?>("Text", typeof(Formulas));

    static Formulas()
    {
        TextProperty.Changed.AddClassHandler<TextBlock>((block, _) => Apply(block));
        // Formulas are drawn at the text's size: follow it (Settings → Text size).
        TextBlock.FontSizeProperty.Changed.AddClassHandler<TextBlock>((block, _) =>
        {
            if (block.IsSet(TextProperty))
                Apply(block);
        });
    }

    public static string? GetText(TextBlock block) => block.GetValue(TextProperty);

    public static void SetText(TextBlock block, string? value) => block.SetValue(TextProperty, value);

    private static void Apply(TextBlock block)
    {
        var text = GetText(block);
        if (MathText.Split(text) is not { } parts)
        {
            block.Inlines = null;
            block.Text = text;
            return;
        }

        block.Text = null;
        var inlines = new InlineCollection();
        foreach (var part in parts)
        {
            if (part is NotesFormula formula)
                inlines.Add(new InlineUIContainer(Create(formula.Latex, formula.Display, block.FontSize)));
            else if (part is NotesText plain)
                inlines.Add(new Run(plain.Text));
        }
        block.Inlines = inlines;
    }

    /// <summary>A drawn formula in the theme's text colour.</summary>
    public static Control Create(string latex, bool display, double fontSize)
    {
        var view = new CSharpMath.Avalonia.MathView
        {
            LaTeX = latex,
            FontSize = (float)fontSize,
            LineStyle = display ? CSharpMath.Atom.LineStyle.Display : CSharpMath.Atom.LineStyle.Text,
            DisplayErrorInline = true,
        };
        // The theme (light/dark) is known once the formula is on screen, and may change while it is.
        view.AttachedToVisualTree += (_, _) => view.TextColor = TextColor(view);
        view.ActualThemeVariantChanged += (_, _) => view.TextColor = TextColor(view);
        return view;
    }

    private static Color TextColor(Control host)
    {
        if (host.TryFindResource("TextFillColorPrimaryBrush", host.ActualThemeVariant, out var brush) && brush is ISolidColorBrush solid)
            return solid.Color;
        return host.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? Colors.White : Colors.Black;
    }
}
