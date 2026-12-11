using System.Collections.Concurrent;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Commands.OrderBooks.SaveOrderBookMinutes;
using ProfitFox.MarketData.Application.Contracts.Instruments;
using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Infrastructure.BackgroundServices;

/// <summary>
///     Collects the order books of the perpetual contracts of Bybit quoted in USDT while <see cref="OrderBookStreamSettings" /> enable
///     Bybit: it subscribes to the books of the listed ones at <see cref="OrderBookStreamSettings.Depth" /> levels a side, keeps each in
///     memory from its snapshot and the changes after it, and samples every collected book once a second, at a whole second of UTC, so
///     a pass sees all of them at one moment. It reads the catalog again every <see cref="OrderBookStreamSettings.RefreshSeconds" /> for
///     the contracts listed since and the ones Bybit did not take, and the settings with it: turned off, the collection ends its
///     subscriptions; with another depth, it subscribes to every contract anew. A book crossed on two samples in a row is subscribed to
///     again for a new snapshot. A delisted contract stays subscribed until the app restarts.
///     The samples of each minute make a minute of the book, the mean of each value over them, which ends with its minute or with the
///     subscription and is saved every <see cref="OrderBookStreamSettings.SaveSeconds" />; a save that fails is sent again at the next
///     one. A stop of the app loses the samples of the minute that goes on.
/// </summary>
internal sealed class OrderBookStreamBackgroundService(
    IServiceScopeFactory scopes,
    IBybitOrderBookStreamClient bybit,
    IOptionsMonitor<OrderBookStreamSettings> settings,
    OrderBookStreamMetrics metrics,
    TimeProvider time,
    ILogger<OrderBookStreamBackgroundService> logger) : BackgroundService
{
    private const string Usdt = "USDT";

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    // The contracts subscribed to, by symbol. The pass reads them while a read of the catalog adds to them.
    private readonly ConcurrentDictionary<string, OrderBookContract> _contracts = new ConcurrentDictionary<string, OrderBookContract>();

    // The subscriptions, which the read of the catalog and the resubscribing of crossed books change one at a time.
    private readonly List<IBybitOrderBookSubscription> _subscriptions = [];

    private readonly SemaphoreSlim _subscribing = new SemaphoreSlim(initialCount: 1, maxCount: 1);

    // The contracts whose books the last pass found crossed, to subscribe to again.
    private readonly ConcurrentQueue<OrderBookContract> _crossed = new ConcurrentQueue<OrderBookContract>();

    // The minutes that ended since the last save; the pass adds to them, the saving takes them.
    private readonly ConcurrentQueue<OrderBookMinute> _endedMinutes = new ConcurrentQueue<OrderBookMinute>();

    // The ended minutes not stored yet, by contract and time, which only the saving reads: a save that failed sends them again.
    private readonly Dictionary<(Guid InstrumentId, DateTimeOffset Time), OrderBookMinute> _unsavedMinutes = [];

    // The depth of the subscriptions there are.
    private int _depth;

    /// <summary>
    ///     Every sample of a collected book, with the id of its contract, on the thread of the pass.
    /// </summary>
    internal event Action<Guid, OrderBookSample>? Sampled;

    public override void Dispose()
    {
        _subscribing.Dispose();
        base.Dispose();
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        metrics.CountBooks(() => _contracts.Values.Count(contract => contract.Book.IsCollected));

        return Task.WhenAll(SubscribeAsync(stoppingToken), SampleAsync(stoppingToken), SaveAsync(stoppingToken));
    }

    // The minutes that ended, in a scope of their own. A save that fails is logged and sent again at the next save with what ended since:
    // a stored minute is replaced, so it is never counted twice.
    private async Task SaveMinutesAsync(CancellationToken stoppingToken)
    {
        while (_endedMinutes.TryDequeue(out OrderBookMinute? minute))
        {
            _unsavedMinutes[(minute.InstrumentId, minute.Time)] = minute;
        }

        if (_unsavedMinutes.Count == 0)
        {
            return;
        }

        try
        {
            await scopes.SendAsync(new SaveOrderBookMinutesCommand([.. _unsavedMinutes.Values]), stoppingToken);
            logger.LogDebug("Saved {Minutes} minutes of the order books of Bybit.", _unsavedMinutes.Count);
            _unsavedMinutes.Clear();
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Saving {Minutes} minutes of the order books failed; it is tried again at the next save.", _unsavedMinutes.Count);
        }
    }

    // Every SaveSeconds: what the samples gave since the last time.
    private async Task SaveAsync(CancellationToken stoppingToken)
    {
        // Valid here: the app checks the settings when it starts.
        OrderBookStreamSettings stream = settings.CurrentValue;

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(stream.SaveSeconds), time, stoppingToken);

            await SaveMinutesAsync(stoppingToken);

            stream = settings.CurrentOrLastValid(stream, logger);
        }
    }

    // Subscribes to what the catalog lists and is not subscribed to yet, again and again; the subscriptions end with the service.
    private async Task SubscribeAsync(CancellationToken stoppingToken)
    {
        // Valid here: the app checks the settings when it starts.
        OrderBookStreamSettings stream = settings.CurrentValue;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await _subscribing.WaitAsync(stoppingToken);

                try
                {
                    if (!stream.Bybit.Enabled || stream.Depth != _depth)
                    {
                        await UnsubscribeAsync();
                    }

                    if (stream.Bybit.Enabled)
                    {
                        await SubscribeToBybitAsync(stream.Depth, stoppingToken);
                    }
                }
                finally
                {
                    _subscribing.Release();
                }

                await Task.Delay(TimeSpan.FromSeconds(stream.RefreshSeconds), time, stoppingToken);

                stream = settings.CurrentOrLastValid(stream, logger);
            }
        }
        finally
        {
            await UnsubscribeAsync();
        }
    }

    // One subscription for the listed perpetual contracts quoted in USDT not subscribed to yet: all of them at the first read, later
    // only the ones listed since and the ones Bybit did not take.
    private async Task SubscribeToBybitAsync(int depth, CancellationToken stoppingToken)
    {
        IReadOnlyCollection<InstrumentInternal> instruments = await scopes.InstrumentsOrNoneAsync(Exchange.Bybit, logger, stoppingToken);

        var listed = instruments
            .Where(instrument => instrument.DelistedAt is null)
            .Select(instrument => (instrument.Id, Listing: (BybitListedInstrumentInternal)instrument.Listing))
            .Where(contract => IsUsdtPerpetual(contract.Listing) && !_contracts.ContainsKey(contract.Listing.Symbol))
            .ToDictionary(contract => contract.Listing.Symbol, contract => new OrderBookContract(contract.Id, contract.Listing.Symbol, OrderBook.Create(depth)));

        if (listed.Count == 0)
        {
            return;
        }

        try
        {
            _subscriptions.Add(
                await bybit.SubscribeAsync(
                    depth,
                    listed.Keys,
                    update => Update(listed, update),
                    symbols => Lost(listed, symbols),
                    _ =>
                    {
                        // A book is whole again with its snapshot, not with its connection.
                    },
                    stoppingToken));
            _depth = depth;

            foreach (OrderBookContract contract in listed.Values)
            {
                _contracts[contract.Symbol] = contract;
            }

            logger.LogInformation("Subscribed to the order books of {Count} perpetual contracts of Bybit, {Depth} levels a side.", listed.Count, depth);
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Subscribing to the order books of {Count} contracts of Bybit failed; it is tried again later.", listed.Count);
        }
    }

    private static bool IsUsdtPerpetual(BybitListedInstrumentInternal listing)
    {
        return listing is { Category: BybitCategory.Linear, ContractType: BybitContractType.LinearPerpetual, QuoteAsset: Usdt };
    }

    // Ends the subscriptions and forgets the contracts, so they are subscribed to anew when Bybit is on again.
    private async Task UnsubscribeAsync()
    {
        foreach (IBybitOrderBookSubscription subscription in _subscriptions)
        {
            await subscription.DisposeAsync();
        }

        _subscriptions.Clear();

        foreach (OrderBookContract contract in _contracts.Values)
        {
            lock (contract.Lock)
            {
                contract.Book.Lose();
                EndMinute(contract);
            }
        }

        _contracts.Clear();
    }

    // Called on the threads of the stream.
    private void Update(Dictionary<string, OrderBookContract> contracts, BybitOrderBookUpdate update)
    {
        if (!contracts.TryGetValue(update.Symbol, out OrderBookContract? contract))
        {
            return;
        }

        metrics.Received(time.GetUtcNow() - update.Time);

        lock (contract.Lock)
        {
            if (update.IsSnapshot)
            {
                contract.Book.Snapshot(update.Bids, update.Asks);
                contract.Resubscribing = false;
            }
            else
            {
                contract.Book.Update(update.Bids, update.Asks);
            }
        }
    }

    private void Lost(Dictionary<string, OrderBookContract> contracts, IReadOnlyCollection<string> symbols)
    {
        var resyncs = 0;

        foreach (string symbol in symbols)
        {
            OrderBookContract contract = contracts[symbol];

            lock (contract.Lock)
            {
                if (contract.Book.IsCollected)
                {
                    resyncs++;
                }

                contract.Book.Lose();
            }
        }

        metrics.Resynced(resyncs);
    }

    // A pass over the books at every whole second, and the subscriptions of the crossed ones made again after it.
    private async Task SampleAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            DateTimeOffset now = time.GetUtcNow();
            DateTimeOffset second = new DateTimeOffset(now.UtcTicks - now.UtcTicks % TimeSpan.TicksPerSecond, TimeSpan.Zero).Add(Second);
            await time.DelayUntilAsync(second, stoppingToken);

            Pass(second);
            await ResubscribeCrossedAsync(stoppingToken);
        }
    }

    private void Pass(DateTimeOffset second)
    {
        foreach (OrderBookContract contract in _contracts.Values)
        {
            OrderBookSample? sample;

            lock (contract.Lock)
            {
                sample = contract.Book.Sample(second);

                if (contract.Minute?.Time != MinuteRange.StartOfMinute(second))
                {
                    EndMinute(contract);
                }

                if (sample is not null)
                {
                    contract.Minute = (contract.Minute ?? OrderBookMinute.Start(contract.InstrumentId, MinuteRange.StartOfMinute(second))).Add(sample);
                }

                if (contract.Book.IsCrossed && !contract.Resubscribing)
                {
                    contract.Resubscribing = true;
                    _crossed.Enqueue(contract);
                    metrics.Resynced(books: 1);
                }
            }

            if (sample is not null)
            {
                Sampled?.Invoke(contract.InstrumentId, sample);
            }
        }
    }

    // Under the lock of the contract: its minute is over, by its end or by the end of the subscription.
    private void EndMinute(OrderBookContract contract)
    {
        if (contract.Minute is { } minute)
        {
            _endedMinutes.Enqueue(minute);
            contract.Minute = null;
        }
    }

    // A book crossed on two samples in a row lost a change Bybit did not tell of: a new subscription brings a new snapshot. When Bybit
    // refuses it, the contracts that lost their subscription with it are forgotten, and the next read of the catalog subscribes to them.
    private async Task ResubscribeCrossedAsync(CancellationToken stoppingToken)
    {
        while (_crossed.TryDequeue(out OrderBookContract? contract))
        {
            logger.LogWarning("The order book of {Symbol} was crossed on two samples in a row; it is subscribed to again.", contract.Symbol);

            await _subscribing.WaitAsync(stoppingToken);

            try
            {
                if (_subscriptions.FirstOrDefault(subscription => subscription.Symbols.Contains(contract.Symbol)) is not { } subscription)
                {
                    continue;
                }

                try
                {
                    await subscription.ResubscribeAsync(contract.Symbol, stoppingToken);
                }
                catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(exception, "Subscribing to the order book of {Symbol} again failed; it is tried again later.", contract.Symbol);
                    ForgetUnsubscribed();
                }
            }
            finally
            {
                _subscribing.Release();
            }
        }
    }

    // Forgets the contracts no subscription has among its symbols any more.
    private void ForgetUnsubscribed()
    {
        HashSet<string> subscribed = [.. _subscriptions.SelectMany(subscription => subscription.Symbols)];

        foreach (string symbol in _contracts.Keys.Where(symbol => !subscribed.Contains(symbol)))
        {
            _contracts.TryRemove(symbol, out _);
        }
    }
}