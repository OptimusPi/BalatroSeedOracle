using System.Collections.Generic;
using System.Linq;

namespace BalatroSeedOracle.Helpers;

/// <summary>Slot numbers as people write them: "0-3, 5" for 0, 1, 2, 3 and 5.</summary>
public static class NumberList
{
    private const int Largest = 9999;

    public static string Format(IEnumerable<int> numbers)
    {
        var parts = new List<string>();
        var sorted = numbers.Distinct().Order().ToArray();
        for (var i = 0; i < sorted.Length; )
        {
            var end = i;
            while (end + 1 < sorted.Length && sorted[end + 1] == sorted[end] + 1)
                end++;
            parts.Add(end == i ? $"{sorted[i]}" : $"{sorted[i]}-{sorted[end]}");
            i = end + 1;
        }
        return string.Join(", ", parts);
    }

    /// <summary>Read a list; blank is an empty one. False when it isn't numbers and ranges.</summary>
    public static bool TryParse(string? text, out int[] numbers)
    {
        var found = new SortedSet<int>();
        numbers = [];
        foreach (var part in (text ?? "").Split([',', ' '], System.StringSplitOptions.RemoveEmptyEntries))
        {
            var ends = part.Split('-');
            if (ends.Length > 2 || !TryNumber(ends[0], out var first) || !TryNumber(ends[^1], out var last) || last < first)
                return false;
            for (var n = first; n <= last; n++)
                found.Add(n);
        }
        numbers = [.. found];
        return true;
    }

    private static bool TryNumber(string text, out int number) =>
        int.TryParse(text, System.Globalization.NumberStyles.None, null, out number) && number <= Largest;
}
