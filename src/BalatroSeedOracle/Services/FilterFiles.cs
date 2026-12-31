using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Motely.Filters;

namespace BalatroSeedOracle.Services;

/// <summary>
/// Filter file locations and load/save: everything under YAMLFilters/ in the run directory
/// (created at startup by App, same convention as Motely.CLI), one file per filter. A JAML
/// filter is .yaml, .yml or .jaml, as the engine reads them; new filters are written .yaml.
/// Saves are atomic (temp file + move) so a crash mid-save never leaves a truncated filter.
/// </summary>
public static class FilterFiles
{
    /// <summary>The run-directory filter folder (created at startup by App).</summary>
    public static string Dir =>
        Directory.Exists("YAMLFilters") ? "YAMLFilters"
        : Directory.Exists("YamlFilters") ? "YamlFilters"
        : "YAMLFilters";

    /// <summary>The extensions a JAML filter is written in; the first is the one new filters get.</summary>
    public static readonly string[] Extensions = [".yaml", ".yml", ".jaml"];

    /// <summary>File-picker patterns for <see cref="Extensions"/>.</summary>
    public static readonly string[] PickerPatterns = [.. Extensions.Select(e => "*" + e)];

    /// <summary>True when the path has a filter extension.</summary>
    public static bool IsFilterFile(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Resolve a filter name or id to its path inside <see cref="Dir"/>: the existing file
    /// whatever its extension (.yaml, .yml, .jaml), else the .yaml path a new filter would get.
    /// </summary>
    public static string Resolve(string filterName, string? directory = null)
    {
        directory ??= Dir;
        var safe = string.Concat(
            (filterName ?? string.Empty).Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)
        ).Trim();
        if (safe.Length == 0)
            safe = "filter";
        if (IsFilterFile(safe))
            return Path.Combine(directory, safe);
        foreach (var extension in Extensions)
        {
            var existing = Path.Combine(directory, safe + extension);
            if (File.Exists(existing))
                return existing;
        }
        return Path.Combine(directory, safe + Extensions[0]);
    }

    /// <summary>
    /// Where a filter that has no file yet goes: its name, or "name (2)" and so on when that is
    /// taken, so a new filter never replaces one that only shares its name.
    /// </summary>
    public static string ResolveNew(string filterName, string? directory = null) =>
        Numbered(filterName, directory).First(path => !File.Exists(path));

    /// <summary>The paths a name can have: "name", "name (2)", "name (3)", …</summary>
    private static IEnumerable<string> Numbered(string filterName, string? directory)
    {
        var name = IsFilterFile(filterName) ? Path.GetFileNameWithoutExtension(filterName) : filterName;
        for (int n = 1; ; n++)
            yield return Resolve(n == 1 ? name : $"{name} ({n})", directory);
    }

