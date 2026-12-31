using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Folding;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.ViewModels.FilterTabs;

namespace BalatroSeedOracle.Components.FilterTabs
{
    /// <summary>The filter's code: highlighting, folding, completion, snippets, hover help and error underlines.</summary>
    public partial class YAMLEditorTab : UserControl
    {
        private readonly FoldingManager _foldings;
        private readonly JamlFoldingStrategy _foldingStrategy = new();
        private readonly JamlCodeSnippetService _snippets;
        private CompletionWindow? _completionWindow;

        /// <summary>The model listened to: the DataContext while this is on screen, otherwise none.</summary>
        private JamlEditorTabViewModel? _followed;

        public JamlEditorTabViewModel? ViewModel => DataContext as JamlEditorTabViewModel;

        public YAMLEditorTab()
        {
            InitializeComponent();
            YAMLEditor.Options.IndentationSize = 2;
            YAMLEditor.Options.ConvertTabsToSpaces = true;
            // Built in code from the engine's clause keys; there is no highlighting file to ship.
            YAMLEditor.SyntaxHighlighting = JamlHighlighting.Definition;

            _foldings = FoldingManager.Install(YAMLEditor.TextArea);
            _snippets = new JamlCodeSnippetService(YAMLEditor);
            YAMLEditor.TextArea.TextView.BackgroundRenderers.Add(new JamlErrorMarkerService(YAMLEditor));
            new JamlHoverTooltipService(YAMLEditor).Install();

            YAMLEditor.TextChanged += (_, _) =>
            {
                if (ViewModel is { } model)
                    model.YamlContent = YAMLEditor.Text;
                _foldingStrategy.UpdateFoldings(_foldings, YAMLEditor.Document);
            };
            // On the way down: the editor indents with Tab itself, and marks the key as handled.
            YAMLEditor.TextArea.AddHandler(KeyDownEvent, OnEditorKeyDown, RoutingStrategies.Tunnel);
            YAMLEditor.TextArea.TextEntered += OnTextEntered;
        }

        protected override void OnDataContextChanged(EventArgs e)
        {
            base.OnDataContextChanged(e);
            Follow(ViewModel);
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            Follow(ViewModel);
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            Follow(null);
            base.OnDetachedFromVisualTree(e);
        }

        private void Follow(JamlEditorTabViewModel? model)
        {
            if (_followed == model)
                return;
            if (_followed is not null)
            {
                _followed.PropertyChanged -= OnModelChanged;
                _followed.JumpToError -= OnJumpToError;
                _followed.Formatted -= OnFormatted;
            }
            _followed = model;
            if (model is null)
                return;
            ShowText(model.YamlContent);
            model.PropertyChanged += OnModelChanged;
            model.JumpToError += OnJumpToError;
            model.Formatted += OnFormatted;
        }

        private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(JamlEditorTabViewModel.YamlContent) && ViewModel is { } model)
                ShowText(model.YamlContent);
        }

        /// <summary>Shows a filter's text. Undo starts afresh, so it never brings back another filter.</summary>
        private void ShowText(string text)
        {
            if (YAMLEditor.Text != text)
                YAMLEditor.Text = text;
        }

        /// <summary>The same filter laid out anew: one edit, which Ctrl+Z takes back.</summary>
        private void OnFormatted(string text)
        {
            var caret = YAMLEditor.CaretOffset;
            YAMLEditor.Document.Text = text;
            YAMLEditor.CaretOffset = Math.Min(caret, text.Length);
        }

        private void OnJumpToError(int lineNumber, int column)
        {
            var document = YAMLEditor.Document;
            var line = document.GetLineByNumber(Math.Clamp(lineNumber, 1, document.LineCount));
            YAMLEditor.CaretOffset = line.Offset + Math.Clamp(column, 0, line.Length);
            YAMLEditor.TextArea.Caret.BringCaretToView();
            YAMLEditor.TextArea.Focus();
        }

        private void OnEditorKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.Control)
            {
                ShowCompletions();
                e.Handled = true;
            }
            // With the completion list open Tab picks from it; with text selected it indents.
            else if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None
                && _completionWindow is null && YAMLEditor.TextArea.Selection.IsEmpty)
            {
                e.Handled = _snippets.TryExpandSnippet();
            }
        }

        private void OnTextEntered(object? sender, TextInputEventArgs e)
        {
            // After "- ", "key: ", "[" and ", ", and on the first letter of a word.
            if (_completionWindow is null
                && JamlLanguage.ShouldAutoTrigger(YAMLEditor.Document.GetText(0, YAMLEditor.CaretOffset), e.Text ?? ""))
                ShowCompletions();
        }

        private void ShowCompletions()
        {
            var caret = YAMLEditor.CaretOffset;
            var before = YAMLEditor.Document.GetText(0, caret);
            var completions = JamlAutocompletionHelper.GetCompletionsForContext(before);
            if (completions.Count == 0)
                return;

            _completionWindow?.Close();
            var window = new CompletionWindow(YAMLEditor.TextArea)
            {
                // What a pick replaces: the word being typed, not a list's "-" or a key's ":".
                StartOffset = JamlLanguage.TokenStart(before, caret),
                EndOffset = caret,
            };
            foreach (var completion in completions)
                window.CompletionList.CompletionData.Add(completion);
            window.Closed += (_, _) =>
            {
                if (_completionWindow == window)
                    _completionWindow = null;
            };
            _completionWindow = window;
            window.Show();
        }
    }
}
