using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace BalatroSeedOracle.Controls
{
    public partial class SpinnerControl : UserControl
    {
        public static readonly StyledProperty<string> LabelProperty = AvaloniaProperty.Register<
            SpinnerControl,
            string
        >(nameof(Label), "");

        public static readonly StyledProperty<int> ValueProperty = AvaloniaProperty.Register<
            SpinnerControl,
            int
        >(nameof(Value), 0, defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

        public static readonly StyledProperty<int> MinimumProperty = AvaloniaProperty.Register<
            SpinnerControl,
            int
        >(nameof(Minimum), 0);

        public static readonly StyledProperty<int> MaximumProperty = AvaloniaProperty.Register<
            SpinnerControl,
            int
        >(nameof(Maximum), 999);

        public static readonly StyledProperty<int> IncrementProperty = AvaloniaProperty.Register<
            SpinnerControl,
            int
        >(nameof(Increment), 1);

        public static readonly StyledProperty<string> SpinnerTypeProperty =
            AvaloniaProperty.Register<SpinnerControl, string>(nameof(SpinnerType), "default");

        public static readonly StyledProperty<string> ShadowDirectionProperty =
            AvaloniaProperty.Register<SpinnerControl, string>(
                nameof(ShadowDirection),
                "south-west"
            );

        public static readonly StyledProperty<string[]?> DisplayValuesProperty =
            AvaloniaProperty.Register<SpinnerControl, string[]?>(nameof(DisplayValues), null);

        public static readonly StyledProperty<bool> AllowAutoProperty = AvaloniaProperty.Register<
            SpinnerControl,
            bool
        >(nameof(AllowAuto), false);

        public static readonly StyledProperty<bool> IsEditingProperty = AvaloniaProperty.Register<
            SpinnerControl,
            bool
        >(nameof(IsEditing), false);

        public static readonly StyledProperty<bool> ReadOnlyProperty = AvaloniaProperty.Register<
            SpinnerControl,
            bool
        >(nameof(ReadOnly), false);

        public string Label
        {
            get => GetValue(LabelProperty);
            set => SetValue(LabelProperty, value);
        }

        public int Value
        {
            get => GetValue(ValueProperty);
            set => SetValue(ValueProperty, Math.Max(Minimum, Math.Min(Top, value)));
        }

        public int Minimum
        {
            get => GetValue(MinimumProperty);
            set => SetValue(MinimumProperty, value);
        }

        public int Maximum
        {
            get => GetValue(MaximumProperty);
            set => SetValue(MaximumProperty, value);
        }

        /// <summary>The highest value it goes to: <see cref="Maximum"/>, but never past the last name.</summary>
        private int Top => DisplayValues is { Length: > 0 } names ? Math.Min(Maximum, names.Length - 1) : Maximum;

        public int Increment
        {
            get => GetValue(IncrementProperty);
            set => SetValue(IncrementProperty, value);
        }

        public string SpinnerType
        {
            get => GetValue(SpinnerTypeProperty);
            set => SetValue(SpinnerTypeProperty, value);
        }

        public string ShadowDirection
        {
            get => GetValue(ShadowDirectionProperty);
            set => SetValue(ShadowDirectionProperty, value);
        }

        public string[]? DisplayValues
        {
            get => GetValue(DisplayValuesProperty);
            set => SetValue(DisplayValuesProperty, value);
        }

        public bool AllowAuto
        {
            get => GetValue(AllowAutoProperty);
            set => SetValue(AllowAutoProperty, value);
        }

        public bool IsEditing
        {
            get => GetValue(IsEditingProperty);
            set => SetValue(IsEditingProperty, value);
        }

        public bool ReadOnly
        {
            get => GetValue(ReadOnlyProperty);
            set => SetValue(ReadOnlyProperty, value);
        }

        public SpinnerControl()
        {
            InitializeComponent();
        }

        protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
        {
            base.OnApplyTemplate(e);

            LabelText.IsVisible = !string.IsNullOrWhiteSpace(Label);
            UpdateArrows();
        }

        /// <summary>The stakes go round, so their arrows always work.</summary>
        private bool GoesRound => SpinnerType == "stake" && Top > Minimum;

        private void UpdateArrows()
        {
            DecrementButton.IsEnabled = GoesRound || Value > Minimum;
            IncrementButton.IsEnabled = GoesRound || Value < Top;
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property == LabelProperty)
                LabelText.IsVisible = !string.IsNullOrWhiteSpace(Label);

            if (
                change.Property == ValueProperty
                || change.Property == MinimumProperty
                || change.Property == MaximumProperty
                || change.Property == DisplayValuesProperty
                || change.Property == SpinnerTypeProperty
            )
                UpdateArrows();
        }

        private void OnDecrementClick(object? sender, RoutedEventArgs e) =>
            Value = GoesRound && Value <= Minimum ? Top : Value - Increment;

        private void OnIncrementClick(object? sender, RoutedEventArgs e) =>
            Value = GoesRound && Value >= Top ? Minimum : Value + Increment;

        private void OnValueButtonClick(object? sender, RoutedEventArgs e)
        {
            // A list of names, such as the stakes, is only stepped through.
            if (ReadOnly)
                return;

            ValueEdit.Text = ValueText.Text;
            IsEditing = true;
            ValueEdit.Focus();
            ValueEdit.SelectAll();
        }

        private void OnValueEditLostFocus(object? sender, RoutedEventArgs e) => TakeTypedValue();

        private void OnValueEditKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key is not (Key.Enter or Key.Escape))
                return;

            if (e.Key == Key.Enter)
                TakeTypedValue();
            IsEditing = false;
            e.Handled = true;
        }

        /// <summary>Anything but a number, or "Auto" where that is allowed, leaves the value as it was.</summary>
        private void TakeTypedValue()
        {
            if (!IsEditing)
                return;

            var typed = ValueEdit.Text?.Trim();
            if (AllowAuto && string.Equals(typed, "Auto", StringComparison.OrdinalIgnoreCase))
                Value = -1;
            else if (long.TryParse(typed, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out var number))
                Value = (int)Math.Clamp(number, Minimum, Top);
            IsEditing = false;
        }
    }
}
