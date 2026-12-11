using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Collects the order books of the perpetual contracts of Bybit quoted in USDT while <see cref="OrderBookStreamSettings" /> enable
///     Bybit.
/// </summary>
internal sealed class OrderBookStreamBackgroundService(
    IServiceScopeFactory scopes,
    IBybitOrderBookStreamClient bybit,
    IOptionsMonitor<OrderBookStreamSettings> settings,
    TimeProvider time,
    ILogger<OrderBookStreamBackgroundService> logger) : BackgroundService
{
    /// <summary>
    ///     Every sample of a collected book, with the id of its contract, on the thread of the pass.
    /// </summary>
    internal event Action<Guid, OrderBookSample>? Sampled;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _ = (scopes, bybit, settings, time, logger, Sampled);

        return Task.CompletedTask;
    }
}