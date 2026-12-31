using System;

namespace BalatroSeedOracle.Helpers;

/// <summary>How the app writes playing cards ("10", "Jack"), against the engine's enums ("Ten", "Jack").</summary>
public static class PlayingCardNames
{
    /// <summary>In the engine's order: the index is the <see cref="MotelyStandardcardRank"/>.</summary>
    public static readonly string[] Ranks =
        ["2", "3", "4", "5", "6", "7", "8", "9", "10", "Jack", "Queen", "King", "Ace"];

    public static readonly string[] Suits = ["Spades", "Hearts", "Diamonds", "Clubs"];

    public static string Label(MotelyStandardcardRank rank) => Ranks[(int)rank];

    public static MotelyStandardcardRank? ParseRank(string? label) =>
        Array.IndexOf(Ranks, label) is var index and >= 0 ? (MotelyStandardcardRank)index : null;

    public static MotelyStandardcardSuit? ParseSuit(string? label) =>
        Enum.TryParse<MotelyStandardcardSuit>(label, out var suit) ? suit : null;

    /// <summary>"King of Hearts", "Mult King of Hearts", "Any King", "Any Hearts card", "Stone card".</summary>
    public static string Describe(string? rank, string? suit, string? enhancement)
    {
        var card = (rank, suit) switch
        {
            (null, null) => enhancement is null ? "Any playing card" : "card",
            (null, _) => enhancement is null ? $"Any {suit} card" : $"{suit} card",
            (_, null) => enhancement is null ? $"Any {rank}" : rank,
            _ => $"{rank} of {suit}",
        };
        return enhancement is null ? card : $"{enhancement} {card}";
    }
}
