using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using BalatroSeedOracle.Controls;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.Views.Modals;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BalatroSeedOracle.ViewModels
{
    /// <summary>
    /// ViewModel for the BalatroMainMenu view
    /// Handles all state management, commands, and business logic
    /// </summary>
    public partial class BalatroMainMenuViewModel : ObservableObject
    {
        private readonly UserProfileService _userProfileService;
        private readonly Func<AnalyzeModalViewModel> _analyzeModalFactory;

        /// <summary>
        /// Active search "desktop icons" — searches that keep running after their
        /// modal was closed. Click one to reconnect without losing your spot.
        /// </summary>
        public System.Collections.ObjectModel.ObservableCollection<SearchWidgetIconViewModel> ActiveSearchWidgets { get; } = new();

        [ObservableProperty]
        private string _mainTitle = "";

        [ObservableProperty]
        private bool _isAnimating = true;

        [ObservableProperty]
        private string _animationIcon = "Pause";

        [ObservableProperty]
        private double _volume = 70;

        [ObservableProperty]
        private string _volumePercentText = "70%";

        [ObservableProperty]
        private string _musicIcon = "VolumeHigh";

        [ObservableProperty]
        private string _muteButtonText = "MUTE";

        [ObservableProperty]
        private string _authorName = "Author";

        [ObservableProperty]
        private bool _authorEditMode = false;

        [ObservableProperty]
        private bool _authorDisplayMode = true;

        [ObservableProperty]
        private bool _isVolumePopupOpen = false;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(SeedSearchCommand))]
        [NotifyCanExecuteChangedFor(nameof(EditorCommand))]
        [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand))]
        [NotifyCanExecuteChangedFor(nameof(ToolCommand))]
        private bool _isModalVisible = false;

        [ObservableProperty]
        private bool _isVibeOutMode = false;

        private double _previousVolume = 70;

        /// <summary>
        /// Singleton SearchModalViewModel - injected, used by ModalHelper to create SearchModal.
        /// </summary>
        public SearchModalViewModel SearchModalViewModel { get; }

        /// <summary>
        /// Singleton FiltersModalViewModel - injected, used by ModalHelper to create FiltersModal.
        /// </summary>
        public FiltersModalViewModel FiltersModalViewModel { get; }

        public BalatroMainMenuViewModel(
            UserProfileService userProfileService,
            SearchModalViewModel searchModalViewModel,
            FiltersModalViewModel filtersModalViewModel,
            Func<AnalyzeModalViewModel> analyzeModalFactory
        )
        {
            _userProfileService = userProfileService;
            _analyzeModalFactory =
                analyzeModalFactory ?? throw new ArgumentNullException(nameof(analyzeModalFactory));
            SearchModalViewModel = searchModalViewModel;
            SearchModalViewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(SearchModalViewModel.IsSearching) or nameof(SearchModalViewModel.FoundCount))
                    UpdateSearchIcons();
            };
            FiltersModalViewModel = filtersModalViewModel;

            LoadSettings();
        }

        /// <summary>The settings of the background and its music effects, for this profile.</summary>
        public AudioVisualizerSettingsModalViewModel CreateVisualizerSettings() => new(_userProfileService);

        /// <summary>Creates an AnalyzeModalViewModel via DI factory (no ServiceHelper). Used by View to show analyze modal.</summary>
        public AnalyzeModalViewModel CreateAnalyzeModalViewModel() => _analyzeModalFactory();

        partial void OnIsAnimatingChanged(bool value)
        {
            AnimationIcon = value ? "Pause" : "Play";
            OnIsAnimatingChangedEvent?.Invoke(this, value);
        }

        private long _volumeChangedAt = Environment.TickCount64;

        partial void OnVolumeChanged(double oldValue, double newValue)
        {
            // A drag is many changes in a row: Unmute goes back to where it started, not to its last step.
            var now = Environment.TickCount64;
            if (!_loadingSettings && oldValue > 0 && now - _volumeChangedAt > 500)
                _previousVolume = oldValue;
            _volumeChangedAt = now;
        }

        partial void OnVolumeChanged(double value)
        {
            VolumePercentText = $"{(int)value}%";
            MusicIcon = value > 0 ? "VolumeHigh" : "VolumeOff";
            MuteButtonText = value > 0 ? "MUTE" : "UNMUTE";

            // Save volume to user profile
            SaveVolumeToProfile();
        }

        partial void OnAuthorNameChanged(string value)
        {
            // Auto-save when changed
            if (!AuthorEditMode && !string.IsNullOrWhiteSpace(value))
            {
                _userProfileService.SetAuthorName(value.Trim());
            }
        }

        partial void OnAuthorEditModeChanged(bool value)
        {
            AuthorDisplayMode = !value;
        }

        #region Events

        /// <summary>
        /// Raised when a modal should be shown
        /// </summary>
        public event EventHandler<ModalRequestedEventArgs>? ModalRequested;

        /// <summary>
        /// Raised when the modal should be hidden
        /// </summary>
        public event EventHandler? HideModalRequested;

        /// <summary>
        /// Raised when animation state changes (for background control)
        /// </summary>
        public event EventHandler<bool>? OnIsAnimatingChangedEvent;

        /// <summary>
        /// Raised when volume popup visibility should change
        /// </summary>

        /// <summary>
        /// Raised when author edit mode is activated (for focus request)
        /// </summary>
        public event EventHandler? OnAuthorEditActivated;

        /// <summary>
        /// Raised when window state should change (for fullscreen vibe mode)
        /// </summary>
        public event EventHandler<bool>? WindowStateChangeRequested;

        #endregion

        #region Command Implementations

        [RelayCommand(CanExecute = nameof(CanOpenModal))]
        private void SeedSearch()
        {
            try
            {
                IsModalVisible = true;
                ModalRequested?.Invoke(this, new ModalRequestedEventArgs(ModalType.Search));
            }
            catch (Exception ex)
            {
                HandleModalOpenError("search", "Search", ex);
            }
        }

        private bool CanOpenModal() => !IsModalVisible;

        [RelayCommand(CanExecute = nameof(CanOpenModal))]
        private void Editor()
        {
            try
            {
                IsModalVisible = true;
                ModalRequested?.Invoke(this, new ModalRequestedEventArgs(ModalType.Filters));
            }
            catch (Exception ex)
            {
                HandleModalOpenError("filters", "Designer", ex);
            }
        }

        [RelayCommand(CanExecute = nameof(CanOpenModal))]
        private void Analyze()
        {
            try
            {
                IsModalVisible = true;
                ModalRequested?.Invoke(this, new ModalRequestedEventArgs(ModalType.Analyze));
            }
            catch (Exception ex)
            {
                HandleModalOpenError("analyze", "Analyzer", ex);
            }
        }

        [RelayCommand(CanExecute = nameof(CanOpenModal))]
        private void Tool()
        {
            try
            {
                IsModalVisible = true;
                ModalRequested?.Invoke(this, new ModalRequestedEventArgs(ModalType.Settings));
            }
            catch (Exception ex)
            {
                HandleModalOpenError("settings", "Settings", ex);
            }
        }

        [RelayCommand]
        private void AnimationToggle()
        {
            IsAnimating = !IsAnimating;
        }

        [RelayCommand]
        private void MusicToggle()
        {
            IsVolumePopupOpen = !IsVolumePopupOpen;
        }

        [RelayCommand]
        private void Mute()
        {
            if (Volume > 0)
            {
                _previousVolume = Volume;
                Volume = 0;
            }
            else
            {
                Volume = _previousVolume > 0 ? _previousVolume : 70;
            }
        }

        [RelayCommand]
        private void ToggleVibeOutMode()
        {
            IsVibeOutMode = !IsVibeOutMode;

            DebugLogger.Log(
                "BalatroMainMenu",
                $"Vibe Out Mode: {(IsVibeOutMode ? "ON" : "OFF")}"
            );

            // Request window state change (true = fullscreen, false = normal)
            WindowStateChangeRequested?.Invoke(this, IsVibeOutMode);
        }

        [RelayCommand]
        private void AuthorClick()
        {
            AuthorEditMode = true;
            OnAuthorEditActivated?.Invoke(this, EventArgs.Empty);
        }

        [RelayCommand]
        private void SaveAuthor()
        {
            var newName = AuthorName?.Trim();
            if (!string.IsNullOrEmpty(newName))
            {
                _userProfileService.SetAuthorName(newName);
                AuthorName = newName;
                DebugLogger.Log("BalatroMainMenuViewModel", $"Author name updated to: {newName}");
            }
            else
            {
                AuthorName = _userProfileService.GetAuthorName();
            }
            AuthorEditMode = false;
        }

        [RelayCommand]
        private void CancelAuthorEdit()
        {
            // Restore original value
            AuthorName = _userProfileService.GetAuthorName();
            AuthorEditMode = false;
        }

        #endregion

        #region Modal Management

        /// <summary>
        /// Shows a modal with the specified title
        /// </summary>
        public void ShowModal(string title, UserControl content)
        {
            MainTitle = title;
            IsModalVisible = true;
            ModalRequested?.Invoke(this, new ModalRequestedEventArgs(content, title));
        }

        /// <summary>
        /// Hides the current modal
        /// </summary>
        public void HideModal()
        {
            MainTitle = "";
            IsModalVisible = false;
            HideModalRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Shows an error modal
        /// </summary>
        private void ShowErrorModal(string errorMessage)
        {
            var errorModal = new StandardModal("ERROR");
            var errorText = new TextBlock
            {
                Text = errorMessage,
                Margin = new Avalonia.Thickness(20),
                TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            };
            errorModal.SetContent(errorText);
            errorModal.BackClicked += (s, ev) => HideModal();
            ShowModal("ERROR", errorModal);
        }

        // Common error path for the modal-launching commands. logName is the
        // lowercase name used in DebugLogger; displayName is the user-facing
        // name shown in the error modal title text.
        private void HandleModalOpenError(string logName, string displayName, Exception ex)
        {
            IsModalVisible = false;
            DebugLogger.LogError("BalatroMainMenuViewModel", $"Failed to open {logName} modal: {ex}");
            ShowErrorModal(
                $"Failed to open {displayName} Modal:\n\n{ex.Message}\n\nPlease check the logs for details."
            );
        }

        #endregion

        #region Settings Management

        /// <summary>
        /// Loads settings from user profile
        /// </summary>
        private void LoadSettings()
        {
            try
            {
                // Load author name
                AuthorName = _userProfileService.GetAuthorName();

                // Load visualizer settings
                var profile = _userProfileService.GetProfile();

                // Load volume and mute state. Read both before assigning Volume: the
                // assignments must not save (and overwrite IsMusicMuted) half-way through.
                var (volume, previous) = VolumeFromProfile(profile);
                _loadingSettings = true;
                try
                {
                    _previousVolume = previous;
                    Volume = volume;
                }
                finally
                {
                    _loadingSettings = false;
                }

                DebugLogger.Log(
                    "BalatroMainMenuViewModel",
                    $"Settings loaded: Volume={profile.MusicVolume}, Muted={profile.IsMusicMuted}"
                );
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "BalatroMainMenuViewModel",
                    $"Error loading settings: {ex.Message}"
                );
            }
        }

        private bool _loadingSettings;

        /// <summary>
        /// Slider value (0-100, 0 = muted) and the value Unmute restores, from the stored
        /// profile (MusicVolume 0-1 is kept while muted).
        /// </summary>
        public static (double Volume, double Previous) VolumeFromProfile(UserProfile profile)
        {
            var stored = Math.Clamp(profile.MusicVolume * 100.0, 0, 100); // Convert 0-1 to 0-100
            var restore = stored > 0 ? stored : 70;
            return profile.IsMusicMuted ? (0, restore) : (stored, restore);
        }

        /// <summary>
        /// Write the slider state to the profile: 0 means muted, and muting keeps the volume to
        /// come back to so a restart can unmute to it.
        /// </summary>
        public static void StoreVolume(UserProfile profile, double volume, double previousVolume)
        {
            profile.IsMusicMuted = volume <= 0;
            var level = profile.IsMusicMuted ? previousVolume : volume;
            profile.MusicVolume = (float)(Math.Clamp(level, 0, 100) / 100.0); // Convert 0-100 to 0-1
        }

        private void SaveVolumeToProfile()
        {
            if (_loadingSettings)
                return;
            try
            {
                var profile = _userProfileService.GetProfile();
                StoreVolume(profile, Volume, _previousVolume);
                _userProfileService.SaveProfile();
                DebugLogger.Log(
                    "BalatroMainMenuViewModel",
                    $"Volume saved: {profile.MusicVolume}, Muted: {profile.IsMusicMuted}"
                );
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "BalatroMainMenuViewModel",
                    $"Error saving volume: {ex.Message}"
                );
            }
        }

        /// <summary>The background as this profile's settings have it.</summary>
        public ShaderParameters CreateBackground()
        {
            var settings = _userProfileService.GetProfile().VisualizerSettings ?? new VisualizerSettings();
            var speed = Math.Clamp(settings.TimeSpeed, 0f, 3f);
            return ShaderPresetHelper.Load("normal", new ShaderParameters()) with
            {
                MainColor = VisualizerColors.FromIndex(settings.MainColor),
                AccentColor = VisualizerColors.FromIndex(settings.AccentColor),
                TimeSpeed = speed,
                SpinTimeSpeed = speed * ShaderParameters.SpinPerTime,
            };
        }

        /// <summary>
        /// Checks for resumable search and restores if needed
        /// </summary>
        public void CheckAndRestoreSearchIcon(Action<string, string?> showIconCallback)
        {
            try
            {
                // The search stopped last is seen to below; these are the other filters', a few.
                var latest = _userProfileService.GetSearchState()?.ConfigPath;
                var others = _userProfileService.GetStoppedSearches()
                    .Where(s => s.ConfigPath != latest && File.Exists(s.ConfigPath))
                    .Take(4);
                foreach (var other in others)
                    showIconCallback(Guid.NewGuid().ToString(), other.ConfigPath);

                if (_userProfileService.GetSearchState() is { } resumeState)
                {
                    // User will close searches they don't want - no need for auto-cleanup!
                    var timeSinceSearch = DateTime.UtcNow - resumeState.LastActiveTime;
                    DebugLogger.Log(
                        "BalatroMainMenuViewModel",
                        $"Found resumable search state from {timeSinceSearch.TotalMinutes:F0} minutes ago"
                    );

                    if (
                        !string.IsNullOrEmpty(resumeState.ConfigPath)
                        && File.Exists(resumeState.ConfigPath)
                    )
                    {
                        var placeholderSearchId = Guid.NewGuid().ToString();
                        showIconCallback?.Invoke(placeholderSearchId, resumeState.ConfigPath);

                        DebugLogger.Log(
                            "BalatroMainMenuViewModel",
                            $"Restored desktop icon for search (not started yet): {resumeState.ConfigPath}"
                        );
                    }
                    else
                    {
                        DebugLogger.Log(
                            "BalatroMainMenuViewModel",
                            $"Skipping desktop icon for resumable search - invalid config path: {resumeState.ConfigPath}"
                        );
                        _userProfileService.ClearSearchState();
                    }
                }
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "BalatroMainMenuViewModel",
                    $"Error checking for resumable search: {ex.Message}"
                );
            }
        }

        #endregion

        #region Desktop Icon Management

        /// <summary>
        /// Adds a search "desktop icon" to the main menu for a search that keeps
        /// running after its modal was closed. Clicking it reconnects to the
        /// running instance (or reopens the filter if the search isn't started yet)
        /// so the user never loses their spot.
        /// </summary>
        public void ShowSearchDesktopIcon(string searchId, string? configPath = null)
        {
            try
            {
                // One icon per filter: an icon restored at start has another id than the search.
                foreach (var existing in ActiveSearchWidgets)
                {
                    if (configPath is null || existing.ConfigPath is null ? existing.SearchId == searchId : IsFor(existing, configPath))
                        return;
                }

                var icon = new SearchWidgetIconViewModel(
                    searchId,
                    configPath,
                    OnSearchWidgetIconClicked
                );
                // Its file is gone: only the search still knows the name.
                if (
                    configPath is not null
                    && SearchModalViewModel.IsWhatIsLeftOf(configPath)
                    && SearchModalViewModel.LoadedConfig?.Name is { Length: > 0 } name
                )
                    icon.FilterName = name;
                if (
                    configPath is not null
                    && _userProfileService.GetSearchStates(configPath).FirstOrDefault() is { TotalBatches: > 0 } state
                )
                    icon.ProgressPercent = 100.0 * state.LastCompletedBatch / state.TotalBatches;
                ActiveSearchWidgets.Add(icon);
                UpdateSearchIcons();

                DebugLogger.Log(
                    "BalatroMainMenuViewModel",
                    $"Search desktop icon created for searchId: {searchId}"
                );
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "BalatroMainMenuViewModel",
                    $"Failed to create search desktop icon: {ex.Message}"
                );
            }
        }

        private static bool IsFor(SearchWidgetIconViewModel icon, string? configPath) =>
            icon.ConfigPath is not null
            && string.Equals(icon.ConfigPath, configPath, StringComparison.OrdinalIgnoreCase);

        /// <summary>Show how the search is getting on, on the icon it was closed to.</summary>
        private void UpdateSearchIcons()
        {
            var search = SearchModalViewModel;
            foreach (var icon in ActiveSearchWidgets)
            {
                if (search.IsSearching && IsFor(icon, search.CurrentFilterPath))
                {
                    icon.IsRunning = true;
                    icon.ProgressPercent = search.SearchProgress;
                    icon.ProgressText = search.SearchProgress >= 0.01 ? $"{search.SearchProgress:0.##}%" : "searching";
                    icon.ResultsText = $"{search.FoundCount:N0} found";
                }
                else if (icon.IsRunning)
                {
                    icon.IsRunning = false;
                    icon.ProgressText = search.WasStopped ? "stopped" : "finished";
                    if (!search.WasStopped)
                        icon.ProgressPercent = 100;
                }
            }
        }

        /// <summary>
        /// A deleted filter's icon goes too, except while its search runs: it is the way back to it.
        /// </summary>
        public void OnFilterDeleted(string configPath)
        {
            if (!SearchModalViewModel.IsSearchingWith(configPath))
                RemoveSearchDesktopIconsFor(configPath);
        }

        /// <summary>Filters are renamed in the picker and the designer: called when one closes.</summary>
        public void TakeFilterNames()
        {
            foreach (var icon in ActiveSearchWidgets)
                icon.TakeFilterName();
        }

        public void RemoveSearchDesktopIconsFor(string configPath)
        {
            foreach (var icon in ActiveSearchWidgets.Where(icon => IsFor(icon, configPath)).ToList())
                ActiveSearchWidgets.Remove(icon);
        }

        /// <summary>
        /// Removes a search desktop icon by search ID
        /// </summary>
        public void RemoveSearchDesktopIcon(string searchId)
        {
            try
            {
                for (int i = ActiveSearchWidgets.Count - 1; i >= 0; i--)
                {
                    if (ActiveSearchWidgets[i].SearchId == searchId)
                    {
                        ActiveSearchWidgets.RemoveAt(i);
                        DebugLogger.Log(
                            "BalatroMainMenuViewModel",
                            $"Search desktop icon removed for searchId: {searchId}"
                        );
                    }
                }
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "BalatroMainMenuViewModel",
                    $"Failed to remove search desktop icon: {ex.Message}"
                );
            }
        }

        /// <summary>
        /// Handles search widget icon click - removes icon and shows appropriate modal
        /// </summary>
        private async void OnSearchWidgetIconClicked(SearchWidgetIconViewModel icon)
        {
            try
            {
                // It goes once its search is open: that can be refused, and then it is still wanted.
                if (
                    string.IsNullOrEmpty(icon.ConfigPath)
                    || !File.Exists(icon.ConfigPath) && !SearchModalViewModel.IsWhatIsLeftOf(icon.ConfigPath)
                )
                    RemoveSearchDesktopIcon(icon.SearchId);

                if (App.GetService<Views.BalatroMainMenu>() is { } mainMenu)
                {
                    if (!string.IsNullOrEmpty(icon.ConfigPath))
                    {
                        // Reopen search modal with filter loaded
                        await mainMenu.ShowSearchModalWithFilterAsync(icon.ConfigPath);
                    }
                    else
                    {
                        mainMenu.ShowSearchModal();
                    }
                }
                else
                {
                    DebugLogger.LogError(
                        "BalatroMainMenuViewModel",
                        "BalatroMainMenu not available - cannot show search modal for desktop icon"
                    );
                }
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "BalatroMainMenuViewModel",
                    $"Failed to handle search widget icon click: {ex.Message}"
                );
            }
        }

        #endregion
    }

    #region Event Args

    /// <summary>
    /// Event args for modal requests
    /// </summary>
    public class ModalRequestedEventArgs : EventArgs
    {
        public ModalType ModalType { get; }
        public UserControl? CustomContent { get; }
        public string? CustomTitle { get; }

        public ModalRequestedEventArgs(ModalType modalType)
        {
            ModalType = modalType;
        }

        public ModalRequestedEventArgs(UserControl customContent, string customTitle)
        {
            ModalType = ModalType.Custom;
            CustomContent = customContent;
            CustomTitle = customTitle;
        }
    }

    /// <summary>
    /// Types of modals
    /// </summary>
    public enum ModalType
    {
        Search,
        Filters,
        Analyze,
        Tools,
        Settings,
        Custom,
    }

    #endregion
}
