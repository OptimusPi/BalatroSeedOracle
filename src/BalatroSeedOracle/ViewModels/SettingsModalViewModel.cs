using System;
using System.Diagnostics;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BalatroSeedOracle.ViewModels
{
    /// <summary>
    /// ViewModel for the simplified dock settings modal (word lists, folders and credits)
    /// </summary>
    public partial class SettingsModalViewModel : ObservableObject
    {
        #region Events

        public event EventHandler? CloseRequested;

        #endregion

        #region Private Methods

        [RelayCommand]
        private void Close()
        {
            DebugLogger.Log("SettingsModalViewModel", "Close requested");
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }

        [RelayCommand]
        private void OpenWordLists()
        {
            App.GetService<Views.BalatroMainMenu>()?.ShowWordListsModalFromSettings();
        }

        [RelayCommand]
        private void OpenVisualizer()
        {
            App.GetService<Views.BalatroMainMenu>()?.ShowAudioVisualizerSettingsModal();
        }

        [RelayCommand]
        private void OpenCredits()
        {
            App.GetService<Views.BalatroMainMenu>()?.ShowCreditsModal();
        }

        [RelayCommand]
        private void OpenFiltersDirectory()
        {
            OpenInFileManager(FilterFiles.Dir);
        }

        [RelayCommand]
        private void OpenAppDirectory()
        {
            OpenInFileManager(".");
        }

        private static void OpenInFileManager(string dir)
        {
            Process.Start(new ProcessStartInfo(System.IO.Path.GetFullPath(dir)) { UseShellExecute = true });
        }

        #endregion
    }
}
