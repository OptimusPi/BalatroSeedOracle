using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Motely.Filters;

namespace BalatroSeedOracle.ViewModels
{
    /// <summary>One number to tick, such as an ante.</summary>
    public partial class NumberChoice(int number, bool isSelected) : ObservableObject
    {
        public int Number { get; } = number;

        [ObservableProperty]
        private bool _isSelected = isSelected;
    }

    /// <summary>
    /// The settings of one card in the builder. It edits a copy of the card's engine clause and
    /// offers only what that clause has. Apply checks the copy with the engine and puts it on the
    /// card; until then the card is untouched, so Cancel needs to undo nothing. A setting left
    /// alone stays exactly as the filter wrote it, including what the panel doesn't show.
    /// </summary>
    public partial class ItemConfigPanelViewModel : ObservableObject
    {
        /// <summary>The choice that asks for nothing.</summary>
        public const string Any = "Any";

        private static readonly int[] EveryAnte = [1, 2, 3, 4, 5, 6, 7, 8];

        private readonly FilterItem _item;
        private readonly MotelyClause _clause;
        private readonly Action? _onApply;
        private readonly Action? _onClose;
        private readonly PropertyInfo? _sourcesProperty;
        private readonly object? _usualSources;

        /// <param name="item">The card.</param>
        /// <param name="clause">What the card saves as now (<see cref="FiltersModalViewModel.ClauseFor"/>).</param>
        /// <param name="isScored">Whether the card is in Should, where a match earns its score.</param>
        public ItemConfigPanelViewModel(
            FilterItem item,
            MotelyClause clause,
            bool isScored,
            Action? onApply = null,
            Action? onClose = null
        )
        {
            _item = item;
            _clause = clause;
            _onApply = onApply;
            _onClose = onClose;
            IsScored = isScored;

            _label = clause.Label ?? "";
            _score = clause.Score;
            _minCount = clause.Min;
            _onlyBestScores = clause is OrClause { Mode: LogicScoreMode.Max };
            _edition = clause.GetEditionString() ?? Any;
            _seal = clause.GetSealString() ?? Any;
            _enhancement = clause.GetEnhancementString() ?? Any;
            if (clause is StandardCardClause card)
            {
                _rank = card.Rank is { } rank ? PlayingCardNames.Label(rank) : Any;
                _suit = card.Suit?.ToString() ?? Any;
            }

            var stickers = clause.GetStickerStrings() ?? [];
            _isEternal = stickers.Contains("Eternal");
            _isPerishable = stickers.Contains("Perishable");
            _isRental = stickers.Contains("Rental");

            var numbers = clause.GetAntes();
            _rolls = NumberList.Format(numbers);
            if (clause is BoosterPackClause offered)
                _packOffers = NumberList.Format(offered.Rolls);
            Antes = HasAntes
                ? Enumerable.Range(0, Math.Max(8, numbers.DefaultIfEmpty().Max()) + 1)
                    .Select(n => new NumberChoice(n, numbers.Contains(n)))
                    .ToArray()
                : [];

            var sources = clause.GetType().GetProperty("Sources");
            if (sources is not null && (Slots(sources.PropertyType, "ShopItems") ?? Slots(sources.PropertyType, "BoosterPacks")) is not null)
            {
                _sourcesProperty = sources;
                _usualSources = clause.CreateFilterDesc().GetType()
                    .GetField("DefaultSources", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                    ?.GetValue(null);
                var written = sources.GetValue(clause);
                _usesUsualSources = written is null;
                _shopSlots = SlotText(written ?? _usualSources, "ShopItems");
                _packs = SlotText(written ?? _usualSources, "BoosterPacks");
                OtherSources = string.Join(", ", OtherSourceNames(written));
            }

            Preview = new FilterItem
            {
                Name = item.Name,
                Type = item.Type,
                Category = item.Category,
                DisplayName = item.DisplayName,
                ItemImage = item.ItemImage ?? CardFace.Art(clause),
                Edition = item.Edition,
                Stickers = item.Stickers,
                Seal = item.Seal,
                Enhancement = item.Enhancement,
                IsInBannedItemsTray = item.IsInBannedItemsTray,
            };
        }

        /// <summary>The card as it would look after Apply.</summary>
        public FilterItem Preview { get; }

        public string ItemName => CardFace.FullName(_clause);

        [ObservableProperty]
        private string _label;

        public bool IsScored { get; }

        [ObservableProperty]
        private decimal? _score;

        [ObservableProperty]
        private decimal? _minCount;

        /// <summary>An "or" that scores can count every match in it, or only its best one.</summary>
        public bool HasScoreMode => IsScored && _clause is OrClause;

        [ObservableProperty]
        private bool _onlyBestScores;

        public bool HasEdition => Has("Edition");
        public bool HasStickers => Has("Stickers");
        public bool HasSeal => Has("Seal");
        public bool HasEnhancement => Has("Enhancement");
        public bool HasRankAndSuit => _clause is StandardCardClause;

        // Playing cards are never Negative; it is offered only to show a filter that asks for it.
        public IReadOnlyList<string> Editions =>
            Choices<MotelyItemEdition>()
                .Where(e => e != "Negative" || !HasRankAndSuit || _clause.GetEditionString() == e)
                .ToArray();
        public IReadOnlyList<string> Seals { get; } = Choices<MotelyItemSeal>();
        public IReadOnlyList<string> Enhancements { get; } = Choices<MotelyItemEnhancement>();
        public IReadOnlyList<string> Ranks { get; } = [Any, .. PlayingCardNames.Ranks];
        public IReadOnlyList<string> Suits { get; } = [Any, .. PlayingCardNames.Suits];

        [ObservableProperty]
        private string _edition;

        [ObservableProperty]
        private string _seal;

        [ObservableProperty]
        private string _enhancement;

        [ObservableProperty]
        private string _rank = Any;

        [ObservableProperty]
        private string _suit = Any;

        [ObservableProperty]
        private bool _isEternal;

        [ObservableProperty]
        private bool _isPerishable;

        [ObservableProperty]
        private bool _isRental;

        public bool HasAntes => _clause is IAnteScopedClause;

        /// <summary>Antes 0 to 8, and on to the last one the filter names.</summary>
        public IReadOnlyList<NumberChoice> Antes { get; }

        /// <summary>Lucky card, Wheel of Fortune and the like count rolls, not antes.</summary>
        public bool HasRolls => _clause is IRollScopedClause && !HasAntes;

        [ObservableProperty]
        private string _rolls;

        /// <summary>A booster pack clause looks at some of an ante's packs: the first two, when the filter doesn't say.</summary>
        public bool HasPackOffers => _clause is BoosterPackClause;

        [ObservableProperty]
        private string _packOffers = "";

        public bool HasSources => _sourcesProperty is not null;
        public bool HasShopSlots => _sourcesProperty is not null && Slots(_sourcesProperty.PropertyType, "ShopItems") is not null;
        public bool HasPacks => _sourcesProperty is not null && Slots(_sourcesProperty.PropertyType, "BoosterPacks") is not null;

        /// <summary>Where the engine looks when the filter doesn't say.</summary>
        public string UsualSourcesText
        {
            get
            {
                var shop = SlotText(_usualSources, "ShopItems");
                var packs = SlotText(_usualSources, "BoosterPacks");
                return (shop, packs) switch
                {
                    ("", "") => "The usual places",
                    (_, "") => $"The usual places: shop slots {shop}",
                    ("", _) => $"The usual places: packs {packs}",
                    _ => $"The usual places: shop slots {shop}, packs {packs}",
                };
            }
        }

        [ObservableProperty]
        private bool _usesUsualSources = true;

        [ObservableProperty]
        private string _shopSlots = "";

        [ObservableProperty]
        private string _packs = "";

        /// <summary>Sources the filter names that have no box here; Apply keeps them.</summary>
        public string OtherSources { get; } = "";

        /// <summary>Why Apply was refused, or null.</summary>
        [ObservableProperty]
        private string? _error;

        partial void OnEditionChanged(string value) => Redraw();

        partial void OnSealChanged(string value) => Redraw();

        partial void OnEnhancementChanged(string value) => Redraw();

        partial void OnRankChanged(string value) => Redraw();

        partial void OnSuitChanged(string value) => Redraw();

        partial void OnIsRentalChanged(bool value) => Redraw();

        // A joker is never both.
        partial void OnIsEternalChanged(bool value)
        {
            if (value)
                IsPerishable = false;
            Redraw();
        }

        partial void OnIsPerishableChanged(bool value)
        {
            if (value)
                IsEternal = false;
            Redraw();
        }

        private void Redraw()
        {
            Preview.Edition = ValueOrNull(Edition);
            Preview.Stickers = Stickers();
            Preview.Seal = ValueOrNull(Seal);
            Preview.Enhancement = ValueOrNull(Enhancement);
            Preview.ItemImage = Picture() ?? Preview.ItemImage;
        }

        private Avalonia.Media.IImage? Picture()
        {
            if (HasRankAndSuit)
                return SpriteService.Instance.GetPlayingCardImage(
                    ValueOrNull(Suit) ?? "Spades",
                    ValueOrNull(Rank) ?? "10",
                    ValueOrNull(Enhancement),
                    ValueOrNull(Seal)
                );
            if (!HasEdition)
                return null;
            var joker = _clause.ShallowCopy();
            SetDecoration(joker, "Edition", Edition, joker.GetEditionString(), joker.SetEditionString);
            return CardFace.Art(joker);
        }

        [RelayCommand]
        private void AllAntes()
        {
            foreach (var ante in Antes)
                ante.IsSelected = EveryAnte.Contains(ante.Number);
        }

        [RelayCommand]
        private void Apply()
        {
            Error = null;
            var clause = _clause.ShallowCopy();
            Error = Edit(clause) ?? Refusal(clause);
            if (Error is not null)
                return;

            _item.Clause = clause;
            _item.Label = clause.Label;
            _item.Score = clause.Score;
            _item.MinCount = clause.Min;
            _item.Antes = clause.GetAntes();
            _item.Edition = clause.GetEditionString();
            _item.Stickers = clause.GetStickerStrings()?.Select(s => s.ToLowerInvariant()).ToList();
            _item.Seal = clause.GetSealString();
            _item.Enhancement = clause.GetEnhancementString();
            _item.ItemImage = Preview.ItemImage;
            if (HasRankAndSuit)
            {
                _item.Rank = ValueOrNull(Rank);
                _item.Suit = ValueOrNull(Suit);
                _item.DisplayName = CardFace.Name(clause);
            }

            _onApply?.Invoke();
            _onClose?.Invoke();
        }

        [RelayCommand]
        private void Cancel() => _onClose?.Invoke();

        /// <summary>Put what was changed on the clause; returns what is wrong with it, or null.</summary>
        private string? Edit(MotelyClause clause)
        {
            clause.Label = string.IsNullOrWhiteSpace(Label) ? null : Label.Trim();
            clause.Score = (int)(Score ?? 1);
            clause.Min = (int)(MinCount ?? 1);
            if (HasScoreMode)
                ((OrClause)clause).Mode = OnlyBestScores ? LogicScoreMode.Max : LogicScoreMode.Sum;

            SetDecoration(clause, "Edition", Edition, _clause.GetEditionString(), clause.SetEditionString);
            SetDecoration(clause, "Seal", Seal, _clause.GetSealString(), clause.SetSealString);
            SetDecoration(clause, "Enhancement", Enhancement, _clause.GetEnhancementString(), clause.SetEnhancementString);

            var stickers = Stickers() ?? [];
            if (!stickers.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(_clause.GetStickerStrings() ?? []))
                clause.SetStickerStrings([.. stickers]);

            if (clause is StandardCardClause card)
            {
                var rank = PlayingCardNames.ParseRank(Rank);
                var suit = PlayingCardNames.ParseSuit(Suit);
                if (rank != card.Rank || suit != card.Suit)
                {
                    card.Card = null; // the whole-card name, which would now say something else
                    card.Rank = rank;
                    card.Suit = suit;
                }
            }

            if (HasAntes)
            {
                var antes = Antes.Where(a => a.IsSelected).Select(a => a.Number).ToArray();
                if (antes.Length == 0)
                    return "Pick at least one ante.";
                if (!antes.ToHashSet().SetEquals(_clause.GetAntes()))
                    clause.SetAntes(antes);
            }
            else if (HasRolls)
            {
                if (!NumberList.TryParse(Rolls, out var rolls) || rolls.Length == 0)
                    return "Rolls: write numbers like 0-3, 5.";
                if (!rolls.ToHashSet().SetEquals(_clause.GetAntes()))
                    clause.SetAntes(rolls);
            }

            if (clause is BoosterPackClause offered)
            {
                if (!NumberList.TryParse(PackOffers, out var packs) || packs.Length == 0)
                    return "Which packs: write numbers like 0-3, 5.";
                if (!packs.ToHashSet().SetEquals(offered.Rolls))
                    offered.Rolls = packs;
            }

            return HasSources ? EditSources(clause) : null;
        }

        private string? EditSources(MotelyClause clause)
        {
            var property = _sourcesProperty!;
            if (UsesUsualSources)
            {
                property.SetValue(clause, null);
                return null;
            }

            if (!NumberList.TryParse(ShopSlots, out var shop))
                return "Shop slots: write numbers like 0-3, 5.";
            if (!NumberList.TryParse(Packs, out var packs))
                return "Booster packs: write numbers like 0-3, 5.";
            if (shop.Length == 0 && packs.Length == 0 && OtherSources.Length == 0)
                return "Pick a shop slot or a pack, or use the usual places.";

            var written = property.GetValue(clause);
            var sources = written?.ShallowCopy() ?? Activator.CreateInstance(property.PropertyType)!;
            foreach (var (name, slots) in new[] { ("ShopItems", shop), ("BoosterPacks", packs) })
                if (Slots(sources.GetType(), name) is { } box && !slots.ToHashSet().SetEquals((int[])box.GetValue(sources)!))
                    box.SetValue(sources, slots);
            property.SetValue(clause, sources);
            return null;
        }

        /// <summary>What the engine says against a filter with just this clause, or null.</summary>
        private string? Refusal(MotelyClause clause)
        {
            var config = new JamlConfig { Name = "Card" };
            (IsScored ? config.Should : config.Must).Add(clause);
            try
            {
                return FilterCheck.TryCheck(JamlConfigText.ToJaml(config), out _, out _, out var error)
                    ? null
                    : Regex.Replace(error, @"^JAML line \d+: ", "");
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                return ex.Message;
            }
        }

        private List<string>? Stickers()
        {
            var stickers = new List<string>();
            if (IsEternal)
                stickers.Add("eternal");
            if (IsPerishable)
                stickers.Add("perishable");
            if (IsRental)
                stickers.Add("rental");
            return stickers.Count > 0 ? stickers : null;
        }

        private bool Has(string property) => _clause.GetType().GetProperty(property) is { CanWrite: true };

        private static void SetDecoration(MotelyClause clause, string property, string value, string? was, Action<string> set)
        {
            if (value == (was ?? Any))
                return;
            if (value == Any)
                clause.ClearDecoration(property);
            else
                set(value);
        }

        private static string? ValueOrNull(string value) => value == Any ? null : value;

        private static string[] Choices<T>()
            where T : struct, Enum => [Any, .. Enum.GetNames<T>().Where(name => name != "None")];

        private static PropertyInfo? Slots(Type sources, string name) =>
            sources.GetProperty(name) is { } property && property.PropertyType == typeof(int[]) ? property : null;

        private static string SlotText(object? sources, string name) =>
            sources is not null && Slots(sources.GetType(), name)?.GetValue(sources) is int[] slots ? NumberList.Format(slots) : "";

        private static IEnumerable<string> OtherSourceNames(object? sources) =>
            sources is null
                ? []
                : sources.GetType().GetProperties()
                    .Where(p => p.Name is not ("ShopItems" or "BoosterPacks"))
                    .Where(p => p.GetValue(sources) is int[] { Length: > 0 } or true)
                    .Select(p => JamlConfigText.Camel(p.Name));
    }
}
