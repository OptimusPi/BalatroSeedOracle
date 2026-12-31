using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Motely;
using Motely.Enums;
using Motely.Filters;

namespace BalatroSeedOracle.Helpers;

/// <summary>
/// Filter checks the editor runs: does the JAML load and plan, and does it ask for a boss in an
/// ante where that boss can never appear.
/// </summary>
public static class FilterCheck
{
    public static bool TryCheck(
        string text,
        [NotNullWhen(true)] out JamlConfig? config,
        [NotNullWhen(true)] out JamlSearchPlan? plan,
        [NotNullWhen(false)] out string? error
    )
    {
        plan = null;
        if (!JamlConfigLoader.TryLoad(text, out config, out var loadError))
        {
            error = loadError ?? "the filter did not load.";
            return false;
        }
        try
        {
            plan = MotelySearchBuilder.CreatePlan(config);
            error = null;
            return true;
        }
        catch (InvalidOperationException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Jokers that end or sell themselves: the game never makes them Eternal.</summary>
    private static readonly HashSet<string> NeverEternal = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cavendish", "DietCola", "GrosMichel", "IceCream", "InvisibleJoker", "Luchador",
        "MrBones", "Popcorn", "Ramen", "Seltzer", "TurtleBean",
    };

    /// <summary>Tags the game keeps for ante 2 and later.</summary>
    private static readonly HashSet<string> LaterTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "NegativeTag", "StandardTag", "MeteorTag", "BuffoonTag", "HandyTag",
        "GarbageTag", "EtherealTag", "TopupTag", "OrbitalTag",
    };

    public static bool IsLaterTag(string tag) => LaterTags.Contains(tag);

    public static bool CanBeEternal(string joker) => !NeverEternal.Contains(joker);

    /// <summary>
    /// Mistakes that load and plan fine but quietly cost matches: a boss asked for in an ante it
    /// can never appear in (The Eye before ante 3, a showdown boss off ante 8), a sticker the
    /// stake or the joker never has, a tag kept for ante 2 in ante 1, a Negative playing card.
    /// </summary>
    public static IReadOnlyList<string> Warnings(JamlConfig config)
    {
        List<string> warnings = [];
        Scan(config.Must, "must", vital: true);
        Scan(config.Should, "should", vital: false);
        Scan(config.MustNot, "mustNot", vital: false);
        return warnings;

        // vital: without this clause nothing matches. One choice of an "or" is not.
        void Scan(IEnumerable<MotelyClause> clauses, string section, bool vital)
        {
            var verdict = vital ? "the filter can never match." : "this clause never counts.";
            foreach (var clause in clauses)
            {
                if (clause is LogicClause logic)
                    Scan(logic.Clauses, section, vital && logic is AndClause);
                else if (clause is BossClause boss)
                    ScanBosses(boss, section, verdict);
                else if (clause is TagClause tags)
                    ScanTags(tags, section, verdict);
                else if (clause is StandardCardClause { Edition: MotelyItemEdition.Negative })
                    warnings.Add($"{section} edition Negative: a playing card is never Negative; {verdict}");
                else if (StickerProblem(clause) is var (sticker, reason))
                    warnings.Add($"{section} sticker {sticker}: {reason}; {verdict}");
            }
        }

        (MotelyJokerSticker Sticker, string Reason)? StickerProblem(MotelyClause clause)
        {
            if (clause.GetType().GetProperty("Stickers")?.GetValue(clause) is not MotelyJokerSticker[] { Length: > 0 } stickers)
                return null;

            foreach (var sticker in stickers)
            {
                var needed = sticker switch
                {
                    MotelyJokerSticker.Eternal => MotelyStake.Black,
                    MotelyJokerSticker.Perishable => MotelyStake.Orange,
                    MotelyJokerSticker.Rental => MotelyStake.Gold,
                    _ => MotelyStake.White,
                };
                if (config.Stake < needed)
                    return (sticker, $"it needs {needed} Stake{(needed == MotelyStake.Gold ? "" : " or higher")}, and this filter is on {config.Stake} Stake");
            }

            if (!stickers.Contains(MotelyJokerSticker.Eternal))
                return null;
            if (stickers.Contains(MotelyJokerSticker.Perishable))
                return (MotelyJokerSticker.Eternal, "a joker is never both Eternal and Perishable");
            if (clause.GetType().GetProperty("Jokers")?.GetValue(clause) is Array { Length: > 0 } jokers)
            {
                var names = jokers.Cast<object>().Select(j => j.ToString()!).ToArray();
                if (!names.Any(CanBeEternal))
                    return (MotelyJokerSticker.Eternal, $"{string.Join(", ", names)} can't be Eternal");
            }
            return null;
        }

        void ScanTags(TagClause clause, string section, string verdict)
        {
            if (clause.Antes.Length == 0 || clause.Antes.Any(ante => ante > 1))
                return;
            foreach (var tag in clause.Tags.Where(tag => IsLaterTag(tag.ToString())))
                warnings.Add($"{section} tag {tag}: it first appears in ante 2; {(clause.Tags.Length == 1 ? verdict : "this tag never counts.")}");
        }

        void ScanBosses(BossClause bossClause, string section, string verdict)
        {
            foreach (var blind in bossClause.Bosses)
            {
                var antes = bossClause.Antes;
                var impossible = antes.Where(a => !CanAppear(blind, a)).ToArray();
                if (impossible.Length == 0)
                    continue;

                var rule = blind.GetBossType() == MotelyBossBlindType.Finisher
                    ? "a showdown boss appears only in antes 8, 16, ..."
                    : $"{blind} first appears in ante {Math.Max(1, blind.GetBossMinAnte())}, and never in antes 8, 16, ...";
                warnings.Add(
                    impossible.Length == antes.Length
                        ? $"{section} boss {blind}: antes [{string.Join(", ", antes)}] are all impossible ({rule}); "
                            + (bossClause.Bosses.Length == 1 ? verdict : "this boss never counts.")
                        : $"{section} boss {blind}: ante(s) {string.Join(", ", impossible)} can never hold it ({rule})."
                );
            }
        }

        static bool CanAppear(MotelyBossBlind blind, int ante) =>
            ante >= 1
            && (
                blind.GetBossType() == MotelyBossBlindType.Finisher
                    ? ante % 8 == 0
                    : ante % 8 != 0 && ante >= blind.GetBossMinAnte()
            );
    }
}
