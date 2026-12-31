using System;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BalatroSeedOracle.ViewModels.FilterTabs
{
    /// <summary>The filter's deck and stake, which the filter builder's own model holds.</summary>
    public sealed class DeckStakeTabViewModel : ObservableObject, IDisposable
    {
        private const int JamlEditorTab = 2;

        private readonly FiltersModalViewModel _parent;

        public DeckStakeTabViewModel(FiltersModalViewModel parent)
        {
            _parent = parent;
            _parent.PropertyChanged += OnParentPropertyChanged;
        }

        public int SelectedDeckIndex
        {
            get => _parent.SelectedDeckIndex;
            set => _parent.SelectedDeckIndex = value;
        }

        public int SelectedStakeIndex
        {
            get => _parent.SelectedStakeIndex;
            set => _parent.SelectedStakeIndex = value;
        }

        /// <summary>On to the next tab.</summary>
        public void Continue() => _parent.SelectedTabIndex = JamlEditorTab;

        // The names are the same here as there.
        private void OnParentPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(SelectedDeckIndex) or nameof(SelectedStakeIndex))
                OnPropertyChanged(e.PropertyName);
        }

        public void Dispose() => _parent.PropertyChanged -= OnParentPropertyChanged;
    }
}
