namespace ProfitFox.MarketData.Application.Ports.OrderBooks;

/// <summary>
///     The order books the collection holds in memory now, as their last sample left them; the book of now reads them without asking an
///     exchange.
/// </summary>
public interface ILiveOrderBooks
{
    /// <summary>
    ///     The book of the instrument as its last sample left it; none while it is not collected.
    /// </summary>
    LiveOrderBook? Get(Guid instrumentId);
}