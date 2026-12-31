using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;

namespace BalatroSeedOracle.Views.Modals
{
    public partial class SearchModal : UserControl
    {
        private static SearchModal? _activeInstance;
        private ContentControl? _tabContentHost;

        public SearchModalViewModel ViewModel { get; }

        public event EventHandler? CloseRequested;

        /// <summary>
        /// Parameterless constructor for Avalonia XAML compiler only. Throws at runtime.
        /// Use <see cref="SearchModal(SearchModalViewModel)"/> - creator passes injected ViewModel.
        /// </summary>
        public SearchModal()
            : this(throwForDesignTimeOnly: true) { }

        private SearchModal(bool throwForDesignTimeOnly)
        {
            if (throwForDesignTimeOnly)
                throw new InvalidOperationException(
                    "Do not use SearchModal(). Creator must pass ViewModel: new SearchModal(viewModel)."
                );
            ViewModel = null!;
            DataContext = null;
            InitializeComponent();
            _tabContentHost = this.FindControl<ContentControl>("TabContentHost");
            WireUpComponentEvents();
        }

        public SearchModal(SearchModalViewModel viewModel)
        {
            ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            if (_activeInstance != null && _activeInstance != this)
            {
                _activeInstance.DetachFromViewModel();
            }

            DataContext = null;
            InitializeComponent();
            _tabContentHost = this.FindControl<ContentControl>("TabContentHost");
            AttachToViewModel();
            WireUpComponentEvents();
        }

        private void AttachToViewModel()
        {
            if (ViewModel == null)
                return;

            if (_activeInstance != null && _activeInstance != this)
            {
                _activeInstance.DetachFromViewModel();
            }

            _activeInstance = this;
            ViewModel.RefreshCurrentTabContent();
            DataContext = ViewModel;
            SubscribeViewModelEvents();
        }

        private void DetachFromViewModel()
        {
            UnsubscribeViewModelEvents();
            if (_tabContentHost != null)
            {
                _tabContentHost.Content = null;
            }
            DataContext = null;

            if (_activeInstance == this)
            {
                ViewModel?.DetachTabViews();
                _activeInstance = null;
            }
        }

        private void SubscribeViewModelEvents()
        {
            if (ViewModel == null)
                return;

            ViewModel.CloseRequested -= OnViewModelCloseRequested;
            ViewModel.MinimizeToDesktopRequested -= OnMinimizeToDesktopRequested;
            ViewModel.ShowDataGridResultsRequested -= OnShowDataGridResultsRequested;

            ViewModel.CloseRequested += OnViewModelCloseRequested;
            ViewModel.MinimizeToDesktopRequested += OnMinimizeToDesktopRequested;
            ViewModel.ShowDataGridResultsRequested += OnShowDataGridResultsRequested;
        }

        private void UnsubscribeViewModelEvents()
        {
            if (ViewModel == null)
                return;

            ViewModel.CloseRequested -= OnViewModelCloseRequested;
            ViewModel.MinimizeToDesktopRequested -= OnMinimizeToDesktopRequested;
            ViewModel.ShowDataGridResultsRequested -= OnShowDataGridResultsRequested;
        }

        private void OnViewModelCloseRequested(object? sender, EventArgs e)
        {
            CloseRequested?.Invoke(this, e);
        }

        private void OnShowDataGridResultsRequested(
            object? sender,
            (SearchModalViewModel Search, string? FilterName) args
        )
        {
            try
            {
                var window = new Windows.DataGridResultsWindow { SearchedWith = args.Search.SearchedWith };
                // Everything found, not only the newest that the live grid keeps.
                window.LoadResults(args.Search.ResultsToExport(), args.FilterName, args.Search.TallyLabels);
                window.Show();
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "SearchModal",
                    $"Failed to open DataGridResultsWindow: {ex.Message}"
                );
            }
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            if (ViewModel != null && DataContext == null)
            {
                AttachToViewModel();
            }
            else
            {
                SubscribeViewModelEvents();
            }
        }

        protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            DetachFromViewModel();
        }

        protected override void OnLoaded(Avalonia.Interactivity.RoutedEventArgs e)
        {
            base.OnLoaded(e);
            if (ViewModel != null && DataContext == null)
            {
                AttachToViewModel();
            }
            else
            {
                SubscribeViewModelEvents();
            }
        }

        protected override void OnUnloaded(Avalonia.Interactivity.RoutedEventArgs e)
        {
            base.OnUnloaded(e);
            DetachFromViewModel();
        }

        /// <summary>
        /// Minimal adapter: wire component events to ViewModel commands
        /// This is proper MVVM - components communicate via events, we forward to ViewModel
        /// </summary>
        private void WireUpComponentEvents()
        {
            // EDIT FILTER button callback - opens FiltersModal with current filter loaded
            ViewModel.SetEditFilterRequestedCallback(EditCurrentFilter);
        }

        /// <summary>
        /// Edits the current filter - closes SearchModal and opens FiltersModal with the filter loaded
        /// </summary>
        private void EditCurrentFilter(string? filterPath)
        {
            try
            {
                if (string.IsNullOrEmpty(filterPath))
                {
                    DebugLogger.LogError(
                        "SearchModal",
                        "Cannot edit filter: filterPath is null or empty"
                    );
                    return;
                }

                if (ViewModel.MainMenu == null)
                {
                    DebugLogger.LogError(
                        "SearchModal",
                        "ViewModel.MainMenu is NULL! Can't open FiltersModal"
                    );
                    return;
                }

                DebugLogger.Log("SearchModal", $"EditCurrentFilter called with path: {filterPath}");

                // mine.yaml and mine.jaml are two filters, so the extension stays.
                var filterId = System.IO.Path.GetFileName(filterPath);

                // Close SearchModal
                CloseRequested?.Invoke(this, EventArgs.Empty);

                // Open FiltersModal with the filter loaded safely on UI thread
                Dispatcher.UIThread.Post(() =>
                {
                    _ = ViewModel.MainMenu.ShowFiltersModalDirectAsync(filterId);
                });

                DebugLogger.Log("SearchModal", $"Opened FiltersModal with filter: {filterId}");
            }
            catch (Exception ex)
            {
                DebugLogger.LogError("SearchModal", $"Error editing current filter: {ex.Message}");
            }
        }

        /// <summary>
        /// Handle minimize to desktop request - creates SearchDesktopIcon and closes modal
        /// </summary>
        private void OnMinimizeToDesktopRequested(
            object? sender,
            (string searchId, string? configPath, string filterName) args
        )
        {
            try
            {
                DebugLogger.Log(
                    "SearchModal",
                    $"OnMinimizeToDesktopRequested: SearchID={args.searchId}, Filter={args.filterName}"
                );

                if (ViewModel.MainMenu == null)
                {
                    DebugLogger.LogError(
                        "SearchModal",
                        "ViewModel.MainMenu is NULL! Can't create desktop icon"
                    );
                    return;
                }

                // Create the SearchDesktopIcon widget on the main menu
                ViewModel.MainMenu.ShowSearchDesktopIcon(args.searchId, args.configPath);

                // Close the search modal
                CloseRequested?.Invoke(this, EventArgs.Empty);

                DebugLogger.Log("SearchModal", "Search minimized to desktop successfully");
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "SearchModal",
                    $"Error minimizing search to desktop: {ex.Message}"
                );
            }
        }
    }
}
