using BalatroSeedOracle.Helpers;
using BalatroSeedOracle.Models;
using Xunit;

namespace BalatroSeedOracle.Tests;

/// <summary>A long search finds more than the grid keeps. What it keeps is the best, not the latest.</summary>
public class LiveResultsTests
{
    private static SearchResult Result(int score, int n) => new() { Seed = $"S{n}", TotalScore = score };

    private static string Seeds(IEnumerable<SearchResult> results) => string.Join(' ', results.Select(r => r.Seed));

    [Fact]
    public void TheBestSeedStays_HoweverEarlyItWasFound()
    {
        var shown = new List<SearchResult>();
        LiveResults.Add(shown, Result(99, 0), 3);
        for (var n = 1; n <= 50; n++)
            LiveResults.Add(shown, Result(n % 5, n), 3);
        Assert.Contains(shown, r => r.Seed == "S0");
        Assert.Equal([99, 4, 4], shown.Select(r => r.TotalScore));
    }

    [Fact]
    public void EqualScores_KeepTheNewest()
    {
        var shown = new List<SearchResult>();
        for (var n = 0; n < 6; n++)
            LiveResults.Add(shown, Result(0, n), 3);
        Assert.Equal("S3 S4 S5", Seeds(shown));
    }

    [Fact]
    public void ReadBackFromTheFile_ItIsTheSameSet()
    {
        var random = new Random(1);
        var all = Enumerable.Range(0, 2000).Select(n => Result(random.Next(40), n)).ToList();
        var shown = new List<SearchResult>();
        foreach (var result in all)
            LiveResults.Add(shown, result, 100);
        Assert.Equal(Seeds(shown), Seeds(LiveResults.Best(all, 100)));
    }

    [Fact]
    public void ANewBest_IsNeverSkipped()
    {
        var gate = new LiveResultGate(1);
        Assert.True(gate.TryEnter(5));
        Assert.False(gate.TryEnter(5));
        Assert.True(gate.TryEnter(6));
        Assert.False(gate.TryEnter(6));
        gate.ForgetBest();
        Assert.True(gate.TryEnter(1));
    }
}
