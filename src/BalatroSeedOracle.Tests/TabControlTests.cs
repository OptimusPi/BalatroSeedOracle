using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BalatroSeedOracle.Controls;
using Xunit;

namespace BalatroSeedOracle.Tests;

[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class TabControlTests(HeadlessAvaloniaFixture avalonia)
{
    [Fact]
    public void OpensOnTheChosenTab_AndItsTriangleStillFollowsAfterBeingShownAgain() =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var tabs = new BalatroTabControl { SelectedIndex = 2 };
            foreach (var header in new[] { "One", "Two", "Three" })
                tabs.Items.Add(new TabItem { Header = header });
            var window = new Window { Width = 600, Height = 300, Content = tabs };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var inner = tabs.GetVisualDescendants().OfType<TabControl>().Single();
            Assert.Equal((2, 2), (tabs.SelectedIndex, inner.SelectedIndex));

            window.Content = null;
            window.Content = tabs;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, tabs.SelectedIndex);
            inner = tabs.GetVisualDescendants().OfType<TabControl>().Single();
            var triangle = tabs.GetVisualDescendants().OfType<Polygon>().First(p => p.Name == "PART_TriangleIndicator");
            var before = Canvas.GetLeft(triangle);

            inner.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, tabs.SelectedIndex);
            Assert.True(Canvas.GetLeft(triangle) < before);

            tabs.SelectedIndex = 1;
            Assert.Equal(1, inner.SelectedIndex);
            window.Close();
            return 0;
        });
}