    /// <summary>
    /// Add a filter someone shared: its text goes in as written, comments included. Returns the
    /// file it is in (the existing one when the same text was imported before), or null and the
    /// reason when it doesn't load or can't be written.
    /// </summary>
    public static string? Import(string text, string fileName, out string? error, string? directory = null)
    {
        if (!JamlConfigLoader.TryLoad(text, out var config, out error) || config is null)
        {
            error ??= "Unknown error";
            return null;
        }
        try
        {
            var name = string.IsNullOrWhiteSpace(config.Name) ? Path.GetFileNameWithoutExtension(fileName) : config.Name;
            Directory.CreateDirectory(directory ?? Dir);
            var path = Numbered(name, directory).First(p => !File.Exists(p) || File.ReadAllText(p) == text);
            if (!File.Exists(path))
                Helpers.JsonFileStore.WriteAllTextAtomic(path, text);
            error = null;
            return path;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>Start an empty filter with this name; null when it can't be written.</summary>
    public static string? CreateNew(string name, string author, string? directory = null)
    {
        var path = ResolveNew(name, directory);
        var config = new JamlConfig
        {
            Name = name,
            Description = "Created with visual filter builder",
            Author = author,
            Must = [],
            Should = [],
            MustNot = [],
        };
        return Save(config, path) ? path : null;
    }

    /// <summary>Load and parse a filter file; null + message when it cannot be read.</summary>
    public static JamlConfig? Load(string path, out string? error)
    {
        try
        {
            error = null;
            return JamlConfigLoader.FromFile(path);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>What a filter is called: its name, or its file's when it has none or doesn't load.</summary>
    public static string NameOf(string path) =>
        Load(path, out _)?.Name is { } name && !string.IsNullOrWhiteSpace(name) ? name : Path.GetFileNameWithoutExtension(path);

    /// <summary>Serialize and write a filter; true on success.</summary>
    public static bool Save(JamlConfig config, string filePath) =>
        SaveText(() => Helpers.JamlConfigText.ToJaml(config), filePath);

    /// <summary>
    /// Write the filter in <paramref name="source"/> to <paramref name="target"/> (the same file, to
    /// rename it) under another name. Only the name changes: comments and layout stay as written.
    /// </summary>
    public static bool SaveAs(string source, JamlConfig config, string name, string target) =>
        SaveText(() => WithName(File.ReadAllText(source), config, name), target);

    /// <summary>The filter's text with another name; <paramref name="config"/> is what the text loads as.</summary>
    public static string WithName(string text, JamlConfig config, string name)
    {
        var wanted = Helpers.JamlConfigText.ToJaml(config with { Name = name });
        // Written by the engine, so quoted where the name needs it.
        var line = Helpers.JamlConfigText.ToJaml(new JamlConfig { Name = name })
            .Split('\n').Select(l => l.TrimEnd('\r')).First(l => l.StartsWith("name:", StringComparison.Ordinal));

        var old = System.Text.RegularExpressions.Regex.Match(text, @"^name[ \t]*:[^\r\n]*", System.Text.RegularExpressions.RegexOptions.Multiline);
        // Without a name: before the first line that is neither a comment nor empty.
        var first = System.Text.RegularExpressions.Regex.Match(text, @"^(?!---)[^\s#]", System.Text.RegularExpressions.RegexOptions.Multiline);
        var renamed =
            old.Success ? text[..old.Index] + line + text[(old.Index + old.Length)..]
            : first.Success ? text[..first.Index] + line + Environment.NewLine + text[first.Index..]
            : wanted;

        // A name written some other way (over several lines, say): the whole filter is written anew.
        return JamlConfigLoader.TryLoad(renamed, out var loaded, out _)
            && loaded is not null
            && Helpers.JamlConfigText.ToJaml(loaded) == wanted
                ? renamed
                : wanted;
    }

    /// <summary>Write a filter's text; true on success. The one it replaces goes to the history.</summary>
    public static bool SaveText(Func<string> text, string filePath)
    {
        try
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            var contents = text();
            KeepHistory(filePath);
            Helpers.JsonFileStore.WriteAllTextAtomic(filePath, contents);
            return true;
        }
        catch (Exception ex)
        {
            Helpers.DebugLogger.LogError(nameof(FilterFiles), $"Save failed for {filePath}: {ex.Message}");
            return false;
        }
    }

    /// <summary>All filter file paths in <see cref="Dir"/>, sorted for stable UI lists.</summary>
    public static List<string> List()
    {
        try
        {
            return Directory.Exists(Dir)
                ? Directory.EnumerateFiles(Dir).Where(IsFilterFile).OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToList()
                : [];
        }
        catch (Exception ex)
        {
            Helpers.DebugLogger.LogError(nameof(FilterFiles), $"List failed: {ex.Message}");
            return [];
        }
    }

    /// <summary>Copies kept per filter in <c>.history/</c>, newest first.</summary>
    public const int HistoryDepth = 10;

    /// <summary>
    /// Before a save replaces a filter, copy it to <c>.history/&lt;file&gt;.&lt;timestamp&gt;</c> beside it
    /// (not a filter extension, so it's never listed), keeping the newest <see cref="HistoryDepth"/>.
    /// A save that loses something — a builder that can't carry a clause's antes, a wrong file —
    /// can then be undone by copying the file back.
    /// </summary>
    public static void KeepHistory(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
                return;
            var history = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(filePath))!, ".history");
            Directory.CreateDirectory(history);
            var name = Path.GetFileName(filePath);
            File.Copy(filePath, Path.Combine(history, $"{name}.{DateTime.Now:yyyyMMdd-HHmmss-fff}"), overwrite: true);
            foreach (var old in Directory.EnumerateFiles(history, name + ".*").OrderByDescending(f => f, StringComparer.Ordinal).Skip(HistoryDepth))
                File.Delete(old);
        }
        catch (Exception ex)
        {
            Helpers.DebugLogger.LogWarning(nameof(FilterFiles), $"Could not keep a copy of {filePath}: {ex.Message}");
        }
    }

    /// <summary>Delete a filter file when it exists.</summary>
    public static bool Delete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex)
        {
            Helpers.DebugLogger.LogError(nameof(FilterFiles), $"Delete failed for {path}: {ex.Message}");
            return false;
        }
    }
}
