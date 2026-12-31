using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using BalatroSeedOracle.Controls;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;

namespace BalatroSeedOracle.Views.Modals
{
    public partial class FilterSelectionModal : UserControl
    {
        public FilterSelectionModalViewModel? ViewModel =>
            DataContext as FilterSelectionModalViewModel;

        public event EventHandler? CloseRequested;

        /// <summary>Parameterless ctor for XAML DataTemplate only (DataContext set by binding to FilterSelectionModalViewModel).</summary>
        public FilterSelectionModal()
        {
            InitializeComponent();
            this.Loaded += OnLoaded;
        }

        public FilterSelectionModal(FilterSelectionModalViewModel viewModel)
        {
            DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            InitializeComponent();
            this.Loaded += OnLoaded;
        }

        private void OnLoaded(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            // Wire up drag-drop for import zone
            if (ImportDropZone != null)
            {
                ImportDropZone.AddHandler(DragDrop.DropEvent, OnFilterDrop);
                ImportDropZone.AddHandler(DragDrop.DragOverEvent, OnFilterDragOver);
            }
        }

        private void OnFilterDragOver(object? sender, DragEventArgs e)
        {
            // Check if files are being dragged
            e.DragEffects =
                e.DataTransfer?.TryGetFiles()?.Any() == true ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private async void OnFilterDrop(object? sender, DragEventArgs e)
        {
            try
            {
                var files = e.DataTransfer?.TryGetFiles();
                if (files == null)
                    return;

                var imported = false;
                foreach (var file in files)
                {
                    if (file is not IStorageFile storageFile)
                        continue;

                    if (Services.FilterFiles.IsFilterFile(storageFile.Name))
                    {
                        await ImportFilterFile(storageFile);
                        imported = true;
                        break; // Only import first valid file
                    }
                }

                if (!imported)
                {
                    await ShowImportError("That is not a filter. Drop a .yaml, .yml or .jaml file.");
                }

                e.Handled = true;
            }
            catch (Exception ex)
            {
                await ShowImportError($"Import failed: {ex.Message}");
            }
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private FilterSelectionModalViewModel? _subscribedViewModel;

        protected override void OnDataContextChanged(EventArgs e)
        {
            base.OnDataContextChanged(e);
            DebugLogger.Log("FilterSelectionModal", "🔵 DataContext changed!");

            // Unsubscribe from old ViewModel
            if (_subscribedViewModel is not null)
            {
                DebugLogger.Log("FilterSelectionModal", "  Unsubscribing from old ViewModel");
                _subscribedViewModel.ModalCloseRequested -= OnModalCloseRequested;
                _subscribedViewModel.DeleteConfirmationRequested -= OnDeleteConfirmationRequested;
                _subscribedViewModel.RenameRequested -= OnRenameRequested;
                _subscribedViewModel = null;
            }

            // Subscribe to new ViewModel
            if (DataContext is FilterSelectionModalViewModel newVm)
            {
                _subscribedViewModel = newVm;
                DebugLogger.Log(
                    "FilterSelectionModal",
                    $"  Subscribing to new ViewModel - EnableSearch={newVm.EnableSearch}"
                );
                newVm.ModalCloseRequested += OnModalCloseRequested;
                newVm.DeleteConfirmationRequested += OnDeleteConfirmationRequested;
                newVm.RenameRequested += OnRenameRequested;
            }
            else if (DataContext is not null)
            {
                DebugLogger.LogError(
                    "FilterSelectionModal",
                    $"  ❌ NEW DATACONTEXT IS NOT FilterSelectionModalViewModel! It is {DataContext.GetType().Name}"
                );
            }
        }

        private async void OnDeleteConfirmationRequested(object? sender, string filterName)
        {
            if (await ModalHelper.ShowConfirmationAsync("Delete filter?", $"Delete '{filterName}'? A copy stays in the .history folder beside your filters.", "Delete")
                && ViewModel?.ConfirmDelete() is { } error)
                await ModalHelper.ShowMessageAsync("Not deleted", error);
        }

        private async void OnRenameRequested(object? sender, string currentName)
        {
            if (await ModalHelper.PromptAsync("Rename filter", currentName, "Rename") is { } name
                && ViewModel?.ConfirmRename(name) is { } error)
                await ModalHelper.ShowMessageAsync("Not renamed", error);
        }

        private void OnModalCloseRequested(object? sender, EventArgs e)
        {
            DebugLogger.Log("FilterSelectionModal", "Close requested from ViewModel");
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }

        private async void OnBrowseFilterClick(
            object? sender,
            Avalonia.Interactivity.RoutedEventArgs e
        )
        {
            try
            {
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel == null)
                {
                    DebugLogger.LogError(
                        "FilterSelectionModal",
                        "TopLevel not found for file picker"
                    );
                    return;
                }

                DebugLogger.Log("FilterSelectionModal", "Opening file picker...");
                var files = await topLevel.StorageProvider.OpenFilePickerAsync(
                    new FilePickerOpenOptions
                    {
                        Title = "Import Filter",
                        AllowMultiple = false,
                        FileTypeFilter = new[]
                        {
                            new FilePickerFileType("Filter Files")
                            {
                                Patterns = Services.FilterFiles.PickerPatterns,
                            },
                        },
                    }
                );

                DebugLogger.Log(
                    "FilterSelectionModal",
                    $"File picker returned {files.Count} files"
                );

                if (files.Count > 0)
                {
                    if (files[0] is IStorageFile storageFile)
                    {
                        DebugLogger.Log(
                            "FilterSelectionModal",
                            $"Selected file: {storageFile.Name}"
                        );
                        await ImportFilterFile(storageFile);
                    }
                }
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "FilterSelectionModal",
                    $"Error in OnBrowseFilterClick: {ex.Message}"
                );
                DebugLogger.LogError("FilterSelectionModal", $"Stack trace: {ex.StackTrace}");

                // Show error message to user
                await ModalHelper.ShowMessageAsync("Error", $"Failed to open file picker: {ex.Message}");
            }
        }

