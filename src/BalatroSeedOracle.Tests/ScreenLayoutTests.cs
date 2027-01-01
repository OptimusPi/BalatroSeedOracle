using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;
using BalatroSeedOracle.ViewModels.FilterTabs;
using BalatroSeedOracle.Views.Modals;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>The screens inside the real main menu, at the size the app is drawn at.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class ScreenLayoutTests(HeadlessAvaloniaFixture avalonia)
{
    private static void Pump(int times)
    {
        for (var i = 0; i < times; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(25);
        }
    }

    private void InMenu(Action<Views.BalatroMainMenu, Window> check) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var profile = new UserProfileService();
            // Searches other tests stopped would put their icons on this menu.
            foreach (var left in profile.GetStoppedSearches())
                profile.ClearSearchState(left.ConfigPath, left.Signature);
            FiltersModalViewModel designer = null!;
            designer = new FiltersModalViewModel(profile, () => new ValidateFilterTabViewModel(designer));
            var menu = new Views.BalatroMainMenu(
                new BalatroMainMenuViewModel(
                    profile,
                    new SearchModalViewModel(profile),
                    designer,
                    () => new AnalyzeModalViewModel(SpriteService.Instance, profile)
                )
            );
            var window = new Window { Width = 1582, Height = 830, Content = menu };
            window.Show();
            try
            {
                // Drawn without a graphics card, the moving background is most of a frame.
                window.GetVisualDescendants().OfType<Control>().First(c => c.Name == "BackgroundControl").IsVisible = false;
                Pump(5);
                check(menu, window);
            }
            finally
            {
                window.Close();
            }
            return true;
        });

    private static T Shown<T>(Window window)
        where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.IsEffectivelyVisible);

    private static Button Back(Window window) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "BackButton" && b.IsEffectivelyVisible);

    private static void GoBack(Window window)
    {
        Back(window).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(25);
    }

    private static Rect On(Window window, Control control) =>
        new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    [Fact]
    public void Settings_ShowsEveryButtonWithoutScrolling() =>
        InMenu((menu, window) =>
        {
            menu.ShowSettingsModal();
            Pump(25);

            var settings = Shown<SettingsModal>(window);
            var scroller = settings.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(
                scroller.Extent.Height <= scroller.Viewport.Height,
                $"{scroller.Extent.Height} high in {scroller.Viewport.Height}."
            );
            var vm = (SettingsModalViewModel)settings.DataContext!;
            Assert.Contains(
                settings.GetVisualDescendants().OfType<Button>(),
                b => ReferenceEquals(b.Command, vm.OpenVisualizerCommand)
            );
        });

    [Fact]
    public void Back_FromAScreenOpenedInSettings_ReturnsToSettings() =>
        InMenu((menu, window) =>
        {
            menu.ShowSettingsModal();
            Pump(25);

            foreach (var open in new[] { menu.ShowAudioVisualizerSettingsModal, menu.ShowWordListsModalFromSettings, menu.ShowCreditsModal })
            {
                open();
                Pump(25);
                Assert.DoesNotContain(window.GetVisualDescendants(), v => v is SettingsModal);
                GoBack(window);
                Assert.NotNull(Shown<SettingsModal>(window));
            }

            GoBack(window);
            Assert.False(menu.ViewModel.IsModalVisible);
        });

    [Fact]
    public void WordLists_EndAboveTheBackButton() =>
        InMenu((menu, window) =>
        {
            menu.ShowWordListsModal();
            Pump(25);

            var lists = Shown<WordListsModal>(window);
            var status = lists.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "StatusText");
            Assert.True(On(window, status).Bottom <= On(window, Back(window)).Top);
        });

    [Fact]
    public void AFilterThatBrokeSinceItWasListed_LeavesThePickerOpen()
    {
        Directory.CreateDirectory(FilterFiles.Dir);
        var path = Path.Combine(FilterFiles.Dir, "bso-test-" + Guid.NewGuid().ToString("N") + ".yaml");
        File.WriteAllText(path, "name: Breaks\nmust:\n  - joker: Blueprint\n");
        try
        {
            InMenu((menu, window) =>
            {
                menu.ShowSearchModal();
                Pump(25);
                var picker = (FilterSelectionModalViewModel)Shown<FilterSelectionModal>(window).DataContext!;
                picker.FilterList.ShowFilter(path);
                picker.FilterList.SelectFilterCommand.Execute(picker.FilterList.CurrentPageFilters.Single(f => f.DisplayText == "Breaks"));
                File.WriteAllText(path, "name: Breaks\nmust:\n  - joker: NotAJoker\n");

                picker.SearchCommand.Execute(null);
                Pump(25);
                Assert.NotNull(Shown<FilterSelectionModal>(window));
                Assert.DoesNotContain(window.GetVisualDescendants(), v => v is SearchModal);

                File.WriteAllText(path, "name: Breaks\nmust:\n  - joker: Blueprint\n");
                picker.SearchCommand.Execute(null);
                Pump(25);
                Assert.NotNull(Shown<SearchModal>(window));
                GoBack(window);
                Assert.NotNull(Shown<FilterSelectionModal>(window));
            });
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("Cancel")]
    [InlineData("Stop it")]
    public void AnotherFilter_DoesNotTakeOverARunningSearch(string answer)
    {
        Directory.CreateDirectory(FilterFiles.Dir);
        var id = "bso-test-" + Guid.NewGuid().ToString("N");
        var (first, second) = (Path.Combine(FilterFiles.Dir, id + "a.yaml"), Path.Combine(FilterFiles.Dir, id + "b.yaml"));
        // Something no seed has, so it runs until it is stopped.
        File.WriteAllText(first, $"name: {id}a\nmust:\n  - legendaryJoker: Perkeo\n    edition: Negative\n    antes: [1]\n  - legendaryJoker: Triboulet\n    edition: Negative\n    antes: [1]\n");
        File.WriteAllText(second, $"name: {id}b\nmust:\n  - joker: Blueprint\n");
        try
        {
            InMenu((menu, window) =>
            {
                var search = menu.ViewModel.SearchModalViewModel;
                var opening = menu.ShowSearchModalWithFilterAsync(first);
                Pump(25);
                Assert.True(opening.IsCompletedSuccessfully);
                search.ThreadCount = 1;
                search.IsSmartAutoMode = false;
                search.StartSearchCommand.Execute(null);
                Pump(5);
                Assert.True(search.IsSearching, search.ConsoleText);
                GoBack(window);
                // A search goes on in an icon, which says how it is getting on.
                menu.ShowSearchDesktopIcon("restored-at-start", first);
                var icon = Assert.Single(menu.ViewModel.ActiveSearchWidgets);
                Assert.True(icon.IsRunning);
                Assert.EndsWith(" found", icon.ResultsText);

                // The same filter comes back to its running search without a question.
                _ = menu.ShowSearchModalWithFilterAsync(first);
                Pump(25);
                Assert.Empty(window.OwnedWindows);
                Assert.True(search.IsSearching);
                Assert.Empty(menu.ViewModel.ActiveSearchWidgets);
                GoBack(window);

                _ = menu.ShowSearchModalWithFilterAsync(second);
                Pump(25);
                window.OwnedWindows.Single().GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, answer))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump(25);

                var stopped = answer == "Stop it";
                Assert.Equal(!stopped, search.IsSearching);
                Assert.Equal(stopped ? second : first, search.CurrentFilterPath);
                Assert.Equal(stopped, window.GetVisualDescendants().OfType<SearchModal>().Any(m => m.IsEffectivelyVisible));
                icon = Assert.Single(menu.ViewModel.ActiveSearchWidgets);
                Assert.Equal(first, icon.ConfigPath);
                Assert.Equal(!stopped, icon.IsRunning);
                if (stopped)
                {
                    Assert.Equal("stopped", icon.ProgressText);
                    return;
                }

                // Edited while it runs: the running search is an older version.
                File.AppendAllText(first, "should:\n  - joker: Blueprint\n");
                Assert.False(search.IsSearchingWith(first));
                search.StopSearchCommand.Execute(null);
                Pump(5);
            });
        }
        finally
        {
            File.Delete(first);
            File.Delete(second);
            if (Directory.Exists("SearchResults"))
                foreach (var lake in Directory.GetFiles("SearchResults", id + "*"))
                    File.Delete(lake);
        }
    }

    [Fact]
    public void ARenamedFilter_HasItsNewNameOnItsIconAndItsSearch()
    {
        Directory.CreateDirectory(FilterFiles.Dir);
        var id = "bso-test-" + Guid.NewGuid().ToString("N");
        var (first, second) = (Path.Combine(FilterFiles.Dir, id + "a.yaml"), Path.Combine(FilterFiles.Dir, id + "b.yaml"));
        // Something no seed has, so it runs until it is stopped.
        File.WriteAllText(first, "name: Two Legends\nmust:\n  - legendaryJoker: Perkeo\n    edition: Negative\n    antes: [1]\n  - legendaryJoker: Triboulet\n    edition: Negative\n    antes: [1]\n");
        File.WriteAllText(second, "must:\n  - joker: Blueprint\n");
        try
        {
            InMenu((menu, window) =>
            {
                var search = menu.ViewModel.SearchModalViewModel;
                _ = menu.ShowSearchModalWithFilterAsync(first);
                Pump(25);
                search.ThreadCount = 1;
                search.IsSmartAutoMode = false;
                search.StartSearchCommand.Execute(null);
                Pump(5);
                Assert.True(search.IsSearching, search.ConsoleText);
                GoBack(window);
                menu.ShowSearchDesktopIcon("another", second);
                // A filter without a name goes by its file's.
                Assert.Equal(["Two Legends", id + "b"], menu.ViewModel.ActiveSearchWidgets.Select(i => i.FilterName));

                menu.ShowFiltersModal();
                Pump(25);
                var picker = (FilterSelectionModalViewModel)Shown<FilterSelectionModal>(window).DataContext!;
                picker.FilterList.ShowFilter(first);
                Assert.Null(picker.ConfirmRename("Renamed"));
                menu.HideModalContent();
                Pump(5);
                Assert.Equal(["Renamed", id + "b"], menu.ViewModel.ActiveSearchWidgets.Select(i => i.FilterName));

                _ = menu.ShowSearchModalWithFilterAsync(first);
                Pump(25);
                Assert.True(search.IsSearching);
                Assert.Equal("Renamed", search.LoadedConfig?.Name);
                search.StopSearchCommand.Execute(null);
                Pump(5);
            });
        }
        finally
        {
            File.Delete(first);
            File.Delete(second);
            foreach (var dir in new[] { "SearchResults", Path.Combine(FilterFiles.Dir, ".history") }.Where(Directory.Exists))
                foreach (var left in Directory.GetFiles(dir, id + "*"))
                    File.Delete(left);
        }
    }

    [Fact]
    public void AFilterRenamedOrDeletedWhileItSearches_StillLeadsBackToItsSearch()
    {
        Directory.CreateDirectory(FilterFiles.Dir);
        var id = "bso-test-" + Guid.NewGuid().ToString("N");
        var (first, second) = (Path.Combine(FilterFiles.Dir, id + "a.yaml"), Path.Combine(FilterFiles.Dir, id + "b.yaml"));
        // Something no seed has, so it runs until it is stopped.
        File.WriteAllText(first, $"name: {id}a\nmust:\n  - legendaryJoker: Perkeo\n    edition: Negative\n    antes: [1]\n  - legendaryJoker: Triboulet\n    edition: Negative\n    antes: [1]\n");
        File.WriteAllText(second, $"name: {id}b\nmust:\n  - joker: Blueprint\n");
        try
        {
            InMenu((menu, window) =>
            {
                var search = menu.ViewModel.SearchModalViewModel;
                var icons = menu.ViewModel.ActiveSearchWidgets;
                _ = menu.ShowSearchModalWithFilterAsync(first);
                Pump(25);
                search.ThreadCount = 1;
                search.IsSmartAutoMode = false;
                search.StartSearchCommand.Execute(null);
                Pump(5);
                Assert.True(search.IsSearching, search.ConsoleText);
                GoBack(window);
                menu.ShowSearchDesktopIcon("another", second);
                Assert.Equal(2, icons.Count);

                menu.ShowFiltersModal();
                Pump(25);
                var picker = (FilterSelectionModalViewModel)Shown<FilterSelectionModal>(window).DataContext!;
                picker.FilterList.ShowFilter(first);
                Assert.Null(picker.ConfirmRename("Renamed"));
                Assert.True(search.IsSearchingWith(first));

                foreach (var path in new[] { first, second })
                {
                    picker.FilterList.ShowFilter(path);
                    Assert.Null(picker.ConfirmDelete());
                    Assert.False(File.Exists(path));
                }
                Assert.Equal(first, Assert.Single(icons).ConfigPath);

                _ = menu.ShowSearchModalWithFilterAsync(first);
                Pump(25);
                Assert.Empty(window.OwnedWindows);
                Assert.True(search.IsSearching);
                Assert.Same(search, Shown<SearchModal>(window).DataContext);
                Assert.Empty(icons);

                // Closed again, the icon still says which one it is.
                GoBack(window);
                Assert.Equal(search.LoadedConfig!.Name, Assert.Single(icons).FilterName);
                _ = menu.ShowSearchModalWithFilterAsync(first);
                Pump(25);

                // Stopped, what it found can still be looked at.
                search.StopSearchCommand.Execute(null);
                Pump(5);
                Assert.True(search.IsWhatIsLeftOf(first));
            });
        }
        finally
        {
            File.Delete(first);
            File.Delete(second);
            foreach (var dir in new[] { "SearchResults", Path.Combine(FilterFiles.Dir, ".history") }.Where(Directory.Exists))
                foreach (var left in Directory.GetFiles(dir, id + "*"))
                    File.Delete(left);
        }
    }

    [Fact]
    public void AResult_IsAnalyzedOnTheDeckAndStakeItWasFoundWith() =>
        InMenu((menu, window) =>
        {
            menu.ShowAnalyzerForSeed("ALEEB", (Motely.Enums.MotelyDeck.Ghost, Motely.Enums.MotelyStake.Gold), ["ALEEB", "PIROCKS"]);
            Pump(25);
            var analyzer = (AnalyzeModalViewModel)Shown<StandardModal>(window).GetVisualDescendants().OfType<AnalyzeModal>().Single().DataContext!;
            for (var i = 0; i < 400 && analyzer.CurrentAnalysis is null; i++)
                Pump(1);

            Assert.Equal("ALEEB", analyzer.CurrentAnalysis?.Seed);
            Assert.Equal(Motely.Enums.MotelyDeck.Ghost, analyzer.CurrentAnalysis!.Deck);
            Assert.Equal(Motely.Enums.MotelyStake.Gold, analyzer.CurrentAnalysis.Stake);

            // Another deck chosen there is worked out again.
            analyzer.DeckIndex = 0;
            analyzer.OnDeckSelected();
            for (var i = 0; i < 400 && analyzer.CurrentAnalysis?.Deck != Motely.Enums.MotelyDeck.Red; i++)
                Pump(1);
            Assert.Equal(Motely.Enums.MotelyDeck.Red, analyzer.CurrentAnalysis?.Deck);
            Assert.Equal(Motely.Enums.MotelyStake.Gold, analyzer.CurrentAnalysis?.Stake);
        });

    [Fact]
    public void ACopyThatFails_DoesNotSayCopied() =>
        avalonia.Run(() =>
        {
            // The test host has no main window, so no clipboard either.
            var tab = new ValidateFilterTabViewModel(new FiltersModalViewModel()) { FilterName = "Mine" };
            tab.CopyJsonCommand.Execute(null);
            Pump(5);
            Assert.Contains("Not copied", tab.StatusMessage);
            return true;
        });

    [Fact]
    public void GoToSearch_IsOfferedOnceTheFilterHasAName() =>
        avalonia.Run(() =>
        {
            var designer = new FiltersModalViewModel();
            var tab = new ValidateFilterTabViewModel(designer) { FilterName = "" };
            var told = 0;
            tab.GoToSearchCommand.CanExecuteChanged += (_, _) => told++;

            tab.FilterName = "Named";

            Assert.True(told > 0);
            Assert.True(tab.GoToSearchCommand.CanExecute(null));
            return true;
        });
}
