using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BalatroSeedOracle.Helpers;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>
/// A control template's own values beat a plain style, so a style on a template part can look
/// right in App.axaml and do nothing. These check the ones the app relies on.
/// </summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class TemplateStyleTests(HeadlessAvaloniaFixture avalonia)
{
    private T InWindow<T>(Func<Window, T> test) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var window = new Window { Width = 400, Height = 200, RequestedThemeVariant = ThemeVariant.Dark };
            window.Show();
            try
            {
                return test(window);
            }
            finally
            {
                window.Close();
            }
        });

    private static T Part<T>(Window window, Control control, string name)
        where T : Control
    {
        window.Content = control;
        Dispatcher.UIThread.RunJobs();
        return control.GetVisualDescendants().OfType<T>().Single(p => p.Name == name);
    }

    [Fact]
    public void HintsInTextBoxes_AreNotFadedToHalf() =>
        Assert.Equal(0.75, InWindow(w => Part<TextBlock>(w, new TextBox { PlaceholderText = "Search" }, "PART_Placeholder").Opacity));

    [Fact]
    public void AnUntickedCheckBox_HasTheAppsBorder_AndATickedOneIsStillRed()
    {
        var (border, unticked, ticked, red) = InWindow(w => (
            Part<Border>(w, new CheckBox(), "NormalRectangle").BorderThickness,
            Part<Border>(w, new CheckBox(), "NormalRectangle").Background?.ToString(),
            Part<Border>(w, new CheckBox { IsChecked = true }, "NormalRectangle").Background?.ToString(),
            Application.Current!.Resources["Red"]?.ToString()
        ));
        Assert.Equal(new Thickness(2), border);
        Assert.NotEqual(red, unticked);
        Assert.Equal(red, ticked);
    }

    [Fact]
    public void ShortenedText_EndsInCharactersTheFontHas()
    {
        var (shortened, missing) = InWindow(w =>
        {
            var text = new TextBlock
            {
                Text = "blue-white-perkeo-blueprint-brainstorm",
                Width = 120,
                TextTrimming = PixelText.Ellipsis,
            };
            w.Content = text;
            Dispatcher.UIThread.RunJobs();
            var runs = text.TextLayout.TextLines[0].TextRuns.OfType<Avalonia.Media.TextFormatting.ShapedTextRun>().ToList();
            return (text.TextLayout.TextLines[0].HasCollapsed, runs.SelectMany(r => r.GlyphRun.GlyphInfos).Count(g => g.GlyphIndex == 0));
        });
        Assert.True(shortened);
        Assert.Equal(0, missing); // glyph 0 is the empty box
    }
}
