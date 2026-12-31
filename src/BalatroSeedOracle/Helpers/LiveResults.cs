using System.Collections.Generic;
using System.Linq;
using BalatroSeedOracle.Models;

namespace BalatroSeedOracle.Helpers;

/// <summary>
/// Which results stay on show when a search has found more than the grid keeps: the best, and
/// among equal scores the newest.
/// </summary>
public static class LiveResults
{
    /// <summary>Add a result, in place of the oldest of the lowest scores when there are <paramref name="max"/>.</summary>
    public static void Add(IList<SearchResult> shown, SearchResult result, int max)
    {
        var worst = 0;
        for (var i = 0; i < shown.Count; i++)
        {
            // A continued search goes over a few batches again.
            if (shown[i].Seed == result.Seed)
                return;
            if (shown[i].TotalScore < shown[worst].TotalScore)
                worst = i;
        }
        if (shown.Count >= max)
        {
            if (result.TotalScore < shown[worst].TotalScore)
                return;
            shown.RemoveAt(worst);
        }
        shown.Add(result);
    }

    /// <summary>The best <paramref name="max"/> of any number of results, in the order they came.</summary>
    public static List<SearchResult> Best(IEnumerable<SearchResult> results, int max)
    {
        var best = new PriorityQueue<(SearchResult Result, long At), (int Score, long At)>();
        long at = 0;
        foreach (var result in results)
        {
            best.Enqueue((result, at), (result.TotalScore, at));
            at++;
            if (best.Count > max)
                best.Dequeue();
        }
        return best.UnorderedItems.OrderBy(item => item.Element.At).Select(item => item.Element.Result).ToList();
    }
}
