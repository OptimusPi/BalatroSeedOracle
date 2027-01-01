using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;
using BalatroSeedOracle.ViewModels.FilterTabs;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>Leaving the designer saves the changes, and asks only when they can't be saved.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class UnsavedChangesTests(HeadlessAvaloniaFixture avalonia)
{
    private const string Text =
        "name: Mine\nauthor: Someone\ndeck: Red\nstake: White\nmust:\n  - joker: Blueprint\n    antes: [1, 2]\nshould:\n  - tag: NegativeTag\n    score: 3\n  - or:\n      - joker: Baron\n      - standardCard: KingOfClubs\n        seal: Red\n    score: 5\n";

    private T Opened<T>(string text, Func<FiltersModalViewModel, VisualBuilderTabViewModel, T> test) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var path = Path.Combine(TestDataRoot.NewDir(), "mine.yaml");
            File.WriteAllText(path, text);
            var designer = new FiltersModalViewModel();
            designer.InitializeTabs();
            designer.CurrentFilterPath = path;
            var loading = designer.ReloadVisualFromSavedFileCommand.ExecuteAsync(null);
            for (var i = 0; i < 40 || !loading.IsCompleted && i < 400; i++)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Thread.Sleep(10);
            }
            return test(designer, (VisualBuilderTabViewModel)designer.VisualBuilderTab!);
        });

    [Fact]
    public void OpeningAndLookingAtEveryTab_ChangesNothing() =>
        Opened(Text, (designer, _) =>
        {
            Assert.False(designer.HasUnsavedChanges());
            foreach (var tab in new[] { 1, 2, 3, 2, 0 })
            {
                designer.SelectedTabIndex = tab;
                Assert.False(designer.HasUnsavedChanges(), $"tab {tab}");
            }
            return true;
        });

    [Fact]
    public void AChange_CountsUntilItIsSaved() =>
        Opened(Text, (designer, builder) =>
        {
            builder.SelectedMust.Add(new FilterItem { Type = "Joker", Name = "Showman" });
            Assert.True(designer.HasUnsavedChanges());
            designer.SaveCurrentFilterCommand.Execute(null);
            Assert.Null(designer.SaveError);
            Assert.False(designer.HasUnsavedChanges());
            Assert.Contains("Showman", File.ReadAllText(designer.CurrentFilterPath!));

            designer.SelectedDeck = Motely.Enums.MotelyDeck.Ghost;
            Assert.True(designer.HasUnsavedChanges());
            return true;
        });

    [Fact]
    public void TextTypedInTheCodeEditor_Counts_AndIsWhatGetsSaved() =>
        Opened(Text, (designer, _) =>
        {
            designer.SelectedTabIndex = 2;
            var editor = (JamlEditorTabViewModel)designer.YAMLEditorTab!;
            editor.YamlContent = editor.YamlContent.Replace("Blueprint", "Brainstorm");
            Assert.True(designer.HasUnsavedChanges());
            designer.SaveCurrentFilterCommand.Execute(null);
            Assert.Null(designer.SaveError);
            Assert.Contains("Brainstorm", File.ReadAllText(designer.CurrentFilterPath!));
            Assert.False(designer.HasUnsavedChanges());
            return true;
        });

    [Fact]
    public void AskedToKeepEditing_TheCodeEditorStillHasWhatWasTyped() =>
        Opened(Text, (designer, _) =>
        {
            designer.SelectedTabIndex = 2;
            var editor = (JamlEditorTabViewModel)designer.YAMLEditorTab!;
            var typed = editor.YamlContent.Replace("deck: Red", "deck: Ghost").Replace("stake: White", "stake: Gold").Replace("Blueprint", "Brainstorm");
            editor.YamlContent = typed;
            Assert.True(designer.HasUnsavedChanges()); // asked when leaving
            Assert.Equal(typed, editor.YamlContent);
            return true;
        });

    private static ValidateFilterTabViewModel Finish(FiltersModalViewModel designer)
    {
        designer.SelectedTabIndex = 3;
        return (ValidateFilterTabViewModel)((Control)designer.TabItems[3].Content!).DataContext!;
    }

    [Fact]
    public void ANameAndDescriptionTypedOnTheLastTab_Count_AndAreSaved() =>
        Opened(Text, (designer, _) =>
        {
            var finish = Finish(designer);
            finish.FilterName = "Renamed";
            finish.FilterDescription = "Two copies";
            Assert.True(designer.HasUnsavedChanges());

            // Still there after a look at the code, which has them too.
            designer.SelectedTabIndex = 2;
            Assert.Contains("name: Renamed", ((JamlEditorTabViewModel)designer.YAMLEditorTab!).YamlContent);
            Assert.Equal(("Renamed", "Two copies"), (Finish(designer).FilterName, Finish(designer).FilterDescription));

            designer.SaveCurrentFilterCommand.Execute(null);
            var saved = File.ReadAllText(designer.CurrentFilterPath!);
            Assert.Contains("name: Renamed", saved);
            Assert.Contains("description: Two copies", saved);
            Assert.False(designer.HasUnsavedChanges());
            return true;
        });

    [Fact]
    public void ANameSavedOnTheLastTab_StaysWhenACardChangesAfterwards() =>
        Opened(Text, (designer, builder) =>
        {
            var finish = Finish(designer);
            finish.FilterName = "Renamed";
            finish.SaveCurrentFilterCommand.Execute(null);
            Assert.False(designer.HasUnsavedChanges());

            designer.SelectedTabIndex = 0;
            builder.SelectedMust.Add(new FilterItem { Type = "Joker", Name = "Showman" });
            designer.SaveCurrentFilterCommand.Execute(null);
            Assert.Contains("name: Renamed", File.ReadAllText(designer.CurrentFilterPath!));
            return true;
        });

    [Fact]
    public void ANameTyped_IsSavedOnceItStopsChanging() =>
        Opened(Text, (designer, _) =>
        {
            var finish = Finish(designer);
            finish.FilterName = "Typed";
            designer.SaveWhenSettled();
            Assert.DoesNotContain("Typed", File.ReadAllText(designer.CurrentFilterPath!)); // still typing
            designer.SaveWhenSettled();
            Assert.Contains("name: Typed", File.ReadAllText(designer.CurrentFilterPath!));
            return true;
        });

    [Fact]
    public void EveryFiltersStoppedSearch_IsRemembered()
    {
        var dir = TestDataRoot.NewDir();
        var paths = new[] { "one.yaml", "two.yaml" }.Select(n => Path.Combine(dir, n)).ToArray();
        avalonia.Run(() =>
        {
            var profile = new UserProfileService();
            foreach (var path in paths)
                profile.SaveSearchState(new SearchResumeState { ConfigPath = path, LastActiveTime = DateTime.UtcNow });
            var stopped = profile.GetStoppedSearches().Select(s => s.ConfigPath).ToList();
            foreach (var path in paths)
                profile.ClearSearchState(path, null);
            Assert.Contains(paths[0], stopped);
            Assert.Contains(paths[1], stopped);
            return true;
        });
    }

    [Fact]
    public void AnEmptiedDescription_LeavesTheFile() =>
        Opened(Text.Replace("author:", "description: Old\nauthor:"), (designer, _) =>
        {
            var finish = Finish(designer);
            finish.FilterDescription = "";
            finish.SaveCurrentFilterCommand.Execute(null);
            Assert.DoesNotContain("description", File.ReadAllText(designer.CurrentFilterPath!));
            Assert.False(designer.HasUnsavedChanges());
            return true;
        });

    private const string Annotated =
        "# My best filter\nname: Mine\nmust:\n  # either is fine\n  - jokers: [Blueprint, Brainstorm]   # copy cats\n    antes: [1, 2]\n";

    [Fact]
    public void AHandWrittenFilter_IsShownAndSavedAsWritten() =>
        Opened(Annotated, (designer, _) =>
        {
            string Saved()
            {
                designer.SaveCurrentFilterCommand.Execute(null);
                Assert.Null(designer.SaveError);
                Assert.False(designer.HasUnsavedChanges());
                return File.ReadAllText(designer.CurrentFilterPath!);
            }

            Assert.Equal(Annotated, Saved());
            designer.SelectedTabIndex = 2;
            var editor = (JamlEditorTabViewModel)designer.YAMLEditorTab!;
            Assert.Equal(Annotated, editor.YamlContent);

            // A comment changes nothing about the search, but it is the author's work.
            var more = Annotated + "# checked on the 31st\n";
            editor.YamlContent = more;
            Assert.True(designer.HasUnsavedChanges());
            Assert.Equal(more, Saved());
            designer.SelectedTabIndex = 0;
            designer.SelectedTabIndex = 2;
            Assert.Equal(more, editor.YamlContent);

            designer.SelectedTabIndex = 0;
            designer.FilterName = "Yours";
            Assert.Equal(more.Replace("name: Mine", "name: Yours"), Saved());
            return true;
        });

    [Fact]
    public void AChangedCard_IsSaved_ThoughTheTextWasHandWritten() =>
        Opened(Annotated, (designer, builder) =>
        {
            builder.SelectedMust.Add(new FilterItem { Type = "Joker", Name = "Showman" });
            Assert.True(designer.HasUnsavedChanges());
            designer.SaveCurrentFilterCommand.Execute(null);
            var saved = File.ReadAllText(designer.CurrentFilterPath!);
            Assert.Contains("Showman", saved);
            Assert.Contains("Brainstorm", saved);
            return true;
        });

    [Fact]
    public void ABrokenFile_CountsOnlyOnceItsTextIsChanged() =>
        Opened("name: Mine\nmust:\n  - joker: NotAJoker\n", (designer, _) =>
        {
            Assert.False(designer.HasUnsavedChanges());
            ((JamlEditorTabViewModel)designer.YAMLEditorTab!).YamlContent = "name: Mine\nmust:\n  - joker: StillNotAJoker\n";
            Assert.True(designer.HasUnsavedChanges());
            designer.SaveCurrentFilterCommand.Execute(null);
            Assert.NotNull(designer.SaveError); // the dialog then stays in the designer
            Assert.Contains(" NotAJoker", File.ReadAllText(designer.CurrentFilterPath!));
            return true;
        });

    [Theory]
    [InlineData("Back")]
    [InlineData("Finish & Close")]
    public void Leaving_SavesByItself_AndKeepsTheFileAsItWasOpened(string leave)
    {
        Directory.CreateDirectory(FilterFiles.Dir);
        var path = Path.Combine(FilterFiles.Dir, "bso-test-" + Guid.NewGuid().ToString("N") + ".yaml");
        File.WriteAllText(path, Text);
        try
        {
            avalonia.Run(() =>
            {
                LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
                var profile = new UserProfileService();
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
                    var opening = menu.ShowFiltersModalDirectAsync(Path.GetFileNameWithoutExtension(path));
                    IEnumerable<Views.Modals.StandardModal> Modals() => window.GetVisualDescendants().OfType<Views.Modals.StandardModal>();
                    Pump(() => opening.IsCompleted && Modals().Any());
                    var modal = Modals().Single();
                    var builder = (VisualBuilderTabViewModel)designer.VisualBuilderTab!;
                    builder.SelectedMust.Add(new FilterItem { Type = "Joker", Name = "Showman" });

                    if (leave == "Back")
                        Press(modal, "Back");
                    else
                        new ValidateFilterTabViewModel(designer).FinishAndCloseCommand.Execute(null);
                    Pump(() => !menu.ViewModel.IsModalVisible);

                    Assert.Empty(window.OwnedWindows);
                    Assert.False(menu.ViewModel.IsModalVisible);
                    Assert.Contains("Showman", File.ReadAllText(path));
                    var opened = Path.Combine(FilterFiles.Dir, ".history", Path.GetFileName(path) + ".opened");
                    Assert.Equal(Text, File.ReadAllText(opened));
                }
                finally
                {
                    window.Close();
                }
                return true;
            });
        }
        finally
        {
            File.Delete(path);
        }

        static void Press(Visual root, string text) =>
            root.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, text))
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

        static void Pump(Func<bool> done)
        {
            for (var i = 0; i < 80 && !done(); i++)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Thread.Sleep(25);
            }
        }
    }

    [Fact]
    public void EveryShippedFilter_OpensUnchanged()
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "JimbosAnteMarkupLanguage", "Filters")))
            root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException();
        var files = Directory.EnumerateFiles(Path.Combine(root, "src", "JimbosAnteMarkupLanguage", "Filters"), "*", SearchOption.AllDirectories)
            .Where(FilterFiles.IsFilterFile)
            .Take(15)
            .ToList();
        Assert.NotEmpty(files);
        foreach (var file in files)
            Assert.False(Opened(File.ReadAllText(file), (designer, _) => designer.HasUnsavedChanges()), file);
    }
}
