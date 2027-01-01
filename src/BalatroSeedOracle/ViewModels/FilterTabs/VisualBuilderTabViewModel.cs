using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Media;
using Avalonia.Threading;
using BalatroSeedOracle.Controls;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BalatroSeedOracle.ViewModels.FilterTabs
{
    public partial class VisualBuilderTabViewModel : ObservableObject
    {
        private readonly FiltersModalViewModel? _parentViewModel;

        // Auto-save debouncing
        private CancellationTokenSource? _autoSaveCts;
        private const int AutoSaveDebounceMs = 500;

        [ObservableProperty]
        private string _autoSaveStatus = "";

        [ObservableProperty]
        private string _searchFilter = "";

        // Expose parent's FilterName for display and editing
        public string FilterName
        {
            get => _parentViewModel?.FilterName ?? "New Filter";
            set
            {
                if (_parentViewModel is not null && _parentViewModel.FilterName != value)
                {
                    _parentViewModel.FilterName = value;
                    OnPropertyChanged(nameof(FilterName));
                }
            }
        }

        // Expose parent's SelectedDeck for flip animation
        public string SelectedDeck => _parentViewModel?.SelectedDeck.ToString() ?? "Red";

        // Available items
        public ObservableCollection<FilterItem> AllJokers { get; }
        public ObservableCollection<FilterItem> AllTags { get; }
        public ObservableCollection<FilterItem> AllVouchers { get; }
        public ObservableCollection<FilterItem> AllTarots { get; }
        public ObservableCollection<FilterItem> AllPlanets { get; }
        public ObservableCollection<FilterItem> AllSpectrals { get; }
        public ObservableCollection<FilterItem> AllBosses { get; }
        public ObservableCollection<FilterItem> AllWildcards { get; }
        public ObservableCollection<FilterItem> AllStandardCards { get; }

        // Main category selection (6 main categories)
        [ObservableProperty]
        private string _selectedMainCategory = "Joker";

        // Grouped items for the new UI
        public class ItemGroup : ObservableObject
        {
            public string GroupName { get; set; } = "";
            public ObservableCollection<FilterItem> Items { get; set; } = new();
        }

        [ObservableProperty]
        private ObservableCollection<ItemGroup> _groupedItems = new();

        // Phase 3: Edition/Sticker/Seal selectors (apply to ALL items in shelf)
        [ObservableProperty]
        private string _selectedEdition = "None"; // None, Foil, Holographic, Polychrome, Negative

        [ObservableProperty]
        private bool _stickerPerishable = false;

        [ObservableProperty]
        private bool _stickerEternal = false;

        [ObservableProperty]
        private bool _stickerRental = false;

        [ObservableProperty]
        private string _selectedSeal = "None"; // None, Purple, Gold, Red, Blue (for StandardCards only)

        public IImage? NegativeEditionImage =>
            SelectedMainCategory == "StandardCard"
                ? SpriteService.Instance.GetEditionImage("negative") // Edition overlay for cards
                : SpriteService.Instance.GetJokerImage("Joker", edition: "negative"); // Negative joker sprite

        // Base image for edition buttons - 10 of Spades for Standard Cards, joker for Jokers
        public IImage? EditionBaseImage =>
            SelectedMainCategory == "StandardCard"
                ? TenOfSpadesImage
                : SpriteService.Instance.GetJokerImage("Joker");

        // 10 of Spades card image for seal/edition buttons
        public IImage? TenOfSpadesImage =>
            SpriteService.Instance.GetPlayingCardImage("Spades", "10");

        // Preferred Deck/Stake selection for previews
        [ObservableProperty]
        private int _selectedDeckIndex = 0;

        [ObservableProperty]
        private int _selectedStakeIndex = 0;

        // Computed properties for button visibility based on category
        // Hide helper buttons when search is active (mixed results)
        public bool ShowEditionButtons =>
            string.IsNullOrWhiteSpace(SearchFilter)
            && (SelectedMainCategory == "Joker" || SelectedMainCategory == "StandardCard");
        public bool ShowStickerButtons =>
            string.IsNullOrWhiteSpace(SearchFilter) && SelectedMainCategory == "Joker";
        public bool ShowSealButtons =>
            string.IsNullOrWhiteSpace(SearchFilter) && SelectedMainCategory == "StandardCard";

        // Negative edition is not available for Standard Cards
        public bool AllowNegativeEdition => SelectedMainCategory == "Joker";

        // Notify property changes when category changes
        partial void OnSelectedMainCategoryChanged(string value)
        {
            OnPropertyChanged(nameof(ShowEditionButtons));
            OnPropertyChanged(nameof(ShowStickerButtons));
            OnPropertyChanged(nameof(ShowSealButtons));
            OnPropertyChanged(nameof(AllowNegativeEdition));
            OnPropertyChanged(nameof(EditionBaseImage));
            OnPropertyChanged(nameof(NegativeEditionImage)); // Update negative button icon when switching categories

            // Reset edition/sticker/seal state when switching categories
            // Cards should start fresh with no enhancements
            SelectedEdition = "None";
            SelectedSeal = "None";
            StickerPerishable = false;
            StickerEternal = false;
            StickerRental = false;
            foreach (var card in AllCards.Where(c => c.Edition is not null || c.Stickers is not null || c.Seal is not null))
                Decorate(card);

            DebugLogger.Log(
                "VisualBuilderTab",
                $"Category changed to: {value} - reset all editions/stickers/seals"
            );
        }

        // Unified Operator Tray - single tray that toggles between OR and AND modes
        public FilterOperatorItem UnifiedOperator { get; }

        // The cards in the two boxes. The filter is built from these; banned cards are a group in Must.
        public ObservableCollection<FilterItem> SelectedMust { get; }
        public ObservableCollection<FilterItem> SelectedShould { get; }

        public VisualBuilderTabViewModel(FiltersModalViewModel? parentViewModel = null)
        {
            _parentViewModel = parentViewModel;

            // Subscribe to parent's property changes to update FilterName and edit mode
            if (_parentViewModel is not null)
            {
                _parentViewModel.PropertyChanged += OnParentPropertyChanged;
            }

            // Initialize collections
            AllJokers = new ObservableCollection<FilterItem>();
            AllTags = new ObservableCollection<FilterItem>();
            AllVouchers = new ObservableCollection<FilterItem>();
            AllTarots = new ObservableCollection<FilterItem>();
            AllPlanets = new ObservableCollection<FilterItem>();
            AllSpectrals = new ObservableCollection<FilterItem>();
            AllBosses = new ObservableCollection<FilterItem>();
            AllWildcards = new ObservableCollection<FilterItem>();
            AllStandardCards = new ObservableCollection<FilterItem>();

            GroupedItems = new ObservableCollection<ItemGroup>();

            // Initialize Unified Operator Tray starting in OR mode
            UnifiedOperator = new FilterOperatorItem("OR")
            {
                DisplayName = "OR",
                Type = "Operator",
                Category = "Operator",
            };

            SelectedMust = new ObservableCollection<FilterItem>();
            SelectedShould = new ObservableCollection<FilterItem>();

            // Subscribe to collection changes for auto-save
            SelectedMust.CollectionChanged += OnZoneCollectionChanged;
            SelectedShould.CollectionChanged += OnZoneCollectionChanged;

            // Initialize commands
            ToggleOperatorCommand = new RelayCommand(ToggleOperator);
            ClearTrayCommand = new RelayCommand(ClearTray);

            // NOTE: SetEditionCommand and SetStickerCommand are auto-generated via [RelayCommand] attributes on their methods

            LoadGameData();
        }

        partial void OnSearchFilterChanged(string value)
        {
            RefreshShelf();
            OnPropertyChanged(nameof(ShowEditionButtons));
            OnPropertyChanged(nameof(ShowStickerButtons));
            OnPropertyChanged(nameof(ShowSealButtons));
        }

        [RelayCommand]
        private void SelectCategory(string category)
        {
            if (string.IsNullOrWhiteSpace(category))
                return;

            SetCategory(category);
        }

        /// <summary>
        /// Marks shelf items as favorite based on the persisted favorites.json set,
        /// so favorites survive restarts. Called once after all item collections load.
        /// </summary>
        private void ApplyPersistedFavorites()
        {
            var favs = Services.FavoritesService.Instance;
            foreach (var item in AllCards)
                item.IsFavorite = favs.IsFavorite(item.ItemKey);
        }

        /// <summary>Every card the shelf can show.</summary>
        private IEnumerable<FilterItem> AllCards =>
            new[]
            {
                AllJokers, AllVouchers, AllTarots, AllPlanets, AllSpectrals,
                AllTags, AllBosses, AllWildcards, AllStandardCards,
            }.SelectMany(group => group);

        [RelayCommand]
        private void AddToFavorites(FilterItem? item)
        {
            if (item is null)
                return;

            item.IsFavorite = true;
            Services.FavoritesService.Instance.Add(item.ItemKey);
            RefreshShelf();
        }

        [RelayCommand]
        private void RemoveFromFavorites(FilterItem? item)
        {
            if (item is null)
                return;

            item.IsFavorite = false;
            Services.FavoritesService.Instance.Remove(item.ItemKey);
            RefreshShelf();
        }

        public void SetCategory(string category)
        {
            // Auto-clear search when switching tabs for clean navigation
            SearchFilter = "";
            SelectedMainCategory = category;

            RefreshShelf();
        }

        private static readonly string[] CardSuits = ["Hearts", "Spades", "Diamonds", "Clubs"];
        private static readonly string[] SuitedEnhancements = ["Mult", "Bonus", "Glass", "Gold", "Steel"];

        /// <summary>Show the chosen page, or whatever the search finds on any page.</summary>
        private void RefreshShelf()
        {
            GroupedItems.Clear();

            var search = SearchFilter.Trim();
            if (search.Length > 0)
            {
                // The 300-odd playing cards join from the second letter: one letter finds most of
                // them, and showing them all takes a moment.
                AddGroup(
                    "SEARCH RESULTS",
                    AllCards.Where(c => search.Length > 1 || c.Type != "StandardCard").Where(c =>
                        c.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || c.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase))
                );
                return;
            }

            switch (SelectedMainCategory)
            {
                case "Favorites":
                    AddGroup("Favorite Items", AllCards.Where(c => c.IsFavorite));
                    break;

                case "Wildcard":
                    AddGroup("Joker Wildcards", AllWildcards.Where(w => w.Type is "Joker" or "SoulJoker"));
                    AddGroup("Consumable Wildcards", AllWildcards.Where(w => w.Type is not ("Joker" or "SoulJoker")));
                    break;

                case "Joker":
                    AddGroup("Legendary Jokers", AllJokers.Where(j => j.Type == "SoulJoker"));
                    foreach (var rarity in new[] { "Rare", "Uncommon", "Common" })
                        AddGroup($"{rarity} Jokers", AllJokers.Where(j => j.Type == "Joker" && j.Category == rarity));
                    break;

                case "Consumable":
                    AddGroup("Tarot Cards", AllTarots);
                    AddGroup("Planet Cards", AllPlanets);
                    AddGroup("Spectral Cards", AllSpectrals);
                    break;

                case "SkipTag":
                    AddGroup("Skip Tags - All Antes", AllTags.Where(t => !FilterCheck.IsLaterTag(t.Name)));
                    AddGroup("Skip Tags - Ante 2+", AllTags.Where(t => FilterCheck.IsLaterTag(t.Name)));
                    break;

                case "Boss":
                    AddGroup("Regular Boss Blinds", AllBosses.Where(b => !IsFinisher(b)));
                    AddGroup("Finisher Boss Blinds", AllBosses.Where(IsFinisher));
                    break;

                case "Voucher":
                    AddGroup("Vouchers", AllVouchers); // in display order: each upgrade under its base
                    break;

                case "StandardCard":
                    // Hundreds of cards: the plain suits show at once, the rest as there is time.
                    foreach (var suit in CardSuits)
                        AddGroup(suit, AllStandardCards.Where(c => c.Category == suit));
                    var later = SuitedEnhancements
                        .SelectMany(e => CardSuits.Select(s => (Name: $"{e} Cards - {s}", Category: $"{e}_{s}")))
                        .Append((Name: "Stone Card", Category: "Stone"))
                        .ToList();
                    AddWhenFree(later, 0, GroupedItems[0]);
                    break;
            }
        }

        private static bool IsFinisher(FilterItem boss) =>
            Enum.TryParse<MotelyBossBlind>(boss.Name, ignoreCase: true, out var blind)
            && blind.GetBossType() == MotelyBossBlindType.Finisher;

        /// <summary>One group each time the screen has nothing else to do.</summary>
        private void AddWhenFree(List<(string Name, string Category)> groups, int next, ItemGroup first) =>
            Dispatcher.UIThread.Post(
                () =>
                {
                    // Another category or search took over since.
                    if (next >= groups.Count || GroupedItems.Count == 0 || GroupedItems[0] != first)
                        return;
                    AddGroup(groups[next].Name, AllStandardCards.Where(c => c.Category == groups[next].Category));
                    AddWhenFree(groups, next + 1, first);
                },
                DispatcherPriority.Background
            );

        private void AddGroup(string groupName, IEnumerable<FilterItem> items) =>
            GroupedItems.Add(new ItemGroup { GroupName = groupName, Items = new ObservableCollection<FilterItem>(items) });

        #region Commands

        // Unified Operator commands
        public ICommand ToggleOperatorCommand { get; }
        public ICommand ClearTrayCommand { get; }

        // Edition commands (SetEditionCommand is auto-generated from the [RelayCommand] attribute)

        #endregion

        #region Command Implementations

        /// <summary>
        /// Toggles the unified operator between OR and AND modes
        /// </summary>
        private void ToggleOperator()
        {
            // Cycle through three operator types: OR → AND → BannedItems → OR
            UnifiedOperator.OperatorType = UnifiedOperator.OperatorType switch
            {
                "OR" => "AND",
                "AND" => "BannedItems",
                "BannedItems" => "OR",
                _ => "OR", // Default fallback
            };
            DebugLogger.Log(
                "VisualBuilderTab",
                $"Toggled operator to {UnifiedOperator.OperatorType} mode"
            );
        }

        /// <summary>
        /// Clears all items from the unified tray
        /// </summary>
        private void ClearTray()
        {
            UnifiedOperator.Children.Clear();
            DebugLogger.Log("VisualBuilderTab", "Cleared unified tray");
        }

        /// <summary>
        /// Removes a single card from the unified operator tray. Issue #13:
        /// previously the only way to clear a tray card was starting a new filter.
        /// </summary>
        [RelayCommand]
        private void RemoveFromTray(FilterItem? item)
        {
            if (item is null)
                return;

            UnifiedOperator.Children.Remove(item);
            DebugLogger.Log("VisualBuilderTab", $"Removed {item.Name} from unified tray");
        }

        [RelayCommand]
        private void ClearMust() => SelectedMust.Clear();

        [RelayCommand]
        private void ClearShould() => SelectedShould.Clear();

        /// <summary>
        /// Clears the whole filter: Must, Should and the operator tray (issue #14: Start Over).
        /// </summary>
        [RelayCommand]
        private void ClearAll()
        {
            SelectedMust.Clear();
            SelectedShould.Clear();
            UnifiedOperator.Children.Clear();
        }

        #endregion

        #region Helper Methods

        private void LoadGameData()
        {
            // Ensure UI thread safety for collection initialization
            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Post(LoadGameData);
                return;
            }

            // Load from BalatroData with sprites
            try
            {
                var spriteService = SpriteService.Instance;

                // Load ALL WILDCARDS FIRST - they will ONLY appear in Specials category
                var allWildcards = new[]
                {
                    ("Wildcard_Joker", "Any Joker", "Joker"),
                    ("Wildcard_JokerCommon", "Any Common Joker", "Joker"),
                    ("Wildcard_JokerUncommon", "Any Uncommon Joker", "Joker"),
                    ("Wildcard_JokerRare", "Any Rare Joker", "Joker"),
                    ("Wildcard_JokerLegendary", "Any Legendary Joker", "SoulJoker"),
                    ("Wildcard_Tarot", "Any Tarot", "Tarot"),
                    ("Wildcard_Planet", "Any Planet", "Planet"),
                    ("Wildcard_Spectral", "Any Spectral", "Spectral"),
                };
                foreach (var (name, displayName, type) in allWildcards)
                {
                    AllWildcards.Add(
                        new FilterItem
                        {
                            Name = name,
                            Type = type,
                            Category = type switch
                            {
                                "Joker" or "SoulJoker" => "Jokers",
                                "SmallBlindTag" or "BigBlindTag" => "Tags",
                                "Voucher" => "Vouchers",
                                "Boss" => "Bosses",
                                _ => "Consumables", // Tarot, Planet, Spectral
                            },
                            DisplayName = displayName,
                            ItemImage = type switch
                            {
                                "Joker" or "SoulJoker" => spriteService.GetJokerImage(name),
                                "Tarot" => spriteService.GetTarotImage(name),
                                "Planet" => spriteService.GetPlanetCardImage(name),
                                "Spectral" => spriteService.GetSpectralImage(name),
                                _ => null,
                            },
                        }
                    );
                }

                // Load Soul Jokers SECOND (after wildcards)
                var legendaryJokers = new[] { "Triboulet", "Yorick", "Chicot", "Perkeo", "Canio" };
                foreach (var legendaryName in legendaryJokers)
                {
                    var item = new FilterItem
                    {
                        Name = legendaryName,
                        Type = "SoulJoker",
                        Category = "Jokers",
                        DisplayName = BalatroData.GetDisplayNameFromSprite(legendaryName),
                        ItemImage = spriteService.GetJokerImage(legendaryName),
                    };
                    AllJokers.Add(item);
                    DebugLogger.Log(
                        "VisualBuilderTab",
                        $"Loaded legendary {legendaryName}: Image={item.ItemImage is not null}, ItemKey={item.ItemKey}"
                    );
                }

                // Load Regular Jokers from BalatroData
                if (BalatroData.Jokers?.Keys is not null)
                {
                    foreach (var jokerName in BalatroData.Jokers.Keys)
                    {
                        // Skip if already added from legendaries
                        if (AllJokers.Any(j => j.Name == jokerName))
                            continue;

                        // Determine actual rarity from BalatroData.JokersByRarity
                        string rarity = "Common"; // Default
                        foreach (var rarityKvp in BalatroData.JokersByRarity)
                        {
                            if (rarityKvp.Value.Contains(jokerName.ToLower()))
                            {
                                rarity = rarityKvp.Key;
                                break;
                            }
                        }

                        var item = new FilterItem
                        {
                            Name = jokerName,
                            Type = "Joker",
                            Category = rarity, // Use actual rarity so shelf filtering works (Common/Uncommon/Rare)
                            DisplayName = BalatroData.GetDisplayNameFromSprite(jokerName),
                            ItemImage = spriteService.GetJokerImage(jokerName),
                        };
                        DebugLogger.Log(
                            "VisualBuilderTab",
                            $"Created regular joker: {jokerName} - Type={item.Type}, Category={item.Category}, ItemImage={item.ItemImage is not null}"
                        );
                        AllJokers.Add(item);
                    }
                }

                // Load Tags from BalatroData
                if (BalatroData.Tags?.Keys is not null)
                {
                    foreach (var tagName in BalatroData.Tags.Keys)
                    {
                        var item = new FilterItem
                        {
                            Name = tagName,
                            Type = "Tag",
                            Category = "Tags",
                            DisplayName = BalatroData.GetDisplayNameFromSprite(tagName),
                            ItemImage = spriteService.GetTagImage(tagName),
                        };
                        AllTags.Add(item);
                    }
                }

                // Load Vouchers from BalatroData
                if (BalatroData.Vouchers?.Keys is not null)
                {
                    // Custom display order: base vouchers in rows 1,3,5,7 and upgrades in rows 2,4,6,8
                    // Assuming 5 columns per row for grid layout
                    var voucherDisplayOrder = new List<string>
                    {
                        // Row 1: Base vouchers
                        "Overstock",
                        "ClearanceSale",
                        "Hone",
                        "RerollSurplus",
                        "CrystalBall",
                        // Row 2: Upgrades (directly below base versions)
                        "OverstockPlus",
                        "Liquidation",
                        "GlowUp",
                        "RerollGlut",
                        "OmenGlobe",
                        // Row 3: Base vouchers
                        "Telescope",
                        "Grabber",
                        "Wasteful",
                        "TarotMerchant",
                        "PlanetMerchant",
                        // Row 4: Upgrades
                        "Observatory",
                        "NachoTong",
                        "Recyclomancy",
                        "TarotTycoon",
                        "PlanetTycoon",
                        // Row 5: Base vouchers
                        "SeedMoney",
                        "Blank",
                        "MagicTrick",
                        "Hieroglyph",
                        "DirectorsCut",
                        // Row 6: Upgrades
                        "MoneyTree",
                        "Antimatter",
                        "Illusion",
                        "Petroglyph",
                        "Retcon",
                        // Row 7-8: Final pair
                        "PaintBrush",
                        "Palette",
                    };

                    var tempVouchers = new List<FilterItem>();
                    foreach (var voucherName in BalatroData.Vouchers.Keys)
                    {
                        var item = new FilterItem
                        {
                            Name = voucherName,
                            Type = "Voucher",
                            Category = "Vouchers",
                            DisplayName = BalatroData.GetDisplayNameFromSprite(voucherName),
                            ItemImage = spriteService.GetVoucherImage(voucherName),
                        };
                        tempVouchers.Add(item);
                    }

                    // Sort by custom display order
                    var sortedVouchers = tempVouchers
                        .OrderBy(v => voucherDisplayOrder.IndexOf(v.Name) is var at and >= 0 ? at : int.MaxValue)
                        .ToList();

                    foreach (var voucher in sortedVouchers)
                    {
                        AllVouchers.Add(voucher);
                    }
                }

                // Load Tarots from BalatroData
                if (BalatroData.TarotCards?.Keys is not null)
                {
                    foreach (var tarotName in BalatroData.TarotCards.Keys)
                    {
                        // Skip old wildcard entries - we have Wildcard_ prefixed ones now
                        if (tarotName is "any" or "*" or "anytarot")
                            continue;

                        var item = new FilterItem
                        {
                            Name = tarotName,
                            Type = "Tarot",
                            DisplayName = BalatroData.GetDisplayNameFromSprite(tarotName),
                            ItemImage = spriteService.GetTarotImage(tarotName),
                        };
                        AllTarots.Add(item);
                    }
                }

                // Load Planets from BalatroData
                try
                {
                    if (BalatroData.PlanetCards?.Keys is not null)
                    {
                        DebugLogger.Log(
                            "VisualBuilderTab",
                            $"Loading {BalatroData.PlanetCards.Keys.Count} planets"
                        );
                        foreach (var planetName in BalatroData.PlanetCards.Keys)
                        {
                            try
                            {
                                // Skip duplicate "Any Planet" wildcards
                                if (
                                    planetName == "any"
                                    || planetName == "*"
                                    || planetName == "anyplanet"
                                )
                                    continue;

                                var item = new FilterItem
                                {
                                    Name = planetName,
                                    Type = "Planet",
                                    DisplayName = BalatroData.GetDisplayNameFromSprite(planetName),
                                    ItemImage = spriteService.GetPlanetCardImage(planetName),
                                };
                                AllPlanets.Add(item);
                            }
                            catch (Exception ex)
                            {
                                DebugLogger.LogError(
                                    "VisualBuilderTab",
                                    $"Error loading planet {planetName}: {ex.Message}"
                                );
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    DebugLogger.LogError(
                        "VisualBuilderTab",
                        $"Error loading planets: {ex.Message}"
                    );
                    throw;
                }

                // Load Spectrals from BalatroData
                if (BalatroData.SpectralCards?.Keys is not null)
                {
                    foreach (var spectralName in BalatroData.SpectralCards.Keys)
                    {
                        // Skip old wildcard entries - we have Wildcard_ prefixed ones now
                        if (spectralName == "any" || spectralName == "*")
                            continue;

                        var item = new FilterItem
                        {
                            Name = spectralName,
                            Type = "Spectral",
                            DisplayName = BalatroData.GetDisplayNameFromSprite(spectralName),
                            ItemImage = spriteService.GetSpectralImage(spectralName),
                        };
                        AllSpectrals.Add(item);
                    }
                }

                // Load Boss Blinds from BalatroData
                try
                {
                    if (BalatroData.BossBlinds?.Keys is not null)
                    {
                        foreach (var bossName in BalatroData.BossBlinds.Keys)
                        {
                            try
                            {
                                var item = new FilterItem
                                {
                                    Name = bossName,
                                    Type = "Boss",
                                    Category = "Bosses",
                                    DisplayName = BalatroData.GetDisplayNameFromSprite(bossName),
                                    ItemImage = spriteService.GetBossImage(bossName),
                                };
                                AllBosses.Add(item);
                            }
                            catch (Exception ex)
                            {
                                DebugLogger.LogError(
                                    "VisualBuilderTab",
                                    $"Error loading boss {bossName}: {ex.Message}"
                                );
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    DebugLogger.LogError("VisualBuilderTab", $"Error loading bosses: {ex.Message}");
                }

                // Load Standard Playing Cards (52 base cards + enhanced variants)
                try
                {
                    var suits = CardSuits;
                    var ranks = new[]
                    {
                        "2",
                        "3",
                        "4",
                        "5",
                        "6",
                        "7",
                        "8",
                        "9",
                        "10",
                        "Jack",
                        "Queen",
                        "King",
                        "Ace",
                    };

                    // Generate base 52 cards (Type A - Normal cards with no enhancement)
                    foreach (var suit in suits)
                    {
                        foreach (var rank in ranks)
                        {
                            var item = new FilterItem
                            {
                                Name = $"{rank}_{suit}",
                                Type = "StandardCard",
                                Category = suit,
                                DisplayName = PlayingCardNames.Describe(rank, suit, null),
                                Rank = rank,
                                Suit = suit,
                                Enhancement = null,
                                ItemImage = spriteService.GetPlayingCardImage(suit, rank),
                            };
                            AllStandardCards.Add(item);
                        }
                    }

                    // Generate enhanced variants (Type B1 and B2) - ALL suits for each enhancement
                    var enhancements = SuitedEnhancements;
                    foreach (var enhancement in enhancements)
                    {
                        foreach (var suit in suits)
                        {
                            foreach (var rank in ranks)
                            {
                                var item = new FilterItem
                                {
                                    Name = $"{enhancement}_{rank}_{suit}",
                                    Type = "StandardCard",
                                    Category = $"{enhancement}_{suit}", // Category includes both enhancement AND suit
                                    DisplayName = PlayingCardNames.Describe(rank, suit, enhancement),
                                    Rank = rank,
                                    Suit = suit,
                                    Enhancement = enhancement,
                                    ItemImage = spriteService.GetPlayingCardImage(
                                        suit,
                                        rank,
                                        enhancement
                                    ),
                                };
                                AllStandardCards.Add(item);
                            }
                        }
                    }

                    // Add Stone card (special case with no rank/suit)
                    var stoneCard = new FilterItem
                    {
                        Name = "Stone",
                        Type = "StandardCard",
                        Category = "Stone",
                        DisplayName = "Stone Card",
                        Rank = null,
                        Suit = null,
                        Enhancement = "Stone",
                        ItemImage = spriteService.GetPlayingCardImage("Hearts", "Ace", "Stone"),
                    };
                    AllStandardCards.Add(stoneCard);

                    DebugLogger.Log(
                        "VisualBuilderTab",
                        $"Loaded {AllStandardCards.Count} standard playing cards"
                    );
                }
                catch (Exception ex)
                {
                    DebugLogger.LogError(
                        "VisualBuilderTab",
                        $"Error loading standard cards: {ex.Message}"
                    );
                }

                DebugLogger.Log(
                    "VisualBuilderTab",
                    $"Loaded {AllJokers.Count} jokers, {AllTags.Count} tags, {AllVouchers.Count} vouchers, {AllTarots.Count} tarots, {AllPlanets.Count} planets, {AllSpectrals.Count} spectrals, {AllBosses.Count} bosses, {AllStandardCards.Count} standard cards with images"
                );
                ApplyPersistedFavorites();
            }
            catch (Exception ex)
            {
                DebugLogger.LogError("VisualBuilderTab", $"Error loading data: {ex.Message}");
            }

            RefreshShelf();
        }

        /// <summary>Take a card or group out of the box it is in.</summary>
        [RelayCommand]
        public void RemoveItem(FilterItem? item)
        {
            if (item is not null && !SelectedMust.Remove(item))
                SelectedShould.Remove(item);
        }

        /// <summary>Make a favorite of a dropped card: the shelf's own card of that name and kind.</summary>
        public void AddFavorite(FilterItem card)
        {
            var onShelf = AllCards.FirstOrDefault(c => c.Name == card.Name && c.Type == card.Type);
            if (onShelf is { IsFavorite: false })
                AddToFavorites(onShelf);
        }

        #endregion

        #region Auto-Save Functionality

        /// <summary>
        /// Handles collection changes in drop zones and triggers debounced auto-save
        /// </summary>
        private void OnZoneCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            // Trigger debounced auto-save
            TriggerAutoSave();
        }

        /// <summary>
        /// Triggers a debounced auto-save operation.
        /// Cancels any pending save and schedules a new one after the debounce delay.
        /// </summary>
        public void TriggerAutoSave()
        {
            // Cancel any pending auto-save
            _autoSaveCts?.Cancel();
            _autoSaveCts?.Dispose();
            _autoSaveCts = new CancellationTokenSource();

            var token = _autoSaveCts.Token;

            // It reports its own failures.
            _ = ThrottledAutoSaveAsync(token);
        }

        private async Task ThrottledAutoSaveAsync(CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(AutoSaveDebounceMs, cancellationToken);

                // If not cancelled, perform the save
                if (!cancellationToken.IsCancellationRequested)
                {
                    await PerformAutoSave();
                }
            }
            catch (TaskCanceledException)
            {
                // Expected when debounce is cancelled
            }
            catch (Exception ex)
            {
                DebugLogger.LogError("VisualBuilderTab", $"Auto-save error: {ex.Message}");
            }
        }

        /// <summary>
        /// Performs the actual auto-save operation by calling the parent's SaveFilterTab logic
        /// </summary>
        private async Task PerformAutoSave()
        {
            if (_parentViewModel is null)
            {
                DebugLogger.Log("VisualBuilderTab", "Auto-save skipped: no parent ViewModel");
                return;
            }

            try
            {
                // A filter with no name yet, one opened from a file, or a name already taken:
                // the reason, if there is one to give, stays on screen.
                var filePath = _parentViewModel.AutoSaveTarget(out var skipReason);
                if (filePath is null)
                {
                    ShowAutoSaveStatus(skipReason);
                    return;
                }

                var config = _parentViewModel.BuildConfigFromCurrentState();
                var saved = FilterFiles.SaveText(() => _parentViewModel.TextOf(config), filePath);
                ShowAutoSaveStatus(saved ? AutoSaved : $"Not saved: couldn't write {System.IO.Path.GetFileName(filePath)}");
                if (!saved)
                    return;

                _parentViewModel.MarkSaved();
                await Task.Delay(2000);
                Dispatcher.UIThread.Post(() =>
                {
                    if (AutoSaveStatus == AutoSaved)
                        AutoSaveStatus = "";
                });
            }
            catch (Exception ex)
            {
                DebugLogger.LogError("VisualBuilderTab", $"Auto-save exception: {ex.Message}");
                ShowAutoSaveStatus($"Not saved: {ex.Message}");
            }
        }

        private const string AutoSaved = "Saved";

        private void ShowAutoSaveStatus(string status) => Dispatcher.UIThread.Post(() => AutoSaveStatus = status);

        #endregion

        #region Edition, sticker and seal buttons

        /// <summary>Choose the edition of the shelf's cards; the chosen one again clears it.</summary>
        [RelayCommand]
        public void SetEdition(string edition)
        {
            SelectedEdition = edition == SelectedEdition ? "None" : edition;
            DecorateShelf();
        }

        [RelayCommand]
        public void ToggleStickerPerishable()
        {
            StickerPerishable = !StickerPerishable;
            if (StickerPerishable)
                StickerEternal = false; // a joker is never both
            DecorateShelf();
        }

        [RelayCommand]
        public void ToggleStickerEternal()
        {
            StickerEternal = !StickerEternal;
            if (StickerEternal)
                StickerPerishable = false;
            DecorateShelf();
        }

        [RelayCommand]
        public void ToggleStickerRental()
        {
            StickerRental = !StickerRental;
            DecorateShelf();
        }

        [RelayCommand]
        public void SetSeal(string seal)
        {
            SelectedSeal = seal;
            DecorateShelf();
        }

        private void DecorateShelf()
        {
            foreach (var card in GroupedItems.SelectMany(group => group.Items))
                Decorate(card);
        }

        /// <summary>
        /// Give a card on the shelf the edition, stickers and seal the buttons are set to. What the
        /// card shows there is what it has when it is dropped; cards in the filter are left alone.
        /// </summary>
        private void Decorate(FilterItem card)
        {
            var edition = SelectedEdition == "None" ? null : SelectedEdition;
            if (card.Type is "Joker" or "SoulJoker")
            {
                card.Edition = edition;
                // Negative is a picture of its own; the others are drawn over the card.
                card.ItemImage = SpriteService.Instance.GetJokerImage(card.Name, edition == "Negative" ? "negative" : null);

                var stickers = new List<string>();
                if (card.Type == "Joker") // a legendary joker never has one
                {
                    if (StickerPerishable)
                        stickers.Add("perishable");
                    else if (StickerEternal && FilterCheck.CanBeEternal(card.Name))
                        stickers.Add("eternal");
                    if (StickerRental)
                        stickers.Add("rental");
                }
                card.Stickers = stickers.Count > 0 ? stickers : null;
            }
            else if (card.Type == "StandardCard")
            {
                card.Edition = edition;
                card.Seal = SelectedSeal == "None" ? null : SelectedSeal;
                card.ItemImage = SpriteService.Instance.GetPlayingCardImage(
                    string.IsNullOrEmpty(card.Suit) ? "Hearts" : card.Suit,
                    string.IsNullOrEmpty(card.Rank) ? "Ace" : card.Rank,
                    enhancement: card.Enhancement,
                    seal: card.Seal
                );
            }
        }

        #endregion

        #region Load/Save Sync

        /// <summary>
        /// Syncs Visual Builder collections from parent's ItemConfigs and Selected* collections
        /// CRITICAL for loading filters into Visual Builder tab!
        /// </summary>
        public void LoadFromParentCollections()
        {
            if (_parentViewModel is null)
            {
                DebugLogger.Log("VisualBuilderTab", "❌ Cannot load - parent view model is null!");
                return;
            }

            DebugLogger.Log(
                "VisualBuilderTab",
                $"🔄 Loading from parent collections - Must: {_parentViewModel.SelectedMust.Count}, Should: {_parentViewModel.SelectedShould.Count}"
            );

            // The parent builds the items (the same ones a filter load shows), each carrying the
            // clause it was loaded from, and MustNot as the Banned Items tray.
            _parentViewModel.FillVisualBuilder(this);

            DebugLogger.Log(
                "VisualBuilderTab",
                $"✅ Finished loading - Now have {SelectedMust.Count} MUST, {SelectedShould.Count} SHOULD items in VisualBuilderTab"
            );

            // CRITICAL: Force UI refresh by notifying property changes
            // This ensures the UI updates even if bindings are stale (especially important for browser)
            OnPropertyChanged(nameof(SelectedMust));
            OnPropertyChanged(nameof(SelectedShould));
        }

        private void OnParentPropertyChanged(
            object? sender,
            System.ComponentModel.PropertyChangedEventArgs e
        )
        {
            if (e.PropertyName == nameof(FiltersModalViewModel.FilterName))
            {
                OnPropertyChanged(nameof(FilterName));
            }
        }

        public void Dispose()
        {
            if (_parentViewModel is not null)
            {
                _parentViewModel.PropertyChanged -= OnParentPropertyChanged;
            }

            SelectedMust.CollectionChanged -= OnZoneCollectionChanged;
            SelectedShould.CollectionChanged -= OnZoneCollectionChanged;
        }

        #endregion
    }
}
