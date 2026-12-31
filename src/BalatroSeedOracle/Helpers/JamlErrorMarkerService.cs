using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

namespace BalatroSeedOracle.Helpers;

/// <summary>
/// Squiggly underlines in the JAML editor, from <see cref="JamlLanguage.Diagnose"/>: red on the
/// word the engine's loader rejects ("'TheEyez' is not a boss name" underlines <c>TheEyez</c>),
/// amber on a clause that can never match (a boss in an ante it can't appear in).
/// </summary>
public class JamlErrorMarkerService : IBackgroundRenderer
{
    private static readonly IPen ErrorPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0x4C, 0x40)), 1.4);
    private static readonly IPen WarningPen = new ImmutablePen(new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x20)), 1.4);
    private static readonly IBrush ErrorTint = new ImmutableSolidColorBrush(Color.FromArgb(0x30, 0xFF, 0x4C, 0x40));
    private static readonly IBrush WarningTint = new ImmutableSolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xB0, 0x20));

    private readonly TextEditor _editor;
    private IReadOnlyList<JamlDiagnostic> _markers = [];

    public JamlErrorMarkerService(TextEditor editor)
    {
        _editor = editor;
        _editor.TextChanged += (_, _) => Check();
        Check();
    }

    /// <summary>Markers covering 1-based <paramref name="line"/> at 0-based <paramref name="column"/>.</summary>
    public IEnumerable<JamlDiagnostic> MarkersAt(int line, int column) =>
        _markers.Where(m => m.Line == line && column >= m.StartColumn && column <= Math.Max(m.EndColumn, m.StartColumn + 1));

    public KnownLayer Layer => KnownLayer.Selection;

    private void Check()
    {
        _markers = JamlLanguage.Diagnose(_editor.Text);
        _editor.TextArea.TextView.InvalidateLayer(Layer);
    }

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        var document = textView.Document;
        if (document is null)
            return;
        textView.EnsureVisualLines();
        if (!textView.VisualLinesValid)
            return;

        foreach (var marker in _markers)
        {
            if (marker.Line < 1 || marker.Line > document.LineCount)
                continue;
            var line = document.GetLineByNumber(marker.Line);
            var start = Math.Clamp(marker.StartColumn, 0, line.Length);
            var end = Math.Clamp(marker.EndColumn, start, line.Length);
            if (end == start)
            {
                // Nothing to underline (empty line, or the column ran past it): mark the line's text.
                start = 0;
                end = line.Length;
            }
            var segment = new TextSegment { StartOffset = line.Offset + start, EndOffset = line.Offset + end };
            var pen = marker.Severity == JamlDiagnosticSeverity.Error ? ErrorPen : WarningPen;
            var tint = marker.Severity == JamlDiagnosticSeverity.Error ? ErrorTint : WarningTint;

            foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, segment))
            {
                var width = Math.Max(rect.Width, 6);
                drawingContext.FillRectangle(tint, new Rect(rect.X, rect.Y, width, rect.Height));
                drawingContext.DrawGeometry(null, pen, Squiggle(rect.BottomLeft, width));
            }
        }
    }

    /// <summary>A zig-zag 3px tall, 4px per wave, just under the text.</summary>
    private static StreamGeometry Squiggle(Point bottomLeft, double width)
    {
        var geometry = new StreamGeometry();
        using var context = geometry.Open();
        const double Step = 2;
        var y = bottomLeft.Y - 1;
        context.BeginFigure(new Point(bottomLeft.X, y), false);
        var up = true;
        for (var x = bottomLeft.X + Step; x <= bottomLeft.X + width; x += Step)
        {
            context.LineTo(new Point(x, up ? y - 2 : y));
            up = !up;
        }
        context.EndFigure(false);
        return geometry;
    }
}
