using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using BalatroSeedOracle.Json;
using BalatroSeedOracle.Models;

namespace BalatroSeedOracle.Helpers;

/// <summary>
/// Visualizer preset persistence: one JSON file per preset in VisualizerPresets/.
/// The format is the plain <see cref="VisualizerPreset"/> JSON (no versioning needed today);
/// unreadable files are skipped and logged, and saves are atomic.
/// </summary>
public static class PresetHelper
{
    /// <summary>Where presets live, relative to the app's home. Tests point this at a temp dir.</summary>
    public static string PresetDir { get; set; } = "VisualizerPresets";

    public static List<VisualizerPreset> LoadAllPresets()
    {
        var presets = new List<VisualizerPreset>();
        try
        {
            if (Directory.Exists(PresetDir))
            {
                foreach (var path in Directory.EnumerateFiles(PresetDir, "*.json"))
                {
                    try
                    {
                        var preset = JsonSerializer.Deserialize(
                            File.ReadAllText(path),
                            BsoJsonSerializerContext.Default.VisualizerPreset
                        );
                        if (preset is not null)
                        {
                            preset.FilePath = path;
                            presets.Add(preset);
                        }
                    }
                    catch (Exception ex)
                    {
                        DebugLogger.LogError(nameof(PresetHelper), $"Skipping {path}: {ex.Message}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            DebugLogger.LogError(nameof(PresetHelper), $"LoadAllPresets failed: {ex.Message}");
        }
        return presets;
    }

    public static bool PresetNameExists(string presetName) =>
        LoadAllPresets().Exists(p => string.Equals(p.Name, presetName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Save a new preset. What a file name can't hold is left out of it, so two names can come to
    /// the same one: the later preset then gets a number.
    /// </summary>
    public static bool SavePreset(VisualizerPreset preset)
    {
        try
        {
            Directory.CreateDirectory(PresetDir);
            var safe = string.Concat(
                (preset.Name ?? "preset").Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)
            );
            if (safe.Length == 0)
                safe = "preset";
            var json = JsonSerializer.Serialize(preset, BsoJsonSerializerContext.Default.VisualizerPreset);
            var path = Path.Combine(PresetDir, $"{safe}.json");
            for (var n = 2; File.Exists(path); n++)
                path = Path.Combine(PresetDir, $"{safe} ({n}).json");
            JsonFileStore.WriteAllTextAtomic(path, json);
            preset.FilePath = path;
            return true;
        }
        catch (Exception ex)
        {
            DebugLogger.LogError(nameof(PresetHelper), $"SavePreset failed: {ex.Message}");
            return false;
        }
    }

    public static bool DeletePreset(VisualizerPreset preset)
    {
        try
        {
            if (File.Exists(preset.FilePath))
                File.Delete(preset.FilePath);
            return true;
        }
        catch (Exception ex)
        {
            DebugLogger.LogError(nameof(PresetHelper), $"DeletePreset failed: {ex.Message}");
            return false;
        }
    }
}
