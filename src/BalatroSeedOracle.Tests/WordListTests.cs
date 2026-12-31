using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;
using BalatroSeedOracle.Views.Modals;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>Word lists: what counts as a seed in one, and that editing never loses a list.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class WordListTests(HeadlessAvaloniaFixture avalonia) : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("bso-words").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Put(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void AListsSeeds_AreSpelledAsTheGameReadsThem_AndTheRestIsCounted()
    {
        var path = Put("a.txt", "# mine\n\njoker\nJOKER\nG00P\n  aleeb \ntoolongword\ntwo words\n");

        Assert.Equal(["JOKER", "GOOP", "ALEEB"], WordLists.ReadSeeds(path, out var skipped));
        Assert.Equal(2, skipped);
        Assert.Equal(["a.txt"], WordLists.Names(_dir));
        Assert.Empty(WordLists.Names(Path.Combine(_dir, "none")));
    }

    [Fact]
    public void ChangingLists_SavesTheEditsToTheOneTheyWereMadeIn()
    {
        var a = Put("a.txt", "ONE");
        var b = Put("b.txt", "TWO");
        var vm = new WordListsModalViewModel(_dir);
        Assert.Equal("a.txt", vm.SelectedFile);

        vm.EditorText = "ONE\nMORE";
        vm.SelectedFile = "b.txt";

        Assert.Equal("ONE\nMORE", File.ReadAllText(a));
        Assert.Equal("TWO", File.ReadAllText(b));
        Assert.Equal("TWO", vm.EditorText);
    }

    [Fact]
    public void WhatIsTypedBeforeThereIsAList_BecomesOne()
    {
        var vm = new WordListsModalViewModel(_dir) { EditorText = "ALEEB" };
        vm.NewFileCommand.Execute(null);

        Assert.Equal(2, vm.Files.Count);
        Assert.Contains(vm.Files, f => File.ReadAllText(Path.Combine(_dir, f)) == "ALEEB");
        Assert.StartsWith("#", vm.EditorText);
    }

    [Fact]
    public void Pasting_AddsToTheList()
    {
        var path = Put("a.txt", "ONE\n");
        var vm = new WordListsModalViewModel(_dir);
        vm.PasteText("TWO\nTHREE");
        vm.SaveCommand.Execute(null);
        Assert.Equal(["ONE", "TWO", "THREE"], File.ReadAllLines(path));
    }

    [Fact]
    public void AListInCapitals_IsAListToo()
    {
        Put("B.TXT", "TWO");
        Put("a.txt", "ONE");
        Put("notes.md", "no");

        Assert.Equal(["a.txt", "B.TXT"], WordLists.Names(_dir));
    }

    [Fact]
    public void BackWithEditsThatCannotBeSaved_StaysOnce_AndSaysWhy()
    {
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var a = Put("a.txt", "ONE");
            var modal = new WordListsModal { DataContext = new WordListsModalViewModel(_dir) };
            var vm = (WordListsModalViewModel)modal.DataContext!;
            Assert.False(modal.TryGoBack()); // nothing typed: Back just goes

            vm.EditorText = "ONE\nMORE";
            File.Delete(a);
            Directory.CreateDirectory(a); // nothing can be written over a folder

            Assert.True(modal.TryGoBack());
            Assert.Contains("Back again", vm.StatusMessage);
            Assert.False(modal.TryGoBack()); // and then it lets go

            return 0;
        });
    }

    [Fact]
    public void AListThatIsGone_LeavesTheOneBeingEdited()
    {
        var a = Put("a.txt", "ONE");
        var b = Put("b.txt", "TWO");
        var vm = new WordListsModalViewModel(_dir);
        File.Delete(b);
        vm.SelectedFile = "b.txt";
        Assert.Equal("a.txt", vm.SelectedFile);
        Assert.Contains("b.txt", vm.StatusMessage);
    }

    [Fact]
    public void ALargeListsPreview_IsNeverSavedOverTheList()
    {
        var text = string.Concat(Enumerable.Range(0, 150_000).Select(i => $"S{i:D6}\n"));
        var path = Put("big.txt", text);
        var vm = new WordListsModalViewModel(_dir);
        Assert.True(vm.IsEditorReadOnly);

        vm.PasteText("GONE");
        vm.SaveCommand.Execute(null);

        Assert.Equal(text.Length, new FileInfo(path).Length);
    }

    /// <summary>Run the UI thread's work until done, five seconds at most.</summary>
    private static void Pump(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(25);
        }
    }

    [Fact]
    public void AWordListSearch_ChecksTheListsSeeds_AndKeepsTheFullSearchsProgress()
    {
        var name = "bso-test-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(WordLists.Dir);
        var list = Path.Combine(WordLists.Dir, name + ".txt");
        File.WriteAllText(list, "ALEEB\nPIROCKS\n");
        var filter = Put("filter.yaml", $"name: {name}\ndeck: Red\nstake: White\nshould:\n  - joker: Any\n    antes: [1, 2, 3, 4, 5, 6, 7, 8]\n");
        var profile = new UserProfileService();
        SearchModalViewModel vm = null!;
        try
        {
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                vm = new SearchModalViewModel(profile);
                var loading = vm.LoadFilterAsync(filter);
                Pump(() => loading.IsCompleted);
                vm.SelectedSearchMode = SearchMode.WordList;
                vm.SelectedWordListIndex = vm.AvailableWordLists.IndexOf(name + ".txt");
                Assert.True(vm.SelectedWordListIndex >= 0);
                profile.SaveSearchState(new Models.SearchResumeState { ConfigPath = filter, LastCompletedBatch = 42 });
                vm.StartSearchCommand.Execute(null);
                Pump(() => !vm.IsSearching);
                Assert.False(vm.IsSearching, vm.ConsoleText);
                Assert.Equal(["ALEEB", "PIROCKS"], vm.SearchResults.Select(r => r.Seed).Order());
                Assert.Equal(42, (int)profile.GetSearchState()!.LastCompletedBatch);
                return 0;
            });
        }
        finally
        {
            vm?.Dispose();
            profile.ClearSearchState();
            File.Delete(list);
            foreach (var lake in Directory.GetFiles("SearchResults", name + "*"))
                File.Delete(lake);
        }
    }
}
