using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using BalatroSeedOracle.Components;
using BalatroSeedOracle.Components.FilterTabs;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.ViewModels;
using BalatroSeedOracle.ViewModels.FilterTabs;
using Motely.Filters;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>What a person gets when they click in the whole designer, not in one control alone.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class BuilderClickTests(HeadlessAvaloniaFixture avalonia)
{
    private const string Filter =
        "name: Clicks\ndeck: Red\nstake: White\nmust:\n  - joker: Perkeo\nshould:\n  - or:\n      - joker: Blueprint\n      - joker: Baron\n    score: 5\n";

    private static void Pump(int times)
    {
        for (var i = 0; i < times; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(25);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RightClick_OpensSettingsLargeEnoughToUse(bool group) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var parent = new FiltersModalViewModel();
            var window = new Window { Width = 1280, Height = 800, Content = new Views.Modals.FiltersModal(parent) };
            window.Show();
            try
            {
                Pump(20);
                parent.LoadConfigIntoState(JamlConfig.FromJaml(Filter));
                Pump(20);

                Control target = group
                    ? window.GetVisualDescendants().OfType<FilterOperatorControl>()
                        .Single(c => c.DataContext is FilterOperatorItem { Children.Count: 2 })
                    : window.GetVisualDescendants().OfType<FilterItemCard>()
                        .Single(c => c.DataContext is FilterItem { Name: "Perkeo" } && c.FindAncestorOfType<Border>() is not null
                            && c.GetVisualAncestors().Any(a => a is Control { Name: "MustDropZone" }));
                // The top of a group is its own header; lower down are its cards.
                var spot = target.TranslatePoint(new Point(target.Bounds.Width / 2, group ? 10 : 40), window)!.Value;
                window.MouseDown(spot, MouseButton.Right);
                window.MouseUp(spot, MouseButton.Right);
                Pump(10);

                var panel = window.GetVisualDescendants().OfType<ItemConfigPanel>().Single();
                var tab = window.GetVisualDescendants().OfType<VisualBuilderTab>().Single();
                Assert.True(panel.IsEffectivelyVisible);
                Assert.True(panel.Bounds.Height > tab.Bounds.Height / 2, $"The panel is only {panel.Bounds.Height} high.");
                Assert.Equal(group ? "Blueprint or Baron" : "Perkeo", ((ItemConfigPanelViewModel)panel.DataContext!).ItemName);
            }
            finally
            {
                window.Close();
            }
            return true;
        });

    [Fact]
    public void ASpinner_StopsAtItsLastName() =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var spinner = new Controls.SpinnerControl { Minimum = 0, Maximum = 9, DisplayValues = ["a", "b", "c"], Value = 7 };
            Assert.Equal(2, spinner.Value);
            return true;
        });

    [Fact]
    public void AFailedAutoSave_SaysSo() =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var parent = new FiltersModalViewModel();
            var builder = new VisualBuilderTabViewModel(parent);
            parent.VisualBuilderTab = builder;
            var name = "bso-test-" + Guid.NewGuid().ToString("N");
            parent.FilterName = name;
            var target = parent.AutoSaveTarget(out _)!;
            Directory.CreateDirectory(target); // a folder with the file's name: it can't be written
            try
            {
                builder.TriggerAutoSave();
                for (var i = 0; i < 200 && builder.AutoSaveStatus == ""; i++)
                    Pump(1);
                Assert.StartsWith("Not saved", builder.AutoSaveStatus);
            }
            finally
            {
                Directory.Delete(target, true);
            }
            return true;
        });
}
