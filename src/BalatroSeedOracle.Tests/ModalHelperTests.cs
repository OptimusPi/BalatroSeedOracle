using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.ViewModels;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>The app's dialogs, and the one tool that deletes everything.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class ModalHelperTests(HeadlessAvaloniaFixture avalonia)
{
    [Theory]
    [InlineData("Delete", null, true, true)]
    [InlineData("Cancel", null, true, false)]
    [InlineData(null, PhysicalKey.Escape, true, false)]
    [InlineData(null, PhysicalKey.Enter, true, false)] // Enter never confirms a deletion
    [InlineData(null, PhysicalKey.Enter, false, true)] // but does accept a typed name
    public void ADialog_IsOnlyConfirmedOnPurpose(string? click, PhysicalKey? key, bool danger, bool confirmed)
    {
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var owner = new Window { Width = 600, Height = 400 };
            owner.Show();
            try
            {
                Control content = danger ? new TextBlock { Text = "Sure?" } : new TextBox { Text = "Name" };
                var dialog = ModalHelper.Build("Title", content, "Delete", "Cancel", danger);
                var answer = dialog.ShowDialog<bool?>(owner);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                if (key is { } pressed)
                    dialog.KeyPressQwerty(pressed, RawInputModifiers.None);
                else
                    dialog.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, click))
                        .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                Assert.True(answer.IsCompleted);
                Assert.Equal(confirmed, answer.Result == true);
            }
            finally
            {
                owner.Close();
            }
            return 0;
        });
    }

    [Fact]
    public void DeletingEverything_GoesOnPastAFileInUse_AndNamesIt()
    {
        if (!OperatingSystem.IsWindows())
            return; // only Windows refuses to delete a file that is open

        var dir = TestDataRoot.NewDir();
        foreach (var name in new[] { "a.csv", "b.csv", "c.csv", "notes.md" })
            File.WriteAllText(Path.Combine(dir, name), "x");
        var kept = new List<string>();

        using (new FileStream(Path.Combine(dir, "b.csv"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Equal(2, ToolsModalViewModel.DeleteFiles(dir, f => f.EndsWith(".csv"), kept));

        Assert.Equal(["b.csv"], kept);
        Assert.Equal(["b.csv", "notes.md"], Directory.GetFiles(dir).Select(Path.GetFileName).Order());
        Assert.Equal(0, ToolsModalViewModel.DeleteFiles(Path.Combine(dir, "none"), _ => true, kept));
    }
}
