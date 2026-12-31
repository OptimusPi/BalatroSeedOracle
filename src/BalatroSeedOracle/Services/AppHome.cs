using System;
using System.IO;
using System.Linq;

namespace BalatroSeedOracle.Services;

/// <summary>
/// The directory the app's relative data folders (YAMLFilters/, SearchResults/, Seeds/ …) live
/// in. They are all opened relative to the current directory, so a launch from a shortcut or a
/// double-clicked exe (current directory = the exe's folder) used to show an empty filter list
/// while the filters sat in the repo root. <see cref="Enter"/> picks the home once, at startup.
/// </summary>
public static class AppHome
{
    /// <summary>Set to a directory to use it as the home, whatever the launch directory.</summary>
    public const string OverrideEnvironmentVariable = "BSO_HOME";

    /// <summary>The folder that marks a home when it holds at least one filter. Its presence alone
    /// is no mark: App creates an empty one wherever it starts.</summary>
    public const string MarkerFolder = "YAMLFilters";

    /// <summary>The read-only filters published beside the exe; its presence marks an installed copy.</summary>
    public const string StarterFolder = "StarterFilters";

    /// <summary>
    /// Makes the home the current directory: <c>BSO_HOME</c> when set; else the current
    /// directory when its YAMLFilters/ holds filters; else the nearest folder at or above the
    /// exe's whose YAMLFilters/ does; else, for an installed copy or a current directory that
    /// can't be written, the user's data directory (given the starter filters on first run);
    /// else the current directory, unchanged.
    /// </summary>
    /// <returns>The home directory.</returns>
    public static string Enter() =>
        Enter(Environment.CurrentDirectory, AppContext.BaseDirectory, AppDataPaths.Root);

    /// <summary><see cref="Enter()"/> with the starting points given, for tests.</summary>
    public static string Enter(string currentDirectory, string exeDirectory, string userDirectory)
    {
        var home = Resolve(
            Environment.GetEnvironmentVariable(OverrideEnvironmentVariable),
            currentDirectory,
            exeDirectory,
            userDirectory
        );
        if (string.Equals(home, userDirectory, StringComparison.Ordinal))
            PrepareUserHome(userDirectory, exeDirectory);
        if (!string.Equals(Path.GetFullPath(home), Path.GetFullPath(currentDirectory), StringComparison.OrdinalIgnoreCase))
            Environment.CurrentDirectory = home;
        return home;
    }

    /// <summary>The home, without changing anything.</summary>
    public static string Resolve(string? overrideDirectory, string currentDirectory, string exeDirectory, string userDirectory)
    {
        if (!string.IsNullOrWhiteSpace(overrideDirectory) && Directory.Exists(overrideDirectory))
            return overrideDirectory;
        if (HoldsFilters(currentDirectory))
            return currentDirectory;
        for (var dir = new DirectoryInfo(exeDirectory); dir is not null; dir = dir.Parent)
            if (HoldsFilters(dir.FullName))
                return dir.FullName;
        if (Directory.Exists(Path.Combine(exeDirectory, StarterFolder)) || !CanWrite(currentDirectory))
            return userDirectory;
        return currentDirectory;
    }

    /// <summary>
    /// Creates the user's home and, the first time only, copies the starter filters into it. An
    /// existing YAMLFilters/ is never touched, so edits and deletions survive an update.
    /// </summary>
    public static void PrepareUserHome(string userDirectory, string exeDirectory)
    {
        var filters = Path.Combine(userDirectory, MarkerFolder);
        if (Directory.Exists(filters))
            return;
        Directory.CreateDirectory(filters);
        var starters = Path.Combine(exeDirectory, StarterFolder);
        if (!Directory.Exists(starters))
            return;
        foreach (var file in Directory.EnumerateFiles(starters))
            File.Copy(file, Path.Combine(filters, Path.GetFileName(file)));
    }

    private static bool CanWrite(string directory)
    {
        try
        {
            using var probe = new FileStream(
                Path.Combine(directory, $".bso-{Guid.NewGuid():N}.tmp"),
                FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool HoldsFilters(string directory)
    {
        return Directory.Exists(directory)
            && Directory.EnumerateDirectories(directory)
                .Where(d => string.Equals(Path.GetFileName(d), MarkerFolder, StringComparison.OrdinalIgnoreCase))
                .SelectMany(Directory.EnumerateFiles)
                .Any(f =>
                    f.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
                    || f.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)
                    || f.EndsWith(".jaml", StringComparison.OrdinalIgnoreCase));
    }
}
