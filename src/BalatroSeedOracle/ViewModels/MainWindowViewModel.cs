using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BalatroSeedOracle.ViewModels
{
    public partial class MainWindowViewModel : ObservableObject
    {
        private readonly UserProfileService _userProfileService;

        [ObservableProperty]
        private bool _isVibeOutMode = false;

        public MainWindowViewModel(UserProfileService userProfileService)
        {
            _userProfileService = userProfileService;

            _ = InitializeWindowAsync();
        }

        #region Helper Methods

        private async Task InitializeWindowAsync()
        {
            try
            {
                await LoadUserProfileAsync();
                DebugLogger.Log("MainWindowViewModel", "MainWindow initialized");
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "MainWindowViewModel",
                    $"Error initializing MainWindow: {ex.Message}"
                );
                throw;
            }
        }

        private async Task LoadUserProfileAsync()
        {
            try
            {
                await _userProfileService.LoadUserProfileAsync();
                DebugLogger.Log("MainWindowViewModel", "User profile loaded");
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "MainWindowViewModel",
                    $"Error loading user profile: {ex.Message}"
                );
            }
        }

        #endregion
    }
}
