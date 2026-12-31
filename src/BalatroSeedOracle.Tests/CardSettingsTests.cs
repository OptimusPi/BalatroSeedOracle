using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using BalatroSeedOracle.ViewModels;
using BalatroSeedOracle.ViewModels.FilterTabs;
using Motely.Enums;
using Motely.Filters;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>
/// The panel a right-click opens on a card: what it sets is what the filter saves, and what it
/// isn't asked to change stays as the filter wrote it.
/// </summary>
[Collection(HeadlessAvaloniaCollection.Name)]
public sealed class CardSettingsTests(HeadlessAvaloniaFixture avalonia)
{
    private T InBuilder<T>(string? text, Func<FiltersModalViewModel, VisualBuilderTabViewModel, T> test) =>
        avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var parent = new FiltersModalViewModel();
            var builder = new VisualBuilderTabViewModel(parent);
            parent.VisualBuilderTab = builder;
            if (text is not null)
                parent.LoadConfigIntoState(JamlConfig.FromJaml(text));
            return test(parent, builder);
        });

    private static ItemConfigPanelViewModel Panel(FilterItem card, bool scored = false) =>
        new(card, FiltersModalViewModel.ClauseFor(card)!, scored);

    /// <summary>The filter as saved and read back.</summary>
    private static JamlConfig Saved(FiltersModalViewModel parent) =>
        JamlConfig.FromJaml(Text(parent));

    /// <summary>The filter's text, less the id: one that has none yet gets a new one each time.</summary>
    private static string Text(FiltersModalViewModel parent)
    {
        var config = parent.BuildConfigFromCurrentState();
        return string.Join('\n', JamlConfigText.ToJaml(config).Split('\n').Where(line => !line.StartsWith("id:", StringComparison.Ordinal)));
    }

    private static IEnumerable<FilterItem> Cards(IEnumerable<FilterItem> zone) =>
        zone.SelectMany(card => card is FilterOperatorItem group ? Cards(group.Children).Prepend(group) : [card]);

    [Fact]
    public void ApplyWithNothingChanged_LeavesEveryFilterTheSame()
    {
        var root = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "src", "JimbosAnteMarkupLanguage", "Filters")))
            root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException();
        var files = new[] { "YamlFilters", "src/JimbosAnteMarkupLanguage/Filters", "src/JimbosAnteMarkupLanguage/Motely.Tests/JamlFilters" }
            .Select(d => Path.Combine(root, d))
            .Where(Directory.Exists)
            .SelectMany(d => Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories))
            .Where(FilterFiles.IsFilterFile)
            .ToList();

        var cards = 0;
        var problems = InBuilder(null, (parent, builder) =>
        {
            var wrong = new List<string>();
            foreach (var file in files)
            {
                if (FilterFiles.Load(file, out _) is not { } config)
                    continue;
                parent.LoadConfigIntoState(config);
                var before = Text(parent);
                foreach (var (zone, scored) in new[] { (builder.SelectedMust, false), (builder.SelectedShould, true) })
                    foreach (var card in Cards(zone).ToList())
                    {
                        if (FiltersModalViewModel.ClauseFor(card) is not { } clause)
                            continue;
                        cards++;
                        var panel = new ItemConfigPanelViewModel(card, clause, scored);
                        panel.ApplyCommand.Execute(null);
                        if (panel.Error is not null)
                            wrong.Add($"{Path.GetFileName(file)} {card.Name}: {panel.Error}");
                    }
                if (Text(parent) != before)
                    wrong.Add($"{Path.GetFileName(file)}: changed");
            }
            return wrong;
        });
        Assert.True(cards > 500, $"only {cards} cards");
        Assert.True(problems.Count == 0, $"{problems.Count} of {cards}:\n" + string.Join("\n", problems.Take(30)));
    }

    [Fact]
    public void WhatIsSet_IsSaved()
    {
        var clause = InBuilder(null, (parent, builder) =>
        {
            var card = new FilterItem { Type = "Joker", Name = "Blueprint" };
            builder.SelectedShould.Add(card);
            var panel = Panel(card, scored: true);
            panel.Score = 50;
            panel.MinCount = 2;
            panel.Label = "copy cat";
            panel.Edition = "Negative";
            panel.IsEternal = true;
            foreach (var ante in panel.Antes)
                ante.IsSelected = ante.Number is 0 or 2;
            panel.UsesUsualSources = false;
            panel.ShopSlots = "0-2, 9";
            panel.Packs = "0";
            panel.ApplyCommand.Execute(null);
            Assert.Null(panel.Error);
            return (JokerClause)Saved(parent).Should.Single();
        });
        Assert.Equal((50, 2, "copy cat"), (clause.Score, clause.Min, clause.Label));
        Assert.Equal(MotelyItemEdition.Negative, clause.Edition);
        Assert.Equal([MotelyJokerSticker.Eternal], clause.Stickers);
        Assert.Equal([0, 2], clause.Antes);
        Assert.Equal([0, 1, 2, 9], clause.Sources!.ShopItems);
        Assert.Equal([0], clause.Sources.BoosterPacks);
    }

    [Fact]
    public void APlayingCard_TakesARankSuitSealAndEnhancement()
    {
        var (clause, name) = InBuilder(null, (parent, builder) =>
        {
            var card = new FilterItem { Type = "StandardCard", Name = "2_Hearts", Rank = "2", Suit = "Hearts" };
            builder.SelectedMust.Add(card);
            var panel = Panel(card);
            Assert.Equal(("2", "Hearts"), (panel.Rank, panel.Suit));
            (panel.Rank, panel.Suit, panel.Seal, panel.Enhancement) = ("10", ItemConfigPanelViewModel.Any, "Red", "Glass");
            panel.ApplyCommand.Execute(null);
            Assert.Null(panel.Error);
            return ((StandardCardClause)Saved(parent).Must.Single(), card.DisplayName);
        });
        Assert.Equal((MotelyStandardcardRank.Ten, null), (clause.Rank, clause.Suit));
        Assert.Equal((MotelyItemSeal.Red, MotelyItemEnhancement.Glass), (clause.Seal, clause.Enhancement));
        Assert.Equal("Glass 10", name);
    }

    [Fact]
    public void ALoadedPlayingCard_ShowsWhichCardItIs()
    {
        var card = InBuilder("must:\n  - standardCard: KingOfClubs\n    enhancement: Steel\n", (_, builder) => builder.SelectedMust.Single());
        Assert.Equal(("King", "Clubs", "Steel King of Clubs"), (card.Rank, card.Suit, card.DisplayName));
    }

    [Theory]
    [InlineData("luckyMoney: any\n    rolls: [0]", "Lucky Money")]
    [InlineData("voucher: any", "Any Voucher")]
    [InlineData("rareJoker: any", "Any Rare")]
    [InlineData("joker: Blueprint", "Blueprint")]
    public void ALoadedCard_HasAName(string clause, string name) =>
        Assert.Equal(name, InBuilder($"must:\n  - {clause}\n", (_, builder) => builder.SelectedMust.Single().DisplayName));

    [Fact]
    public void ABoosterPack_SaysWhichPacksItLooksAt_AndTakesMore()
    {
        var (before, error, saved) = InBuilder("must:\n  - boosterPack: Arcana\n    antes: [2, 3]\n", (parent, builder) =>
        {
            var card = Cards(builder.SelectedMust).Single();
            var panel = Panel(card);
            Assert.True(panel.HasPackOffers);
            var was = panel.PackOffers;
            panel.PackOffers = "";
            panel.ApplyCommand.Execute(null);
            var refused = panel.Error;
            panel.PackOffers = "0-5";
            panel.ApplyCommand.Execute(null);
            return (was, refused, Assert.IsType<BoosterPackClause>(Saved(parent).Must.Single()));
        });

        Assert.Equal("0-1", before);
        Assert.StartsWith("Which packs", error);
        Assert.Equal([0, 1, 2, 3, 4, 5], saved.Rolls);
        Assert.Equal([2, 3], saved.Antes);
    }

    [Fact]
    public void OneChange_KeepsTheRestOfTheClause()
    {
        const string text = "should:\n  - legendaryJoker: Perkeo\n    antes: [0, 12]\n    score: 7\n    sources:\n      boosterPacks: [0, 1]\n      arcanaPacks: [2]\n    with:\n      jokers: [Showman]\n";
        var clause = InBuilder(text, (parent, builder) =>
        {
            var panel = Panel(builder.SelectedShould.Single(), scored: true);
            Assert.False(panel.HasShopSlots); // a legendary never comes from the shop
            Assert.Equal("arcanaPacks", panel.OtherSources);
            Assert.Equal(13, panel.Antes.Count);
            panel.Score = 90;
            panel.ApplyCommand.Execute(null);
            Assert.Null(panel.Error);
            return (LegendaryJokerClause)Saved(parent).Should.Single();
        });
        Assert.Equal(90, clause.Score);
        Assert.Equal([0, 12], clause.Antes);
        Assert.Equal([0, 1], clause.Sources!.BoosterPacks);
        Assert.Equal([2], clause.Sources.ArcanaPacks);
        Assert.Equal([MotelyJoker.Showman], clause.With.Jokers);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AGroup_TakesAScoreLabelAndMinimum(bool loaded)
    {
        var (clause, inside) = InBuilder(loaded ? "should:\n  - or:\n      - joker: Blueprint\n      - joker: Baron\n" : null, (parent, builder) =>
        {
            if (!loaded)
            {
                var made = new FilterOperatorItem("OR");
                made.Children.Add(new FilterItem { Type = "Joker", Name = "Blueprint" });
                made.Children.Add(new FilterItem { Type = "Joker", Name = "Baron" });
                builder.SelectedShould.Add(made);
            }
            var group = (FilterOperatorItem)builder.SelectedShould.Single();
            var panel = Panel(group, scored: true);
            Assert.False(panel.HasAntes || panel.HasRolls || panel.HasSources || panel.HasEdition);
            (panel.Score, panel.Label, panel.MinCount) = (40, "copies", 2);
            panel.ApplyCommand.Execute(null);
            Assert.Null(panel.Error);

            var child = Panel(group.Children[0], scored: true);
            child.Edition = "Negative";
            child.ApplyCommand.Execute(null);
            Assert.Null(child.Error);
            var saved = (OrClause)Saved(parent).Should.Single();
            return (saved, saved.Clauses);
        });
        Assert.Equal((40, "copies", 2), (clause.Score, clause.Label, clause.Min));
        Assert.Equal([MotelyItemEdition.Negative, null], inside.Cast<JokerClause>().Select(joker => joker.Edition));
    }

    [Fact]
    public void AnOrGroup_NamesItsColumnAfterItsCards_AndCanCountOnlyItsBestMatch()
    {
        var (plain, best) = InBuilder(null, (parent, builder) =>
        {
            var group = new FilterOperatorItem("OR");
            group.Children.Add(new FilterItem { Type = "Joker", Name = "Blueprint" });
            group.Children.Add(new FilterItem { Type = "Joker", Name = "Baron" });
            builder.SelectedShould.Add(group);
            var before = (OrClause)Saved(parent).Should.Single();

            var panel = Panel(group, scored: true);
            Assert.True(panel.HasScoreMode);
            Assert.False(Panel(group).HasScoreMode); // in Must there is no score to count
            panel.OnlyBestScores = true;
            panel.ApplyCommand.Execute(null);
            Assert.Null(panel.Error);
            return (before, (OrClause)Saved(parent).Should.Single());
        });
        Assert.Null(plain.Label); // the engine then names it "Blueprint or Baron"
        Assert.NotEqual(LogicScoreMode.Max, plain.Mode);
        Assert.Equal(LogicScoreMode.Max, best.Mode);
    }

    [Fact]
    public void Cancel_ChangesNothing_AndABadSettingIsRefusedWithAReason()
    {
        InBuilder("must:\n  - joker: Blueprint\n    edition: Foil\n", (parent, builder) =>
        {
            var before = Text(parent);
            var card = builder.SelectedMust.Single();
            var panel = Panel(card);
            panel.Edition = "Negative";
            panel.Label = "no";
            Assert.Equal("Negative", panel.Preview.Edition);
            panel.CancelCommand.Execute(null);
            Assert.Equal("Foil", card.Edition);

            panel.UsesUsualSources = false;
            foreach (var (shop, packs, reason) in new[] { ("x", "", "Shop slots"), ("", "3-1", "Booster packs"), ("", "", "Pick a shop slot") })
            {
                (panel.ShopSlots, panel.Packs) = (shop, packs);
                panel.ApplyCommand.Execute(null);
                Assert.StartsWith(reason, panel.Error);
            }
            panel.UsesUsualSources = true;
            foreach (var ante in panel.Antes)
                ante.IsSelected = false;
            panel.ApplyCommand.Execute(null);
            Assert.StartsWith("Pick at least one ante", panel.Error);

            Assert.Equal(before, Text(parent));
            return 0;
        });
    }

    [Fact]
    public void Settings_AreStillThereAfterLookingAtAnotherTab()
    {
        var score = avalonia.Run(() =>
        {
            LifecycleAndRegressionTests.EnsureAppResourcesLoaded();
            var parent = new FiltersModalViewModel();
            _ = new Views.Modals.FiltersModal(parent);
            parent.LoadConfigIntoState(JamlConfig.FromJaml("should:\n  - joker: Blueprint\n"));
            var panel = Panel(((VisualBuilderTabViewModel)parent.VisualBuilderTab!).SelectedShould.Single(), scored: true);
            panel.Score = 25;
            panel.ApplyCommand.Execute(null);
            parent.SelectedTabIndex = 1;
            parent.SelectedTabIndex = 0;
            return Saved(parent).Should.Single().Score;
        });
        Assert.Equal(25, score);
    }

    [Theory]
    [InlineData("0-3, 5", "0-3, 5")]
    [InlineData("5 3,4", "3-5")]
    [InlineData("", "")]
    [InlineData("3-1", null)]
    [InlineData("a", null)]
    [InlineData("-1", null)]
    [InlineData("0-99999999", null)]
    public void SlotNumbers_ReadAndWriteAsRanges(string text, string? expected) =>
        Assert.Equal(expected, NumberList.TryParse(text, out var numbers) ? NumberList.Format(numbers) : null);
}
