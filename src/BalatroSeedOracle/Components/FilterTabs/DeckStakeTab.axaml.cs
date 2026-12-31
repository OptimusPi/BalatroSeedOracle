using System;
using Avalonia.Controls;
using BalatroSeedOracle.ViewModels.FilterTabs;

namespace BalatroSeedOracle.Components.FilterTabs
{
    public partial class DeckStakeTab : UserControl
    {
        public DeckStakeTab() => InitializeComponent();

        private void OnDeckSelected(object? sender, EventArgs e) => (DataContext as DeckStakeTabViewModel)?.Continue();
    }
}
