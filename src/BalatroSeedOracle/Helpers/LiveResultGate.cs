using System.Threading;

namespace BalatroSeedOracle.Helpers;

/// <summary>
/// Limits how many search results wait for the UI thread at once. Worker threads call
/// <see cref="TryEnter"/> before posting a result and the UI thread calls <see cref="Leave"/> when it
/// takes one. Past <c>capacity</c> a result is skipped (the seed lake still has it), so a filter that
/// matches nearly every seed cannot queue results faster than the UI drains them.
/// </summary>
public sealed class LiveResultGate(int capacity)
{
    private int _waiting;
    private int _skipped;
    private int _best = int.MinValue;

    /// <summary>
    /// Like <see cref="TryEnter()"/>, but a score above every one before always gets in: the best
    /// seed must not wait for the end of the search to be seen.
    /// </summary>
    public bool TryEnter(int score)
    {
        for (var best = Volatile.Read(ref _best); score > best; )
        {
            var seen = Interlocked.CompareExchange(ref _best, score, best);
            if (seen == best)
            {
                Interlocked.Increment(ref _waiting);
                return true;
            }
            best = seen;
        }
        return TryEnter();
    }

    /// <summary>Another search starts: its scores aren't compared with the last one's.</summary>
    public void ForgetBest() => Volatile.Write(ref _best, int.MinValue);

    /// <summary>True when one more result may be posted. False counts as a skipped result.</summary>
    public bool TryEnter()
    {
        if (Interlocked.Increment(ref _waiting) <= capacity)
            return true;
        Interlocked.Decrement(ref _waiting);
        Volatile.Write(ref _skipped, 1);
        return false;
    }

    /// <summary>The UI thread took one posted result.</summary>
    public void Leave() => Interlocked.Decrement(ref _waiting);

    /// <summary>True once if any result was skipped since the last call.</summary>
    public bool TakeSkipped() => Interlocked.Exchange(ref _skipped, 0) != 0;
}
