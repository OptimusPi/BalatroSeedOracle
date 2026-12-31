using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BalatroSeedOracle.Controls;

/// <summary>
/// Cards in a row, like a hand: <see cref="Gap"/> apart while they fit, closer together when they
/// don't, so they never leave the panel. From five cards on they can be a <see cref="Fan"/>, whose
/// outer cards lean out and hang a little lower.
/// </summary>
public class HandPanel : Panel
{
    /// <summary>How much lower the outermost cards of a fan are than the middle one.</summary>
    private const double Arc = 12;

    public static readonly StyledProperty<double> GapProperty =
        AvaloniaProperty.Register<HandPanel, double>(nameof(Gap));

    public static readonly StyledProperty<double> FanProperty =
        AvaloniaProperty.Register<HandPanel, double>(nameof(Fan));

    public static readonly StyledProperty<double> FanGapProperty =
        AvaloniaProperty.Register<HandPanel, double>(nameof(FanGap));

    static HandPanel() => AffectsMeasure<HandPanel>(GapProperty, FanProperty, FanGapProperty);

    /// <summary>The space between two cards; below zero they overlap.</summary>
    public double Gap
    {
        get => GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    /// <summary>How far the outermost cards of a fan lean, in degrees; 0 is a row, however many cards.</summary>
    public double Fan
    {
        get => GetValue(FanProperty);
        set => SetValue(FanProperty, value);
    }

    /// <summary><see cref="Gap"/> for a fan.</summary>
    public double FanGap
    {
        get => GetValue(FanGapProperty);
        set => SetValue(FanGapProperty, value);
    }

    private bool IsFan => Fan != 0 && Children.Count > 4;

    private double WantedGap => IsFan ? FanGap : Gap;

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (var card in Children)
            card.Measure(Size.Infinity);
        if (Children.Count == 0)
            return default;

        var (side, below) = LeanRoom();
        var width = Children.Sum(c => c.DesiredSize.Width) + WantedGap * (Children.Count - 1) + 2 * side;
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
        var gap = count == 1 ? 0 : Math.Min(WantedGap, (room - cards) / (count - 1));
        var height = Children.Max(c => c.DesiredSize.Height);
        var x = side + (room - cards - gap * (count - 1)) / 2;

        for (var i = 0; i < count; i++)
        {
            var card = Children[i];
            var width = card.DesiredSize.Width;
            var place = IsFan ? 2.0 * i / (count - 1) - 1 : 0; // -1 the first card, 1 the last
            card.RenderTransformOrigin = new RelativePoint(0.5, 1, RelativeUnit.Relative);
            card.RenderTransform = IsFan ? new RotateTransform(Fan * place) : null;
            card.Arrange(new Rect(x, Arc * place * place, width, height));
            x += width + gap;
        }
        return finalSize;
    }

    /// <summary>The room the leaning outer cards need beside and below the row.</summary>
    private (double Side, double Below) LeanRoom()
    {
        if (!IsFan)
            return default;
        var lean = Math.Sin(Math.Abs(Fan) * Math.PI / 180);
        return (Children.Max(c => c.DesiredSize.Height) * lean, Arc + Children.Max(c => c.DesiredSize.Width) / 2 * lean);
    }
}
