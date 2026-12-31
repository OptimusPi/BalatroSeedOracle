using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BalatroSeedOracle.Components;
using BalatroSeedOracle.Controls;
using BalatroSeedOracle.Models;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>The deck and stake pickers and the number spinner, used with the mouse.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class PickerTests(HeadlessAvaloniaFixture avalonia)
{
    private void Shown(Func<Control> make, Action<Window> test) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var window = new Window { Width = 700, Height = 600, Content = make() };
            window.Show();
            Settle();
            try
            {
                test(window);
            }
            finally
            {
                window.Close();
            }
            return 0;
        });

    private static void Settle()
    {
        for (var i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
    }

    private static void Click(Window window, Control control)
    {
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle();
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().First(c => c.Name == name && c.IsEffectivelyVisible);

    [Fact]
    public void TheDeckPicker_ShowsTheDeckItIsGiven_WhileItIsOpen() =>
        Shown(() => new DeckAndStakeSelector { DeckIndex = 3 }, window =>
        {
            var picker = (DeckAndStakeSelector)window.Content!;
            var decks = BalatroData.Decks.Values.ToList();
            Assert.Equal(decks[3], Named<TextBlock>(window, "TitleText").Text);

            picker.DeckIndex = 7;
            Settle();
            Assert.Equal(decks[7], Named<TextBlock>(window, "TitleText").Text);

            Click(window, Named<Button>(window, "NextButton"));
            Assert.Equal(8, picker.DeckIndex);
            Assert.Equal(decks[8], Named<TextBlock>(window, "TitleText").Text);

            picker.StakeIndex = 5;
            Settle();
            Assert.Equal(8, picker.DeckIndex);

            picker.DeckIndex = 0;
            Settle();
            Click(window, Named<Button>(window, "PrevButton"));
            Assert.Equal(decks.Count - 1, picker.DeckIndex);
        });

    [Fact]
    public void EveryDeckDescription_FitsItsBox() =>
        Shown(() => new DeckAndStakeSelector(), window =>
        {
            var picker = (DeckAndStakeSelector)window.Content!;
            var text = Named<TextBlock>(window, "DescriptionText");
            var box = (Border)text.Parent!;
            for (var i = 0; i < BalatroData.Decks.Count; i++)
            {
                picker.DeckIndex = i;
                Settle();
                var lines = text.TextLayout.TextLines;
                Assert.Equal(BalatroData.DeckDescriptions.Values.ElementAt(i), text.Text);
                Assert.True(text.TextLayout.Height <= box.Bounds.Height - box.Padding.Top - box.Padding.Bottom, $"{text.Text}: {lines.Count} lines");
                Assert.DoesNotContain(lines, line => line.HasCollapsed || line.HasOverflowed);
            }
        });

    [Fact]
    public void ANumber_CanBeTyped() =>
        Shown(
            () => new StackPanel { Children = { new SpinnerControl { Width = 200, Maximum = 20, Value = 3 }, new TextBox { Name = "Other", Width = 100 } } },
            window =>
            {
                var spinner = window.GetVisualDescendants().OfType<SpinnerControl>().Single();
                Click(window, Named<Button>(window, "ValueButton"));
                Assert.Equal("3", Named<TextBox>(window, "ValueEdit").Text);
                Named<TextBox>(window, "ValueEdit").Text = "5";
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Settle();
                Assert.Equal(5, spinner.Value);

                foreach (var (typed, then) in new[] { ("99999999999", 20), ("", 20), ("six", 20), ("-4", 0), ("5", 5) })
                {
                    Click(window, Named<Button>(window, "ValueButton"));
                    Named<TextBox>(window, "ValueEdit").Text = typed;
                    window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                    Settle();
                    Assert.Equal(then, spinner.Value);
                }

                Click(window, Named<Button>(window, "ValueButton"));
                Named<TextBox>(window, "ValueEdit").Text = "9";
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                Settle();
                Assert.Equal(5, spinner.Value);

                Click(window, Named<Button>(window, "IncrementButton"));
                Assert.Equal(6, spinner.Value);
                Click(window, Named<Button>(window, "ValueButton"));
                Click(window, Named<TextBox>(window, "Other"));
                Assert.False(spinner.IsEditing);
                Assert.Equal(6, spinner.Value);
            });
}
