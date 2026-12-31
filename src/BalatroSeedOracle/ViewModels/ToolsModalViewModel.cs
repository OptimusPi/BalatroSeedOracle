using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Services;

namespace BalatroSeedOracle.ViewModels
{
    public partial class ToolsModalViewModel : ObservableObject
    {
        [ObservableProperty]
        private bool _supportsAudio = true;

        [RelayCommand]
        private async Task ImportFilesAsync()
        {
            var topLevel = TopLevel.GetTopLevel(App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
                ? desktop.MainWindow
                : null);

            if (topLevel == null)
            {
                DebugLogger.LogError("ToolsModalViewModel", "Could not get TopLevel for file picker");
                return;
            }

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions
                {
                    Title = "Import Filter Configuration",
                    AllowMultiple = true,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("JAML Filters") { Patterns = Services.FilterFiles.PickerPatterns },
                    },
                }
            );

            if (files.Count == 0)
                return;

            int successCount = 0;
            var failures = new List<string>();

            foreach (var file in files)
            {
                if (file is not IStorageFile storageFile)
                    continue;

                string text;
                await using (var stream = await storageFile.OpenReadAsync())
                using (var reader = new StreamReader(stream))
                {
                    text = await reader.ReadToEndAsync().ConfigureAwait(false);
                }

                if (FilterFiles.Import(text, storageFile.Name, out var error) is null)
                {
                    DebugLogger.LogError("ToolsModalViewModel", $"Failed to import {storageFile.Name}: {error}");
                    failures.Add($"{storageFile.Name}: {error}");
                    continue;
                }
                successCount++;
            }

            var message = string.Join(
                "\n",
                failures.Prepend(successCount == 1 ? "Imported 1 filter." : $"Imported {successCount} filters.")
            );

            await ModalHelper.ShowMessageAsync(successCount > 0 ? "Import complete" : "Nothing imported", message);
        }

        [RelayCommand]
        private void ShowWordLists()
        {
            var menu = App.GetService<Views.BalatroMainMenu>();
            menu?.HideModal();
            menu?.ShowWordListsModal();
        }

        [RelayCommand]
        private void ShowCredits()
        {
            var menu = App.GetService<Views.BalatroMainMenu>();
            menu?.HideModal();
            menu?.ShowCreditsModal();
        }

        [RelayCommand]
        private void ShowAudioVisualizerSettings()
        {
            var menu = App.GetService<Views.BalatroMainMenu>();
            menu?.HideModal();
            menu?.ShowAudioVisualizerSettingsModal();
        }

        [RelayCommand]
        private void OpenMyWebsite()
        {
            OpenWebView("My Website", new Uri("https://optimuspi.workers.dev/", UriKind.Absolute));
        }

        [RelayCommand]
        private void OpenBalatroSite()
        {
            OpenWebView("Balatro", new Uri("https://optimuspi.workers.dev/", UriKind.Absolute));
        }

        [RelayCommand]
        private void OpenWebApp()
        {
            OpenWebView("Web App", new Uri("http://localhost:3141/BSO/", UriKind.Absolute));
        }

        private void OpenWebView(string title, Uri source)
        {
            var dialog = new Avalonia.Controls.NativeWebDialog
            {
                Title = title,
                CanUserResize = true,
                Source = source,
            };
            dialog.Show();
        }

        [RelayCommand]
        private async Task NukeEverythingAsync()
        {
            var confirmed = await ModalHelper.ShowConfirmationAsync(
                "⚠️ CONFIRM NUKE ⚠️",
                "This will DELETE ALL:\n\n• All filter files in YAMLFilters/\n• All search results in SearchResults/\n\nThis action CANNOT be undone!",
                "Nuke it"
            );

            if (!confirmed)
                return;

            var kept = new List<string>();
            var deletedFilters = DeleteFiles(FilterFiles.Dir, FilterFiles.IsFilterFile, kept);
            var deletedResults = DeleteFiles("SearchResults", _ => true, kept);

            var message = $"Deleted:\n{deletedFilters} filter files\n{deletedResults} search result files\n\n";
            if (kept.Count > 0)
                message += $"Couldn't delete (still in use?):\n{string.Join("\n", kept)}\n\n";
            await ModalHelper.ShowMessageAsync("💥 NUKE COMPLETE 💥", message + "pifreak loves you!");

            DebugLogger.Log("ToolsModalViewModel", $"Nuked {deletedFilters} filters and {deletedResults} results");
        }

        /// <summary>
        /// Deletes the matching files and returns how many. Those that can't be, such as the results
        /// of a search still running, are left and named in <paramref name="kept"/>.
        /// </summary>
        public static int DeleteFiles(string directory, Func<string, bool> matches, List<string> kept)
        {
            if (!Directory.Exists(directory))
                return 0;

            var deleted = 0;
            foreach (var file in Directory.GetFiles(directory).Where(matches))
            {
                try
                {
                    File.Delete(file);
                    deleted++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    DebugLogger.LogError("ToolsModalViewModel", $"Could not delete {file}: {ex.Message}");
                    kept.Add(Path.GetFileName(file));
                }
            }
            return deleted;
        }
    }
}
