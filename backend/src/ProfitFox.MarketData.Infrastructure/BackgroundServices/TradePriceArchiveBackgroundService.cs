using Microsoft.Extensions.Hosting;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Rebuilds the days of trades by price from the archive.
/// </summary>
internal sealed class TradePriceArchiveBackgroundService : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        return Task.CompletedTask;
    }
}