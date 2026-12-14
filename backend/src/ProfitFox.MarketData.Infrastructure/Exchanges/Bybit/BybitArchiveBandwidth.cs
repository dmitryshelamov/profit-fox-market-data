using ProfitFox.MarketData.Infrastructure.BackgroundServices;

namespace ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

/// <summary>
///     Holds the reading of the archive of trades of Bybit to <see cref="MegabitsPerSecond" /> on average over the last ten seconds,
///     whatever number of files is read at a time: a read waits while the bytes of the last ten seconds reach the limit, until enough of
///     them are older than that. The archive of trades by price makes it follow its settings, read at every read. The bytes read go to
///     the metrics of the archive. Safe from any thread.
/// </summary>
internal sealed class BybitArchiveBandwidth(TimeProvider time, TradePriceMetrics? metrics = null)
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(10);

    private readonly Lock _lock = new Lock();

    // The reads of the last ten seconds, the oldest first, and their bytes.
    private readonly Queue<(DateTimeOffset Time, long Bytes)> _reads = new Queue<(DateTimeOffset Time, long Bytes)>();

    private long _bytes;

    private int _megabitsPerSecond = 20;

    // Where the limit is read from at every read, once the collection says so.
    private Func<int>? _follow;

    /// <summary>
    ///     The limit now: the one the bandwidth follows, or the one set.
    /// </summary>
    public int MegabitsPerSecond
    {
        get => _follow?.Invoke() ?? _megabitsPerSecond;
        set => _megabitsPerSecond = value;
    }

    /// <summary>
    ///     Waits until a read keeps the mean speed of the last ten seconds under the limit; at once when it does.
    /// </summary>
    public async ValueTask WaitAsync(CancellationToken cancellationToken)
    {
        while (Wait() is { } wait && wait > TimeSpan.Zero)
        {
            await Task.Delay(wait, time, cancellationToken);
        }
    }

    /// <summary>
    ///     A read of <paramref name="bytes" /> was made now.
    /// </summary>
    public void Count(int bytes)
    {
        lock (_lock)
        {
            _reads.Enqueue((time.GetUtcNow(), bytes));
            _bytes += bytes;
        }

        metrics?.Read(bytes);
    }

    /// <summary>
    ///     From now on the limit is read from <paramref name="megabitsPerSecond" /> at every read, so a change of the settings holds the
    ///     reads that go on as well.
    /// </summary>
    public void Follow(Func<int> megabitsPerSecond)
    {
        _follow = megabitsPerSecond;
    }

    // How long until the bytes of the last ten seconds are under what the limit lets through ten seconds; zero when they are now.
    private TimeSpan Wait()
    {
        lock (_lock)
        {
            DateTimeOffset now = time.GetUtcNow();

            while (_reads.TryPeek(out (DateTimeOffset Time, long Bytes) oldest) && oldest.Time + Window <= now)
            {
                _reads.Dequeue();
                _bytes -= oldest.Bytes;
            }

            long allowed = MegabitsPerSecond * 1_000_000L / 8 * (long)Window.TotalSeconds;
            long left = _bytes;

            foreach ((DateTimeOffset read, long bytes) in _reads)
            {
                if (left < allowed)
                {
                    break;
                }

                left -= bytes;

                if (left < allowed)
                {
                    return read + Window - now;
                }
            }

            return TimeSpan.Zero;
        }
    }
}