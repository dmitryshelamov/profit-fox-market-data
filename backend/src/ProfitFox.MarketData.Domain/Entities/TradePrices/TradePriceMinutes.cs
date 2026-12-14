using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Entities.TradePrices;

/// <summary>
///     The minutes by price of the instruments being collected while they go on.
/// </summary>
public sealed class TradePriceMinutes : AggregateRoot
{
    public TimeSpan Late { get; }

    private TradePriceMinutes(TimeSpan late)
    {
        Late = late;
    }

    public static TradePriceMinutes Create(TimeSpan late)
    {
        return new TradePriceMinutes(late);
    }

    public bool Count(Guid instrumentId, DateTimeOffset time, decimal price, decimal size, bool bought)
    {
        return true;
    }

    public IReadOnlyList<TradePriceMinute> Close(DateTimeOffset now)
    {
        return [];
    }
}