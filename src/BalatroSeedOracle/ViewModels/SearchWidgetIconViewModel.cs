using System;
using System.IO;
using BalatroSeedOracle.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BalatroSeedOracle.ViewModels
{
    /// <summary>
    /// Lightweight "desktop icon" for a search that keeps running after its modal is
    /// closed. Lives on the main menu and reopens the search modal when clicked.
    /// </summary>
    public partial class SearchWidgetIconViewModel : ObservableObject
    {
        private readonly Action<SearchWidgetIconViewModel> _openCallback;

        [ObservableProperty]
        private string _filterName = "Search";

        [ObservableProperty]
        private double _progressPercent;

        [ObservableProperty]
        private string _progressText = "resumable";

        [ObservableProperty]
        private string _resultsText = "";

        [ObservableProperty]
        private bool _isRunning;

        public string SearchId { get; }
        public string? ConfigPath { get; }

        public SearchWidgetIconViewModel(
            string searchId,
            string? configPath,
            Action<SearchWidgetIconViewModel> openCallback
        )
        {
            SearchId = searchId;
            ConfigPath = configPath;
            _openCallback = openCallback;

            if (configPath is not null)
                FilterName = Path.GetFileNameWithoutExtension(configPath);
            TakeFilterName();
        }

        /// <summary>Show the filter's name as it is now; one whose file is gone keeps the name it had.</summary>
        public void TakeFilterName()
        {
            if (File.Exists(ConfigPath))
                FilterName = FilterFiles.NameOf(ConfigPath);
        }

        [RelayCommand]
        private void Open()
        {
            _openCallback(this);
        }
    }
}
