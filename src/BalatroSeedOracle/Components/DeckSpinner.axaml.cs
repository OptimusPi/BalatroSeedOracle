using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using Motely.Enums;

namespace BalatroSeedOracle.Components
{
    /// <summary>One deck at a time, with the stake's sticker on it, and arrows that go round.</summary>
    public partial class DeckSpinner : UserControl
    {
        private static readonly string[] Decks = Enum.GetNames<MotelyDeck>();
        private static readonly string[] Stakes = Enum.GetNames<MotelyStake>();

        public static readonly StyledProperty<int> DeckIndexProperty = AvaloniaProperty.Register<DeckSpinner, int>(
            nameof(DeckIndex),
            defaultBindingMode: BindingMode.TwoWay
        );

        public static readonly StyledProperty<int> StakeIndexProperty = AvaloniaProperty.Register<DeckSpinner, int>(
            nameof(StakeIndex)
        );

        /// <summary>The deck's place in the engine's list.</summary>
        public int DeckIndex
        {
            get => GetValue(DeckIndexProperty);
            set => SetValue(DeckIndexProperty, value);
        }

        /// <summary>The stake's place in the engine's list.</summary>
        public int StakeIndex
        {
            get => GetValue(StakeIndexProperty);
            set => SetValue(StakeIndexProperty, value);
        }

        public DeckSpinner()
        {
            InitializeComponent();
            ShowDeck();
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == DeckIndexProperty || change.Property == StakeIndexProperty)
                ShowDeck();
        }

        private void ShowDeck()
        {
            var place = Math.Clamp(DeckIndex, 0, Decks.Length - 1);
            var deck = Decks[place];
            TitleText.Text = deck;
            DescriptionText.Text = BalatroData.DeckDescriptions.GetValueOrDefault(deck);
            DeckImage.Source = SpriteService.Instance.GetDeckWithStakeSticker(
                deck,
                Stakes[Math.Clamp(StakeIndex, 0, Stakes.Length - 1)]
            );
            PlaceText.Text = $"{place + 1}/{Decks.Length}";
        }

        private void OnPrevClick(object? sender, RoutedEventArgs e) => Step(-1);

        private void OnNextClick(object? sender, RoutedEventArgs e) => Step(1);

        private void Step(int by)
        {
            SoundEffectService.Instance.PlayFilterSwitch();
            SetCurrentValue(DeckIndexProperty, (DeckIndex + by + Decks.Length) % Decks.Length);
        }
    }
}
