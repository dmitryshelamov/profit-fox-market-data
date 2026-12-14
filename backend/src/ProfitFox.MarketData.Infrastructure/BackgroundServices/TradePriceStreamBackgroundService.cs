using Microsoft.Extensions.Hosting;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Collects the trades by price.
/// </summary>
internal sealed class TradePriceStreamBackgroundService : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        return Task.CompletedTask;
    }
}