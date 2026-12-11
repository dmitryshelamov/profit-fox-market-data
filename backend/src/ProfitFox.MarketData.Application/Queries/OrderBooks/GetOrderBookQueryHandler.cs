using MediatR;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Contracts.OrderBooks.Converters;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Application.Queries.OrderBooks;

/// <summary>
///     The book of a perpetual contract of Bybit quoted in USDT is the last sample the collection holds in memory; no exchange is asked.
///     The book of a spot pair of Bybit is a snapshot Bybit gives on request, sampled the same way. A delisted instrument and any other
///     instrument have no book now.
/// </summary>
internal sealed class GetOrderBookQueryHandler(IInstrumentRepository instruments, ILiveOrderBooks books, IBybitOrderBookClient spot)
    : IRequestHandler<GetOrderBookQuery, OrderBookInternal>
{
    private const string Usdt = "USDT";

    /// <exception cref="InstrumentNotFoundException">The catalog has no instrument of the id.</exception>
    /// <exception cref="ExchangePausedException">Bybit limited the requests, for a spot pair.</exception>
    /// <exception cref="TransientExchangeException">Bybit did not answer for a spot pair.</exception>
    /// <exception cref="HttpRequestException">Bybit refused the book of a spot pair.</exception>
    public async Task<OrderBookInternal> Handle(GetOrderBookQuery request, CancellationToken cancellationToken)
    {
        Instrument instrument = await instruments.GetAsync(request.InstrumentId, cancellationToken)
            ?? throw new InstrumentNotFoundException(request.InstrumentId);

        if (instrument.DelistedAt is not null || instrument.Listing is not BybitListedInstrument listing)
        {
            return OrderBookInternal.None;
        }

        if (listing is { Category: BybitCategory.Linear, ContractType: BybitContractType.LinearPerpetual, QuoteAsset: Usdt })
        {
            return books.Get(instrument.Id)?.ToInternal() ?? OrderBookInternal.None;
        }

        if (listing.Category == BybitCategory.Spot)
        {
            BybitOrderBookSnapshot snapshot = await spot.GetSpotAsync(listing.Symbol, cancellationToken);
            var book = OrderBook.Create(IBybitOrderBookClient.Depth);
            book.Snapshot(snapshot.Bids, snapshot.Asks);

            return book.Sample(snapshot.Time) is { } sample ? sample.ToInternal() : OrderBookInternal.None;
        }

        return OrderBookInternal.None;
    }
}