using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BalatroSeedOracle.Controls;

/// <summary>
/// Cards in a row, like a hand: <see cref="Gap"/> apart while they fit, closer together when they
/// don't, so they never leave the panel. With a <see cref="Fan"/> the outer cards lean out and
/// hang a little lower.
/// </summary>
public class HandPanel : Panel
{
    /// <summary>How much lower the outermost cards of a fan are than the middle one.</summary>
    private const double Arc = 12;

    public static readonly StyledProperty<double> GapProperty =
        AvaloniaProperty.Register<HandPanel, double>(nameof(Gap));

    public static readonly StyledProperty<double> FanProperty =
        AvaloniaProperty.Register<HandPanel, double>(nameof(Fan));

    static HandPanel() => AffectsMeasure<HandPanel>(GapProperty, FanProperty);

    /// <summary>The space between two cards; below zero they overlap.</summary>
    public double Gap
    {
        get => GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    /// <summary>How far the outermost cards lean, in degrees; 0 is a straight row.</summary>
    public double Fan
    {
        get => GetValue(FanProperty);
        set => SetValue(FanProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var card in Children)
            card.Measure(Size.Infinity);
        if (Children.Count == 0)
            return default;

        var (side, below) = LeanRoom();
        var width = Children.Sum(c => c.DesiredSize.Width) + Gap * (Children.Count - 1) + 2 * side;
        return new Size(Math.Min(width, availableSize.Width), Children.Max(c => c.DesiredSize.Height) + below);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var count = Children.Count;
        if (count == 0)
            return finalSize;

        var (side, _) = LeanRoom();
        var cards = Children.Sum(c => c.DesiredSize.Width);
        var room = finalSize.Width - 2 * side;
        var gap = count == 1 ? 0 : Math.Min(Gap, (room - cards) / (count - 1));
        var x = side + (room - cards - gap * (count - 1)) / 2;

        for (var i = 0; i < count; i++)
        {
            var card = Children[i];
            var size = card.DesiredSize;
            var place = count == 1 ? 0 : 2.0 * i / (count - 1) - 1; // -1 the first card, 1 the last
            var drop = Fan == 0 ? 0 : Arc * place * place;
            card.RenderTransformOrigin = new RelativePoint(0.5, 1, RelativeUnit.Relative);
            card.RenderTransform = Fan == 0 ? null : new RotateTransform(Fan * place);
            card.Arrange(new Rect(new Point(x, drop), size));
            x += size.Width + gap;
        }
        return finalSize;
    }

    /// <summary>The room the leaning outer cards need beside and below the row.</summary>
    private (double Side, double Below) LeanRoom()
    {
        if (Fan == 0 || Children.Count < 2)
            return default;
        var lean = Math.Sin(Math.Abs(Fan) * Math.PI / 180);
        return (Children.Max(c => c.DesiredSize.Height) * lean, Arc + Children.Max(c => c.DesiredSize.Width) / 2 * lean);
    }
}
