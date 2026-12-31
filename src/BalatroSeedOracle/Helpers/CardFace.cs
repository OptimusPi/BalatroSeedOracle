using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using BalatroSeedOracle.Models;
using BalatroSeedOracle.Services;
using Motely;

namespace BalatroSeedOracle.Helpers;

/// <summary>
/// The picture and name a filter clause has as a card. Clauses that name no item get the art of
/// what they are about: Lucky Money is a Lucky card, Cavendish Extinct is Cavendish.
/// </summary>
public static class CardFace
{
    /// <summary>A name short enough for under the card: "Blueprint", "Blueprint or 2 more", "Any Voucher".</summary>
    public static string Name(MotelyClause clause) =>
        Names(clause) is [var first, _, _, ..] many ? $"{first} or {many.Count - 1} more" : FullName(clause);

    /// <summary>The name with every item the clause accepts: "Blueprint or Brainstorm or Baron".</summary>
    public static string FullName(MotelyClause clause)
    {
        switch (clause)
        {
            case StandardCardClause card:
                return PlayingCardNames.Describe(Label(card.Rank), card.Suit?.ToString(), clause.GetEnhancementString());
            case StartingDrawClause draw:
                return $"Draw {PlayingCardNames.Describe(Label(draw.Rank), draw.Suit?.ToString(), null)}";
            case ErraticRankClause erratic:
                return $"{Label(erratic.Rank)}s in deck";
            case ErraticSuitClause erratic:
                return $"{erratic.Suit} in deck";
        }

        if (clause is LogicClause { Clauses: { Length: > 0 } inside })
            return string.Join(clause is AndClause ? " and " : " or ", inside.Select(FullName));

        var type = clause.GetTypeName() ?? "";
        return Names(clause) switch
        {
            { Count: > 0 } names => string.Join(" or ", names),
            _ when clause.GetValueName() is null => TypeName(type),
            _ when JamlClauseExtensions.WildcardCardFor(type) is { } wildcard =>
                BalatroData.GetDisplayNameFromSprite(wildcard.Name),
            _ => "Any " + TypeName(type),
        };
    }

    /// <summary>The card's picture; several items show the first. The edition is drawn over it by the card.</summary>
    public static IImage? Art(MotelyClause clause)
    {
        var sprites = SpriteService.Instance;
        var type = clause.GetTypeName() ?? "";
        var item = clause.GetValueName()?.Split(", ")[0];
        if (item == "Any")
            item = JamlClauseExtensions.WildcardCardFor(type)?.Name;

        return clause switch
        {
            StandardCardClause card => sprites.GetPlayingCardImage(
                card.Suit?.ToString() ?? "Spades",
                Label(card.Rank) ?? "10",
                clause.GetEnhancementString(),
                clause.GetSealString()
            ),
            StartingDrawClause draw => sprites.GetPlayingCardImage(draw.Suit?.ToString() ?? "Spades", Label(draw.Rank) ?? "10"),
            ErraticRankClause erratic => sprites.GetPlayingCardImage("Spades", Label(erratic.Rank)!),
            ErraticSuitClause erratic => sprites.GetPlayingCardImage(erratic.Suit.ToString(), "Ace"),
            VoucherClause => sprites.GetVoucherImage(item ?? "Blank"),
            BossClause => sprites.GetBossImage(item ?? "BigBlind"),
            TagClause => sprites.GetTagImage(item ?? "Any"),
            BoosterPackClause => sprites.GetBoosterImage(item ?? "Arcana"),
            PokerHandClause => sprites.GetPlanetCardImage(PlanetFor(item)),
            TarotCardClause => sprites.GetTarotImage(item ?? "Any"),
            PlanetCardClause => sprites.GetPlanetCardImage(item ?? "Any"),
            SpectralCardClause => sprites.GetSpectralImage(item ?? "Any"),
            LegendarySoulOrderClause => sprites.GetSpectralImage("TheSoul"),
            LuckyMoneyClause or LuckyMultClause => sprites.GetEnhancementImage("Lucky"),
            GlassDestroyClause => sprites.GetEnhancementImage("Glass"),
            WheelOfFortuneClause => sprites.GetTarotImage("TheWheelOfFortune"),
            WheelStaysFlippedClause => sprites.GetBossImage("TheWheel"),
            CavendishExtinctClause => sprites.GetJokerImage("Cavendish"),
            GrosMichelExtinctClause => sprites.GetJokerImage("GrosMichel"),
            SpaceLevelupClause => sprites.GetJokerImage("SpaceJoker"),
            BusinessPayoutClause => sprites.GetJokerImage("BusinessCard"),
            ParkingPayoutClause => sprites.GetJokerImage("ReservedParking"),
            BloodstoneTriggerClause => sprites.GetJokerImage("Bloodstone"),
            MisprintMultClause => sprites.GetJokerImage("Misprint"),
            LogicClause logic => logic.Clauses is [var first, ..] ? Art(first) : null,
            _ when item is not null && type.EndsWith("Joker", System.StringComparison.Ordinal) =>
                sprites.GetJokerImage(item, clause.GetEditionString() == "Negative" ? "negative" : null),
            _ => null,
        };
    }

    private static string TypeName(string type) => FormatUtils.FormatDisplayName(type).Replace(" Of ", " of ");

    private static List<string> Names(MotelyClause clause) =>
        clause.GetValueName() is { } value and not "Any"
            ? value.Split(", ").Select(BalatroData.GetDisplayNameFromSprite).ToList()
            : [];

    private static string? Label(MotelyStandardcardRank? rank) =>
        rank is { } known ? PlayingCardNames.Label(known) : null;

    /// <summary>The planet that levels up a poker hand.</summary>
    private static string PlanetFor(string? hand) =>
        hand switch
        {
            "Pair" => "Mercury",
            "TwoPair" => "Uranus",
            "ThreeOfAKind" => "Venus",
            "Straight" => "Saturn",
            "Flush" => "Jupiter",
            "FullHouse" => "Earth",
            "FourOfAKind" => "Mars",
            "StraightFlush" => "Neptune",
            _ => "Pluto",
        };
}
