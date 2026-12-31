using System.Runtime.CompilerServices;
using BalatroSeedOracle.Services;

namespace BalatroSeedOracle.Tests;

/// <summary>
/// Redirects the app data directory (favorites, profile, logs) and the run directory (filters,
/// search results) to a throwaway temp folder before any test runs, so no test can ever touch
/// the real %APPDATA%\BalatroSeedOracle or leave files for the next run to trip on.
/// </summary>
internal static class TestDataRoot
{
    public static string Root { get; private set; } = "";

    [ModuleInitializer]
    internal static void Initialize()
    {
        Root = Path.Combine(Path.GetTempPath(), "bso-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        AppDataPaths.SetRootOverride(Root);
        // Filters and search results go in the run folder: the app saves them there by itself, and
        // left in the build output they would be taken for the shipped filters on the next run.
        Environment.CurrentDirectory = Directory.CreateDirectory(Path.Combine(Root, "Run")).FullName;
        Directory.CreateDirectory("SearchResults");
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                Environment.CurrentDirectory = AppContext.BaseDirectory; // Windows keeps a folder in use
                Directory.Delete(Root, recursive: true);
            }
            catch
            {
                // Temp cleanup is best effort (log file may still be open).
            }
        };
    }

    /// <summary>A fresh empty directory under the test root.</summary>
    public static string NewDir()
    {
        var dir = Path.Combine(Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }
}
