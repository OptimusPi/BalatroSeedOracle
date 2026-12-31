using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Motely.Enums;

namespace BalatroSeedOracle.Components;

/// <summary>The deck and stake pickers with a CONTINUE button, as places in the engine's lists.</summary>
public partial class DeckAndStakeSelector : UserControl
{
    public static readonly string[] StakeNames = Enum.GetNames<MotelyStake>().Select(stake => $"{stake} Stake").ToArray();

    public static readonly StyledProperty<int> DeckIndexProperty = AvaloniaProperty.Register<DeckAndStakeSelector, int>(
        nameof(DeckIndex),
        defaultBindingMode: BindingMode.TwoWay
    );

    public static readonly StyledProperty<int> StakeIndexProperty = AvaloniaProperty.Register<DeckAndStakeSelector, int>(
        nameof(StakeIndex),
        defaultBindingMode: BindingMode.TwoWay
    );

    public int DeckIndex
    {
        get => GetValue(DeckIndexProperty);
        set => SetValue(DeckIndexProperty, value);
    }

    public int StakeIndex
    {
        get => GetValue(StakeIndexProperty);
        set => SetValue(StakeIndexProperty, value);
    }

    /// <summary>Raised by the CONTINUE button.</summary>
    public event EventHandler? DeckSelected;

    public DeckAndStakeSelector() => InitializeComponent();

    private void OnContinueClick(object? sender, RoutedEventArgs e) => DeckSelected?.Invoke(this, EventArgs.Empty);
}
