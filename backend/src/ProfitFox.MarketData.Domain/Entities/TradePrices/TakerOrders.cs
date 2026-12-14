using ProfitFox.MarketData.Domain.Entities.Base;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Domain.Entities.TradePrices;

/// <summary>
///     The taker orders of the collected instruments.
/// </summary>
public sealed class TakerOrders : AggregateRoot
{
    private TakerOrders()
    {
    }

    public static TakerOrders Create()
    {
        return new TakerOrders();
    }

    public void Count(Guid instrumentId, DateTimeOffset time, decimal price, decimal size, bool bought)
    {
    }

    public IReadOnlyList<LargeTrade> Take(DateTimeOffset now, decimal minTurnover)
    {
        return [];
    }
}