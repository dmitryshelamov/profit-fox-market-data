using MediatR;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using NSubstitute;

using ProfitFox.MarketData.Application.Ports.TradePrices;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.TradePrices.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradePrices;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradePrices;

/// <summary>
///     What the tests of the reads of trades by price share: the database emptied with SOLUSDT, BTCUSDT and a share in the catalog, the
///     clock of the app at <see cref="Now" />, what the collection counted and did not store yet in <see cref="Live" />, and the ways to
///     store minutes, hours, days, large orders and coverage as the collection does.
/// </summary>
internal sealed class TradePriceReadFixture : IAsyncDisposable
{
    /// <summary>
    ///     14:32:05 of 13.12: the candle of 15 minutes of 14:30 goes on.
    /// </summary>
    public static readonly DateTimeOffset Now = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 14, minute: 32, second: 5, TimeSpan.Zero);

    public static readonly DateTimeOffset Midnight = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 0, minute: 0, second: 0, TimeSpan.Zero);

    public static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    public static readonly Instrument Btc = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear());

    public static readonly Instrument Share = InstrumentGenerator.Generate(TInvestListedShareGenerator.Generate());

    private readonly ServiceProvider _services;

    private TradePriceReadFixture(ServiceProvider services, ILiveTradePrices live)
    {
        _services = services;
        Live = live;
    }

    /// <summary>
    ///     What the collection counted and did not store yet; nothing unless a test says so.
    /// </summary>
    public ILiveTradePrices Live { get; }

    public static async Task<TradePriceReadFixture> CreateAsync()
    {
        await IntegrationEnvironment.ResetDatabase();
        ILiveTradePrices live = Substitute.For<ILiveTradePrices>();
        live.UnsavedMinutes(Arg.Any<Guid>()).Returns([]);
        live.UnsavedLargeTrades(Arg.Any<Guid>(), Arg.Any<decimal>()).Returns([]);
        ServiceProvider services = IntegrationEnvironment.Services(registered => registered
            .AddSingleton<TimeProvider>(new FakeTimeProvider(Now))
            .AddSingleton(live));
        await services.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol, Btc, Share], CancellationToken.None);

        return new TradePriceReadFixture(services, live);
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
    }

    public async Task<TResponse> ReadAsync<TResponse>(IRequest<TResponse> query)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(query, CancellationToken.None);
    }

    public static TradePriceRow Bought(decimal price, decimal volume, int count = 1)
    {
        return new TradePriceRow(price, volume, sellVolume: 0m, count, sellCount: 0);
    }

    public static TradePriceRow Sold(decimal price, decimal volume, int count = 1)
    {
        return new TradePriceRow(price, buyVolume: 0m, volume, buyCount: 0, count);
    }

    public async Task MinuteAsync(Instrument instrument, DateTimeOffset minute, params TradePriceRow[] rows)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ITradePriceMinuteRepository>()
            .SaveAsync([new TradePriceMinute(instrument.Id, minute, rows)], CancellationToken.None);
    }

    public async Task BuildAsync(TradePricePeriod period, DateTimeOffset time)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ITradePricePeriodRepository>().BuildAsync(period, time, CancellationToken.None);
    }

    public async Task CoverAsync(Instrument instrument, DateTimeOffset from, DateTimeOffset to)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ITradePriceCoverageRepository>()
            .AddAsync([new CoveredMinutes(instrument.Id, from, to)], CancellationToken.None);
    }

    public async Task LargeAsync(params LargeTrade[] trades)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ILargeTradeRepository>().SaveAsync(trades, CancellationToken.None);
    }

    public static LargeTrade Large(DateTimeOffset time, TradeSide side, decimal turnover, Instrument? instrument = null)
    {
        return new LargeTrade((instrument ?? Sol).Id, time, side, price: 50m, volume: turnover / 50m, turnover, fills: 2);
    }
}