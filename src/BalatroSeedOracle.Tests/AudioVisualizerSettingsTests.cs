using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BalatroSeedOracle.Views.Modals;
using Xunit;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;

namespace BalatroSeedOracle.Tests;

[Collection(HeadlessAvaloniaCollection.Name)]
public class AudioVisualizerSettingsTests(HeadlessAvaloniaFixture avalonia)
{
    [Fact]
    public void Opening_the_screen_keeps_saved_settings_and_edits_are_stored()
    {
        var dir = Directory.CreateTempSubdirectory("bso-viz").FullName;
        var service = new UserProfileService(Path.Combine(dir, "userprofile.json"));
        var settings = service.GetProfile().VisualizerSettings;
        settings.ThemeIndex = 3;
        settings.MainColor = 2;
        settings.AccentColor = 5;
        settings.AudioIntensity = 1.7f;
        settings.TimeSpeed = 2.2f;
        settings.SpinSource = 4;
        settings.ColorSaturationIntensity = 80f;

        var vm = new AudioVisualizerSettingsModalViewModel(service);

        Assert.Equal(2, settings.MainColor);
        Assert.Equal(5, settings.AccentColor);
        Assert.Equal(1.7f, settings.AudioIntensity);
        Assert.Equal(2.2f, settings.TimeSpeed);
        Assert.Equal(4, settings.SpinSource);
        Assert.Equal(80f, settings.ColorSaturationIntensity);
        Assert.Equal(5, vm.AccentColor);

        vm.SpinSource = 1;
        Assert.Equal(1, settings.SpinSource);
        Assert.Equal(5, settings.AccentColor);
    }

    [Fact]
    public void The_screen_shows_the_saved_settings_and_its_controls_change_them()
    {
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var dir = Directory.CreateTempSubdirectory("bso-viz").FullName;
            var service = new UserProfileService(Path.Combine(dir, "userprofile.json"));
            var settings = service.GetProfile().VisualizerSettings;
            settings.MainColor = 2;
            settings.AccentColor = 5;
            settings.TimeSpeed = 2.2f;

            var view = new AudioVisualizerSettingsModal { DataContext = new AudioVisualizerSettingsModalViewModel(service) };
            var window = new Window { Width = 700, Height = 1100, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var combos = view.GetVisualDescendants().OfType<ComboBox>().ToList();
            var sliders = view.GetVisualDescendants().OfType<Slider>().ToList();
            Assert.Equal([2, 5, 2, 4, 4], combos.Select(c => c.SelectedIndex));
            Assert.Equal(5, sliders.Count);
            Assert.Equal(2.2, sliders[0].Value, 3);
            Assert.Equal(2, settings.MainColor);
            Assert.Equal(5, settings.AccentColor);

            combos[1].SelectedIndex = 7;
            sliders[2].Value = 90;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(7, settings.AccentColor);
            Assert.Equal(90f, settings.SpinIntensity);
            window.Close();
            return 0;
        });
    }
}
