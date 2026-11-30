using NSubstitute;
using NSubstitute.Core;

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
        _days.GetLastReadVenueAsync(Arg.Any<CancellationToken>()).Returns((string?)null);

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

    // The stored days of the venue, as the repository gives those of the period asked.
    private void Stored(params TInvestTradingDay[] stored)
    {
        _days.GetAsync(Venue, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<TInvestTradingDay>)[.. stored.Where(day => day.Date >= (DateOnly)call[1]! && day.Date <= (DateOnly)call[2]!)]);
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

    private Task<SyncTInvestTradingScheduleResult> SyncAsync(DateTimeOffset from, DateTimeOffset to, bool dryRun = false)
    {
        return _handler.Handle(new SyncTInvestTradingScheduleCommand(from, to, Venue: null, Now, dryRun), CancellationToken.None);
    }

    // The named days from Monday on, as a manual read of them asks: from the midnight of Moscow of the first to the one after the last.
    private Task<SyncTInvestTradingScheduleResult> SyncDaysAsync(int count, bool dryRun = false, bool force = false)
    {
        return _handler.Handle(
            new SyncTInvestTradingScheduleCommand(MoscowMidnight(Monday), MoscowMidnight(Monday.AddDays(count)), Venue: null, Now, dryRun, Force: force),
            CancellationToken.None);
    }

    private static DateTimeOffset MoscowMidnight(DateOnly date)
    {
        return new DateTimeOffset(date, TimeOnly.MinValue, TimeSpan.FromHours(3));
    }

    // The saves the handler asked the repository for; it reads the venue read last on every read.
    private IEnumerable<ICall> Saves()
    {
        return _days.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ITInvestTradingDayRepository.SaveAsync));
    }

    private Task AskedAsync(string venue)
    {
        return _schedule.Received(1).ReadAsync(venue, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    private static TInvestTradingDay[] Days(DateOnly from, int count, Func<DateOnly, TInvestTradingDay> day)
    {
        return [.. Enumerable.Range(start: 0, count).Select(offset => day(from.AddDays(offset)))];
    }

    [TestCase(0, "2026-11-30")]
    [TestCase(1, "2026-12-01")]
    public void A_read_ahead_without_today_or_tomorrow_is_a_failed_read_and_saves_nothing(int missing, string date)
    {
        Answer([.. Days(Monday, count: 8, d => TInvestTradingDayGenerator.Generate(d)).Where(day => day.Date != Monday.AddDays(missing))]);

        ExchangeAnswerUnusableException? failure = Assert.ThrowsAsync<ExchangeAnswerUnusableException>(() => SyncAsync());

        Assert.Multiple(() =>
        {
            Assert.That(failure!.Message, Does.Contain(date));
            Assert.That(Saves(), Is.Empty);
        });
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
            Assert.That(Saves(), Is.Empty);
        });
    }

    [Test]
    public async Task A_dry_run_of_a_short_answer_without_a_main_session_of_a_venue_that_never_traded_tells_why()
    {
        Answer(["regular_trading_session"], Days(Monday, count: 2, TInvestTradingDayGenerator.GenerateWithoutSession));

        SyncTInvestTradingScheduleResult result = await SyncAsync(dryRun: true);

        Assert.That(result.Rejection, Does.Contain("regular_trading_session"));
    }

    [Test]
    public async Task A_dry_run_of_an_answer_a_read_would_not_save_tells_why_and_saves_nothing()
    {
        Answer(["regular_trading_session"], Days(Monday, count: 8, TInvestTradingDayGenerator.GenerateWithoutSession));

        SyncTInvestTradingScheduleResult result = await SyncAsync(dryRun: true);

        Assert.Multiple(() =>
        {
            Assert.That(result.Rejection, Does.Contain("regular_trading_session"));
            Assert.That(Saves(), Is.Empty);
        });
    }

    [Test]
    public async Task A_dry_run_tells_the_named_days_T_Invest_did_not_name()
    {
        Answer(Days(Monday, count: 2, date => TInvestTradingDayGenerator.Generate(date)));

        SyncTInvestTradingScheduleResult result = await SyncDaysAsync(count: 7, dryRun: true);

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
            Assert.That(Saves(), Is.Empty);
        });
    }

    [Test]
    public async Task A_first_short_answer_with_main_sessions_is_saved_with_nothing_stored()
    {
        TInvestTradingDay[] days = Days(Monday, count: 2, date => TInvestTradingDayGenerator.Generate(date));
        Answer(days);

        await SyncAsync();

        Assert.That(_saved, Is.EqualTo(days));
    }

    [Test]
    public async Task A_forced_read_replaces_a_stored_main_session_that_started()
    {
        Stored(TInvestTradingDayGenerator.Generate(Monday));
        TInvestTradingDay[] days = Days(Monday, count: 1, TInvestTradingDayGenerator.GenerateWithoutSession);
        Answer(days);

        SyncTInvestTradingScheduleResult result = await SyncDaysAsync(count: 1, force: true);

        Assert.Multiple(() =>
        {
            Assert.That(_saved, Is.EqualTo(days));
            Assert.That(result.KeptSessions, Is.Empty);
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
            Assert.That(_saved, Is.EqualTo(days.Skip(1).Take(6)));
            Assert.That(result.KeptSessions, Is.EqualTo(new[] { Monday }));
        });
    }

    [Test]
    public async Task A_read_ahead_answered_for_five_days_of_seven_saves_them_and_tells_the_weekend_untold()
    {
        TInvestTradingDay[] days = Days(Monday, count: 5, date => TInvestTradingDayGenerator.Generate(date));
        Answer(days);

        SyncTInvestTradingScheduleResult result = await SyncAsync();

        Assert.Multiple(() =>
        {
            Assert.That(_saved, Is.EqualTo(days));
            Assert.That(result.Days, Is.EqualTo(5));
            Assert.That(result.Untold, Is.EqualTo(new[] { new DateOnly(year: 2026, month: 12, day: 5), new DateOnly(year: 2026, month: 12, day: 6) }));
        });
    }

    [Test]
    public async Task A_read_ahead_answered_for_today_and_tomorrow_saves_them_and_tells_the_rest_untold()
    {
        TInvestTradingDay[] days = Days(Monday, count: 2, date => TInvestTradingDayGenerator.Generate(date));
        Answer(days);

        SyncTInvestTradingScheduleResult result = await SyncAsync();

        Assert.Multiple(() =>
        {
            Assert.That(_saved, Is.EqualTo(days));
            Assert.That(result.Untold, Is.EqualTo(Enumerable.Range(start: 2, count: 5).Select(Monday.AddDays)));
            Assert.That(result.UncheckedWeekdays, Is.Empty);
        });
    }

    [Test]
    public async Task A_read_ahead_does_not_save_the_day_its_period_ends_in()
    {
        // From Monday noon for seven days: the period ends at 15:00 of the next Monday in Moscow, whose intervals T-Invest may cut.
        Answer(Days(Monday, count: 8, date => TInvestTradingDayGenerator.Generate(date)));

        SyncTInvestTradingScheduleResult result = await SyncAsync();

        Assert.Multiple(() =>
        {
            Assert.That(_saved?.Select(day => day.Date), Does.Not.Contain(Monday.AddDays(7)));
            Assert.That(_saved?.Select(day => day.Date).Max(), Is.EqualTo(Monday.AddDays(6)));
            Assert.That(result.Untold, Is.Empty);
        });
    }

    [Test]
    public void A_read_ahead_of_five_weekdays_without_a_main_session_is_a_failed_read()
    {
        Answer(["regular_trading_session"], Days(Monday, count: 5, TInvestTradingDayGenerator.GenerateWithoutSession));

        ExchangeAnswerUnusableException? failure = Assert.ThrowsAsync<ExchangeAnswerUnusableException>(() => SyncAsync());

        Assert.That(failure!.Message, Does.Contain("regular_trading_session"));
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
            Assert.That(_saved, Is.EqualTo(days.Take(7)));
            Assert.That(result.KeptSessions, Is.Empty);
        });
    }

    [Test]
    public void A_read_of_named_days_that_misses_the_last_of_them_is_a_failed_read()
    {
        Answer(Days(Monday, count: 4, date => TInvestTradingDayGenerator.Generate(date)));

        ExchangeAnswerUnusableException? failure = Assert.ThrowsAsync<ExchangeAnswerUnusableException>(() => SyncDaysAsync(count: 5));

        Assert.Multiple(() =>
        {
            Assert.That(failure!.Message, Does.Contain("2026-12-04"));
            Assert.That(Saves(), Is.Empty);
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
            Assert.That(Saves(), Is.Empty);
        });
    }

    [Test]
    public void A_short_answer_of_weekdays_without_a_main_session_of_a_venue_that_never_traded_is_a_failed_read()
    {
        // A venue whose intervals are of other types: it never had a main session stored, only days without one.
        Stored(TInvestTradingDayGenerator.GenerateWithoutSession(Monday.AddDays(-3)));
        Answer(["regular_trading_session"], Days(Monday, count: 2, TInvestTradingDayGenerator.GenerateWithoutSession));

        ExchangeAnswerUnusableException? failure = Assert.ThrowsAsync<ExchangeAnswerUnusableException>(() => SyncAsync());

        Assert.Multiple(() =>
        {
            Assert.That(failure!.Message, Does.Contain("regular_trading_session").And.Contain("14"));
            Assert.That(Saves(), Is.Empty);
        });
    }

    [Test]
    public async Task A_short_answer_of_weekdays_without_a_main_session_of_a_venue_that_traded_14_days_ago_is_saved_and_told_unchecked()
    {
        // Two weekdays are too few to tell an unknown type of interval from holidays; a venue that traded lately tells its types right.
        Stored(TInvestTradingDayGenerator.Generate(Monday.AddDays(-14)));
        TInvestTradingDay[] days = Days(Monday, count: 2, TInvestTradingDayGenerator.GenerateWithoutSession);
        Answer(["regular_trading_session"], days);

        SyncTInvestTradingScheduleResult result = await SyncAsync();

        Assert.Multiple(() =>
        {
            Assert.That(_saved, Is.EqualTo(days));
            Assert.That(result.UncheckedWeekdays, Is.EqualTo(new[] { Monday, Monday.AddDays(1) }));
        });
    }

    [Test]
    public void A_short_answer_of_weekdays_without_a_main_session_of_a_venue_that_traded_15_days_ago_is_a_failed_read()
    {
        Stored(TInvestTradingDayGenerator.Generate(Monday.AddDays(-15)));
        Answer(["regular_trading_session"], Days(Monday, count: 2, TInvestTradingDayGenerator.GenerateWithoutSession));

        Assert.ThrowsAsync<ExchangeAnswerUnusableException>(() => SyncAsync());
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
    public async Task A_tie_of_venues_keeps_the_venue_read_last()
    {
        // By name MOEX would go first; the venue read last keeps the read, so one share more or less does not flip it back and forth.
        Catalog(Share("MOEX"), Share(Venue));
        _days.GetLastReadVenueAsync(Arg.Any<CancellationToken>()).Returns(Venue);

        await SyncAsync();

        await AskedAsync(Venue);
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
            Assert.That(Saves(), Is.Empty);
        });
    }

    [Test]
    public async Task Holidays_of_a_venue_that_traded_the_day_before_are_saved_and_told_unchecked()
    {
        // 31 December to 2 January of a venue that traded on 30 December: two weekdays without a session and a Saturday.
        var newYearsEve = new DateOnly(year: 2026, month: 12, day: 31);
        Stored(TInvestTradingDayGenerator.Generate(newYearsEve.AddDays(-1)));
        TInvestTradingDay[] days = Days(newYearsEve, count: 3, TInvestTradingDayGenerator.GenerateWithoutSession);
        Answer([], days);

        SyncTInvestTradingScheduleResult result = await SyncAsync(MoscowMidnight(newYearsEve), MoscowMidnight(newYearsEve.AddDays(3)));

        Assert.Multiple(() =>
        {
            Assert.That(_saved, Is.EqualTo(days));
            Assert.That(result.UncheckedWeekdays, Is.EqualTo(new[] { newYearsEve, newYearsEve.AddDays(1) }));
        });
    }

    [Test]
    public async Task Only_the_days_of_the_period_count_and_are_saved()
    {
        // Monday to Thursday by the dates of Moscow: four weekdays, too few for a week without trading to fail, of a venue that traded on Friday.
        var thursday = new DateOnly(year: 2026, month: 12, day: 3);
        Stored(TInvestTradingDayGenerator.Generate(Monday.AddDays(-3)));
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
            Assert.That(result.Days, Is.EqualTo(7));
            Assert.That(_saved, Is.EqualTo(days.Take(7)));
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
            Assert.That(Saves(), Is.Empty);
        });
    }
}