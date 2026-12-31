using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Motely;

namespace BalatroSeedOracle.Models
{
    public class ItemConfig
    {
        public string ItemKey { get; set; } = "";
        public string ItemType { get; set; } = ""; // Joker, Tag, Voucher, etc
        public string ItemName { get; set; } = ""; // Display name

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<int>? Antes { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Edition { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Seal { get; set; } // Red, Blue, Gold, Purple

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Enhancement { get; set; } // Bonus, Mult, Wild, Glass, Steel, Stone, Lucky

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Rank { get; set; } // For playing cards

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Suit { get; set; } // For playing cards

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int Score { get; set; } = 1; // Score for should clauses

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public object? Sources { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Label { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? TagType { get; set; } // "smallblindtag" or "bigblindtag" for tag items

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? Stickers { get; set; } // "eternal", "perishable", "rental"

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Min { get; set; } // Minimum count required (for Must items)

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<int>? ShopSlots { get; set; } // Shop slot positions

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<int>? PackSlots { get; set; } // Pack slot positions

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool SkipBlindTags { get; set; } // From skip blind tags

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool IsMegaArcana { get; set; } // Mega arcana pack only

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool IsSoulJoker { get; set; } // For SoulJoker type

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool IsMultiValue { get; set; } // For multi-value clauses

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? Values { get; set; } // For multi-value clauses

        // Operator-specific fields
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? OperatorType { get; set; } // "Or" or "And"

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Mode { get; set; } // "Max" for Or operators

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<ItemConfig>? Children { get; set; } // Child items for operators

        /// <summary>
        /// The engine clause this item was loaded from, when it came from a filter file. The
        /// builder shows only part of a clause (name, edition, stickers, …); building the filter
        /// emits this clause with just the builder's edits applied, so everything the builder
        /// cannot show (antes, sources, score, min/max, label, nested clauses, …) survives.
        /// Null for items dragged in from the palette.
        /// </summary>
        [JsonIgnore]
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
