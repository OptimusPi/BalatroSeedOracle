using Avalonia.Controls;
using Avalonia.Threading;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;
using BalatroSeedOracle.ViewModels.FilterTabs;
using BalatroSeedOracle.Views.Modals;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>
/// Code that doesn't load, opened from a file or typed in the JAML Editor, stays as written: it is
/// not replaced from the cards, and nothing is saved over the file until it loads.
/// </summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class UnreadableFilterTests(HeadlessAvaloniaFixture avalonia)
{
    private const int Code = 2, Validate = 3;
    private const string Good = "name: Good\nmust:\n  - joker: Blueprint\n";
    private const string Broken = "name: Broken\nmust:\n  - joker: NotAJoker\n";
    private const string Fixed = "name: Mended\ncutoff: 3\nmust:\n  - joker: Brainstorm\n";

    private readonly string _dir = TestDataRoot.NewDir();

    private string Write(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>Open the designer on a file, in a window, as the main menu does.</summary>
    private static void Open(FiltersModalViewModel vm, Window window, string path)
    {
        var modal = new FiltersModal(vm);
        vm.CurrentFilterPath = path;
        vm.ReloadVisualFromSavedFile().GetAwaiter().GetResult();
        window.Content = modal;
        Dispatcher.UIThread.RunJobs();
    }

    private void InDesigner(Action<FiltersModalViewModel, Window> test) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var window = new Window { Width = 1200, Height = 800 };
            window.Show();
            try
            {
                test(new FiltersModalViewModel(), window);
            }
            finally
            {
                window.Close();
            }
            return 0;
        });

    private static JamlEditorTabViewModel Editor(FiltersModalViewModel vm) => (JamlEditorTabViewModel)vm.YAMLEditorTab!;

    [Fact]
    public void ABrokenFilter_OpensOnItsOwnTextAndError_NotTheLastFiltersCards()
    {
        var good = Write("good.yaml", Good);
        var broken = Write("broken.yaml", Broken);
        InDesigner((vm, window) =>
        {
            Open(vm, window, good);
            Assert.Single(((VisualBuilderTabViewModel)vm.VisualBuilderTab!).SelectedMust);

            Open(vm, window, broken);
            Assert.Equal(Code, vm.SelectedTabIndex);
            Assert.Equal(Broken, Editor(vm).YamlContent);
            Assert.Contains("NotAJoker", Editor(vm).ErrorMessage);
            Assert.Empty(((VisualBuilderTabViewModel)vm.VisualBuilderTab!).SelectedMust);

            vm.SelectedTabIndex = Validate;
            vm.SaveCurrentFilterCommand.Execute(null);
            Assert.Contains("NotAJoker", vm.SaveError);
        });
        Assert.Equal(Broken, File.ReadAllText(broken));
        Assert.Equal(Good, File.ReadAllText(good));
    }

    [Fact]
    public void ABrokenFilter_FixedInTheEditor_SavesTheFix()
    {
        var broken = Write("broken.yaml", Broken);
        InDesigner((vm, window) =>
        {
            Open(vm, window, broken);
            Editor(vm).YamlContent = Fixed;
            vm.SelectedTabIndex = Validate;
            vm.SaveCurrentFilterCommand.Execute(null);
            Assert.Null(vm.SaveError);
        });
        var saved = FilterFiles.Load(broken, out var error);
        Assert.Null(error);
        Assert.Equal(("Mended", 3), (saved!.Name, saved.Cutoff));
        Assert.Equal("Brainstorm", Helpers.ClauseExtensions.GetValueName(Assert.Single(saved.Must)));
    }

    [Fact]
    public void CodeThatDoesNotLoad_IsStillThereAfterLookingAtAnotherTab_AndClearingItGoesBackToTheCards()
    {
        var good = Write("good.yaml", Good);
        InDesigner((vm, window) =>
        {
            Open(vm, window, good);
            vm.SelectedTabIndex = Code;
            Editor(vm).YamlContent = Broken;

            vm.SelectedTabIndex = 1;
            vm.SelectedDeckIndex = 3; // regenerates the code from the cards when it may
            vm.SelectedTabIndex = Code;
            Assert.Equal(Broken, Editor(vm).YamlContent);

            Editor(vm).YamlContent = "";
            vm.SelectedTabIndex = 0;
            vm.SelectedTabIndex = Code;
            Assert.Contains("Blueprint", Editor(vm).YamlContent);
        });
    }

    [Fact]
    public void AFilter_OpensOnItsCards_WhateverTabTheLastOneWasLeftOn()
    {
        var good = Write("good.yaml", Good);
        var other = Write("other.yaml", Fixed);
        InDesigner((vm, window) =>
        {
            Open(vm, window, good);
            vm.SelectedTabIndex = Validate;

            Open(vm, window, other);
            Assert.Equal(0, vm.SelectedTabIndex);
            vm.SelectedTabIndex = Validate;
            vm.SaveCurrentFilterCommand.Execute(null);
        });
        Assert.Equal("Mended", FilterFiles.Load(other, out _)!.Name);
        Assert.Equal(Good, File.ReadAllText(good));
    }
}
