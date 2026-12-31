using System.Text;
using BalatroSeedOracle.Analysis;
using BalatroSeedOracle.Helpers;
using Motely;
using Motely.Enums;
using Motely.Filters;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>
/// What the analyzer shows for a seed is what a search finds in it: for random seeds, each thing
/// on show is asked for at exactly its place, and a column of the results is the number of times
/// it is on show. Seeds that offer Hieroglyph or Petroglyph are left out: there a search takes
/// the voucher as bought and the analyzer doesn't. Bought, it brings one more voucher, which changes
/// the later ones, and from ante 2 it leads back to ante 1, which then offers four more packs.
/// </summary>
public class AnalyzerAgreesWithSearchTests
{
    private const int Seeds = 60;
    private const int LastAnte = 8;

    [Fact]
    public async Task WhatIsShown_IsWhatIsFoundAndCounted()
    {
        var random = new Random(20261231);
        var wrong = new List<string>();
        var checkedKinds = new HashSet<string>();
        for (var done = 0; done < Seeds; )
        {
            const string letters = "ABCDEFGHIJKLMNPQRSTUVWXYZ123456789";
            var seed = new string(Enumerable.Range(0, 8).Select(_ => letters[random.Next(letters.Length)]).ToArray());
            var deck = One(Enum.GetValues<MotelyDeck>());
            var stake = One(Enum.GetValues<MotelyStake>());
            var analysis = MotelyUnitTestAnalyzer.Analyze(new(seed, deck, stake, LastAnte));
            Assert.Null(analysis.Error);
            if (analysis.Antes.Any(a => a.Voucher is MotelyVoucher.Hieroglyph or MotelyVoucher.Petroglyph))
                continue;
            done++;

            var antes = analysis.Antes.Where(a => a.Ante >= 1).OrderBy(_ => random.Next()).Take(4).ToArray();
            var from = antes[0];
            var clauses = new List<(string Text, int Count)>
            {
                ($"boss: {from.Boss}\n", antes.Count(a => a.Boss == from.Boss)),
                ($"voucher: {from.Voucher}\n", antes.Count(a => a.Voucher == from.Voucher)),
                ($"smallBlindTag: {from.SmallBlindTag}\n", antes.Count(a => a.SmallBlindTag == from.SmallBlindTag)),
                ($"bigBlindTag: {from.BigBlindTag}\n", antes.Count(a => a.BigBlindTag == from.BigBlindTag)),
            };
            var pack = random.Next(from.Packs.Count);
            clauses.Add(($"boosterPack: {from.Packs[pack].Type}\n    rolls: [{pack}]\n", antes.Count(a => pack < a.Packs.Count && a.Packs[pack].Type == from.Packs[pack].Type)));
            for (var i = 0; i < 4; i++)
            {
                var slot = random.Next(antes.Min(a => a.ShopQueue.Count)); // ante 1 shows fewer
                var inShop = from.ShopQueue[slot];
                if (Clause(inShop) is { } shopClause)
                    clauses.Add((shopClause + $"    sources:\n      shopItems: [{slot}]\n", antes.Count(a => Answers(a.ShopQueue[slot], inShop))));
                pack = random.Next(from.Packs.Count);
                var inPack = One(from.Packs[pack].Items);
                if (Clause(inPack) is { } packClause)
                    clauses.Add((packClause + $"    sources:\n      boosterPacks: [{pack}]\n", antes.Where(a => pack < a.Packs.Count).Sum(a => a.Packs[pack].Items.Count(item => Answers(item, inPack)))));
            }

            var text = new StringBuilder($"deck: {deck}\nstake: {stake}\nshould:\n");
            foreach (var clause in clauses)
                text.Append($"  - {clause.Text}    antes: [{string.Join(", ", antes.Select(a => a.Ante))}]\n    score: 3\n");
            Assert.True(FilterCheck.TryCheck(text.ToString(), out var config, out _, out var error), $"{error}\n{text}");

            var (total, columns) = (0, Array.Empty<int>());
            using var search = MotelySearchBuilder.CreateSettings(config)
                .WithDeck(deck).WithStake(stake).WithThreadCount(1).WithSeedList([seed])
                .WithScoredResultCallback(r => (total, columns) = (r.Score, r.TallyValuesSpan.ToArray()))
                .Start(CancellationToken.None);
            await search.WaitForCompletionAsync(CancellationToken.None);

            Assert.Equal(clauses.Count, columns.Length);
            for (var i = 0; i < columns.Length; i++)
            {
                checkedKinds.Add(clauses[i].Text.Split(':')[0]);
                if (columns[i] != clauses[i].Count)
                    wrong.Add($"{seed} {deck} {stake} {clauses[i].Text.Replace("\n", " ")}: found {columns[i]}, shown {clauses[i].Count}");
            }
            if (total != 3 * clauses.Sum(c => c.Count))
                wrong.Add($"{seed} {deck} {stake}: total {total}, shown {3 * clauses.Sum(c => c.Count)}");
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        foreach (var kind in new[] { "boss", "voucher", "smallBlindTag", "bigBlindTag", "boosterPack", "joker", "tarotCard", "planetCard", "spectralCard", "standardCard" })
            Assert.Contains(kind, checkedKinds);

        T One<T>(IReadOnlyList<T> all) => all[random.Next(all.Count)];
    }

    /// <summary>The clause that asks for this item with all that is on it.</summary>
    private static string? Clause(MotelyAnalyzedItem item)
    {
        var stickers = new[] { item.IsEternal ? "Eternal" : null, item.IsPerishable ? "Perishable" : null, item.IsRental ? "Rental" : null }.OfType<string>().ToArray();
        var extras = (item.Edition == MotelyItemEdition.None ? "" : $"    edition: {item.Edition}\n")
            + (item.Seal == MotelyItemSeal.None ? "" : $"    seal: {item.Seal}\n")
            + (item.Enhancement == MotelyItemEnhancement.None ? "" : $"    enhancement: {item.Enhancement}\n")
            + (stickers.Length == 0 ? "" : $"    stickers: [{string.Join(", ", stickers)}]\n");
        return item.TypeCategory switch
        {
            MotelyItemTypeCategory.Joker => $"joker: {item.Type}\n{extras}",
            MotelyItemTypeCategory.TarotCard => $"tarotCard: {item.Type}\n",
            MotelyItemTypeCategory.PlanetCard => $"planetCard: {item.Type}\n",
            MotelyItemTypeCategory.SpectralCard => $"spectralCard: {item.Type}\n",
            MotelyItemTypeCategory.Standardcard => $"standardCard: {item.StandardcardRank}Of{item.StandardcardSuit}\n{extras}",
            _ => null,
        };
    }

    /// <summary>What the clause doesn't mention may be anything, so a card with more on it counts too.</summary>
    private static bool Answers(MotelyAnalyzedItem item, MotelyAnalyzedItem wanted) =>
        item.TypeCategory == wanted.TypeCategory
        && (wanted.TypeCategory == MotelyItemTypeCategory.Standardcard
            ? (item.StandardcardRank, item.StandardcardSuit) == (wanted.StandardcardRank, wanted.StandardcardSuit)
            : item.Type == wanted.Type)
        && (wanted.Edition == MotelyItemEdition.None || item.Edition == wanted.Edition)
        && (wanted.Seal == MotelyItemSeal.None || item.Seal == wanted.Seal)
        && (wanted.Enhancement == MotelyItemEnhancement.None || item.Enhancement == wanted.Enhancement)
        && (item.IsEternal || !wanted.IsEternal)
        && (item.IsPerishable || !wanted.IsPerishable)
        && (item.IsRental || !wanted.IsRental);
}
