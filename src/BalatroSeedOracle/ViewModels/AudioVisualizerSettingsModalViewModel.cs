using System;
using System.Collections.ObjectModel;
using System.Linq;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BalatroSeedOracle.ViewModels
{
    /// <summary>
    /// The audio visualizer screen: background colors and speed, what each effect follows in the
    /// music, and named presets of all of it. Every change is stored in the profile at once.
    /// </summary>
    public partial class AudioVisualizerSettingsModalViewModel : ObservableObject
    {
        private readonly UserProfileService _userProfileService;
        private bool _loadingSettings;

        [ObservableProperty]
        private int _mainColor;

        [ObservableProperty]
        private int _accentColor;

        [ObservableProperty]
        private float _audioIntensity;

        [ObservableProperty]
        private float _timeSpeed;

        // What each effect follows: 0=None, 1=Drums, 2=Bass, 3=Chords, 4=Melody
        [ObservableProperty]
        private int _spinSource;

        [ObservableProperty]
        private int _zoomThumpSource;

        [ObservableProperty]
        private int _colorSaturationSource;

        // Effect strengths, 0-100%
        [ObservableProperty]
        private float _spinIntensity;

        [ObservableProperty]
        private float _zoomThumpIntensity;

        [ObservableProperty]
        private float _colorSaturationIntensity;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(LoadPresetCommand), nameof(DeletePresetCommand))]
        private VisualizerPreset? _selectedPreset;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(SavePresetCommand))]
        private string _presetName = string.Empty;

        [ObservableProperty]
        private string _errorMessage = string.Empty;

        public ObservableCollection<VisualizerPreset> Presets { get; } = [];

        public string AudioIntensityNumeric => $"{AudioIntensity:F2}x";
        public string TimeSpeedNumeric => $"{TimeSpeed:F2}x";

        public event EventHandler<int>? MainColorChangedEvent;
        public event EventHandler<int>? AccentColorChangedEvent;
        public event EventHandler<float>? TimeSpeedChangedEvent;

        public AudioVisualizerSettingsModalViewModel(UserProfileService userProfileService)
        {
            _userProfileService = userProfileService
                ?? throw new ArgumentNullException(nameof(userProfileService));

            // Assigning a property saves every property, so saving stays off until all are
            // loaded; otherwise opening the screen resets the profile.
            _loadingSettings = true;
            try
            {
                LoadSettings();
            }
            finally
            {
                _loadingSettings = false;
            }

            foreach (var preset in PresetHelper.LoadAllPresets().OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
                Presets.Add(preset);
        }

        partial void OnMainColorChanged(int value)
        {
            SaveSettings();
            MainColorChangedEvent?.Invoke(this, value);
        }

        partial void OnAccentColorChanged(int value)
        {
            SaveSettings();
            AccentColorChangedEvent?.Invoke(this, value);
        }

        partial void OnTimeSpeedChanged(float value)
        {
            SaveSettings();
            OnPropertyChanged(nameof(TimeSpeedNumeric));
            TimeSpeedChangedEvent?.Invoke(this, value);
        }

        partial void OnAudioIntensityChanged(float value)
        {
            SaveSettings();
            OnPropertyChanged(nameof(AudioIntensityNumeric));
        }

        partial void OnSpinSourceChanged(int value) => SaveSettings();

        partial void OnZoomThumpSourceChanged(int value) => SaveSettings();

        partial void OnColorSaturationSourceChanged(int value) => SaveSettings();

        partial void OnSpinIntensityChanged(float value) => SaveSettings();

        partial void OnZoomThumpIntensityChanged(float value) => SaveSettings();

        partial void OnColorSaturationIntensityChanged(float value) => SaveSettings();

        private void LoadSettings()
        {
            var settings = _userProfileService.GetProfile().VisualizerSettings;
            MainColor = settings.MainColor;
            AccentColor = settings.AccentColor;
            AudioIntensity = settings.AudioIntensity;
            TimeSpeed = settings.TimeSpeed;
            SpinSource = settings.SpinSource;
            ZoomThumpSource = settings.ZoomThumpSource;
            ColorSaturationSource = settings.ColorSaturationSource;
            SpinIntensity = settings.SpinIntensity;
            ZoomThumpIntensity = settings.ZoomThumpIntensity;
            ColorSaturationIntensity = settings.ColorSaturationIntensity;
        }

        /// <summary>Stores what the screen shows; settings it doesn't show are left alone.</summary>
        private void SaveSettings()
        {
            if (_loadingSettings)
                return;

            var settings = _userProfileService.GetProfile().VisualizerSettings;
            settings.MainColor = MainColor;
            settings.AccentColor = AccentColor;
            settings.AudioIntensity = AudioIntensity;
            settings.TimeSpeed = TimeSpeed;
            settings.SpinSource = SpinSource;
            settings.ZoomThumpSource = ZoomThumpSource;
            settings.ColorSaturationSource = ColorSaturationSource;
            settings.SpinIntensity = SpinIntensity;
            settings.ZoomThumpIntensity = ZoomThumpIntensity;
            settings.ColorSaturationIntensity = ColorSaturationIntensity;
            _userProfileService.SaveProfile(); // debounced by the service
        }

        private bool CanSavePreset => !string.IsNullOrWhiteSpace(PresetName);
        private bool HasSelectedPreset => SelectedPreset is not null;

        /// <summary>Saves what the screen shows under <see cref="PresetName"/>.</summary>
        [RelayCommand(CanExecute = nameof(CanSavePreset))]
        private void SavePreset()
        {
            var name = PresetName.Trim();
            if (PresetHelper.PresetNameExists(name))
            {
                ErrorMessage = $"\"{name}\" already exists. Pick another name, or delete it first.";
                return;
            }

            var preset = new VisualizerPreset
            {
                Name = name,
                MainColor = MainColor,
                AccentColor = AccentColor,
                AudioIntensity = AudioIntensity,
                TimeSpeed = TimeSpeed,
                SpinSource = SpinSource,
                ZoomThumpSource = ZoomThumpSource,
                ColorSaturationSource = ColorSaturationSource,
                SpinIntensity = SpinIntensity,
                ZoomThumpIntensity = ZoomThumpIntensity,
                ColorSaturationIntensity = ColorSaturationIntensity,
            };
            if (!PresetHelper.SavePreset(preset))
            {
                ErrorMessage = $"Could not save \"{name}\".";
                return;
            }

            Presets.Add(preset);
            SelectedPreset = preset;
            PresetName = string.Empty;
            ErrorMessage = string.Empty;
        }

        /// <summary>Applies the selected preset. Files from before the effect settings were saved
        /// in presets leave those as they are.</summary>
        [RelayCommand(CanExecute = nameof(HasSelectedPreset))]
        private void LoadPreset()
        {
            if (SelectedPreset is not { } preset)
                return;

            MainColor = preset.MainColor ?? VisualizerColors.None;
            AccentColor = preset.AccentColor ?? VisualizerColors.None;
            AudioIntensity = preset.AudioIntensity;
            TimeSpeed = preset.TimeSpeed;
            SpinSource = preset.SpinSource ?? SpinSource;
            ZoomThumpSource = preset.ZoomThumpSource ?? ZoomThumpSource;
            ColorSaturationSource = preset.ColorSaturationSource ?? ColorSaturationSource;
            SpinIntensity = preset.SpinIntensity ?? SpinIntensity;
            ZoomThumpIntensity = preset.ZoomThumpIntensity ?? ZoomThumpIntensity;
            ColorSaturationIntensity = preset.ColorSaturationIntensity ?? ColorSaturationIntensity;
            ErrorMessage = string.Empty;
        }

        [RelayCommand(CanExecute = nameof(HasSelectedPreset))]
        private void DeletePreset()
        {
            if (SelectedPreset is not { } preset)
                return;

            if (!PresetHelper.DeletePreset(preset))
            {
                ErrorMessage = $"Could not delete \"{preset.Name}\".";
                return;
            }

            Presets.Remove(preset);
            SelectedPreset = null;
            ErrorMessage = string.Empty;
        }
    }
}
