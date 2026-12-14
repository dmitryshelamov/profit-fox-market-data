using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Entities.TradePrices;

/// <summary>
///     Which minutes of the collected instruments are collected whole.
/// </summary>
public sealed class TradePriceCoverage : AggregateRoot
{
    private TradePriceCoverage()
    {
    }

    public static TradePriceCoverage Create(DateTimeOffset closedBefore)
    {
        return new TradePriceCoverage();
    }

    public void Watch(Guid instrumentId, DateTimeOffset since)
    {
    }

    public void Lose(Guid instrumentId)
    {
    }

    public IReadOnlyList<CoveredMinutes> Close(DateTimeOffset closedBefore)
    {
        return [];
    }
}