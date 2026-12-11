using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.OrderBooks;

public static class OrderBookMapColumnGenerator
{
    /// <summary>
    ///     A column of the map of the book of an instrument at <paramref name="time" />: five minutes of 300 samples, buy orders worth 1000
    ///     in row 5470 and sell orders worth 2000 in row 5480 unless said otherwise.
    /// </summary>
    public static OrderBookMapColumn Generate(
        Guid instrumentId,
        DateTimeOffset time,
        MapInterval interval = MapInterval.FiveMinutes,
        int samples = 300,
        int bidFrom = 5470,
        double[]? bids = null,
        int askFrom = 5480,
        double[]? asks = null)
    {
        return new OrderBookMapColumn(instrumentId, interval, time, samples, bidFrom, bids ?? [1000], askFrom, asks ?? [2000]);
    }
}