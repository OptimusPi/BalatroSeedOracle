using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;

namespace BalatroSeedOracle.Helpers;

public static class ClipboardHelper
{
    /// <summary>Put text on the clipboard. Returns null when it is there, else why it isn't.</summary>
    public static async Task<string?> CopyAsync(string text)
    {
        try
        {
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow.Clipboard: { } clipboard })
                return "the clipboard isn't available";
            await clipboard.SetTextAsync(text);
            return null;
        }
        catch (Exception ex)
        {
            // Another program can be holding the clipboard.
            DebugLogger.LogError(nameof(ClipboardHelper), $"Copy failed: {ex}");
            return ex.Message;
        }
    }
}
