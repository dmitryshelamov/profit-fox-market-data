using MediatR;

using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Application.Contracts.TradingSchedule;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.TradingSchedule;
using ProfitFox.MarketData.Domain.Entities.Candles;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.TradingSchedule;

[TestFixture]
public class CheckTInvestTradingCalendarQueryHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _scope = _services.CreateAsyncScope();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Share], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly Instrument Share = InstrumentGenerator.Generate(TInvestListedShareGenerator.Generate());

    // Tuesday noon: Monday the 9th is the last past day.
    private static readonly DateTimeOffset Now = new DateTimeOffset(year: 2026, month: 11, day: 10, hour: 12, minute: 0, second: 0, TimeSpan.Zero);

    // From November on 10:00–18:55 in Moscow, 07:00–15:55 UTC; Wednesday the 4th, a public holiday, does not trade.
    private static readonly TInvestTradingCalendar Calendar = new TInvestTradingCalendar(
        [
            new TInvestCalendarPeriod(
                new DateOnly(year: 2026, month: 11, day: 1),
                new TimeOnly(hour: 10, minute: 0),
                new TimeOnly(hour: 18, minute: 55),
                new TimeOnly(hour: 19, minute: 0))
        ],
        [new DateOnly(year: 2026, month: 11, day: 4)],
        []);

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;

    private static DateTimeOffset At(int day, int hour, int minute)
    {
        return new DateTimeOffset(year: 2026, month: 11, day, hour, minute, second: 0, TimeSpan.Zero);
    }

    private static DateOnly Date(int day)
    {
        return new DateOnly(year: 2026, month: 11, day);
    }

    private Task<TradingCalendarCheckInternal> CheckAsync(Guid instrumentId)
    {
        return _scope.ServiceProvider.GetRequiredService<ISender>()
            .Send(new CheckTInvestTradingCalendarQuery(instrumentId, new TradingSchedulePeriod(Date(1), Date(12)), Calendar, Now), CancellationToken.None);
    }

    [Test]
    public async Task Each_disagreement_of_the_calendar_and_the_candles_is_listed()
    {
        // Covered from Monday the 2nd to Monday the 9th, but for Thursday the 5th. Monday the 2nd and the 9th trade; Tuesday the 3rd and
        // Friday the 6th have no candle in the session; the holiday has three; the weekend has none.
        var series = CandleSeries.Create(Share.Id);
        series.Cover(
            new MinuteRange(At(day: 2, hour: 0, minute: 0), At(day: 5, hour: 0, minute: 0)),
            [
                CandleGenerator.Generate(At(day: 2, hour: 7, minute: 0)),
                CandleGenerator.Generate(At(day: 2, hour: 15, minute: 54)),
                CandleGenerator.Generate(At(day: 4, hour: 8, minute: 0)),
                CandleGenerator.Generate(At(day: 4, hour: 9, minute: 0)),
                CandleGenerator.Generate(At(day: 4, hour: 10, minute: 0))
            ]);
        series.Cover(
            new MinuteRange(At(day: 6, hour: 0, minute: 0), At(day: 10, hour: 0, minute: 0)),
            [CandleGenerator.Generate(At(day: 6, hour: 16, minute: 30)), CandleGenerator.Generate(At(day: 9, hour: 12, minute: 0))]);
        await _scope.ServiceProvider.GetRequiredService<ICandleSeriesRepository>().SaveAsync(series, CancellationToken.None);

        TradingCalendarCheckInternal check = await CheckAsync(Share.Id);

        Assert.Multiple(() =>
        {
            Assert.That(check.SessionWithoutCandles, Is.EqualTo(new[] { Date(3), Date(6) }));
            Assert.That(check.CandlesWithoutSession, Is.EqualTo(new[] { new CalendarDayCandlesInternal(Date(4), Candles: 3) }));
            Assert.That(check.NotCovered, Is.EqualTo(new[] { Date(1), Date(5) }));
        });
    }

    [Test]
    public async Task Without_stored_minutes_no_day_is_covered()
    {
        TradingCalendarCheckInternal check = await CheckAsync(Share.Id);

        Assert.Multiple(() =>
        {
            Assert.That(check.NotCovered, Is.EqualTo(Enumerable.Range(start: 1, count: 9).Select(Date)));
            Assert.That(check.SessionWithoutCandles, Is.Empty);
        });
    }

    [Test]
    public void An_instrument_the_catalog_does_not_have_is_not_found()
    {
        Assert.ThrowsAsync<InstrumentNotFoundException>(() => CheckAsync(Guid.NewGuid()));
    }
}