using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Input.Platform;
using Avalonia.Media;
using BalatroSeedOracle.Constants;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BalatroSeedOracle.ViewModels.FilterTabs
{
    /// <summary>
    /// ViewModel for YAML Editor Tab
    /// YAML (Joker Ante Markup Language) is a YAML-based format for Balatro filters
    /// </summary>
    public partial class JamlEditorTabViewModel : ObservableObject
    {
        private readonly FiltersModalViewModel? _parentViewModel;

        [ObservableProperty]
        private string _yamlContent = "";

        [ObservableProperty]
        private string _validationStatus = "Ready";

        [ObservableProperty]
        private string _errorMessage = "";

        [ObservableProperty]
        private bool _hasError = false;

        [ObservableProperty]
        private IBrush _validationStatusColor = UIColors.StatusIdle;

        [ObservableProperty]
        private ObservableCollection<FilterItem> _previewItems = new();

        [ObservableProperty]
        private ObservableCollection<ValidationErrorItem> _validationErrors = new();

        [ObservableProperty]
        private bool _hasErrors = false;

        [ObservableProperty]
        private int _errorCount = 0;

        public event System.Action<int, int>? JumpToError;

        /// <summary>The text laid out anew by "Format", for the editor to put in as an edit that can be undone.</summary>
        public event System.Action<string>? Formatted;

        /// <summary>
        /// Public method to trigger jump to error (for use from outside the class)
        /// </summary>
        public void RequestJumpToError(int lineNumber, int column)
        {
            JumpToError?.Invoke(lineNumber, column);
        }

        private System.Threading.CancellationTokenSource? _validationThrottleCts;
        private Task? _validationThrottleTask;

        partial void OnYamlContentChanged(string value)
        {
            // Throttle validation to avoid lag while typing
            _validationThrottleCts?.Cancel();
            _validationThrottleCts = new System.Threading.CancellationTokenSource();
            var token = _validationThrottleCts.Token;

            // Track throttled validation task - no fire-and-forget!
            _validationThrottleTask = ThrottledValidationAsync(token);
        }

        private async Task ThrottledValidationAsync(
            System.Threading.CancellationToken cancellationToken
        )
        {
            try
            {
                await Task.Delay(500, cancellationToken);
                if (cancellationToken.IsCancellationRequested)
                    return;

                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                {
                    ValidateAndPreview();
                });
            }
            catch (TaskCanceledException)
            {
                // Expected when throttling - ignore
            }
        }

        private void ValidateAndPreview()
        {
            ValidationErrors.Clear();
            HasError = false;
            ErrorMessage = "";

            if (string.IsNullOrWhiteSpace(YamlContent))
            {
                ValidationStatus = "Empty";
                ValidationStatusColor = UIColors.StatusIdle;
                PreviewItems.Clear();
            }
            else
            {
                // The same check that underlines the text.
                foreach (var found in JamlLanguage.Diagnose(YamlContent))
                    ValidationErrors.Add(new(found.Line, found.StartColumn, found.Message, found.Severity));

                if (!JamlConfigLoader.TryLoad(YamlContent, out var config, out var loadError) || config is null)
                {
                    ValidationStatus = "✗ Invalid JAML syntax";
                    ValidationStatusColor = UIColors.StatusBad;
                    ErrorMessage = loadError ?? "Invalid JAML syntax";
                    HasError = true;
                }
                else
                {
                    ValidationStatus = ValidationErrors.Count switch
                    {
                        0 => "✓ JAML is valid",
                        1 => "1 warning",
                        var count => $"{count} warnings",
                    };
                    ValidationStatusColor = ValidationErrors.Count == 0 ? UIColors.StatusGood : UIColors.StatusWarn;
                    UpdatePreview(config);
                }
            }

            ErrorCount = ValidationErrors.Count;
            HasErrors = ErrorCount > 0;
        }

        private void UpdatePreview(JamlConfig config)
        {
            PreviewItems.Clear();

            AddPreview(config.Must, FilterItemStatus.MustHave, "Must");
            AddPreview(config.Should, FilterItemStatus.ShouldHave, "Should");
            AddPreview(config.MustNot, FilterItemStatus.MustNotHave, "MustNot");
        }

        private void AddPreview(IEnumerable<MotelyClause> clauses, FilterItemStatus status, string category)
        {
            foreach (var clause in clauses)
            {
                // An and/or has no card of its own; show what is in it.
                if (clause.GetClauses() is { } children)
                {
                    AddPreview(children, status, category);
                    continue;
                }

                PreviewItems.Add(new FilterItem
                {
                    Name = clause.GetValueName() ?? "",
                    DisplayName = CardFace.Name(clause),
                    ItemImage = CardFace.Art(clause),
                    Status = status,
                    IsInBannedItemsTray = status == FilterItemStatus.MustNotHave,
                    Category = category,
                    Type = clause.GetTypeName() ?? "",
                    Edition = clause.GetEditionString(),
                    Seal = clause.GetSealString(),
                    Enhancement = clause.GetEnhancementString(),
                    Stickers = clause.GetStickerStrings()?.ToList(),
                    Score = clause.Score,
                    MinCount = clause.Min,
                    Clause = clause,
                });
            }
        }

        /// <summary>
        /// Returns the current filter name from the parent ViewModel for display in the editor header
        /// </summary>
        public string FilterFileName =>
            !string.IsNullOrWhiteSpace(_parentViewModel?.FilterName)
                ? $"📄 {_parentViewModel.FilterName}.yaml"
                : "📄 filter.yaml";

        public JamlEditorTabViewModel(FiltersModalViewModel? parentViewModel = null)
        {
            _parentViewModel = parentViewModel;

            // Listen for filter name changes from parent to update display
            if (_parentViewModel is not null)
            {
                _parentViewModel.PropertyChanged += OnParentPropertyChanged;
            }
        }

        private void OnParentPropertyChanged(
            object? sender,
            System.ComponentModel.PropertyChangedEventArgs e
        )
        {
            if (e.PropertyName == nameof(FiltersModalViewModel.FilterName))
            {
                OnPropertyChanged(nameof(FilterFileName));
            }
        }

        public void Dispose()
        {
            if (_parentViewModel is not null)
            {
                _parentViewModel.PropertyChanged -= OnParentPropertyChanged;
            }

            _validationThrottleCts?.Cancel();
            _validationThrottleCts?.Dispose();
            _validationThrottleCts = null;
        }

        #region Command Implementations

        [RelayCommand]
        private async Task SyncToVisual()
        {
            if (HasError || string.IsNullOrWhiteSpace(YamlContent) || _parentViewModel is null)
                return;

            try
            {
                if (!JamlConfigLoader.TryLoad(YamlContent, out var config, out var loadError) || config is null)
                {
                    ValidationStatus = $"✗ Sync failed: {loadError ?? "Invalid JAML"}";
                    ValidationStatusColor = UIColors.StatusBad;
                    ErrorMessage = loadError ?? "Invalid JAML";
                    HasError = true;
                    return;
                }

                // Load the config into the parent state
                _parentViewModel.LoadConfigIntoState(config);

                // Update the Visual Builder UI components
                await _parentViewModel.UpdateVisualBuilderFromItemConfigs();
                _parentViewModel.KeepAsWritten(YamlContent);

                ValidationStatus = "✓ Synced to Visual Builder";
                ValidationStatusColor = Brushes.LightGreen;

                DebugLogger.LogImportant(
                    "YAMLEditorTab",
                    "Successfully synced YAML to Visual Builder"
                );
            }
            catch (Exception ex)
            {
                ValidationStatus = "✗ Sync failed";
                ValidationStatusColor = UIColors.StatusBad;
                ErrorMessage = $"Sync error: {ex.Message}";
                HasError = true;
                DebugLogger.LogError("YAMLEditorTab", $"Sync error: {ex.Message}");
            }
        }

        [RelayCommand]
        private void FormatYAML()
        {
            if (string.IsNullOrWhiteSpace(YamlContent))
                return;

            // Writing it anew drops what the author wrote beside the filter: say how to get it back.
            var commented = YamlContent.Split('\n').Any(line => line.TrimStart().StartsWith('#') || line.Contains(" #"));

            try
            {
                if (JamlConfigLoader.TryLoad(YamlContent, out var config, out _) && config is not null)
                {
                    var text = JamlConfigText.ToJaml(config);
                    Formatted?.Invoke(text);
                    YamlContent = text;
                    ValidationStatus = commented ? "✓ Formatted. Ctrl+Z brings your comments back" : "✓ Formatted";
                    ValidationStatusColor = Brushes.LightGreen;
                }
                else
                {
                    ValidationStatus = "✗ Cannot format invalid JAML";
                    ValidationStatusColor = UIColors.StatusBad;
                }
            }
            catch (Exception ex)
            {
                ValidationStatus = "✗ Format failed";
                ValidationStatusColor = UIColors.StatusBad;
                ErrorMessage = ex.Message;
                HasError = true;
            }
        }

        [RelayCommand]
        private async Task CopyYAML()
        {
            if (string.IsNullOrWhiteSpace(YamlContent))
                return;

            var error = await ClipboardHelper.CopyAsync(YamlContent);
            ValidationStatus = error is null ? "✓ Copied to clipboard" : $"✗ Not copied: {error}";
            ValidationStatusColor = error is null ? Brushes.LightGreen : UIColors.StatusBad;
        }

        /// <summary>
        /// Auto-generates YAML from Visual Builder (called when visual builder changes)
        /// </summary>
        public void AutoGenerateFromVisual()
        {
            try
            {
                if (_parentViewModel is null)
                    return;

                if (_parentViewModel.UnreadableCode is { } code)
                {
                    YamlContent = code;
                    ValidateAndPreview();
                    return;
                }

                // Use the parent's BuildConfigFromCurrentState method - it handles everything properly!
                var config = _parentViewModel.BuildConfigFromCurrentState();

                // Convert to YAML (uses YAML serialization since YAML is YAML-based)
                YamlContent = _parentViewModel.TextOf(config);

                // Validate the generated YAML immediately to catch errors
                ValidateAndPreview();

                // Update status based on validation
                if (HasError)
                {
                    ValidationStatus = $"✗ Invalid JAML: {ErrorMessage}";
                    ValidationStatusColor = UIColors.StatusBad;
                    DebugLogger.LogError(
                        "YAMLEditorTab",
                        $"Generated invalid YAML: {ErrorMessage}"
                    );
                }
                else
                {
                    // Silent status update
                    var totalItems = (config.Must?.Count ?? 0) + (config.Should?.Count ?? 0);
                    ValidationStatus =
                        totalItems > 0 ? $"Auto-synced ({totalItems} items)" : "Ready";
                    ValidationStatusColor = UIColors.StatusIdle;

                    DebugLogger.Log(
                        "YAMLEditorTab",
                        $"Auto-synced YAML from visual builder: {config.Must?.Count ?? 0} must, {config.Should?.Count ?? 0} should"
                    );
                }
            }
            catch (Exception ex)
            {
                ValidationStatus = $"✗ Error generating JAML: {ex.Message}";
                ValidationStatusColor = UIColors.StatusBad;
                ErrorMessage = ex.Message;
                HasError = true;
                DebugLogger.LogError(
                    "YAMLEditorTab",
                    $"Error generating YAML: {ex.Message}\n{ex.StackTrace}"
                );
            }
        }

        #endregion
    }
}
