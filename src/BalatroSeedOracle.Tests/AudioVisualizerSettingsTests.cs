using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BalatroSeedOracle.Extensions;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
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
            Assert.Equal([2, 5, 2, 4, 4], combos.Where(c => c.Name != "PresetPicker").Select(c => c.SelectedIndex));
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

    [Fact]
    public void A_preset_brings_back_everything_the_screen_shows()
    {
        var dir = Directory.CreateTempSubdirectory("bso-viz").FullName;
        var before = PresetHelper.PresetDir;
        PresetHelper.PresetDir = Path.Combine(dir, "presets");
        try
        {
            var service = new UserProfileService(Path.Combine(dir, "userprofile.json"));
            var vm = new AudioVisualizerSettingsModalViewModel(service);
            Assert.False(vm.SavePresetCommand.CanExecute(null));
            (vm.MainColor, vm.AccentColor, vm.TimeSpeed, vm.AudioIntensity) = (1, 5, 2f, 1.5f);
            (vm.SpinSource, vm.ZoomThumpSource, vm.ColorSaturationSource) = (4, 3, 2);
            (vm.SpinIntensity, vm.ZoomThumpIntensity, vm.ColorSaturationIntensity) = (10f, 20f, 30f);
            vm.PresetName = "Goop";
            vm.SavePresetCommand.Execute(null);
            Assert.Equal("", vm.ErrorMessage);

            vm.PresetName = "goop";
            vm.SavePresetCommand.Execute(null);
            Assert.NotEqual("", vm.ErrorMessage);

            (vm.MainColor, vm.AccentColor, vm.TimeSpeed, vm.AudioIntensity) = (0, 0, 0f, 0f);
            (vm.SpinSource, vm.ZoomThumpSource, vm.ColorSaturationSource) = (0, 0, 0);
            (vm.SpinIntensity, vm.ZoomThumpIntensity, vm.ColorSaturationIntensity) = (0f, 0f, 0f);

            // A fresh screen reads the preset back from disk.
            vm = new AudioVisualizerSettingsModalViewModel(service);
            vm.SelectedPreset = Assert.Single(vm.Presets);
            vm.LoadPresetCommand.Execute(null);
            Assert.Equal((1, 5, 2f, 1.5f), (vm.MainColor, vm.AccentColor, vm.TimeSpeed, vm.AudioIntensity));
            Assert.Equal((4, 3, 2), (vm.SpinSource, vm.ZoomThumpSource, vm.ColorSaturationSource));
            Assert.Equal((10f, 20f, 30f), (vm.SpinIntensity, vm.ZoomThumpIntensity, vm.ColorSaturationIntensity));

            vm.DeletePresetCommand.Execute(null);
            Assert.Empty(PresetHelper.LoadAllPresets());
        }
        finally
        {
            PresetHelper.PresetDir = before;
        }
    }

    [Fact]
    public void A_preset_uses_the_colors_the_screen_names()
    {
        var parameters = new VisualizerPreset { MainColor = 1, AccentColor = VisualizerColors.None }.ToShaderParameters();

        Assert.Equal(new SkiaSharp.SKColor(255, 165, 0), parameters.MainColor); // Orange
        Assert.Equal(new SkiaSharp.SKColor(30, 43, 45), parameters.AccentColor); // dark background
    }

    [Fact]
    public void PresetsWithNearlyTheSameName_EachKeepTheirOwnFile()
    {
        var before = PresetHelper.PresetDir;
        PresetHelper.PresetDir = Path.Combine(TestDataRoot.NewDir(), "presets");
        static string[] Names() => [.. PresetHelper.LoadAllPresets().Select(p => p.Name).Order(StringComparer.Ordinal)];
        try
        {
            foreach (var name in new[] { "AB", "A/B", "A:B" })
                Assert.True(PresetHelper.SavePreset(new VisualizerPreset { Name = name }));
            Assert.Equal(["A/B", "A:B", "AB"], Names());

            Assert.True(PresetHelper.DeletePreset(PresetHelper.LoadAllPresets().Single(p => p.Name == "A/B")));
            Assert.Equal(["A:B", "AB"], Names());

            // Someone else's preset, under a file name of their own.
            File.Move(Directory.GetFiles(PresetHelper.PresetDir, "AB.json").Single(), Path.Combine(PresetHelper.PresetDir, "shared.json"));
            Assert.True(PresetHelper.DeletePreset(PresetHelper.LoadAllPresets().Single(p => p.Name == "AB")));
            Assert.Equal(["A:B"], Names());

            // One just saved can be deleted without reading it back.
            var fresh = new VisualizerPreset { Name = "AB" };
            Assert.True(PresetHelper.SavePreset(fresh));
            Assert.True(PresetHelper.DeletePreset(fresh));
            Assert.Equal(["A:B"], Names());
            Assert.DoesNotContain("FilePath", File.ReadAllText(Directory.GetFiles(PresetHelper.PresetDir).Single()), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            PresetHelper.PresetDir = before;
        }
    }
}
