using System;
using System.Security.Cryptography;
using System.Text;
using BalatroSeedOracle.Helpers;
using Motely;
using Motely.Enums;
using Motely.Filters;

namespace BalatroSeedOracle.Services;

/// <summary>
/// Tells searches apart by what they look for. Two searches share a signature when every clause,
/// the deck, the stake and the cutoff are the same; a filter's name, author and description don't
/// count. Saved results and saved progress only hold for the search they came from.
/// </summary>
public static class SearchSignature
{
    /// <summary>Eight hex digits, fit for a file name.</summary>
    public static string Of(JamlConfig config, MotelyDeck deck, MotelyStake stake, int? cutoff)
    {
        var text = JamlConfigText.ToJaml(
            config with
            {
                Id = "",
                Name = null,
                Author = null,
                Description = null,
                DateCreated = null,
                Deck = deck,
                Stake = stake,
                Cutoff = cutoff ?? config.Cutoff,
            }
        );
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8];
    }
}
