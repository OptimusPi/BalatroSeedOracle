using Avalonia.Media;

namespace BalatroSeedOracle.Helpers;

/// <summary>Text settings for the app's pixel font.</summary>
public static class PixelText
{
    /// <summary>
    /// Shorten text that doesn't fit, ending in three dots. The built-in trimming ends in the
    /// single "…" character, which the font doesn't have: it drew an empty box.
    /// </summary>
    public static TextTrimming Ellipsis { get; } = new TextTrailingTrimming("...", false);
}
