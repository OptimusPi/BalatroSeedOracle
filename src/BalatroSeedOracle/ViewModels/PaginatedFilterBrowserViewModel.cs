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
                    Cutoff = config.Cutoff,
                    Must = ItemsOf(config.Must ?? []),
                    Should = ItemsOf(config.Should ?? []),
                    MustNot = ItemsOf(config.MustNot ?? []),
                };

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

        /// <summary>Everything the clauses ask for, in file order, with and/or groups opened up.</summary>
        private static FilterItems ItemsOf(IEnumerable<MotelyClause> clauses)
        {
            var items = new List<ItemConfig>();
            Collect(clauses, null, items);
            return new FilterItems(items);
        }

        /// <param name="groupScore">The score of the and/or group the clauses are in, which counts instead of their own.</param>
        private static void Collect(IEnumerable<MotelyClause> clauses, int? groupScore, List<ItemConfig> items)
        {
            foreach (var clause in clauses)
            {
                if (clause.GetClauses() is { Length: > 0 } children)
                {
                    Collect(children, groupScore ?? clause.Score, items);
                    continue;
                }

                var type = clause.GetTypeName() ?? "";
                var (rank, suit) = clause switch
                {
                    StandardCardClause card => (card.Rank?.ToString(), card.Suit?.ToString()),
                    StartingDrawClause draw => (draw.Rank?.ToString(), draw.Suit?.ToString()),
                    _ => (null, null),
                };
                // A clause that names nothing (an event roll) is known by its own key.
                var name = clause.GetValueName() ?? type;
                items.Add(new ItemConfig
                {
                    ItemKey = name,
                    ItemType = type,
                    ItemName = name,
                    Antes = clause is IRollScopedClause ? null : clause.GetAntes().ToList(),
                    Edition = clause.GetEditionString(),
                    Seal = clause.GetSealString(),
                    Enhancement = clause.GetEnhancementString(),
                    Rank = rank,
                    Suit = suit,
                    Score = groupScore ?? clause.Score,
                    Label = clause.Label,
                    Stickers = clause.GetStickerStrings()?.ToList(),
                });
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

        /// <summary>The filter's own score floor, or null when it sets none.</summary>
        public int? Cutoff { get; set; }

        public FilterItems Must { get; set; } = new([]);
        public FilterItems Should { get; set; } = new([]);
        public FilterItems MustNot { get; set; } = new([]);

        /// <summary>Its file name with the extension: mine.yaml and mine.jaml are two filters.</summary>
        public string FilterId => Path.GetFileName(FilePath);
        public string StatsText =>
            IsBroken ? "⚠ Doesn't load — open it with Edit to fix"
            : $"Must: {MustCount}, Should: {ShouldCount}, Must Not: {MustNotCount}";
    }

    /// <summary>One part of a filter (must, should or mustNot) as the picker shows it.</summary>
    public class FilterItems(List<ItemConfig> items)
    {
        /// <summary>Every item, for the text list.</summary>
        public List<ItemConfig> Items { get; } = items;

        private List<FilterItem>? _cards;

        /// <summary>
        /// The cards to draw, each once: a clause that takes any of several ("Blueprint,
        /// Brainstorm") gives one for each, and items with no picture give none.
        /// </summary>
        public List<FilterItem> Cards =>
            _cards ??= Items
                .Where(HasPicture)
                .SelectMany(item => item.ItemName.Split(", ").Select(name => CardOf(item, name)))
                .DistinctBy(card => (card.Type, card.DisplayName))
                .ToList();

        private static FilterItem CardOf(ItemConfig item, string name)
        {
            var sprites = SpriteService.Instance;
            var isNegative = string.Equals(item.Edition, "Negative", StringComparison.OrdinalIgnoreCase);
            return new FilterItem
            {
                Name = name,
                DisplayName = new ItemConfig
                {
                    ItemName = name,
                    ItemType = item.ItemType,
                    Edition = item.Edition,
                    Stickers = item.Stickers,
                    Seal = item.Seal,
                    Enhancement = item.Enhancement,
                    Rank = item.Rank,
                    Suit = item.Suit,
                }.ToString(),
                Type = item.ItemType,
                Category = FiltersModalViewModel.DetermineCategoryFromType(item.ItemType),
                Edition = item.Edition,
                Stickers = item.Stickers,
                ItemImage = item switch
                {
                    { Rank: { } rank, Suit: { } suit } => sprites.GetPlayingCardImage(suit, rank, item.Enhancement, item.Seal),
                    _ when isNegative && name != "Any" && item.ItemType.EndsWith("Joker") => sprites.GetJokerImage(name, "negative"),
                    _ => sprites.GetItemImage(name, item.ItemType),
                },
            };
        }

        private static bool HasPicture(ItemConfig item) =>
            item.ItemType switch
            {
                "StandardCard" or "StartingDraw" => item.Rank is not null && item.Suit is not null,
                "ErraticRank" or "ErraticSuit" => false,
                _ => item.ItemName != item.ItemType,
            };
    }

    public partial class FilterBrowserItemViewModel : ObservableObject
    {
        [ObservableProperty]
        private bool _isSelected;

        public FilterBrowserItem FilterBrowserItem { get; set; } = null!;
        public string DisplayText { get; set; } = "";
    }
}
