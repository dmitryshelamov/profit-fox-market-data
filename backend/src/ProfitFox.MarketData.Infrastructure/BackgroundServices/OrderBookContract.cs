using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     A contract the collection of order books is subscribed to, or was, with what the collection keeps of it in memory. The messages of
///     its stream, the passes over the books, the trades and the saving use it on threads of their own: each takes it under its lock. A
///     contract whose subscription ended keeps its walls, which are saved as before and go on once it is subscribed to anew, with a new
///     book.
/// </summary>
internal sealed class OrderBookContract(Guid instrumentId, string symbol, OrderBook book, OrderBookWalls walls)
{
    public Lock Lock { get; } = new Lock();

    public Guid InstrumentId { get; } = instrumentId;

    public string Symbol { get; } = symbol;

    /// <summary>
    ///     The book of the subscription of now; a new one for each subscription.
    /// </summary>
    public OrderBook Book { get; set; } = book;

    /// <summary>
    ///     Its subscription ended: the passes leave it out until it is subscribed to anew.
    /// </summary>
    public bool Detached { get; set; }

    /// <summary>
    ///     When its subscription ended the last time: its walls end as lost then if it leaves the catalog before a new one.
    /// </summary>
    public DateTimeOffset DetachedAt { get; set; }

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