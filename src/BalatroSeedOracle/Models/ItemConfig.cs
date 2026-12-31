using System;
using System.Collections.Generic;
using System.Linq;
using Motely;

namespace BalatroSeedOracle.Models
{
    public class ItemConfig
    {
        public string ItemKey { get; set; } = "";
        public string ItemType { get; set; } = ""; // Joker, Tag, Voucher, etc
        public string ItemName { get; set; } = ""; // Display name

        public List<int>? Antes { get; set; }

        public string? Edition { get; set; }

        public string? Seal { get; set; } // Red, Blue, Gold, Purple

        public string? Enhancement { get; set; } // Bonus, Mult, Wild, Glass, Steel, Stone, Lucky

        public string? Rank { get; set; } // For playing cards

        public string? Suit { get; set; } // For playing cards

        public int Score { get; set; } = 1; // Score for should clauses

        public object? Sources { get; set; }

        public string? Label { get; set; }

        public List<string>? Stickers { get; set; } // "eternal", "perishable", "rental"

        public int? Min { get; set; } // Minimum count required (for Must items)

        public List<int>? ShopSlots { get; set; } // Shop slot positions

        public bool IsSoulJoker { get; set; } // For SoulJoker type

        public List<string>? Values { get; set; } // For multi-value clauses

        // Operator-specific fields
        public string? OperatorType { get; set; } // "Or" or "And"

        public string? Mode { get; set; } // "Max" for Or operators

        public List<ItemConfig>? Children { get; set; } // Child items for operators

        /// <summary>
        /// The engine clause this item was loaded from, when it came from a filter file. The
        /// builder shows only part of a clause (name, edition, stickers, …); building the filter
        /// emits this clause with just the builder's edits applied, so everything the builder
        /// cannot show (antes, sources, score, min/max, label, nested clauses, …) survives.
        /// Null for items dragged in from the palette.
        /// </summary>
        public Motely.Filters.MotelyClause? Clause { get; set; }

        /// <summary>What the item asks for, in words: "Eternal Negative Blueprint", "Any Rare
        /// Joker", "Red Seal Glass Ace of Hearts", "Blueprint or Brainstorm".</summary>
        public override string ToString()
        {
            var parts = new List<string>();
            if (Stickers is not null)
                parts.AddRange(Stickers);
            if (IsSet(Seal))
                parts.Add($"{Seal} Seal");
            if (IsSet(Enhancement))
                parts.Add(Enhancement!);
            if (IsSet(Edition))
                parts.Add(Edition!);
            parts.Add(NameText());
            return string.Join(" ", parts);
        }

        private string NameText()
        {
            switch (ItemType)
            {
                case "StandardCard":
                    return CardText();
                case "StartingDraw":
                    return $"{CardText()} in the starting draw";
            }

            var name = string.IsNullOrEmpty(ItemName) ? ItemKey : ItemName;
            if (name is "" or "Any")
                return $"Any {(ItemType == "SoulJoker" ? "Legendary Joker" : FormatUtils.FormatDisplayName(ItemType))}";

            name = string.Join(" or ", name.Split(", ").Select(FormatUtils.FormatDisplayName));
            return ItemType switch
            {
                "SmallBlindTag" => $"{name} on the small blind",
                "BigBlindTag" => $"{name} on the big blind",
                "ErraticRank" or "ErraticSuit" => $"{name} in the Erratic Deck",
                _ => name,
            };
        }

        private string CardText() =>
            (IsSet(Rank), IsSet(Suit)) switch
            {
                (true, true) => $"{Rank} of {Suit}",
                (true, false) => $"{Rank}",
                (false, true) => $"{Suit} card",
                _ => "playing card",
            };

        private static bool IsSet(string? value) =>
            !string.IsNullOrEmpty(value) && !value.Equals("none", StringComparison.OrdinalIgnoreCase);
    }
}
