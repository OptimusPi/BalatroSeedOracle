using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;
using BalatroSeedOracle.ViewModels.FilterTabs;
using BalatroSeedOracle.Views;
using BalatroSeedOracle.Views.Modals;
using Motely.Enums;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>The main menu: full screen, the author's name, and screens opened over other screens.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class MainMenuTests(HeadlessAvaloniaFixture avalonia)
{
    private static void Pump(int times)
    {
        for (var i = 0; i < times; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(20);
        }
    }

    private void InApp(Action<MainWindow, Func<int>> check) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var profile = new UserProfileService();
            var author = profile.GetAuthorName();
            FiltersModalViewModel designer = null!;
            designer = new FiltersModalViewModel(profile, () => new ValidateFilterTabViewModel(designer));
            var menu = new BalatroMainMenu(new BalatroMainMenuViewModel(profile, new SearchModalViewModel(profile), designer,
                () => new AnalyzeModalViewModel(SpriteService.Instance, profile)));
            var ended = 0;
            var window = new MainWindow(new MainWindowViewModel(profile), menu) { EndProcess = () => ended++ };
            window.Show();
            try
            {
                window.GetVisualDescendants().OfType<Control>().First(c => c.Name == "BackgroundControl").IsVisible = false;
                Pump(5);
                check(window, () => ended);
            }
            finally
            {
                menu.Dispose();
                window.Hide();
                profile.SetAuthorName(author);
            }
            return true;
        });

    private static T Shown<T>(Window window) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => c.IsEffectivelyVisible);

    private static void GoBack(Window window)
    {
        var modal = Shown<StandardModal>(window);
        modal.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "BackButton" && b.IsEffectivelyVisible)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(5);
    }

    [Theory]
    [InlineData(WindowState.Maximized)]
    [InlineData(WindowState.Normal)]
    public void FullScreen_GoesBackToTheWindowAsItWas(WindowState before) =>
        InApp((window, _) =>
        {
            window.WindowState = before;
            Pump(3);

            window.KeyPressQwerty(PhysicalKey.F11, RawInputModifiers.None);
            Pump(3);
            Assert.Equal(WindowState.FullScreen, window.WindowState);

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Pump(3);
            Assert.Equal(before, window.WindowState);
        });

    [Fact]
    public void FullScreen_StillWorksAfterAScreenWasClosed() =>
        InApp((window, _) =>
        {
            window.MainMenu!.ShowSettingsModal();
            Pump(5);
            Shown<StandardModal>(window).GetVisualDescendants().OfType<Button>().First(b => b.Name == "BackButton").Focus();
            GoBack(window);

            window.KeyPressQwerty(PhysicalKey.F11, RawInputModifiers.None);
            Pump(3);

            Assert.True(window.MainMenu.ViewModel.IsVibeOutMode);
        });

    [Fact]
    public void AnEmptiedAuthorName_IsTheOldOneAgain() =>
        InApp((window, _) =>
        {
            var menu = window.MainMenu!.ViewModel;
            menu.AuthorName = "Jimbo";
            menu.SaveAuthorCommand.Execute(null);

            menu.AuthorClickCommand.Execute(null);
            menu.AuthorName = "  ";
            menu.SaveAuthorCommand.Execute(null);

            Assert.False(menu.AuthorEditMode);
            Assert.Equal("Jimbo", menu.AuthorName);
        });

    [Fact]
    public void AVolumeDraggedToNothing_ComesBackAsItWasBeforeTheDrag() =>
        InApp((window, _) =>
        {
            var menu = window.MainMenu!.ViewModel;
            var before = menu.Volume;
            menu.Volume = 30;
            Thread.Sleep(700);

            for (var volume = 28; volume >= 0; volume -= 4)
                menu.Volume = volume;
            menu.MuteCommand.Execute(null);

            Assert.Equal(30, menu.Volume);
            menu.Volume = before;
        });

    [Fact]
    public void SeedsAnalyzedOneAfterAnother_AreOneStepBack() =>
        InApp((window, _) =>
        {
            var menu = window.MainMenu!;
            menu.ShowSettingsModal();
            Pump(5);
            foreach (var seed in new[] { "ALEEB", "PIROCKS", "ALEEBOOO" })
            {
                menu.ShowAnalyzerForSeed(seed, (MotelyDeck.Red, MotelyStake.White));
                Pump(5);
            }
            Assert.Equal("ALEEBOOO", ((AnalyzeModalViewModel)Shown<AnalyzeModal>(window).DataContext!).SeedInput);

            GoBack(window);

            Assert.NotNull(Shown<SettingsModal>(window));
        });

    [Fact]
    public void UnsavedChanges_AreAskedAbout_BehindTheAnalyzerToo()
    {
        Directory.CreateDirectory(FilterFiles.Dir);
        var path = Path.Combine(FilterFiles.Dir, "bso-test-" + Guid.NewGuid().ToString("N") + ".yaml");
        File.WriteAllText(path, "name: Behind\nmust:\n  - joker: Blueprint\n");
        try
        {
            InApp((window, ended) =>
            {
                var menu = window.MainMenu!;
                var opening = menu.ShowFiltersModalDirectAsync(Path.GetFileName(path));
                for (var i = 0; i < 80 && !opening.IsCompleted; i++)
                    Pump(1);
                ((VisualBuilderTabViewModel)menu.ViewModel.FiltersModalViewModel.VisualBuilderTab!).SelectedMust.Add(new FilterItem { Type = "Joker", Name = "Showman" });
                menu.ShowAnalyzerForSeed("ALEEB", (MotelyDeck.Red, MotelyStake.White));
                Pump(5);

                window.Close();
                Pump(5);

                Assert.Equal(0, ended());
                window.OwnedWindows.Single().GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Save"))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(10);
                Assert.Equal(1, ended());
                Assert.Contains("Showman", File.ReadAllText(path));
            });
        }
        finally
        {
            File.Delete(path);
        }
    }
}