        private static async System.Threading.Tasks.Task ShowImportError(string message)
        {
            DebugLogger.LogError("FilterSelectionModal", message);
            await ModalHelper.ShowMessageAsync("Import Error", message);
        }

        private async System.Threading.Tasks.Task ImportFilterFile(IStorageFile file)
        {
            try
            {
                var extension = Path.GetExtension(file.Name).ToLowerInvariant();
                if (!Services.FilterFiles.IsFilterFile(file.Name))
                {
                    await ShowImportError($"Invalid file type: {extension}. Expected .yaml, .yml or .jaml");
                    return;
                }

                DebugLogger.Log("FilterSelectionModal", $"Reading file content: {file.Name}");
                string text;
                await using (var stream = await file.OpenReadAsync())
                using (var reader = new StreamReader(stream))
                {
                    // Remove ConfigureAwait(false) to stay on UI thread context
                    text = await reader.ReadToEndAsync();
                }

                DebugLogger.Log("FilterSelectionModal", $"Read {text.Length} chars. Parsing...");

                var path = FilterFiles.Import(text, file.Name, out var error);
                if (path is null)
                {
                    await ShowImportError($"{file.Name} was not imported:\n{error}");
                    return;
                }

                DebugLogger.Log("FilterSelectionModal", $"Imported {file.Name} as {path}");
                ViewModel?.FilterList.RefreshFilters();
                ViewModel?.FilterList.ShowFilter(path);
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "FilterSelectionModal",
                    $"Failed to import filter: {ex.Message}"
                );
                DebugLogger.LogError("FilterSelectionModal", $"Stack trace: {ex.StackTrace}");

                await ModalHelper.ShowMessageAsync("Import Error", $"Failed to import filter: {ex.Message}");
            }
        }
    }
}
