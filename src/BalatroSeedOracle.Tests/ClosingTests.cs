using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;
using BalatroSeedOracle.ViewModels.FilterTabs;
using BalatroSeedOracle.Views;
using BalatroSeedOracle.Windows;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>Closing the main window: what it asks, what it saves, and that the app ends.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class ClosingTests(HeadlessAvaloniaFixture avalonia)
{
    private static void Pump(int times)
    {
        for (var i = 0; i < times; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(25);
        }
    }

    /// <summary>The whole app window with a filter of its own; the last argument counts how often the app ended.</summary>
    private void InApp(string body, Action<MainWindow, string, UserProfileService, Func<int>> check)
    {
        Directory.CreateDirectory(FilterFiles.Dir);
        var id = "bso-test-" + Guid.NewGuid().ToString("N");
        var path = Path.Combine(FilterFiles.Dir, id + ".yaml");
        File.WriteAllText(path, $"name: {id}\n{body}");
        try
        {
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                var profile = new UserProfileService();
                var before = profile.GetSearchState();
                FiltersModalViewModel designer = null!;
                designer = new FiltersModalViewModel(profile, () => new ValidateFilterTabViewModel(designer));
                var menu = new BalatroMainMenu(
                    new BalatroMainMenuViewModel(
                        profile,
                        new SearchModalViewModel(profile),
                        designer,
                        () => new AnalyzeModalViewModel(SpriteService.Instance, profile)
                    )
                );
                var ended = 0;
                var window = new MainWindow(new MainWindowViewModel(profile), menu) { EndProcess = () => ended++ };
                window.Show();
                try
                {
                    window.GetVisualDescendants().OfType<Control>().First(c => c.Name == "BackgroundControl").IsVisible = false;
                    Pump(5);
                    check(window, path, profile, () => ended);
                }
                finally
                {
                    menu.Dispose();
                    window.Hide();
                    if (before is null)
                        profile.ClearSearchState();
                    else
                        profile.SaveSearchState(before);
                }
                return true;
            });
        }
        finally
        {
            File.Delete(path);
            if (Directory.Exists("SearchResults"))
                foreach (var lake in Directory.GetFiles("SearchResults", id + "*"))
                    File.Delete(lake);
        }
    }

    [Theory]
    [InlineData("Keep editing", 0, false)]
    [InlineData("Don't save", 1, false)]
    [InlineData("Save", 1, true)]
    public void UnsavedChanges_AreAskedAboutFirst(string answer, int ends, bool saved) =>
        InApp("must:\n  - joker: Blueprint\n", (window, path, _, ended) =>
        {
            var opening = window.MainMenu!.ShowFiltersModalDirectAsync(Path.GetFileName(path));
            for (var i = 0; i < 80 && !opening.IsCompleted; i++)
                Pump(1);
            var designer = window.MainMenu.ViewModel.FiltersModalViewModel;
            ((VisualBuilderTabViewModel)designer.VisualBuilderTab!).SelectedMust.Add(new FilterItem { Type = "Joker", Name = "Showman" });

            window.Close();
            Pump(5);
            Assert.Equal(0, ended());
            window.Close(); // closing again while it asks doesn't ask twice
            Pump(5);
            window.OwnedWindows.Single().GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, answer))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(10);

            Assert.Equal(ends, ended());
            Assert.Equal(saved, File.ReadAllText(path).Contains("Showman"));
        });

    [Fact]
    public void GoToSearch_SavesTheFilter_AndOpensTheSearchOnIt() =>
        InApp("must:\n  - joker: Blueprint\n", (window, path, _, _) =>
        {
            var menu = window.MainMenu!;
            var opening = menu.ShowFiltersModalDirectAsync(Path.GetFileName(path));
            for (var i = 0; i < 80 && !opening.IsCompleted; i++)
                Pump(1);
            var designer = menu.ViewModel.FiltersModalViewModel;
            ((VisualBuilderTabViewModel)designer.VisualBuilderTab!).SelectedMust.Add(new FilterItem { Type = "Joker", Name = "Showman" });
            designer.SelectedTabIndex = 3;
            Pump(5);

            window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Go to Search") && b.IsEffectivelyVisible)
                .Command!.Execute(null);
            Pump(20);

            Assert.Contains("Showman", File.ReadAllText(path));
            var search = window.GetVisualDescendants().OfType<Views.Modals.SearchModal>().Single(m => m.IsEffectivelyVisible);
            Assert.Equal(Path.GetFullPath(path), Path.GetFullPath(search.ViewModel.CurrentFilterPath!));
            Assert.Equal(2, search.ViewModel.LoadedConfig!.Must.Count);
        });

    [Fact]
    public void AnalyzeInTheResultsWindow_BringsBackAMinimizedApp() =>
        InApp("must:\n  - joker: Blueprint\n", (window, _, _, _) =>
        {
            var services = (Dictionary<Type, object>)typeof(App)
                .GetField("_services", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
            var results = new DataGridResultsWindow();
            services[typeof(BalatroMainMenu)] = window.MainMenu!;
            try
            {
                results.LoadResults([new SearchResult { Seed = "ALEEB" }]);
                results.Show();
                Pump(5);
                results.FindControl<DataGrid>("ResultsGrid")!.SelectedIndex = 0;
                window.WindowState = WindowState.Minimized;
                typeof(DataGridResultsWindow).GetMethod("OnAnalyze", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                    .Invoke(results, [null, new RoutedEventArgs()]);
                Pump(5);
                Assert.Equal(WindowState.Normal, window.WindowState);
                Assert.Single(window.GetVisualDescendants().OfType<Views.Modals.AnalyzeModal>());
            }
            finally
            {
                services.Remove(typeof(BalatroMainMenu));
                results.Close();
            }
        });

    [Fact]
    public void AFilterFileDroppedOnTheImportBox_IsImported() =>
        InApp("must:\n  - joker: Blueprint\n", (window, path, _, _) =>
        {
            window.MainMenu!.ShowFiltersModal();
            Pump(10);
            var modal = window.GetVisualDescendants().OfType<Views.Modals.FilterSelectionModal>().Single();
            modal.ViewModel!.SelectedFilter = null;
            Pump(5);
            var box = modal.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ImportDropZone");
            Assert.True(box.IsEffectivelyVisible);

            var name = Path.GetFileNameWithoutExtension(path) + "-dropped";
            var shared = Path.Combine(TestDataRoot.NewDir(), "shared.yaml");
            File.WriteAllText(shared, $"name: {name}\nmust:\n  - joker: Perkeo\n");
            var data = new Avalonia.Input.DataTransfer();
            data.Add(Avalonia.Input.DataTransferItem.CreateFile(StorageFile(shared)));
            var at = box.TranslatePoint(new Avalonia.Point(10, 10), window)!.Value;
            foreach (var step in new[] { Avalonia.Input.Raw.RawDragEventType.DragEnter, Avalonia.Input.Raw.RawDragEventType.DragOver, Avalonia.Input.Raw.RawDragEventType.Drop })
                Avalonia.Headless.HeadlessWindowExtensions.DragDrop(window, at, step, data, Avalonia.Input.DragDropEffects.Copy);
            Pump(10);

            var imported = FilterFiles.Resolve(name);
            Assert.True(File.Exists(imported));
            File.Delete(imported);
            Assert.Equal(name, modal.ViewModel.SelectedFilter?.Name);
        });

    /// <summary>A file on disk as the app is given it, which only Avalonia can make.</summary>
    private static Avalonia.Platform.Storage.IStorageFile StorageFile(string path) =>
        (Avalonia.Platform.Storage.IStorageFile)Activator.CreateInstance(
            typeof(Avalonia.Platform.Storage.IStorageFile).Assembly.GetTypes().Single(t => t.Name == "BclStorageFile"),
            new FileInfo(path)
        )!;

    [Fact]
    public void AnOpenResultsWindow_DoesNotKeepTheAppAlive() =>
        InApp("must:\n  - joker: Blueprint\n", (window, _, _, ended) =>
        {
            var results = new DataGridResultsWindow();
            results.LoadResults([new SearchResult { Seed = "AAA" }]);
            results.Show(window);
            try
            {
                Pump(3);
                window.Close();
                Pump(5);
                Assert.Equal(1, ended());
            }
            finally
            {
                results.Close();
            }
        });

    [Fact]
    public void ARunningSearch_IsStoppedAndCanBeContinued() =>
        // Something no seed has, so it runs until it is stopped.
        InApp("must:\n  - legendaryJoker: Perkeo\n    edition: Negative\n    antes: [1]\n  - legendaryJoker: Triboulet\n    edition: Negative\n    antes: [1]\n", (window, path, _, ended) =>
        {
            var search = window.MainMenu!.ViewModel.SearchModalViewModel;
            var loading = search.LoadFilterAsync(path);
            for (var i = 0; i < 80 && !loading.IsCompleted; i++)
                Pump(1);
            search.StartSearchCommand.Execute(null);
            Assert.True(search.IsSearching, search.ConsoleText);
            for (var i = 0; i < 400 && search.LatestProgress is not { SeedsSearched: > 0 }; i++)
                Pump(1);

            window.Close();
            Pump(5);

            Assert.Equal(1, ended());
            Assert.False(search.IsSearching);
            // Read from disk, as the next start of the app does.
            var state = new UserProfileService().GetSearchState();
            Assert.Equal(path, state?.ConfigPath);
            Assert.True(state!.LastCompletedBatch > 0);
        });

    [Fact]
    public void AStoppedSearch_GivesTheBackgroundItsOwnLookBack() =>
        InApp("must:\n  - legendaryJoker: Perkeo\n    edition: Negative\n    antes: [1]\n  - legendaryJoker: Triboulet\n    edition: Negative\n    antes: [1]\n", (window, path, profile, _) =>
        {
            var settings = profile.GetProfile().VisualizerSettings;
            var search = window.MainMenu!.ViewModel.SearchModalViewModel;
            search.MainMenu = window.MainMenu;
            var background = window.MainMenu.ShaderBackground;
            var own = background.Parameters = background.Parameters with { MainColor = SkiaSharp.SKColors.Purple };
            settings.EnableSearchTransition = true;
            try
            {
                var loading = search.LoadFilterAsync(path);
                for (var i = 0; i < 80 && !loading.IsCompleted; i++)
                    Pump(1);
                search.StartSearchCommand.Execute(null);
                Assert.True(search.IsSearching, search.ConsoleText);
                for (var i = 0; i < 400 && background.Parameters == own; i++)
                    Pump(1);
                Assert.Equal(ShaderParameters.Intro.Contrast, background.Parameters.Contrast, 0.1f);

                search.StopSearchCommand.Execute(null);
                Pump(5);
                Assert.Equal(own, background.Parameters);
            }
            finally
            {
                settings.EnableSearchTransition = false;
            }
        });
}
