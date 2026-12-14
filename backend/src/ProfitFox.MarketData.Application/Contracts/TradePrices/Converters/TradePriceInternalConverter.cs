using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;

namespace ProfitFox.MarketData.Application.Contracts.TradePrices.Converters;

public static class TradePriceInternalConverter
{
    public static TradePriceRowInternal ToInternal(this TradePriceRow row)
    {
        return new TradePriceRowInternal(row.Price, row.BuyVolume, row.SellVolume, row.BuyCount, row.SellCount);
    }

    public static LargeTradeInternal ToInternal(this LargeTrade trade)
    {
        return new LargeTradeInternal(trade.Time, trade.Side.ToString(), trade.Price, trade.Volume, trade.Turnover, trade.Fills);
    }
}