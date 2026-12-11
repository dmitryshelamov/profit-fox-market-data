using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     A contract the collection of order books is subscribed to, with what the collection keeps of it in memory. The messages of its
///     stream and the passes over the books use it on threads of their own: each takes it under its lock.
/// </summary>
internal sealed class OrderBookContract(Guid instrumentId, string symbol, OrderBook book, OrderBookWalls walls)
{
    public Lock Lock { get; } = new Lock();

    public Guid InstrumentId { get; } = instrumentId;

    public string Symbol { get; } = symbol;

    public OrderBook Book { get; } = book;

    public OrderBookWalls Walls { get; } = walls;

    /// <summary>
    ///     Its book was found crossed and its subscription is made again; set back by the next snapshot.
    /// </summary>
    public bool Resubscribing { get; set; }

    /// <summary>
    ///     The minute the samples of the book go to now; none until a sample of it comes.
    /// </summary>
    public OrderBookMinute? Minute { get; set; }

    /// <summary>
    ///     The column of five minutes of the map the samples of the book go to now; none until a sample of it comes.
    /// </summary>
    public OrderBookMapAccumulator? Map { get; set; }
}