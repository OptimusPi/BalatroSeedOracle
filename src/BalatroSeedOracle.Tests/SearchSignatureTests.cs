using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;
using Motely;
using Motely.Enums;
using Motely.Filters;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>Results and progress belong to one search, not to every filter that shares a name.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class SearchSignatureTests(HeadlessAvaloniaFixture avalonia)
{
    private static JamlConfig Filter(string name, string joker, string antes = "[1, 2]") =>
        JamlConfig.FromJaml($"name: {name}\ndeck: Red\nstake: White\nshould:\n  - joker: {joker}\n    antes: {antes}\n");

    private static string Sign(JamlConfig c, MotelyDeck deck = MotelyDeck.Red, MotelyStake stake = MotelyStake.White, int? cutoff = null) =>
        SearchSignature.Of(c, deck, stake, cutoff);

    [Fact]
    public void AResultsFileInUse_IsSaidInTheConsole()
    {
        var name = "bso-test-" + Guid.NewGuid().ToString("N");
        var path = Path.Combine(TestDataRoot.NewDir(), name + ".yaml");
        File.WriteAllText(path, $"name: {name}\nshould:\n  - joker: Any\n    antes: [1]\n");
        try
        {
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                using var vm = new SearchModalViewModel(new UserProfileService());
                var loading = vm.LoadFilterAsync(path);
                Pump(() => loading.IsCompleted);
                var ghost = Array.IndexOf(vm.DeckDisplayValues, "Ghost");
                vm.SelectedDeckIndex = ghost;
                Search();
                vm.SelectedDeckIndex = 0;
                Assert.Equal(Motely.Enums.MotelyDeck.Ghost, vm.SearchedWith.Deck); // the results', not the choice for the next
                vm.SelectedDeckIndex = ghost;
                Assert.Contains("Search completed", vm.ConsoleText);
                Assert.DoesNotContain("NOT being saved", vm.ConsoleText);

                if (!OperatingSystem.IsWindows())
                    return 0; // elsewhere an open file doesn't keep others from writing to it

                // As a second copy of the app holds it. The first sink is let go of first.
                vm.Dispose();
                using (new FileStream(Directory.GetFiles("SearchResults", name + "*").Single(), FileMode.Append, FileAccess.Write, FileShare.Read))
                    Search();
                Assert.Contains("NOT being saved", vm.ConsoleText);
                return 0;

                void Search()
                {
                    vm.SelectedSearchMode = SearchMode.SingleSeed;
                    vm.SeedInput = "ALEEB";
                    vm.StartSearchCommand.Execute(null);
                    Pump(() => !vm.IsSearching);
                    // The last lines wait for a timer, which doesn't run here; a later line brings them.
                    Thread.Sleep(150);
                    vm.StopSearchCommand.Execute(null);
                }
            });
        }
        finally
        {
            foreach (var lake in Directory.GetFiles("SearchResults", name + "*"))
                File.Delete(lake);
        }
    }

    [Fact]
    public void AFilterThatDoesNotLoad_IsRefused_AndTheOneBeforeStays()
    {
        var dir = TestDataRoot.NewDir();
        var (good, bad) = (Path.Combine(dir, "good.yaml"), Path.Combine(dir, "bad.yaml"));
        File.WriteAllText(good, "name: Good\nmust:\n  - joker: Blueprint\n");
        File.WriteAllText(bad, "name: Bad\nmust:\n  - joker: NotAJoker\n");
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            using var vm = new SearchModalViewModel(new UserProfileService());
            var first = vm.LoadFilterAsync(good);
            Pump(() => first.IsCompleted);
            var second = vm.LoadFilterAsync(bad);
            Pump(() => second.IsCompleted);

            Assert.IsType<InvalidDataException>(second.Exception?.InnerException);
            Assert.Contains("bad.yaml", second.Exception!.InnerException!.Message);
            Assert.Equal(good, vm.CurrentFilterPath);
            Assert.Equal("Good", vm.LoadedConfig?.Name);
            return 0;
        });
    }

    [Fact]
    public void ASignature_ChangesWithWhatIsSearched_AndNotWithTheName()
    {
        var first = Sign(Filter("One", "Blueprint"));

        Assert.Equal(first, Sign(Filter("Two", "Blueprint")));
        Assert.NotEqual(first, Sign(Filter("One", "Brainstorm")));
        Assert.NotEqual(first, Sign(Filter("One", "Blueprint", "[1, 2, 3]")));
        Assert.NotEqual(first, Sign(Filter("One", "Blueprint"), deck: MotelyDeck.Ghost));
        Assert.NotEqual(first, Sign(Filter("One", "Blueprint"), stake: MotelyStake.Gold));
        Assert.NotEqual(first, Sign(Filter("One", "Blueprint"), cutoff: 3));
    }

    [Fact]
    public void AnEditedFilter_DoesNotShowTheSeedsItsOlderVersionFound()
    {
        var name = "bso-test-" + Guid.NewGuid().ToString("N");
        var path = Path.Combine(TestDataRoot.NewDir(), "filter.yaml");
        try
        {
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                var vm = new SearchModalViewModel(new UserProfileService());

                Assert.Equal(["ALEEB"], Search("ALEEB", "[1, 2, 3, 4, 5, 6, 7, 8]"));
                Assert.Equal(["ALEEB", "PIROCKS"], Search("PIROCKS", "[1, 2, 3, 4, 5, 6, 7, 8]")); // the same search: they add up
                Assert.Equal(["PIROCKS"], Search("PIROCKS", "[1, 2, 3, 4, 5, 6, 7]"));

                vm.Dispose();
                return 0;

                IEnumerable<string> Search(string seed, string antes)
                {
                    File.WriteAllText(path, $"name: {name}\ndeck: Red\nstake: White\nshould:\n  - joker: Any\n    antes: {antes}\n");
                    var loading = vm.LoadFilterAsync(path);
                    Pump(() => loading.IsCompleted);
                    vm.SelectedSearchMode = SearchMode.SingleSeed;
                    vm.SeedInput = seed;
                    vm.StartSearchCommand.Execute(null);
                    Pump(() => !vm.IsSearching);
                    Assert.False(vm.IsSearching, vm.ConsoleText);
                    vm.ReconnectFromLake();
                    return vm.SearchResults.Select(r => r.Seed).Order().ToList();
                }
            });
        }
        finally
        {
            foreach (var lake in Directory.GetFiles("SearchResults", name + "*"))
                File.Delete(lake);
        }
    }

    [Fact]
    public void ClearedBeforeTheCountCaughtUp_TheCountIsNotShort()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var id = "bso-test-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory("SearchResults");
        var lake = SeedLakeSink.SeedFilePath(null, id);
        File.WriteAllLines(lake, ["SEED1,1", "SEED2,2", "SEED3,3"]);
        try
        {
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                using var vm = new SearchModalViewModel(new UserProfileService());
                typeof(SearchModalViewModel).GetField("_lakeId", hidden)!.SetValue(vm, id);
                vm.ReconnectFromLake();
                // Results reach the screen before the engine reports how many it has.
                Assert.Equal(3, vm.FoundCount);

                vm.ClearResultsCommand.Execute(null);
                Progress(3);
                Assert.Equal(0, vm.FoundCount);
                Assert.Empty(vm.ResultsToExport());

                File.AppendAllLines(lake, ["SEED4,1"]);
                Progress(4);
                Assert.Equal(1, vm.FoundCount);
                vm.ReconnectFromLake();
                Assert.Equal(["SEED4"], vm.SearchResults.Select(r => r.Seed));
                Assert.Equal(["SEED4"], vm.ResultsToExport().Select(r => r.Seed));

                Thread.Sleep(150);
                vm.StartSearchCommand.Execute(null); // no filter: only a line, which brings the console up to date
                Assert.DoesNotContain("Found 3 new seeds", vm.ConsoleText);
                return 0;

                void Progress(long found) =>
                    typeof(SearchModalViewModel).GetMethod("OnProgressUpdated", hidden)!
                        .Invoke(vm, [new MotelyProgress { MatchingSeeds = found, SeedsSearched = 1000 }]);
            });
        }
        finally
        {
            File.Delete(lake);
        }
    }

    [Fact]
    public void ClearedResults_StayCleared_WhileTheSearchGoesOn()
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var id = "bso-test-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory("SearchResults");
        var lake = SeedLakeSink.SeedFilePath(null, id);
        File.WriteAllLines(lake, ["SEED1,1", "SEED2,2", "SEED3,3"]);
        try
        {
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                using var vm = new SearchModalViewModel(new UserProfileService());
                typeof(SearchModalViewModel).GetField("_lakeId", hidden)!.SetValue(vm, id);
                vm.ReconnectFromLake();
                Progress(3);
                Assert.Equal(3, vm.FoundCount);

                vm.ClearResultsCommand.Execute(null);
                Progress(3);
                Assert.Equal(0, vm.FoundCount);
                Assert.Empty(vm.ResultsToExport());

                File.AppendAllLines(lake, ["SEED4,1"]);
                Progress(4);
                Assert.Equal(1, vm.FoundCount);
                vm.ReconnectFromLake();
                Assert.Equal(["SEED4"], vm.SearchResults.Select(r => r.Seed));
                Assert.Equal(["SEED4"], vm.ResultsToExport().Select(r => r.Seed));

                Thread.Sleep(150);
                vm.StartSearchCommand.Execute(null); // no filter: only a line, which brings the console up to date
                Assert.DoesNotContain("Found 3 new seeds", vm.ConsoleText);
                return 0;

                void Progress(long found) =>
                    typeof(SearchModalViewModel).GetMethod("OnProgressUpdated", hidden)!
                        .Invoke(vm, [new MotelyProgress { MatchingSeeds = found, SeedsSearched = 1000 }]);
            });
        }
        finally
        {
            File.Delete(lake);
        }
    }

    [Fact]
    public void ALateResult_DoesNotLandInTheNextSearch()
    {
        var name = "bso-test-" + Guid.NewGuid().ToString("N");
        var path = Path.Combine(TestDataRoot.NewDir(), "filter.yaml");
        File.WriteAllText(path, $"name: {name}\ndeck: Red\nstake: White\nshould:\n  - joker: Any\n    antes: [1, 2, 3]\n");
        try
        {
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                using var vm = new SearchModalViewModel(new UserProfileService());
                var loading = vm.LoadFilterAsync(path);
                Pump(() => loading.IsCompleted);
                vm.SelectedSearchMode = SearchMode.SingleSeed;
                vm.SeedInput = "ALEEB";
                vm.StartSearchCommand.Execute(null);
                // Found, and on its way to the screen, which has not got to it yet.
                for (var i = 0; i < 200 && !Directory.GetFiles("SearchResults", name + "*").Any(f => SeedLakeSink.ReadLines(f).Any()); i++)
                    Thread.Sleep(25);
                Thread.Sleep(250);
                vm.StopSearchCommand.Execute(null);
                Assert.Empty(vm.SearchResults);

                vm.SeedInput = "PIROCKS";
                vm.StartSearchCommand.Execute(null);
                Pump(() => !vm.IsSearching);
                Pump(() => vm.SearchResults.Count > 0);
                Assert.Equal(["PIROCKS"], vm.SearchResults.Select(r => r.Seed));
                return 0;
            });
        }
        finally
        {
            foreach (var lake in Directory.GetFiles("SearchResults", name + "*"))
                File.Delete(lake);
        }
    }

    [Fact]
    public void SavedProgress_IsOnlyContinuedByTheSameSearch()
    {
        var name = "bso-test-" + Guid.NewGuid().ToString("N");
        var path = Path.Combine(TestDataRoot.NewDir(), "filter.yaml");
        var text = $"name: {name}\ndeck: Red\nstake: White\nmust:\n  - legendaryJoker: Perkeo\n    edition: Negative\n    antes: [1]\n  - joker: Blueprint\n    edition: Negative\n    antes: [1]\n"; // rare: found seeds would push the lines below out of the console
        File.WriteAllText(path, text);
        var signature = Sign(JamlConfig.FromJaml(text));
        var profile = new UserProfileService();
        try
        {
            Assert.Contains("Resuming from batch 42", ConsoleAfterStart(signature));
            Assert.Contains("Starting fresh", ConsoleAfterStart("0ld0ld00"));
            Assert.Contains("Starting fresh", ConsoleAfterStart(null)); // saved before signatures were
        }
        finally
        {
            profile.ClearSearchState();
            foreach (var lake in Directory.GetFiles("SearchResults", name + "*"))
                File.Delete(lake);
        }

        string ConsoleAfterStart(string? saved) =>
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                profile.ClearSearchState(); // the run before saved its own
                var vm = new SearchModalViewModel(profile);
                var loading = vm.LoadFilterAsync(path);
                Pump(() => loading.IsCompleted);
                profile.SaveSearchState(new SearchResumeState { ConfigPath = path, Signature = saved, LastCompletedBatch = 42 });
                vm.SelectedSearchMode = SearchMode.AllSeeds;
                vm.ContinueFromLast = true;
                vm.StartSearchCommand.Execute(null);
                // The console is redrawn a few times a second, not on every line.
                Pump(() => vm.ConsoleText.Contains("Resuming from") || vm.ConsoleText.Contains("Starting fresh"));
                var console = vm.ConsoleText;
                vm.StopSearchCommand.Execute(null);
                vm.Dispose();
                return console;
            });
    }

    [Fact]
    public void AStoppedSearch_IsOfferedAgainWithItsDeckStakeAndScore()
    {
        var name = "bso-test-" + Guid.NewGuid().ToString("N");
        var path = Path.Combine(TestDataRoot.NewDir(), "filter.yaml");
        File.WriteAllText(path, $"name: {name}\ndeck: Red\nstake: White\nmust:\n  - legendaryJoker: Perkeo\n    edition: Negative\n    antes: [1]\n  - joker: Blueprint\n    edition: Negative\n    antes: [1]\n");
        var profile = new UserProfileService();
        try
        {
            avalonia.Run(() =>
            {
                using var vm = Open();
                Assert.False(vm.IsContinueVisible);
                Assert.Equal("Start Search", vm.CookButtonText);
                vm.SelectedDeckIndex = Array.IndexOf(vm.DeckDisplayValues, "Ghost");
                vm.MinScore = 7;
                vm.StartSearchCommand.Execute(null);
                for (var tries = 0; tries < 20 && profile.GetSearchState() is null; tries++)
                    Pump(() => profile.GetSearchState() is not null);
                Assert.Equal("Stop Search", vm.CookButtonText);
                vm.StopSearchCommand.Execute(null);
                Pump(() => !vm.IsSearching);
                Assert.Equal("Resume Search", vm.CookButtonText);
                return true;
            });
            avalonia.Run(() =>
            {
                using var vm = Open();
                Assert.True(vm.IsContinueVisible);
                Assert.True(vm.ContinueFromLast);
                Assert.Equal(("Ghost", 7), (vm.DeckSelection, vm.MinScore));

                vm.MinScore = 8; // another search: nothing of it was done yet
                Assert.False(vm.IsContinueVisible);
                Assert.Equal("Start Search", vm.CookButtonText);
                return true;
            });
        }
        finally
        {
            profile.ClearSearchState();
            foreach (var lake in Directory.GetFiles("SearchResults", name + "*"))
                File.Delete(lake);
        }

        SearchModalViewModel Open()
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var vm = new SearchModalViewModel(profile);
            var loading = vm.LoadFilterAsync(path);
            Pump(() => loading.IsCompleted);
            return vm;
        }
    }

    [Fact]
    public void AStoppedSearch_IsStillThereAfterAnotherOneRan()
    {
        var name = "bso-test-" + Guid.NewGuid().ToString("N");
        var dir = TestDataRoot.NewDir();
        string Put(string file, string joker)
        {
            var path = Path.Combine(dir, file);
            File.WriteAllText(path, $"name: {name}-{joker}\ndeck: Red\nstake: White\nmust:\n  - legendaryJoker: Perkeo\n    edition: Negative\n    antes: [1]\n  - joker: {joker}\n    edition: Negative\n    antes: [1]\n");
            return path;
        }
        var first = Put("first.yaml", "Blueprint");
        var second = Put("second.yaml", "Brainstorm");
        var profilePath = Path.Combine(dir, "userprofile.json");
        try
        {
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                var profile = new UserProfileService(profilePath);
                using var vm = new SearchModalViewModel(profile);
                foreach (var path in new[] { first, second })
                {
                    Load(vm, path);
                    vm.StartSearchCommand.Execute(null);
                    for (var tries = 0; tries < 20 && profile.GetSearchState()?.ConfigPath != path; tries++)
                        Pump(() => profile.GetSearchState()?.ConfigPath == path);
                    vm.StopSearchCommand.Execute(null);
                }
                return 0;
            });
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                using var vm = new SearchModalViewModel(new UserProfileService(profilePath)); // the app opened again
                Load(vm, first);
                Assert.Equal("Resume Search", vm.CookButtonText);
                Load(vm, second);
                Assert.Equal("Resume Search", vm.CookButtonText);
                return 0;
            });
        }
        finally
        {
            foreach (var lake in Directory.GetFiles("SearchResults", name + "*"))
                File.Delete(lake);
        }

        static void Load(SearchModalViewModel vm, string path)
        {
            var loading = vm.LoadFilterAsync(path);
            Pump(() => loading.IsCompleted);
        }
    }

    [Fact]
    public void ProgressIsSavedForTheSearchThatRuns_NotForWhatIsChosenByNow()
    {
        var name = "bso-test-" + Guid.NewGuid().ToString("N");
        var path = Path.Combine(TestDataRoot.NewDir(), "filter.yaml");
        File.WriteAllText(path, $"name: {name}\ndeck: Red\nstake: White\nmust:\n  - legendaryJoker: Perkeo\n    edition: Negative\n    antes: [1]\n  - joker: Blueprint\n    edition: Negative\n    antes: [1]\n");
        var profile = new UserProfileService();
        try
        {
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                using var vm = new SearchModalViewModel(profile);
                var loading = vm.LoadFilterAsync(path);
                Pump(() => loading.IsCompleted);
                vm.SelectedDeckIndex = Array.IndexOf(vm.DeckDisplayValues, "Ghost");
                vm.MinScore = 7;
                vm.StartSearchCommand.Execute(null);
                for (var tries = 0; tries < 20 && profile.GetSearchState() is null; tries++)
                    Pump(() => profile.GetSearchState() is not null);
                vm.SelectedDeckIndex = Array.IndexOf(vm.DeckDisplayValues, "Plasma");
                vm.SelectedStakeIndex = Array.IndexOf(vm.StakeDisplayValues, "Gold");
                vm.MinScore = 9;
                vm.StopSearchCommand.Execute(null);

                var saved = profile.GetSearchState();
                Assert.NotNull(saved);
                Assert.Equal(("Ghost", "White", 7), (saved.Deck, saved.Stake, saved.MinScore));
                return 0;
            });
        }
        finally
        {
            profile.ClearSearchState();
            foreach (var lake in Directory.GetFiles("SearchResults", name + "*"))
                File.Delete(lake);
        }
    }

    [Fact]
    public void AContinuedSearch_CountsAndExportsWhatWasFoundBefore()
    {
        const int before = 6000; // more than the grid keeps
        var name = "bso-test-" + Guid.NewGuid().ToString("N");
        var path = Path.Combine(TestDataRoot.NewDir(), "filter.yaml");
        var text = $"name: {name}\ndeck: Red\nstake: White\nmust:\n  - legendaryJoker: Perkeo\n    edition: Negative\n    antes: [1]\n  - joker: Blueprint\n    edition: Negative\n    antes: [1]\n";
        File.WriteAllText(path, text);
        var signature = Sign(JamlConfig.FromJaml(text));
        Directory.CreateDirectory("SearchResults");
        // The filter was renamed after it was stopped: its finds are under the name before.
        var lakeId = $"{name}-before-{signature}";
        File.WriteAllLines(SeedLakeSink.SeedFilePath(null, lakeId), Enumerable.Range(0, before).Select(n => $"S{n}"));
        var profile = new UserProfileService();
        profile.SaveSearchState(new SearchResumeState { ConfigPath = path, Signature = signature, LakeId = lakeId, LastCompletedBatch = 42, Deck = "Red", Stake = "White", MinScore = -1 });
        try
        {
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                using var vm = new SearchModalViewModel(profile);
                var loading = vm.LoadFilterAsync(path);
                Pump(() => loading.IsCompleted);
                Assert.Equal("Resume Search", vm.CookButtonText);
                vm.StartSearchCommand.Execute(null);
                Pump(() => vm.LatestProgress is not null);
                vm.StopSearchCommand.Execute(null);
                Assert.InRange(vm.FoundCount, before, before + 100);
                Assert.Equal(vm.FoundCount, vm.ResultsToExport().Count);
                return 0;
            });
        }
        finally
        {
            profile.ClearSearchState();
            foreach (var lake in Directory.GetFiles("SearchResults", name + "*"))
                File.Delete(lake);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASearchThatFails_SaysSo_AndCanBeStartedAgain(bool whileRunning) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var profile = new UserProfileService();
            using var vm = new SearchModalViewModel(profile);
            vm.LoadedConfig = Filter("fails", "Blueprint");
            if (whileRunning)
            {
                // A worker thread of the engine threw: its task ends with that.
                const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                var broken = System.Reflection.DispatchProxy.Create<IMotelySearch, BrokenSearch>();
                typeof(SearchModalViewModel).GetField("_search", hidden)!.SetValue(vm, broken);
                vm.IsSearching = true;
                typeof(SearchModalViewModel).GetMethod("TrackSearchCompletionAsync", hidden)!.Invoke(vm, [broken, CancellationToken.None]);
            }
            else
            {
                // Damaged saved progress: the engine refuses a batch below 0.
                vm.CurrentFilterPath = "fails.yaml";
                profile.SaveSearchState(new SearchResumeState { ConfigPath = "fails.yaml", Signature = Sign(vm.LoadedConfig), LastCompletedBatch = ulong.MaxValue });
                vm.ContinueFromLast = true;
                vm.StartSearchCommand.Execute(null);
                profile.ClearSearchState();
            }
            Pump(() => !vm.IsSearching);
            Assert.False(vm.IsSearching);
            Assert.True(vm.WasStopped);
            Assert.True(vm.StartSearchCommand.CanExecute(null));
            Thread.Sleep(150);
            vm.StopSearchCommand.Execute(null); // brings the console up to date
            Assert.Contains("The search failed: ", vm.ConsoleText);
            return 0;
        });

    public class BrokenSearch : System.Reflection.DispatchProxy
    {
        protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args) =>
            method!.ReturnType == typeof(Task) ? Task.FromException(new InvalidOperationException("broken"))
            : method.ReturnType is { IsValueType: true } type && type != typeof(void) ? Activator.CreateInstance(type)
            : null;
    }

    [Theory]
    [InlineData(999, "999")]
    [InlineData(45_000, "45K")]
    [InlineData(12_000_000, "12M")]
    [InlineData(12_345_000_000, "12.35B")]
    [InlineData(2_318_107_019_761, "2.32T")]
    public void LargeSeedCounts_FitTheirBox(long count, string text) =>
        Assert.Equal(text, SearchModalViewModel.FormatSeedsCount(count));

    [Theory]
    [InlineData(59, "00:00:59")]
    [InlineData(86_399, "23:59:59")]
    [InlineData(90_240, "1d 01:04")]
    public void Durations_KeepTheirDays(int seconds, string text) =>
        Assert.Equal(text, SearchModalViewModel.FormatDuration(TimeSpan.FromSeconds(seconds)));

    private static void Pump(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(25);
        }
    }
}
