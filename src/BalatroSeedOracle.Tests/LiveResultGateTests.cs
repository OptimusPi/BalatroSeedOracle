using BalatroSeedOracle.Helpers;
using Xunit;

namespace BalatroSeedOracle.Tests;

// The search posts each match to the UI thread. The gate caps how many wait there, so a filter that
// matches nearly every seed (a bare `joker:` clause) cannot queue results without limit.
public class LiveResultGateTests
{
    [Fact]
    public void LetsResultsInUpToCapacity_ThenSkips()
    {
        var gate = new LiveResultGate(3);

        Assert.True(gate.TryEnter());
        Assert.True(gate.TryEnter());
        Assert.True(gate.TryEnter());
        Assert.False(gate.TryEnter());
        Assert.False(gate.TryEnter());
    }

    [Fact]
    public void ARefusedResultDoesNotTakeAPlace()
    {
        var gate = new LiveResultGate(1);
        Assert.True(gate.TryEnter());
        Assert.False(gate.TryEnter());

        gate.Leave();

        Assert.True(gate.TryEnter());
    }

    [Fact]
    public void TakeSkipped_IsTrueOnceAfterASkip_AndFalseWhenNothingWasSkipped()
    {
        var gate = new LiveResultGate(1);
        Assert.True(gate.TryEnter());
        Assert.False(gate.TakeSkipped());

        Assert.False(gate.TryEnter());

        Assert.True(gate.TakeSkipped());
        Assert.False(gate.TakeSkipped());
    }

    [Fact]
    public async Task ManyThreadsAtOnce_NeverHaveMoreThanCapacityWaiting()
    {
        const int capacity = 256;
        var gate = new LiveResultGate(capacity);
        int entered = 0;

        await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() =>
        {
            for (int i = 0; i < 100_000; i++)
                if (gate.TryEnter())
                    Interlocked.Increment(ref entered);
        })));

        Assert.Equal(capacity, entered);
        Assert.True(gate.TakeSkipped());
    }
}
