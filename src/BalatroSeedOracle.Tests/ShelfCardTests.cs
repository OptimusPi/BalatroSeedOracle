using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.ViewModels;
using BalatroSeedOracle.ViewModels.FilterTabs;
using Motely.Filters;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>Every card on the builder's shelf must save as the engine clause for that card.</summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class ShelfCardTests(HeadlessAvaloniaFixture avalonia)
{
    [Fact]
    public void EveryShelfCard_SavesAsItself()
    {
        var problems = avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var parent = new FiltersModalViewModel();
            var builder = new VisualBuilderTabViewModel(parent);
            parent.VisualBuilderTab = builder;
            for (var i = 0; i < 200 && builder.AllStandardCards.Count == 0; i++)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Thread.Sleep(25);
            }

            var cards = builder.AllJokers.Concat(builder.AllTags).Concat(builder.AllVouchers).Concat(builder.AllTarots)
                .Concat(builder.AllPlanets).Concat(builder.AllSpectrals).Concat(builder.AllBosses)
                .Concat(builder.AllStandardCards).Concat(builder.AllWildcards).ToList();
            Assert.True(cards.Count > 500, $"only {cards.Count} cards on the shelf");

            var wrong = new List<string>();
            foreach (var card in cards)
            {
                builder.SelectedMust.Clear();
                builder.SelectedMust.Add(card);
                try
                {
                    var clause = JamlConfig.FromJaml(JamlConfigText.ToJaml(parent.BuildConfigFromCurrentState())).Must.Single();
                    if (Difference(card, clause) is { } difference)
                        wrong.Add($"{card.Type} {card.Name}: {difference}");
                }
                catch (Exception ex)
                {
                    wrong.Add($"{card.Type} {card.Name}: {ex.Message}");
                }
            }
            return wrong;
        });
        Assert.True(problems.Count == 0, $"{problems.Count} wrong:\n" + string.Join("\n", problems.Take(40)));
    }

    private static string? Difference(FilterItem card, MotelyClause clause)
    {
        if (clause is StandardCardClause standard)
        {
            var got = (Rank: standard.Rank?.ToString(), Suit: standard.Suit?.ToString(), Enhancement: clause.GetEnhancementString());
            var want = (Rank: RankName(card.Rank), Suit: card.Suit, card.Enhancement);
            return got == want ? null : $"saved as {got}, is {want}";
        }
        var name = clause.GetValueName();
        var expected = card.Name.StartsWith("Wildcard_", StringComparison.Ordinal) ? "Any" : card.Name;
        return string.Equals(name, expected, StringComparison.OrdinalIgnoreCase) ? null : $"saved as {name}";
    }

    private static string? RankName(string? rank) =>
        rank switch
        {
            "2" => "Two", "3" => "Three", "4" => "Four", "5" => "Five", "6" => "Six",
            "7" => "Seven", "8" => "Eight", "9" => "Nine", "10" => "Ten", _ => rank,
        };
}
