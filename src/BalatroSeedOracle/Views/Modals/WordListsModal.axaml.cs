using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.ViewModels;

namespace BalatroSeedOracle.Views.Modals
{
    /// <summary>
    /// Word lists modal - view wiring only. All list/file logic lives in
    /// WordListsModalViewModel. Code-behind owns only clipboard access (a view concern).
    /// </summary>
    public partial class WordListsModal : UserControl, IModalBackNavigable
    {
        // Edits that couldn't be saved, and Back was pressed: the next Back leaves without them.
        private string? _keptFor;
        private WordListsModalViewModel? Vm => DataContext as WordListsModalViewModel;

        public WordListsModal()
        {
            InitializeComponent();
            DataContext = new WordListsModalViewModel();
        }

        /// <summary>Back saves first. When that fails the screen stays, once, and says why.</summary>
        public bool TryGoBack()
        {
            if (Vm is not { } vm || vm.SaveChanges())
                return false;
            if (_keptFor == vm.EditorText)
                return false;

            _keptFor = vm.EditorText;
            vm.ReportStatus($"{vm.StatusMessage}. Press Back again to leave without saving.");
            return true;
        }

        protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
        {
            Vm?.SaveChanges();
            base.OnDetachedFromVisualTree(e);
        }

        // view-only: OK — clipboard requires TopLevel; text is handed straight to the VM
        private async void OnPasteClick(object? sender, RoutedEventArgs e)
        {
            if (Vm is not { } vm)
                return;

            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.Clipboard == null)
            {
                vm.ReportStatus("Clipboard not available");
                return;
            }

            string? clipboardText;
            try
            {
                clipboardText = await topLevel.Clipboard.TryGetTextAsync();
            }
            catch (System.Exception ex)
            {
                // Another program can be holding the clipboard.
                vm.ReportStatus($"Couldn't read the clipboard: {ex.Message}");
                return;
            }

            if (!string.IsNullOrEmpty(clipboardText))
            {
                vm.PasteText(clipboardText);
            }
            else
            {
                vm.ReportStatus("Clipboard is empty");
            }
        }
    }
}
