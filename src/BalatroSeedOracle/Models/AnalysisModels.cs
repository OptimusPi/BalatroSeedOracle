using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using BalatroSeedOracle.Analysis;
using Motely;
using Motely.Enums;

namespace BalatroSeedOracle.Models;

/// <summary>Tabs of the Analyze modal.</summary>
public enum AnalyzeModalTab
{
    Settings,
    Analyzer,
}

/// <summary>
/// UI model for one analyzed seed: header info plus per-ante breakdowns.
/// </summary>
public class SeedAnalysisModel
{
    public string Seed { get; set; } = string.Empty;

    public MotelyDeck Deck { get; set; }

    public MotelyStake Stake { get; set; }

    public string? Error { get; set; }

    /// <summary>
    /// IList so both <see cref="System.Collections.ObjectModel.ObservableCollection{T}"/>
    /// (live analysis) and plain lists (re-mapped snapshots) can be assigned.
    /// </summary>
    public IList<AnteAnalysisModel> Antes { get; set; } = new List<AnteAnalysisModel>();

    public string DeckStakeText => $"{Deck} Deck — {Stake} Stake";
}

/// <summary>UI model for one ante of an analyzed seed.</summary>
public class AnteAnalysisModel
{
    public int AnteNumber { get; set; }

    public string AnteTitle => $"Ante {AnteNumber}";

    public MotelyBossBlind Boss { get; set; }

    public string BossName => FormatUtils.FormatBoss(Boss);

    public MotelyVoucher Voucher { get; set; }

    public bool HasVoucher => Voucher.ToString() != "None";

    /// <summary>A search takes a voucher as bought and this screen doesn't, which only shows for
    /// the two that send the run back an ante.</summary>
    public bool SearchDiffers => Voucher is MotelyVoucher.Hieroglyph or MotelyVoucher.Petroglyph;

    public string VoucherName => HasVoucher ? FormatUtils.FormatVoucher(Voucher) : string.Empty;

    public TagModel SmallBlindTag { get; set; } = new();

    public TagModel BigBlindTag { get; set; } = new();

    public IList<ShopItemModel> ShopItems { get; } = new List<ShopItemModel>();

    public IList<BoosterPackModel> BoosterPacks { get; } = new List<BoosterPackModel>();

    public bool HasShopItems => ShopItems.Count > 0;

    public bool HasBoosterPacks => BoosterPacks.Count > 0;

    public string ShopItemsCountText => ShopItems.Count == 1 ? "1 shop item" : $"{ShopItems.Count} shop items";

    /// <summary>What the engine found in one ante, ready to show.</summary>
    public static AnteAnalysisModel From(MotelyAnteAnalysis ante)
    {
        var model = new AnteAnalysisModel
        {
            AnteNumber = ante.Ante,
            Boss = ante.Boss,
            Voucher = ante.Voucher,
            SmallBlindTag = new TagModel { BlindType = "Small Blind", Tag = ante.SmallBlindTag },
            BigBlindTag = new TagModel { BlindType = "Big Blind", Tag = ante.BigBlindTag },
        };

        foreach (var item in ante.ShopQueue)
            model.ShopItems.Add(
                new ShopItemModel
                {
                    TypeCategory = item.TypeCategory,
                    ItemType = item.Type,
                    Edition = item.Edition,
                }
            );

        foreach (var pack in ante.Packs)
        {
            var packModel = new BoosterPackModel { Pack = pack.Type };
            packModel.Items.AddRange(pack.Items.Select(item => item.Name));
            model.BoosterPacks.Add(packModel);
        }

        return model;
    }
}

/// <summary>UI model for a skip tag (small/big blind).</summary>
public class TagModel
{
    /// <summary>"Small Blind" / "Big Blind" — which blind this tag came from.</summary>
    public string BlindType { get; set; } = string.Empty;

    public MotelyTag Tag { get; set; }

    public string TagName => FormatUtils.FormatTag(Tag);

    public string TagSpriteKey => Tag.ToString();
}

/// <summary>UI model for one shop queue entry.</summary>
public class ShopItemModel
{
    public MotelyItemTypeCategory TypeCategory { get; set; }

    public MotelyItemType ItemType { get; set; }

    public MotelyItemEdition Edition { get; set; }

    public string ItemName => ItemType.ToString();

    /// <summary>The name as the game writes it, edition first: "Negative Oops! All 6s".</summary>
    public string DisplayName => $"{EditionName} {BalatroData.GetDisplayNameFromSprite(ItemName)}".TrimStart();

    /// <summary>Sprite lookup key (engine enum name, e.g. "Joker4").</summary>
    public string SpriteKey => ItemType.ToString();

    public bool HasEdition => Edition.ToString() != "None";

    public string EditionName => HasEdition ? Edition.ToString() : string.Empty;

    /// <summary>
    /// Text color for the edition label, from the app palette (App.axaml): Foil = blue (chips),
    /// Holographic = red (mult), Polychrome = purple, Negative = bright silver (readable on the dark item boxes). Fixed brushes, not
    /// resource lookups, because this model is built off the visual tree.
    /// </summary>
    public IBrush EditionColor =>
        Edition switch
        {
            MotelyItemEdition.Foil => FoilBrush,
            MotelyItemEdition.Holographic => HolographicBrush,
            MotelyItemEdition.Polychrome => PolychromeBrush,
            MotelyItemEdition.Negative => NegativeBrush,
            _ => Brushes.White,
        };

    private static readonly IBrush FoilBrush = new SolidColorBrush(Color.Parse("#0093ff")).ToImmutable();
    private static readonly IBrush HolographicBrush = new SolidColorBrush(Color.Parse("#ff4c40")).ToImmutable();
    private static readonly IBrush PolychromeBrush = new SolidColorBrush(Color.Parse("#7d60e0")).ToImmutable();
    private static readonly IBrush NegativeBrush = new SolidColorBrush(Color.Parse("#b9c2d2")).ToImmutable();
}

/// <summary>UI model for one booster pack of an ante.</summary>
public class BoosterPackModel
{
    public MotelyBoosterPack Pack { get; set; }

    /// <summary>Size and kind, as the game writes it: "Jumbo Arcana Pack".</summary>
    public string PackName => FormatUtils.FormatPackName(Pack);

    public string PackSpriteKey => PackName;

    public List<string> Items { get; } = new();

    public bool HasItems => Items.Count > 0;

    public string ItemsText => string.Join(", ", Items);
}
