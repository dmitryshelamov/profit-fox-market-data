using Microsoft.Extensions.Time.Testing;

using ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Exchanges.Bybit;

[TestFixture]
public class BybitArchiveBandwidthTests
{
    [SetUp]
    public void SetUp()
    {
        _time = new FakeTimeProvider(Start);
        _bandwidth = new BybitArchiveBandwidth(_time) { MegabitsPerSecond = 20 };
    }

    private static readonly DateTimeOffset Start = new DateTimeOffset(year: 2026, month: 12, day: 14, hour: 3, minute: 0, second: 0, TimeSpan.Zero);

    private FakeTimeProvider _time = null!;
    private BybitArchiveBandwidth _bandwidth = null!;

    [Test]
    public async Task A_higher_limit_lets_the_next_read_go_at_once()
    {
        _bandwidth.Count(25_000_000);

        _bandwidth.MegabitsPerSecond = 40;

        await _bandwidth.WaitAsync(CancellationToken.None).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task A_read_under_the_limit_does_not_wait()
    {
        _bandwidth.Count(10_000_000);
        _time.Advance(TimeSpan.FromSeconds(5));
        _bandwidth.Count(10_000_000);

        await _bandwidth.WaitAsync(CancellationToken.None).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task A_read_waits_until_the_mean_speed_of_the_last_ten_seconds_falls_to_the_limit()
    {
        // 25 MB in the last ten seconds: 20 megabits a second.
        _bandwidth.Count(15_000_000);
        _time.Advance(TimeSpan.FromSeconds(4));
        _bandwidth.Count(10_000_000);

        Task waiting = _bandwidth.WaitAsync(CancellationToken.None).AsTask();
        _time.Advance(TimeSpan.FromSeconds(5.9));
        bool beforeTheFirstLeft = waiting.IsCompleted;
        _time.Advance(TimeSpan.FromSeconds(0.1));

        await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(beforeTheFirstLeft, Is.False);
    }
}