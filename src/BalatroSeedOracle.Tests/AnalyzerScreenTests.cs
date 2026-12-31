using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;
using BalatroSeedOracle.Views.Modals;
using BalatroSeedOracle.Windows;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>The analyzer screen and its pop-out window: which seed they show, and what they say when they can't.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class AnalyzerScreenTests(HeadlessAvaloniaFixture avalonia)
{
    private static void Pump(Func<bool> done)
    {
        for (var i = 0; i < 400 && !done(); i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(25);
        }
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    private void InAnalyzer(Action<AnalyzeModalViewModel, Window> check) =>
        Shown(() => new AnalyzeModal(new AnalyzeModalViewModel(SpriteService.Instance, new UserProfileService())), (window) =>
            check((AnalyzeModalViewModel)((Control)window.Content!).DataContext!, window));

    private void Shown(Func<Control> content, Action<Window> check) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var window = new Window { Width = 1200, Height = 800, Content = content() };
            window.Show();
            try
            {
                check(window);
            }
            finally
            {
                window.Close();
            }
            return true;
        });

    private static bool Says(Window window, string text) =>
        window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.Contains(text) == true);

    [Fact]
    public void ASeedTheGameCantHave_IsSaidSo() =>
        InAnalyzer((vm, window) =>
        {
            vm.SetSeedAndAnalyze("AB!");
            Pump(() => vm.CurrentAnalysis is not null);
            Assert.True(Says(window, "'AB!' is not a Balatro seed"));
            Assert.False(vm.HasAnalysisResults);
        });

    [Fact]
    public void ThePopOutWindow_SaysItToo() =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var vm = new AnalyzerViewModel();
            var window = new AnalyzerWindow(vm);
            window.Show();
            try
            {
                Pump(() => true);
                Assert.True(Says(window, "Paste a seed above"));

                vm.SetSeeds(["AB!", "ALEEB"]);
                Pump(() => vm.CurrentAnalysis is not null);
                Assert.True(Says(window, "'AB!' is not a Balatro seed"));
                Assert.False(Says(window, "Paste a seed above"));

                vm.NextResultCommand.Execute(null);
                Pump(() => vm.HasAntes);
                Assert.True(Says(window, "Boss Blind"));
                Assert.False(Says(window, "No analysis available"));
                Assert.False(Says(window, "is not a Balatro seed"));
            }
            finally
            {
                window.Close();
            }
            return true;
        });

    [Fact]
    public void ATypedSeed_IsTheOnePoppedOut_NotTheListsLast() =>
        InAnalyzer((vm, window) =>
        {
            vm.SetSeedsAndAnalyze("ALEEB", ["ALEEB", "PIROCKS"]);
            Pump(() => vm.CurrentAnalysis is not null && !vm.IsAnalyzing);
            Assert.Contains("1 of 2", vm.AnalysisHeader);
            Assert.Equal(["ALEEB", "PIROCKS"], vm.PopOut().SeedList);

            vm.SeedInput = "g00p";
            vm.AnalyzeSeedCommand.Execute(null);
            Pump(() => vm.CurrentAnalysis is not null && !vm.IsAnalyzing);

            Assert.Contains("Seed: GOOP", vm.AnalysisHeader);
            Assert.DoesNotContain("of 2", vm.AnalysisHeader);
            Assert.Equal(["GOOP"], vm.PopOut().SeedList);
        });

    [Fact]
    public void EnterInTheSeedBox_AnalyzesIt() =>
        InAnalyzer((vm, window) =>
        {
            vm.ActiveTab = Models.AnalyzeModalTab.Analyzer;
            Pump(() => true);
            var box = window.GetVisualDescendants().OfType<TextBox>().First(t => t.PlaceholderText == "Enter seed...");
            box.Focus();
            window.KeyTextInput("ALEEB");
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Pump(() => vm.CurrentAnalysis is not null);
            Assert.Equal("ALEEB", vm.CurrentAnalysis?.Seed);
        });

    [Fact]
    public void PastingNoSeeds_IsSaidSo() =>
        InAnalyzer((vm, window) =>
        {
            vm.ActiveTab = Models.AnalyzeModalTab.Analyzer;
            vm.SeedPasteText = "https://example.com/";
            vm.ApplySeedPasteCommand.Execute(null);
            Pump(() => true);
            Assert.True(Says(window, "No seeds in that"));
            vm.SeedPasteText = "ALEEB";
            Pump(() => true);
            Assert.False(Says(window, "No seeds in that"));
        });
}
