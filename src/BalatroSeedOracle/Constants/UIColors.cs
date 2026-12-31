using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace BalatroSeedOracle.Constants
{
    /// <summary>
    /// Color constants matching App.axaml StaticResource definitions.
    /// Use these instead of magic color strings to maintain consistency.
    /// </summary>
    public static class UIColors
    {
        // Primary Colors
        public const string Red = "#ff4c40";
        public const string Blue = "#0093ff";
        public const string Orange = "#ff9800";
        public const string Gold = "#eac058";

        public const string LightTextGrey = "#bfc7d5";
 // Also used as VeryDarkGrey

 // Gold for info/stats

        // Status lines on the dark panels. The system Green (#008000) and Gray (#808080) are
        // too dark to read there, so these come from the app's own palette.
        public const string BrightGreen = "#35bd86";
        public static readonly IBrush StatusGood = new ImmutableSolidColorBrush(Color.Parse(BrightGreen));
        public static readonly IBrush StatusBad = new ImmutableSolidColorBrush(Color.Parse(Red));
        public static readonly IBrush StatusWarn = new ImmutableSolidColorBrush(Color.Parse(Orange));
        public static readonly IBrush StatusIdle = new ImmutableSolidColorBrush(Color.Parse(LightTextGrey));
    }
}
