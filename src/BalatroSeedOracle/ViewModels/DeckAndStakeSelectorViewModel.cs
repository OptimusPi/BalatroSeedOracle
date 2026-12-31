using System;
using System.Linq;
using Avalonia.Media;
using BalatroSeedOracle.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Motely;

namespace BalatroSeedOracle.ViewModels
{
    /// <summary>The deck and stake chosen in a DeckAndStakeSelector, as places in the engine's lists.</summary>
    public partial class DeckAndStakeSelectorViewModel : ObservableObject
    {
        private static readonly string[] Decks = Enum.GetNames<MotelyDeck>();
        private static readonly string[] Stakes = Enum.GetNames<MotelyStake>();

        private readonly SpriteService _spriteService;

        [ObservableProperty]
        private int _deckIndex;

        [ObservableProperty]
        private int _stakeIndex;

        [ObservableProperty]
        private IImage? _deckImage;

        [ObservableProperty]
        private IImage? _stakeImage;

        public string[] StakeDisplayValues { get; } = Stakes.Select(stake => $"{stake} Stake").ToArray();

        /// <summary>Raised when the deck or stake changes.</summary>
        public event EventHandler<(int deckIndex, int stakeIndex)>? SelectionChanged;

        /// <summary>Raised when the Select button is clicked.</summary>
        public event EventHandler? DeckSelected;

        public DeckAndStakeSelectorViewModel(SpriteService spriteService)
        {
            _spriteService = spriteService;
            DeckImage = _spriteService.GetDeckImage(Decks[0]);
            StakeImage = _spriteService.GetStakeImage(Stakes[0]);
        }

        partial void OnDeckIndexChanged(int value)
        {
            DeckImage = _spriteService.GetDeckImage(Decks.ElementAtOrDefault(value) ?? Decks[0]);
            SelectionChanged?.Invoke(this, (DeckIndex, StakeIndex));
        }

        partial void OnStakeIndexChanged(int value)
        {
            StakeImage = _spriteService.GetStakeImage(Stakes.ElementAtOrDefault(value) ?? Stakes[0]);
            SelectionChanged?.Invoke(this, (DeckIndex, StakeIndex));
        }

        [RelayCommand]
        private void Select() => DeckSelected?.Invoke(this, EventArgs.Empty);
    }
}
