using NSubstitute;

using ProfitFox.MarketData.Application.Commands.TradingSchedule.SyncTInvestTradingSchedule;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.TradingSchedule;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Tests.Unit.Application.Commands.TradingSchedule;

[TestFixture]
public class SyncTInvestTradingScheduleCommandHandlerTests
{
    [SetUp]
    public void SetUp()
    {
        _schedule = Substitute.For<ITInvestTradingScheduleClient>();
        _instruments = Substitute.For<IInstrumentRepository>();
        _days = Substitute.For<ITInvestTradingDayRepository>();
        _saved = null;
        _days.SaveAsync(Arg.Any<string>(), Arg.Do<IReadOnlyCollection<TInvestTradingDay>>(saved => _saved = saved), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        Catalog(Share(Venue));
        Answer(Days(Monday, count: 8, date => TInvestTradingDayGenerator.Generate(date)));
        Stored();

        _handler = new SyncTInvestTradingScheduleCommandHandler(_schedule, _instruments, _days);
    }

    private const string Venue = "moex_mrng_evng_e_wknd_dlr";

    private static readonly DateTimeOffset Now = new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 12, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly DateOnly Monday = new DateOnly(year: 2026, month: 11, day: 30);

    private ITInvestTradingScheduleClient _schedule = null!;
    private IInstrumentRepository _instruments = null!;
    private ITInvestTradingDayRepository _days = null!;
    private IReadOnlyCollection<TInvestTradingDay>? _saved;
    private SyncTInvestTradingScheduleCommandHandler _handler = null!;

    private static Instrument Share(string venue)
    {
        return InstrumentGenerator.Generate(TInvestListedShareGenerator.Generate(venue: venue));
    }

    private void Catalog(params Instrument[] shares)
    {
        _instruments.GetByExchangeAsync(Exchange.TInvest, Arg.Any<CancellationToken>()).Returns(shares);
    }

    private void Stored(params TInvestTradingDay[] stored)
    {
        _days.GetAsync(Venue, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(stored);
    }

    private void Answer(params TInvestTradingDay[] days)
    {
        Answer(["regular_trading_session_main"], days);
    }

    private void Answer(string[] intervalTypes, params TInvestTradingDay[] days)
    {
        _schedule.ReadAsync(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(new TInvestTradingSchedule(days, intervalTypes));
    }

    // Seven days ahead from Monday noon, as the background reads: Monday to the next Monday by the dates of Moscow.
    private Task<SyncTInvestTradingScheduleResult> SyncAsync(string? venue = null, bool dryRun = false)
    {
        return _handler.Handle(SyncTInvestTradingScheduleCommand.Ahead(Now, days: 7, venue) with { DryRun = dryRun }, CancellationToken.None);
    }

    private Task<SyncTInvestTradingScheduleResult> SyncAsync(DateTimeOffset from, DateTimeOffset to)
    {
        return _handler.Handle(new SyncTInvestTradingScheduleCommand(from, to, Venue: null, Now), CancellationToken.None);
    }

    private static DateTimeOffset MoscowMidnight(DateOnly date)
    {
        return new DateTimeOffset(date, TimeOnly.MinValue, TimeSpan.FromHours(3));
    }

    private Task AskedAsync(string venue)
    {
        return _schedule.Received(1).ReadAsync(venue, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    private static TInvestTradingDay[] Days(DateOnly from, int count, Func<DateOnly, TInvestTradingDay> day)
    {
        return [.. Enumerable.Range(start: 0, count).Select(offset => day(from.AddDays(offset)))];
    }

    [Test]
    public async Task A_dry_run_gives_the_answer_and_saves_nothing()
    {
        TInvestTradingDay[] days = Days(Monday, count: 8, date => TInvestTradingDayGenerator.Generate(date));
        Answer(days);

        SyncTInvestTradingScheduleResult result = await SyncAsync(venue: "MOEX", dryRun: true);

        Assert.Multiple(() =>
        {
            Assert.That(result.Venue, Is.EqualTo("MOEX"));
            Assert.That(result.Answer?.Days, Is.EqualTo(days));
            Assert.That(result.Rejection, Is.Null);
            Assert.That(result.Days, Is.Zero);
            Assert.That(_days.ReceivedCalls(), Is.Empty);
        });
    }

    [Test]
    public async Task A_dry_run_of_an_answer_a_read_would_not_save_tells_why_and_saves_nothing()
    {
        Answer(["regular_trading_session"], Days(Monday, count: 8, TInvestTradingDayGenerator.GenerateWithoutSession));

        SyncTInvestTradingScheduleResult result = await SyncAsync(dryRun: true);

        Assert.Multiple(() =>
        {
            Assert.That(result.Rejection, Does.Contain("regular_trading_session"));
            Assert.That(_days.ReceivedCalls(), Is.Empty);
        });
    }

    [Test]
    public async Task A_dry_run_tells_the_days_of_the_period_T_Invest_did_not_name()
    {
        Answer(Days(Monday, count: 2, date => TInvestTradingDayGenerator.Generate(date)));

        SyncTInvestTradingScheduleResult result = await SyncAsync(dryRun: true);

        Assert.That(result.Rejection, Does.Contain("2026-12-02").And.Contain("2026-12-06"));
    }

    [Test]
    public void A_failed_read_saves_nothing()
    {
        _schedule.ReadAsync(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<TInvestTradingSchedule>(new TransientExchangeException("T-Invest is down.")));

        Assert.Multiple(() =>
        {
            Assert.ThrowsAsync<TransientExchangeException>(() => SyncAsync());
            Assert.That(_days.ReceivedCalls(), Is.Empty);
        });
    }

    [Test]
    public async Task A_period_of_holidays_with_some_trading_weekdays_is_saved()
    {
        var newYearsEve = new DateOnly(year: 2026, month: 12, day: 31);
        DateOnly[] trading = [new DateOnly(year: 2027, month: 1, day: 4), new DateOnly(year: 2027, month: 1, day: 5), new DateOnly(year: 2027, month: 1, day: 6)];
        TInvestTradingDay[] days = Days(
            newYearsEve,
            count: 8,
            date => trading.Contains(date) ? TInvestTradingDayGenerator.Generate(date) : TInvestTradingDayGenerator.GenerateWithoutSession(date));
        Answer(days);

        await SyncAsync(MoscowMidnight(newYearsEve), MoscowMidnight(newYearsEve.AddDays(8)));

        Assert.Multiple(() =>
        {
            Assert.That(_saved, Is.EqualTo(days));
            _days.Received(1).SaveAsync(Venue, Arg.Any<IReadOnlyCollection<TInvestTradingDay>>(), Now, Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task A_read_after_a_stored_main_session_started_keeps_it_when_T_Invest_names_none()
    {
        // The read at Monday noon comes after the session of Monday started at 07:00: T-Invest may cut the intervals by the moment asked.
        Stored(TInvestTradingDayGenerator.Generate(Monday));
        TInvestTradingDay[] days = Days(Monday, count: 8, date => date == Monday ? TInvestTradingDayGenerator.GenerateWithoutSession(date) : TInvestTradingDayGenerator.Generate(date));
        Answer(days);

        SyncTInvestTradingScheduleResult result = await SyncAsync();

        Assert.Multiple(() =>
        {
            Assert.That(_saved, Is.EqualTo(days.Skip(1)));
            Assert.That(result.KeptSessions, Is.EqualTo(new[] { Monday }));
        });
    }

    [Test]
    public async Task A_read_before_a_stored_main_session_starts_may_take_it_away()
    {
        DateOnly tuesday = Monday.AddDays(1);
        Stored(TInvestTradingDayGenerator.Generate(tuesday));
        TInvestTradingDay[] days = Days(Monday, count: 8, date => date == tuesday ? TInvestTradingDayGenerator.GenerateWithoutSession(date) : TInvestTradingDayGenerator.Generate(date));
        Answer(days);

        SyncTInvestTradingScheduleResult result = await SyncAsync();

        Assert.Multiple(() =>
        {
            Assert.That(_saved, Is.EqualTo(days));
            Assert.That(result.KeptSessions, Is.Empty);
        });
    }

    [Test]
    public void A_read_that_misses_a_day_of_the_period_is_a_failed_read_and_saves_nothing()
    {
        Answer([.. Days(Monday, count: 8, date => TInvestTradingDayGenerator.Generate(date)).Where(day => day.Date != Monday.AddDays(3))]);

        ExchangeAnswerUnusableException? failure = Assert.ThrowsAsync<ExchangeAnswerUnusableException>(() => SyncAsync());

        Assert.Multiple(() =>
        {
            Assert.That(failure!.Message, Does.Contain("2026-12-03"));
            Assert.That(_days.ReceivedCalls(), Is.Empty);
        });
    }

    [Test]
    public async Task A_short_read_without_a_main_session_is_saved()
    {
        var saturday = new DateOnly(year: 2026, month: 12, day: 5);
        Answer([], TInvestTradingDayGenerator.GenerateWithoutSession(saturday));

        await SyncAsync(MoscowMidnight(saturday), MoscowMidnight(saturday.AddDays(1)));

        Assert.That(_saved, Is.EqualTo(new[] { TInvestTradingDayGenerator.GenerateWithoutSession(saturday) }));
    }

    [Test]
    public async Task A_tie_of_venues_goes_to_the_first_by_name()
    {
        Catalog(Share("moex_mrng_evng_e_wknd_dlr"), Share("MOEX"));

        await SyncAsync();

        await AskedAsync("MOEX");
    }

    [Test]
    public void A_week_whose_only_main_session_is_on_a_weekend_is_a_failed_read()
    {
        var saturday = new DateOnly(year: 2026, month: 12, day: 5);
        Answer(Days(Monday, count: 8, date => date == saturday ? TInvestTradingDayGenerator.Generate(date) : TInvestTradingDayGenerator.GenerateWithoutSession(date)));

        Assert.ThrowsAsync<ExchangeAnswerUnusableException>(() => SyncAsync());
    }

    [Test]
    public void A_week_without_any_main_session_is_a_failed_read_and_saves_nothing()
    {
        Answer(["regular_trading_session"], Days(Monday, count: 8, TInvestTradingDayGenerator.GenerateWithoutSession));

        ExchangeAnswerUnusableException? failure = Assert.ThrowsAsync<ExchangeAnswerUnusableException>(() => SyncAsync());

        Assert.Multiple(() =>
        {
            Assert.That(failure!.Message, Does.Contain("regular_trading_session"));
            Assert.That(_days.ReceivedCalls(), Is.Empty);
        });
    }

    [Test]
    public async Task Only_the_days_of_the_period_count_and_are_saved()
    {
        // Monday to Thursday by the dates of Moscow: four weekdays, too few for a week without trading to fail.
        var thursday = new DateOnly(year: 2026, month: 12, day: 3);
        TInvestTradingDay[] days = Days(Monday.AddDays(-3), count: 9, TInvestTradingDayGenerator.GenerateWithoutSession);
        Answer(["regular_trading_session"], days);

        SyncTInvestTradingScheduleResult result = await SyncAsync(MoscowMidnight(Monday), MoscowMidnight(thursday.AddDays(1)));

        Assert.Multiple(() =>
        {
            Assert.That(_saved?.Select(day => day.Date), Is.EqualTo(new[] { Monday, Monday.AddDays(1), Monday.AddDays(2), thursday }));
            Assert.That(result.Days, Is.EqualTo(4));
        });
    }

    [Test]
    public async Task Shares_without_a_venue_or_delisted_do_not_count()
    {
        Instrument delisted = Share("moex_mrng_evng_e_wknd_dlr");
        delisted.Delist(Now);
        Catalog(Share(""), Share(""), delisted, Share("MOEX"));

        SyncTInvestTradingScheduleResult result = await SyncAsync();

        Assert.Multiple(() =>
        {
            Assert.That((result.Venue, result.SharesOnVenue, result.SharesElsewhere), Is.EqualTo(("MOEX", 1, 0)));
            _schedule.Received(1).ReadAsync("MOEX", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task The_days_of_the_answer_are_saved_in_one_call()
    {
        TInvestTradingDay[] days = Days(Monday, count: 8, date => TInvestTradingDayGenerator.Generate(date));
        Answer(days);

        SyncTInvestTradingScheduleResult result = await SyncAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.Days, Is.EqualTo(8));
            Assert.That(_saved, Is.EqualTo(days));
            _days.Received(1).SaveAsync(Venue, Arg.Any<IReadOnlyCollection<TInvestTradingDay>>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task The_period_goes_to_T_Invest_as_the_command_names_it()
    {
        await SyncAsync();

        await _schedule.Received(1).ReadAsync(Venue, Now, Now.AddDays(7), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task The_setting_wins_over_the_catalog()
    {
        SyncTInvestTradingScheduleResult result = await SyncAsync(venue: "MOEX");

        Assert.Multiple(() =>
        {
            Assert.That(result.Venue, Is.EqualTo("MOEX"));
            Assert.That(result.SharesOnVenue, Is.Zero);
            Assert.That(result.SharesElsewhere, Is.EqualTo(1));
            _schedule.Received(1).ReadAsync("MOEX", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task The_venue_of_most_shares_of_the_catalog_is_read()
    {
        Catalog([.. Enumerable.Range(start: 0, count: 240).Select(_ => Share(Venue)), .. Enumerable.Range(start: 0, count: 10).Select(_ => Share("MOEX"))]);

        SyncTInvestTradingScheduleResult result = await SyncAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.Venue, Is.EqualTo(Venue));
            Assert.That(result.SharesOnVenue, Is.EqualTo(240));
            Assert.That(result.SharesElsewhere, Is.EqualTo(10));
            _schedule.Received(1).ReadAsync(Venue, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        });
    }

    [Test]
    public async Task Without_a_venue_nothing_is_read()
    {
        Catalog();

        SyncTInvestTradingScheduleResult result = await SyncAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result, Is.EqualTo(SyncTInvestTradingScheduleResult.NoVenue));
            Assert.That(_schedule.ReceivedCalls(), Is.Empty);
            Assert.That(_days.ReceivedCalls(), Is.Empty);
        });
    }
}