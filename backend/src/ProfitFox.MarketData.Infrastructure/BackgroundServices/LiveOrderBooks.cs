using System.Collections.Concurrent;

using ProfitFox.MarketData.Application.Ports.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     The last sample of every collected book, which the collection puts here after each pass and the book of now reads.
/// </summary>
internal sealed class LiveOrderBooks : ILiveOrderBooks
{
    private readonly ConcurrentDictionary<Guid, LiveOrderBook> _books = new ConcurrentDictionary<Guid, LiveOrderBook>();

    public LiveOrderBook? Get(Guid instrumentId)
    {
        return _books.GetValueOrDefault(instrumentId);
    }

    /// <summary>
    ///     The book of the instrument as its last sample left it.
    /// </summary>
    public void Publish(Guid instrumentId, LiveOrderBook book)
    {
        _books[instrumentId] = book;
    }

    /// <summary>
    ///     The book of the instrument is not collected now.
    /// </summary>
    public void Remove(Guid instrumentId)
    {
        _books.TryRemove(instrumentId, out _);
    }

    /// <summary>
    ///     No book is collected now.
    /// </summary>
    public void Clear()
    {
        _books.Clear();
    }
}