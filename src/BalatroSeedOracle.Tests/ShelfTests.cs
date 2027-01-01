using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using BalatroSeedOracle.Components;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.ViewModels.FilterTabs;
using Motely;
using Motely.Enums;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>Every card the builder knows can be found on its page of the shelf, and by its name.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public class ShelfTests(HeadlessAvaloniaFixture avalonia)
{
    private void OnShelf(Action<VisualBuilderTabViewModel> test) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var shelf = new VisualBuilderTabViewModel();
            Dispatcher.UIThread.RunJobs();
            test(shelf);
            return 0;
        });

    private static Dictionary<string, List<FilterItem>> Page(VisualBuilderTabViewModel shelf, string category)
    {
        shelf.SetCategory(category);
        Dispatcher.UIThread.RunJobs(); // a long page fills in when the screen is free
        return shelf.GroupedItems.ToDictionary(g => g.GroupName, g => g.Items.ToList());
    }

    [Fact]
    public void EveryCard_IsOnItsPageOnce() =>
        OnShelf(shelf =>
        {
            var pages = new (string Page, IEnumerable<FilterItem> Cards)[]
            {
                ("Joker", shelf.AllJokers),
                ("Consumable", [.. shelf.AllTarots, .. shelf.AllPlanets, .. shelf.AllSpectrals]),
                ("SkipTag", shelf.AllTags),
                ("Boss", shelf.AllBosses),
                ("Voucher", shelf.AllVouchers),
                ("StandardCard", shelf.AllStandardCards),
                ("Wildcard", shelf.AllWildcards),
            };
            var wrong = new List<string>();
            foreach (var (page, cards) in pages)
            {
                Assert.NotEmpty(cards);
                var shown = Page(shelf, page).Values.SelectMany(c => c).ToList();
                wrong.AddRange(cards.Where(c => shown.Count(s => s == c) != 1).Select(c => $"{page}: {c.Name} ({c.DisplayName}) x{shown.Count(s => s == c)}"));
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        });

    [Fact]
    public void Bosses_AreGroupedAsTheGameDoes() =>
        OnShelf(shelf =>
        {
            var page = Page(shelf, "Boss");
            bool Finisher(FilterItem b) => Enum.Parse<MotelyBossBlind>(b.Name, ignoreCase: true).GetBossType() == MotelyBossBlindType.Finisher;
            Assert.Equal(5, page["Finisher Boss Blinds"].Count);
            Assert.All(page["Finisher Boss Blinds"], b => Assert.True(Finisher(b), b.Name));
            Assert.All(page["Regular Boss Blinds"], b => Assert.False(Finisher(b), b.Name));
        });

    [Fact]
    public void Jokers_AreGroupedByTheirRarity() =>
        OnShelf(shelf =>
        {
            var page = Page(shelf, "Joker");
            void Is<T>(string group) where T : struct, Enum =>
                Assert.Equal(Enum.GetNames<T>().Order(StringComparer.OrdinalIgnoreCase), page[group].Select(j => j.Name).Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            Is<MotelyJokerLegendary>("Legendary Jokers");
            Is<MotelyJokerRare>("Rare Jokers");
            Is<MotelyJokerUncommon>("Uncommon Jokers");
            Is<MotelyJokerCommon>("Common Jokers");
        });

    [Fact]
    public void MakingAFavorite_KeepsTheSearch() =>
        OnShelf(shelf =>
        {
            shelf.SearchFilter = "blueprint";
            var card = Assert.Single(shelf.GroupedItems.SelectMany(g => g.Items));
            shelf.AddToFavoritesCommand.Execute(card);
            try
            {
                Assert.Equal("blueprint", shelf.SearchFilter);
                Assert.Contains(card, Page(shelf, "Favorites").Values.SelectMany(c => c));
            }
            finally
            {
                shelf.RemoveFromFavoritesCommand.Execute(card);
            }
            Assert.DoesNotContain(card, Page(shelf, "Favorites").Values.SelectMany(c => c));
        });

    [Fact]
    public void NoName_IsBrokenInsideAWord() =>
        OnShelf(shelf =>
        {
            var caption = new FilterItemCard { DataContext = shelf.AllJokers[0] };
            var window = new Window { Content = caption };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var text = caption.GetVisualDescendants().OfType<TextBlock>().Single();
            double Width(string word)
            {
                var alone = new TextBlock { Text = word, FontFamily = text.FontFamily, FontSize = text.FontSize };
                alone.Measure(Size.Infinity);
                return alone.DesiredSize.Width;
            }
            var cards = shelf.AllJokers.Concat(shelf.AllTarots).Concat(shelf.AllPlanets).Concat(shelf.AllSpectrals).Concat(shelf.AllTags)
                .Concat(shelf.AllBosses).Concat(shelf.AllVouchers).Concat(shelf.AllWildcards).Concat(shelf.AllStandardCards);
            var broken = cards.SelectMany(c => c.DisplayName.Split(' ')).Distinct()
                .Select(word => (word, width: Width(word)))
                .Where(w => w.width > text.MaxWidth)
                .Select(w => $"{w.word} {w.width:0}")
                .ToList();
            window.Close();
            Assert.True(broken.Count == 0, $"wider than {text.MaxWidth}: {string.Join(", ", broken)}");
        });

    [Fact]
    public void EveryCard_IsFoundByItsName() =>
        OnShelf(shelf =>
        {
            FilterItem[] some =
            [
                shelf.AllJokers[3], shelf.AllTarots[0], shelf.AllPlanets[0], shelf.AllSpectrals[0], shelf.AllTags[0],
                shelf.AllBosses[0], shelf.AllVouchers[0], shelf.AllWildcards[0], shelf.AllStandardCards[0],
                shelf.AllStandardCards.First(c => c.Enhancement == "Glass"),
            ];
            var lost = new List<string>();
            foreach (var card in some)
            {
                shelf.SearchFilter = $" {card.DisplayName} ";
                if (!shelf.GroupedItems.SelectMany(g => g.Items).Contains(card))
                    lost.Add($"{card.Type}: {card.DisplayName}");
            }
            Assert.True(lost.Count == 0, string.Join("\n", lost));
        });
}
