using SkiaSharp;

namespace BalatroSeedOracle.Helpers;

/// <summary>
/// The visualizer's color choices, in the order the settings screen lists them. The live
/// background and saved presets both read this, so an index means one color everywhere.
/// </summary>
public static class VisualizerColors
{
    /// <summary>No color picked: the dark background.</summary>
    public const int None = 8;

    public static SKColor FromIndex(int? index) =>
        (index ?? None) switch
        {
            0 => new SKColor(255, 76, 64), // Red (Balatro Red)
            1 => new SKColor(255, 165, 0), // Orange
            2 => new SKColor(255, 215, 0), // Yellow (Gold)
            3 => new SKColor(0, 255, 127), // Green (Spring Green)
            4 => new SKColor(0, 147, 255), // Blue (Balatro Blue)
            5 => new SKColor(147, 51, 234), // Purple
            6 => new SKColor(139, 69, 19), // Brown (Saddle Brown)
            7 => new SKColor(255, 255, 255), // White
            None => new SKColor(30, 43, 45), // Dark background
            _ => new SKColor(255, 76, 64),
        };
}
