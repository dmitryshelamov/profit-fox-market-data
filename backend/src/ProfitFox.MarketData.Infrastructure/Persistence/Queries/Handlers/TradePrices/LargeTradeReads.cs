using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;

namespace ProfitFox.MarketData.Infrastructure.Persistence.Queries.Handlers.TradePrices;

/// <summary>
///     What the reads of large orders check the same way.
/// </summary>
internal static class LargeTradeReads
{
    /// <summary>
    ///     Refuses a least turnover below the one storage keeps the orders from: the orders under it are not there to read.
    /// </summary>
    /// <exception cref="QueryRefusedException">The least turnover is below the one of the settings.</exception>
    public static void RefuseBelowStorage(decimal minTurnover, IOptionsMonitor<TradePriceStreamSettings> settings)
    {
        decimal stored = settings.CurrentValue.LargeTradeMinTurnover;

        if (minTurnover < stored)
        {
            throw new QueryRefusedException($"The least turnover must be {stored} or more: storage keeps the orders from it.");
        }
    }
}