using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using BalatroSeedOracle.Constants;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BalatroSeedOracle.ViewModels.FilterTabs
{
    /// <summary>The designer's last tab: name the filter, see whether it will search, save it and go on.</summary>
    public partial class ValidateFilterTabViewModel : ObservableObject, IDisposable
    {
        private readonly FiltersModalViewModel _designer;

        [ObservableProperty]
        private string _statusMessage = "Ready to validate filter";

        [ObservableProperty]
        private IBrush _statusColor = UIColors.StatusIdle;

        public ValidateFilterTabViewModel(FiltersModalViewModel designer)
        {
            _designer = designer;
            _designer.PropertyChanged += OnDesignerChanged;
        }

        public void Dispose() => _designer.PropertyChanged -= OnDesignerChanged;

        // The designer's own name and description, so every tab and every way to save has the same.
        public string FilterName
        {
            get => _designer.FilterName;
            set => _designer.FilterName = value;
        }

        public string FilterDescription
        {
            get => _designer.FilterDescription;
            set => _designer.FilterDescription = value;
        }

        private void OnDesignerChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(FiltersModalViewModel.FilterDescription))
                OnPropertyChanged(nameof(FilterDescription));
            if (e.PropertyName != nameof(FiltersModalViewModel.FilterName))
                return;
            OnPropertyChanged(nameof(FilterName));
            SaveCurrentFilterCommand.NotifyCanExecuteChanged();
            ExportFilterCommand.NotifyCanExecuteChanged();
            GoToSearchCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// The engine's own check (the one behind <c>motely check</c> and the MCP's seed_validate)
        /// on the filter as it stands in the builder/editor: it loads and its search plan builds,
        /// or the one-line reason it doesn't; then any clause that loads but can never hold (a
        /// boss asked for before its first ante). Runs each time the tab is entered.
        /// </summary>
        public void Validate()
        {
            JamlConfig config;
            try
            {
                config = _designer.BuildConfigFromCurrentState();
            }
            catch (Exception ex)
            {
                UpdateStatus($"✗ {ex.Message}", true);
                return;
            }

            var text = JamlConfigText.ToJaml(config);
            if (!FilterCheck.TryCheck(text, out var checkedConfig, out _, out var error))
            {
                UpdateStatus($"✗ This filter won't search: {error}", true);
                return;
            }

            var summary =
                $"✓ Valid: {checkedConfig.Must.Count} must, {checkedConfig.Should.Count} should, "
                + $"{checkedConfig.MustNot.Count} mustNot; the search plan builds.";
            var warnings = FilterCheck.Warnings(checkedConfig);
            if (warnings.Count == 0)
            {
                UpdateStatus(summary, false);
                return;
            }

            StatusMessage = summary + "\n" + string.Join("\n", warnings.Select(w => "⚠ " + w));
            StatusColor = UIColors.StatusWarn;
            DebugLogger.Log("ValidateFilterTab", $"Status: {StatusMessage}");
        }

        [RelayCommand(CanExecute = nameof(CanSave))]
        private void SaveCurrentFilter() => TrySave();

        /// <summary>False when it was not saved, with the reason in the status line.</summary>
        private bool TrySave()
        {
            _designer.SaveCurrentFilterCommand.Execute(null);
            if (_designer.SaveError is { } error)
            {
                UpdateStatus($"✗ Not saved: {error}", true);
                return false;
            }
            UpdateStatus($"✓ Filter saved: {Path.GetFileName(_designer.CurrentFilterPath)}", false);
            return true;
        }

        [RelayCommand]
        private void FinishAndClose() => _designer.RequestClose?.Invoke();

        [RelayCommand]
        private async Task CopyJson()
        {
            string yaml;
            try
            {
                yaml = _designer.TextOf(_designer.BuildConfigFromCurrentState());
            }
            catch (Exception ex)
            {
                UpdateStatus($"✗ Not copied: {ex.Message}", true);
                return;
            }

            if (await ClipboardHelper.CopyAsync(yaml) is { } error)
                UpdateStatus($"✗ Not copied: {error}", true);
            else
                UpdateStatus("✓ JAML copied to clipboard", false);
        }

        /// <summary>Save, and search with what was saved. A filter that didn't save is not searched.</summary>
        [RelayCommand(CanExecute = nameof(CanSave))]
        private void GoToSearch()
        {
            if (TrySave())
                _designer.RequestNavigateToSearch?.Invoke(_designer.CurrentFilterPath!);
        }

        [RelayCommand(CanExecute = nameof(CanSave))]
        private async Task ExportFilter()
        {
            string yaml;
            try
            {
                yaml = _designer.TextOf(_designer.BuildConfigFromCurrentState());
            }
            catch (Exception ex)
            {
                UpdateStatus($"✗ Not exported: {ex.Message}", true);
                return;
            }

            var topLevel = TopLevelHelper.GetTopLevel();
            if (topLevel?.StorageProvider is null || !topLevel.StorageProvider.CanSave)
            {
                UpdateStatus("Export not available (no StorageProvider)", true);
                return;
            }

            try
            {
                var file = await topLevel.StorageProvider.SaveFilePickerAsync(
                    new FilePickerSaveOptions
                    {
                        Title = "Export Filter",
                        // As a file name: "Win or bust?" can't be one.
                        SuggestedFileName = Path.GetFileName(FilterFiles.Resolve(FilterName)),
                        FileTypeChoices = [new FilePickerFileType("JAML") { Patterns = FilterFiles.PickerPatterns }],
                    }
                );
                if (file is null)
                    return;

                await using (var stream = await file.OpenWriteAsync())
                    await stream.WriteAsync(Encoding.UTF8.GetBytes(yaml));
                UpdateStatus($"✓ Exported: {file.Name}", false);
            }
            catch (Exception ex)
            {
                UpdateStatus($"✗ Not exported: {ex.Message}", true);
            }
        }

        private bool CanSave() => !string.IsNullOrWhiteSpace(FilterName);

        private void UpdateStatus(string message, bool isError)
        {
            StatusMessage = message;
            StatusColor = isError ? UIColors.StatusBad : UIColors.StatusGood;
            DebugLogger.Log("ValidateFilterTab", $"Status: {message} (Error: {isError})");
        }
    }
}
