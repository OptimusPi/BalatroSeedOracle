using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BalatroSeedOracle.ViewModels
{
    public partial class PaginatedFilterBrowserViewModel : ObservableObject
    {
        private const int ITEMS_PER_PAGE = 10;

        private readonly List<FilterBrowserItem> _allFilters = [];
        private readonly Func<IEnumerable<string>> _listFilters;

        [ObservableProperty]
        private FilterBrowserItem? _selectedFilter;

        private int _currentPage = 0;

        // Properties
        public ObservableCollection<FilterBrowserItemViewModel> CurrentPageFilters { get; } = new();

        public string PageIndicatorText => $"Page {_currentPage + 1}/{TotalPages}";

        private int TotalPages => Math.Max(1, (int)Math.Ceiling((double)_allFilters.Count / ITEMS_PER_PAGE));

        /// <param name="listFilters">Where the filter files are; tests pass their own folder.</param>
        public PaginatedFilterBrowserViewModel(Func<IEnumerable<string>>? listFilters = null)
        {
            _listFilters = listFilters ?? Services.FilterFiles.List;
            LoadFilters();
        }

        partial void OnSelectedFilterChanged(FilterBrowserItem? value)
        {
            UpdateCurrentPageSelection();
        }

        [RelayCommand]
        private void SelectFilter(FilterBrowserItemViewModel? row)
        {
            if (row is not null)
                SelectedFilter = row.FilterBrowserItem;
        }

        /// <summary>Selects the filter loaded from this file and turns to the page it is on.</summary>
        public void ShowFilter(string filePath)
        {
            var index = _allFilters.FindIndex(f => f.FilePath == filePath);
            if (index < 0)
                return;

            _currentPage = index / ITEMS_PER_PAGE;
            SelectedFilter = _allFilters[index];
            UpdateCurrentPage();
        }

        [RelayCommand(CanExecute = nameof(CanPreviousPage))]
        private void PreviousPage()
        {
            if (_currentPage > 0)
            {
                _currentPage--;
                UpdateCurrentPage();
            }
        }

        private bool CanPreviousPage() => _currentPage > 0;

        [RelayCommand(CanExecute = nameof(CanNextPage))]
        private void NextPage()
        {
            if (_currentPage < TotalPages - 1)
            {
                _currentPage++;
                UpdateCurrentPage();
            }
        }

        private bool CanNextPage() => _currentPage < TotalPages - 1;

        private void LoadFilters()
        {
            try
            {
                _allFilters.Clear();

                foreach (var path in _listFilters())
                {
                    var filterItem = LoadFilterBrowserItem(path);
                    if (filterItem is not null)
                    {
                        _allFilters.Add(filterItem);
                    }
                }

                // Newest saved filters first (issue #14).
                var sorted = _allFilters.OrderByDescending(f => f.DateCreated).ToList();
                _allFilters.Clear();
                foreach (var f in sorted)
                    _allFilters.Add(f);

                // The page being shown may be gone when its last filter was deleted.
                _currentPage = Math.Min(_currentPage, TotalPages - 1);
                UpdateCurrentPage();
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "PaginatedFilterBrowserViewModel",
                    $"Error loading filters: {ex.Message}"
                );
            }
        }

        private FilterBrowserItem? LoadFilterBrowserItem(string filePath)
        {
            try
            {
                var config = Services.FilterFiles.Load(filePath, out var loadError);
                if (config is null)
                {
                    // Listed, not hidden: a filter that silently vanished from the browser left
                    // its author nothing to fix. The engine's one-line error names the fix.
                    DebugLogger.LogWarning(
                        "PaginatedFilterBrowserViewModel",
                        $"Filter does not load: {filePath}: {loadError}"
                    );
                    return new FilterBrowserItem
                    {
                        Name = Path.GetFileNameWithoutExtension(filePath),
                        Description = $"This filter doesn't load:\n{loadError}\n\nOpen it with Edit this Filter to fix it.",
                        Author = "",
                        DateCreated = File.GetLastWriteTime(filePath),
                        FilePath = filePath,
                        LoadError = loadError ?? "the filter did not load.",
                    };
                }

                var item = new FilterBrowserItem
                {
                    // A filter without `name:` is still a filter; its file name stands in.
                    Name = string.IsNullOrWhiteSpace(config.Name)
                        ? Path.GetFileNameWithoutExtension(filePath)
                        : config.Name,
                    Description = config.Description ?? "",
                    Author = config.Author ?? "Unknown",
                    DateCreated = File.GetLastWriteTime(filePath),
                    FilePath = filePath,
                    MustCount = config.Must?.Count ?? 0,
                    ShouldCount = config.Should?.Count ?? 0,
                    MustNotCount = config.MustNot?.Count ?? 0,
                    DeckName = config.Deck.ToString(),
                    StakeName = config.Stake.ToString(),
                };

                // Parse Must items
                if (config.Must is not null)
                {
                    item.Must = ParseItemCollections(config.Must);
                }

                // Parse Should items
                if (config.Should is not null)
                {
                    item.Should = ParseItemCollections(config.Should);
                }

                // Parse MustNot items
                if (config.MustNot is not null)
                {
                    item.MustNot = ParseItemCollections(config.MustNot);
                }

                return item;
            }
            catch (Exception ex)
            {
                DebugLogger.LogError(
                    "PaginatedFilterBrowserViewModel",
                    $"Error parsing filter {filePath}: {ex.Message}"
                );
                return null;
            }
        }

        /// <summary>
        /// Extracts item names from filter clauses and groups them by category
        /// </summary>
        private FilterItemCollections ParseItemCollections(
            System.Collections.Generic.IList<MotelyClause> clauses,
            int? scoreOverride = null
        )
        {
            var collections = new FilterItemCollections();

            foreach (var clause in clauses)
            {
                var itemValue = clause.GetValueName();

                if (!string.IsNullOrEmpty(itemValue))
                {
                    AddItemToCollection(collections, clause, itemValue, scoreOverride);
                }

                var childClauses = clause.GetClauses();
                if (childClauses is not null && childClauses.Length > 0)
                {
                    var nestedCollections = ParseItemCollections(
                        childClauses,
                        scoreOverride ?? clause.Score
                    );
                    collections.Jokers.AddRange(nestedCollections.Jokers);
                    collections.Consumables.AddRange(nestedCollections.Consumables);
                    collections.Vouchers.AddRange(nestedCollections.Vouchers);
                    collections.Tags.AddRange(nestedCollections.Tags);
                    collections.Bosses.AddRange(nestedCollections.Bosses);
                    collections.StandardCards.AddRange(nestedCollections.StandardCards);
                }
            }

            // Remove duplicates by ItemName while preserving first occurrence's data
            collections.Jokers = collections
                .Jokers.GroupBy(x => x.ItemName)
                .Select(g => g.First())
                .ToList();
            collections.Consumables = collections
                .Consumables.GroupBy(x => x.ItemName)
                .Select(g => g.First())
                .ToList();
            collections.Vouchers = collections
                .Vouchers.GroupBy(x => x.ItemName)
                .Select(g => g.First())
                .ToList();
            collections.Tags = collections
                .Tags.GroupBy(x => x.ItemName)
                .Select(g => g.First())
                .ToList();
            collections.Bosses = collections
                .Bosses.GroupBy(x => x.ItemName)
                .Select(g => g.First())
                .ToList();
            collections.StandardCards = collections
                .StandardCards.GroupBy(x => x.ItemName)
                .Select(g => g.First())
                .ToList();

            return collections;
        }

        /// <summary>
        /// Adds an item to the appropriate collection based on its type
        /// Creates a full ItemConfig from the clause data
        /// </summary>
        private void AddItemToCollection(
            FilterItemCollections collections,
            MotelyClause clause,
            string itemValue,
            int? scoreOverride = null
        )
        {
            var typeName = clause.GetTypeName() ?? "";
            var itemType = typeName.ToLowerInvariant();

            var itemConfig = new ItemConfig
            {
                ItemKey = itemValue,
                ItemType = typeName,
                ItemName = itemValue,
                Antes = clause.GetAntes().ToList(),
                Edition = clause.GetEditionString() ?? "none",
                Seal = clause.GetSealString() ?? "None",
                Enhancement = clause.GetEnhancementString() ?? "None",
                Rank = clause is StandardCardClause sc ? sc.Rank?.ToString() : clause is StartingDrawClause sd ? sd.Rank?.ToString() : null,
                Suit = clause is StandardCardClause sc2 ? sc2.Suit?.ToString() : clause is StartingDrawClause sd2 ? sd2.Suit?.ToString() : null,
                Score = scoreOverride ?? (clause.Score > 0 ? clause.Score : 1),
                Label = clause.Label,
                Stickers = clause.GetStickerStrings()?.ToList(),
            };

            switch (itemType)
            {
                case "joker":
                case "commonjoker":
                case "uncommonjoker":
                case "rarejoker":
                case "souljoker":
                    collections.Jokers.Add(itemConfig);
                    break;

                case "tarot":
                case "planet":
                case "spectral":
                    collections.Consumables.Add(itemConfig);
                    break;

                case "voucher":
                    collections.Vouchers.Add(itemConfig);
                    break;

                case "tag":
                case "smallblindtag":
                case "bigblindtag":
                    collections.Tags.Add(itemConfig);
                    break;

                case "boss":
                    collections.Bosses.Add(itemConfig);
                    break;

                case "standardcard":
                    collections.StandardCards.Add(itemConfig);
                    break;
            }
        }

        private List<FilterBrowserItem> GetCurrentPageItems()
        {
            var startIndex = _currentPage * ITEMS_PER_PAGE;
            return _allFilters.Skip(startIndex).Take(ITEMS_PER_PAGE).ToList();
        }

        private void UpdateCurrentPage()
        {
            CurrentPageFilters.Clear();

            var pageItems = GetCurrentPageItems();
            for (int i = 0; i < pageItems.Count; i++)
            {
                var filter = pageItems[i];

                var itemViewModel = new FilterBrowserItemViewModel
                {
                    FilterBrowserItem = filter,
                    DisplayText = filter.Name,
                    IsSelected = SelectedFilter?.FilePath == filter.FilePath,
                };
                CurrentPageFilters.Add(itemViewModel);
            }

            OnPropertyChanged(nameof(PageIndicatorText));

            // Update command states
            PreviousPageCommand.NotifyCanExecuteChanged();
            NextPageCommand.NotifyCanExecuteChanged();
        }

        private void UpdateCurrentPageSelection()
        {
            foreach (var item in CurrentPageFilters)
            {
                item.IsSelected = SelectedFilter?.FilePath == item.FilterBrowserItem.FilePath;
            }
        }

        public void RefreshFilters()
        {
            LoadFilters();
        }
    }

    // Data models
    public class FilterBrowserItem
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Author { get; set; } = "";
        public DateTime DateCreated { get; set; }
        public string FilePath { get; set; } = "";
        public int MustCount { get; set; }
        public int ShouldCount { get; set; }
        public int MustNotCount { get; set; }

        /// <summary>Why the file doesn't load, when it doesn't; such an item can be edited, not searched.</summary>
        public string? LoadError { get; set; }

        public bool IsBroken => LoadError is not null;

        public string DeckName { get; set; } = "Red";
        public string StakeName { get; set; } = "White";

        // Item collections for sprite display
        public FilterItemCollections Must { get; set; } = new();
        public FilterItemCollections Should { get; set; } = new();
        public FilterItemCollections MustNot { get; set; } = new();

        public string FilterId => Path.GetFileNameWithoutExtension(FilePath);
        public string AuthorText => IsBroken ? "⚠ doesn't load" : $"by {Author}";
        public string DateText => DateCreated.ToString("MMM dd, yyyy");
        public string StatsText =>
            IsBroken ? "⚠ Doesn't load — open it with Edit to fix"
            : $"Must: {MustCount}, Should: {ShouldCount}, Must Not: {MustNotCount}";
    }

    /// <summary>
    /// Collections of items grouped by category for sprite display
    /// </summary>
    public class FilterItemCollections
    {
        public List<ItemConfig> Jokers { get; set; } = new();
        public List<ItemConfig> Consumables { get; set; } = new();
        public List<ItemConfig> Vouchers { get; set; } = new();
        public List<ItemConfig> Tags { get; set; } = new();
        public List<ItemConfig> Bosses { get; set; } = new();
        public List<ItemConfig> StandardCards { get; set; } = new();

        /// <summary>
        /// All items combined for fanned card hand display: one card per name, so a clause that
        /// takes any of several ("Blueprint, Brainstorm") shows a card for each.
        /// </summary>
        public List<ItemConfig> AllItems =>
            Jokers
                .Concat(Vouchers)
                .Concat(Consumables)
                .Concat(Tags)
                .Concat(Bosses)
                .Concat(StandardCards)
                .SelectMany(item => item.ItemName.Split(", ").Select(name => new ItemConfig
                {
                    ItemKey = name,
                    ItemName = name,
                    ItemType = item.ItemType,
                    Edition = item.Edition,
                }))
                .ToList();
    }

    public partial class FilterBrowserItemViewModel : ObservableObject
    {
        [ObservableProperty]
        private bool _isSelected;

        public FilterBrowserItem FilterBrowserItem { get; set; } = null!;
        public string DisplayText { get; set; } = "";
    }
}
