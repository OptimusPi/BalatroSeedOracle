using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Data.Converters;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using Motely;

namespace BalatroSeedOracle.Converters
{
    /// <summary>
    /// Converts an item name string to a formatted display string using FormatUtils.FormatItem().
    /// Supports ItemConfig, string, and handles Edition/Stickers/Seal/Enhancement formatting.
    /// </summary>
    public class ItemNameToFormattedStringConverter : IValueConverter
    {
        public object? Convert(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            return value switch
            {
                ItemConfig config => config.ToString(),
                string str => FormatUtils.FormatDisplayName(str),
                _ => value?.ToString() ?? "",
            };
        }

        public object? ConvertBack(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            throw new NotSupportedException("One-way binding only");
        }
    }

    /// <summary>
    /// Formats a list of ante integers into a human-readable range string.
    /// Examples: [1] -> "1", [1,2,3] -> "1-3", [1,2,3,5,8] -> "1-3, 5, 8"
    /// Supports ItemConfig, List<int>, and int[] types.
    /// </summary>
    public class AntesFormatterConverter : IValueConverter
    {
        public object? Convert(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            List<int>? antes = value switch
            {
                ItemConfig config => config.Antes,
                List<int> list => list,
                int[] array => array.ToList(),
                _ => null,
            };

            if (antes == null || antes.Count == 0)
                return "Any";

            return NumberList.Format(antes);
        }

        public object? ConvertBack(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            throw new NotSupportedException("One-way binding only");
        }
    }
}
