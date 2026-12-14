namespace ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

/// <summary>
///     The speed the archive of trades of Bybit is read at.
/// </summary>
internal sealed class BybitArchiveBandwidth(TimeProvider time)
{
    public int MegabitsPerSecond { get; set; } = 20;

    public ValueTask WaitAsync(CancellationToken cancellationToken)
    {
        _ = time.GetUtcNow();

        return ValueTask.CompletedTask;
    }

    public void Count(int bytes)
    {
    }
}