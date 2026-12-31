using System;
using System.Globalization;
using System.Linq;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;

namespace BalatroSeedOracle.Converters
{
    /// <summary>
    /// Converts a ShopItemModel to its sprite image
    /// </summary>
    public class ShopItemSpriteConverter : IValueConverter
    {
        public object? Convert(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            if (value is not ShopItemModel item)
                return null;

            try
            {
                var spriteService = ServiceHelper.GetRequiredService<SpriteService>();
                return item.TypeCategory switch
                {
                    Motely.Enums.MotelyItemTypeCategory.Joker => spriteService.GetJokerImage(
                        item.SpriteKey
                    ),
                    Motely.Enums.MotelyItemTypeCategory.TarotCard => spriteService.GetTarotImage(
                        item.SpriteKey
                    ),
                    Motely.Enums.MotelyItemTypeCategory.PlanetCard => spriteService.GetPlanetCardImage(
                        item.SpriteKey
                    ),
                    Motely.Enums.MotelyItemTypeCategory.SpectralCard => spriteService.GetSpectralImage(
                        item.SpriteKey
                    ),
                    _ => null,
                };
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "ShopItemSpriteConverter",
                    $"Failed to get sprite for '{item.SpriteKey}' (ItemName: {item.ItemName}, Type: {item.TypeCategory}): {ex.Message}"
                );
                return null;
            }
        }

        public object ConvertBack(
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
    /// Converts a BoosterPackModel to its sprite image
    /// </summary>
    public class BoosterPackSpriteConverter : IValueConverter
    {
        public object? Convert(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            if (value is not BoosterPackModel pack)
                return null;

            try
            {
                var spriteService = ServiceHelper.GetRequiredService<SpriteService>();
                return spriteService.GetBoosterImage(pack.PackSpriteKey);
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "BoosterPackSpriteConverter",
                    $"Failed to get booster sprite for '{pack.PackSpriteKey}': {ex.Message}"
                );
                return null;
            }
        }

        public object ConvertBack(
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
    /// Converts a TagModel to its sprite image
    /// </summary>
    public class TagSpriteConverter : IValueConverter
    {
        public object? Convert(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            if (value is not TagModel tag)
                return null;

            try
            {
                var spriteService = ServiceHelper.GetRequiredService<SpriteService>();
                return spriteService.GetTagImage(tag.TagSpriteKey);
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "TagSpriteConverter",
                    $"Failed to get tag sprite for '{tag.TagSpriteKey}': {ex.Message}"
                );
                return null;
            }
        }

        public object ConvertBack(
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
    /// Converts an item type string to its sprite image
    /// </summary>
    public class ItemTypeToSpriteConverter : IValueConverter
    {
        public object? Convert(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            if (value is not string itemType || string.IsNullOrEmpty(itemType))
                return null;

            try
            {
                var spriteService = ServiceHelper.GetRequiredService<SpriteService>();
                return spriteService.GetItemImage(itemType);
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "ItemTypeToSpriteConverter",
                    $"Failed to get item sprite for type '{itemType}': {ex.Message}"
                );
                return null;
            }
        }

        public object ConvertBack(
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
    /// Converts a MotelyBossBlind enum to its sprite image
    /// </summary>
    public class BossSpriteConverter : IValueConverter
    {
        public object? Convert(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            if (value == null)
                return null;

            try
            {
                var spriteService = ServiceHelper.GetRequiredService<SpriteService>();
                var bossName = value.ToString();
                if (string.IsNullOrEmpty(bossName))
                    return null;

                return spriteService.GetBossImage(bossName);
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "BossSpriteConverter",
                    $"Failed to get boss sprite for '{value}': {ex.Message}"
                );
                return null;
            }
        }

        public object ConvertBack(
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
    /// Converts a MotelyVoucher enum to its sprite image
    /// </summary>
    public class VoucherSpriteConverter : IValueConverter
    {
        public object? Convert(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            if (value == null)
                return null;

            try
            {
                var spriteService = ServiceHelper.GetRequiredService<SpriteService>();
                var voucherName = value.ToString();
                if (string.IsNullOrEmpty(voucherName) || voucherName == "None")
                    return null;

                return spriteService.GetVoucherImage(voucherName);
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "VoucherSpriteConverter",
                    $"Failed to get voucher sprite for '{value}': {ex.Message}"
                );
                return null;
            }
        }

        public object ConvertBack(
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
    /// Converts an edition string to its sprite image (OVERLAY ONLY, not composite)
    /// </summary>
    public class EditionSpriteConverter : IValueConverter
    {
        public static readonly EditionSpriteConverter Instance = new();

        public object? Convert(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            var edition = parameter as string ?? value as string;
            if (string.IsNullOrEmpty(edition))
                return null;

            try
            {
                var spriteService = ServiceHelper.GetRequiredService<SpriteService>();
                // Get JUST the edition overlay image (foil/holo/poly/negative), NOT the composite
                return spriteService.GetEditionImage(edition);
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "EditionSpriteConverter",
                    $"Failed to get edition sprite for '{edition}': {ex.Message}"
                );
                return null;
            }
        }

        public object ConvertBack(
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
    /// Converts a sticker string to its sprite image (Joker with sticker overlay)
    /// </summary>
    public class StickerSpriteConverter : IValueConverter
    {
        public static readonly StickerSpriteConverter Instance = new();

        public object? Convert(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            var sticker = parameter as string ?? value as string;
            if (string.IsNullOrEmpty(sticker))
                return null;

            try
            {
                var spriteService = ServiceHelper.GetRequiredService<SpriteService>();
                // Return composite image of Joker with sticker overlay
                return spriteService.GetJokerWithStickerImage(sticker);
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "StickerSpriteConverter",
                    $"Failed to get sticker sprite for '{sticker}': {ex.Message}"
                );
                return null;
            }
        }

        public object ConvertBack(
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
    /// Converts a seal string to its sprite image
    /// </summary>
    public class SealSpriteConverter : IValueConverter
    {
        public static readonly SealSpriteConverter Instance = new();

        public object? Convert(
            object? value,
            Type targetType,
            object? parameter,
            CultureInfo culture
        )
        {
            var seal = parameter as string ?? value as string;
            if (
                string.IsNullOrEmpty(seal)
                || seal.Equals("None", StringComparison.OrdinalIgnoreCase)
            )
                return null;

            try
            {
                var spriteService = ServiceHelper.GetRequiredService<SpriteService>();
                return spriteService.GetSealImage(seal);
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "SealSpriteConverter",
                    $"Failed to get seal sprite for '{seal}': {ex.Message}"
                );
                return null;
            }
        }

        public object ConvertBack(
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
