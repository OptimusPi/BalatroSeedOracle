using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BalatroSeedOracle.ViewModels
{
    /// <summary>
    /// ViewModel for the Word Lists modal - edits the lists of seeds under WordLists/.
    /// </summary>
    public partial class WordListsModalViewModel : ObservableObject
    {
        private readonly string _wordListsPath;

        private string? _currentFile;
        private bool _hasUnsavedChanges;
        private bool _isLoadingFile;

        public ObservableCollection<string> Files { get; } = new();

        [ObservableProperty]
        private string? _selectedFile;

        [ObservableProperty]
        private string _editorText = string.Empty;

        [ObservableProperty]
        private bool _isEditorReadOnly;

        [ObservableProperty]
        private string _statusMessage = "Pick a list to edit, or make a new one";

        public WordListsModalViewModel(string directory = WordLists.Dir)
        {
            _wordListsPath = Path.GetFullPath(directory);
            Directory.CreateDirectory(_wordListsPath);
            LoadFileList();
        }

        partial void OnSelectedFileChanged(string? value)
        {
            if (string.IsNullOrEmpty(value) || value == _currentFile)
                return;

            // Edits go with the list they were made to; if they can't be saved, stay on it.
            if (!SaveChanges())
            {
                SelectedFile = _currentFile;
                return;
            }

            if (!LoadFile(value))
                SelectedFile = _currentFile;
        }

        partial void OnEditorTextChanged(string value)
        {
            if (_isLoadingFile)
                return;

            _hasUnsavedChanges = true;
            StatusMessage = "Modified - click Save to persist changes";
        }

        private void LoadFileList()
        {
            Files.Clear();

            foreach (var file in WordLists.Names(_wordListsPath))
            {
                Files.Add(file);
            }

            if (Files.Count > 0)
            {
                SelectedFile = Files[0];
            }
        }

        /// <summary>Show a list; false when it can't be read, and what was shown stays.</summary>
        private bool LoadFile(string fileName)
        {
            try
            {
                var filePath = Path.Combine(_wordListsPath, fileName);
                if (!File.Exists(filePath))
                {
                    StatusMessage = $"{fileName} is no longer there";
                    return false;
                }

                var fileInfo = new FileInfo(filePath);
                _isLoadingFile = true;
                try
                {
                    if (fileInfo.Length > 1_000_000) // 1MB
                    {
                        var lines = File.ReadLines(filePath).Take(10000).ToList();
                        EditorText =
                            string.Join("\n", lines)
                            + $"\n\n... (showing first {lines.Count:N0} lines only)\n"
                            + $"Large file ({fileInfo.Length / 1024:N0} KB) - read-only preview.\n"
                            + $"Use external text editor to view/edit full file.";
                        IsEditorReadOnly = true;
                        StatusMessage = "Large file - showing preview only (read-only)";
                    }
                    else
                    {
                        EditorText = File.ReadAllText(filePath);
                        IsEditorReadOnly = false;
                        StatusMessage = $"Loaded: {fileName}";
                    }
                }
                finally
                {
                    _isLoadingFile = false;
                }

                _currentFile = fileName;
                _hasUnsavedChanges = false;
                return true;
            }
            catch (Exception ex)
            {
                DebugLogger.LogError("WordListsModalViewModel", $"Error loading file: {ex.Message}");
                StatusMessage = $"Error loading file: {ex.Message}";
                return false;
            }
        }

        [RelayCommand]
        private void NewFile()
        {
            // What was typed goes in its own list first.
            if (!SaveChanges())
                return;

            var newFileName = UnusedName();
            var newFilePath = Path.Combine(_wordListsPath, newFileName);

            try
            {
                File.WriteAllText(
                    newFilePath,
                    "# One seed per line, up to 8 letters and numbers\n\n"
                );
                LoadFileList();

                if (Files.Contains(newFileName))
                {
                    SelectedFile = newFileName;
                }

                StatusMessage = $"Created: {newFileName}";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error creating file: {ex.Message}";
            }
        }

        private string UnusedName()
        {
            var name = $"custom_{DateTime.Now:yyyyMMdd_HHmmss}";
            var unused = name + ".txt";
            for (var n = 2; File.Exists(Path.Combine(_wordListsPath, unused)); n++)
                unused = $"{name}_{n}.txt";
            return unused;
        }

        [RelayCommand]
        private void Save()
        {
            // A large list shows only its first lines: writing those back would lose the rest.
            if (IsEditorReadOnly)
            {
                StatusMessage = "This list is too large to edit here";
                return;
            }
            if (_currentFile is null && string.IsNullOrWhiteSpace(EditorText))
            {
                StatusMessage = "There is nothing to save yet";
                return;
            }
            _hasUnsavedChanges = true;
            SaveChanges();
        }

        /// <summary>Write the edits not saved yet; false when they couldn't be written.</summary>
        public bool SaveChanges()
        {
            if (!_hasUnsavedChanges || IsEditorReadOnly)
                return true;
            if (_currentFile is null && string.IsNullOrWhiteSpace(EditorText))
                return true;

            // Typed before there was any list: this is the first one.
            var name = _currentFile ?? UnusedName();
            try
            {
                JsonFileStore.WriteAllTextAtomic(Path.Combine(_wordListsPath, name), EditorText);
                _hasUnsavedChanges = false;
                if (_currentFile is null)
                {
                    _currentFile = name;
                    Files.Add(name);
                    SelectedFile = name;
                }
                StatusMessage = $"Saved: {name}";
                return true;
            }
            catch (Exception ex)
            {
                StatusMessage = $"Error saving file: {ex.Message}";
                return false;
            }
        }

        /// <summary>
        /// Adds clipboard text to the end of the list (the view reads the clipboard).
        /// </summary>
        public void PasteText(string text)
        {
            if (IsEditorReadOnly)
            {
                StatusMessage = "This list is too large to edit here";
                return;
            }
            var list = EditorText.TrimEnd('\r', '\n');
            EditorText = list.Length == 0 ? text : list + "\n" + text;
            _hasUnsavedChanges = true;
            StatusMessage = "Pasted at the end - click Save to persist";
        }

        public void ReportStatus(string message)
        {
            StatusMessage = message;
        }
    }
}
