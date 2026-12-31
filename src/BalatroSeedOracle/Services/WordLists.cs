using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Motely;

namespace BalatroSeedOracle.Services;

/// <summary>Lists of seeds to search, one per line, as text files under WordLists/.</summary>
public static class WordLists
{
    public const string Dir = "WordLists";

    /// <summary>The names of the lists there are, sorted.</summary>
    public static IReadOnlyList<string> Names(string dir = Dir) =>
        Directory.Exists(dir)
            ?
            [
                .. Directory
                    .EnumerateFiles(dir)
                    .Where(f => f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    .Select(f => Path.GetFileName(f))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase),
            ]
            : [];

    /// <summary>
    /// The seeds in a list, each once, spelled as the game reads them (upper case, 0 as O). Blank
    /// lines and # comments are passed over; <paramref name="skipped"/> counts the lines that
    /// can't be a seed, such as words over 8 letters.
    /// </summary>
    public static string[] ReadSeeds(string path, out int skipped)
    {
        skipped = 0;
        var seeds = new List<string>();
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;
            if (CliSearchMode.TryNormalizeSeed(line, out var seed) && seed.Length > 0)
                seeds.Add(seed);
            else
                skipped++;
        }
        return [.. seeds.Distinct()];
    }
}
