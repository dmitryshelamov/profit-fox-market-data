using Grpc.Core;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.TradingSchedule;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;
using ProfitFox.MarketData.Infrastructure.Exchanges.TInvest;
using ProfitFox.MarketData.Tests.Integration.Grpc;

using Tinkoff.InvestApi.V1;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Exchanges.TInvest;

[TestFixture]
public class TInvestTradingScheduleClientTests
{
    [SetUp]
    public void SetUp()
    {
        _api = new StubGrpcInvoker();
        _logger = new FakeLogger<TInvestTradingScheduleClient>();
        _time = new FakeTimeProvider(Now);
        _schedule = Schedule(Token);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _services.DisposeAsync();
    }

    private const string Token = "test-token";

    private const string Venue = "moex_mrng_evng_e_wknd_dlr";

    private static readonly DateTimeOffset Now = new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 12, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly DateOnly Monday = new DateOnly(year: 2026, month: 11, day: 30);

    private StubGrpcInvoker _api = null!;
    private FakeLogger<TInvestTradingScheduleClient> _logger = null!;
    private FakeTimeProvider _time = null!;
    private ServiceProvider _services = null!;
    private TInvestTradingScheduleClient _schedule = null!;

    // The settings as the app binds them from the TInvestApi section.
    private TInvestTradingScheduleClient Schedule(string token)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Token"] = token }).Build();
        _services = new ServiceCollection().Configure<TInvestApiSettings>(configuration).BuildServiceProvider();

        return new TInvestTradingScheduleClient(
            new InstrumentsService.InstrumentsServiceClient(_api),
            _services.GetRequiredService<IOptionsMonitor<TInvestApiSettings>>(),
            _time,
            _logger);
    }

    private Task<TInvestTradingSchedule> ReadAsync()
    {
        return _schedule.ReadAsync(Venue, Now, Now.AddDays(7), CancellationToken.None);
    }

    private static DateTimeOffset At(DateOnly date, int hour, int minute)
    {
        return new DateTimeOffset(date, new TimeOnly(hour, minute), TimeSpan.Zero);
    }

    // The midnight of Moscow that starts the date: 21:00 UTC of the day before.
    private static DateTimeOffset MoscowMidnight(DateOnly date)
    {
        return new DateTimeOffset(date, TimeOnly.MinValue, TimeSpan.FromHours(3));
    }

    private static TradingInterval MainTrading(DateOnly date)
    {
        return TInvestAnswers.Interval("regular_trading_session_main", At(date, hour: 7, minute: 0), At(date, hour: 15, minute: 55));
    }

    // An answer of one Monday with the intervals.
    private void AnswerMonday(params TradingInterval[] intervals)
    {
        _api.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue, TInvestAnswers.TradingDay(Monday, trading: true, intervals)));
    }

    [TestCase(StatusCode.Unimplemented)]
    [TestCase(StatusCode.DataLoss)]
    public void A_failure_that_no_retry_mends_is_an_unusable_answer(StatusCode status)
    {
        _api.Fail("TradingSchedules", status);

        Assert.ThrowsAsync<ExchangeAnswerUnusableException>(ReadAsync);
    }

    [TestCase(StatusCode.InvalidArgument)]
    [TestCase(StatusCode.FailedPrecondition)]
    [TestCase(StatusCode.NotFound)]
    [TestCase(StatusCode.OutOfRange)]
    public void A_refusal_of_the_request_tells_the_code_of_T_Invest(StatusCode status)
    {
        _api.Fail("TradingSchedules", status, "30003", []);

        ExchangeRefusedException? refused = Assert.ThrowsAsync<ExchangeRefusedException>(ReadAsync);

        Assert.That(refused!.Code, Is.EqualTo("30003"));
    }

    [TestCase(StatusCode.Unauthenticated)]
    [TestCase(StatusCode.PermissionDenied)]
    public void A_token_T_Invest_does_not_accept_is_told_apart(StatusCode status)
    {
        _api.Fail("TradingSchedules", status);

        Assert.ThrowsAsync<ExchangeTokenRejectedException>(ReadAsync);
    }

    [TestCase(StatusCode.Unavailable)]
    [TestCase(StatusCode.DeadlineExceeded)]
    [TestCase(StatusCode.Internal)]
    [TestCase(StatusCode.Aborted)]
    [TestCase(StatusCode.Unknown)]
    [TestCase(StatusCode.Cancelled)]
    public void A_transient_failure_means_T_Invest_is_unavailable_for_now(StatusCode status)
    {
        _api.Fail("TradingSchedules", status);

        Assert.ThrowsAsync<TransientExchangeException>(ReadAsync);
    }

    [Test]
    public void A_closing_auction_that_ends_before_the_trading_fails_the_read()
    {
        AnswerMonday(MainTrading(Monday), TInvestAnswers.Interval("closing_auction_main", At(Monday, hour: 15, minute: 0), At(Monday, hour: 15, minute: 30)));

        Assert.ThrowsAsync<ExchangeAnswerUnusableException>(ReadAsync);
    }

    [Test]
    public async Task A_day_named_by_the_midnight_of_moscow_keeps_its_date()
    {
        var saturday = new DateOnly(year: 2026, month: 12, day: 5);
        _api.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(
                Venue,
                TInvestAnswers.TradingDayNamedAt(MoscowMidnight(Monday), trading: true, MainTrading(Monday)),
                TInvestAnswers.TradingDayNamedAt(MoscowMidnight(saturday), trading: false)));

        TInvestTradingSchedule schedule = await ReadAsync();

        Assert.That(schedule.Days.Select(day => (day.Date, day.MainSession?.Start)), Is.EqualTo(new[] { (Monday, (DateTimeOffset?)At(Monday, hour: 7, minute: 0)), (saturday, null) }));
    }

    [Test]
    public async Task A_day_named_not_trading_has_no_main_session()
    {
        var newYear = new DateOnly(year: 2027, month: 1, day: 1);
        _api.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue, TInvestAnswers.TradingDay(newYear, trading: false)));

        TInvestTradingSchedule schedule = await ReadAsync();

        Assert.That(schedule.Days, Is.EqualTo(new[] { new TInvestTradingDay(newYear, MainSession: null) }));
    }

    [Test]
    public async Task A_day_with_only_the_hours_of_the_dealer_has_no_main_session()
    {
        var sunday = new DateOnly(year: 2026, month: 12, day: 6);
        _api.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(
                Venue,
                TInvestAnswers.TradingDay(
                    sunday,
                    trading: true,
                    TInvestAnswers.Interval("dealer_regular_trading_session_main", At(sunday, hour: 7, minute: 0), At(sunday, hour: 16, minute: 0)))));

        TInvestTradingSchedule schedule = await ReadAsync();

        Assert.That(schedule.Days, Is.EqualTo(new[] { new TInvestTradingDay(sunday, MainSession: null) }));
    }

    // What T-Invest told on the bench on 2026-11-30: it ends an interval by its last second or half a minute, not by the minute after.
    // The consumer takes a session only with bounds on whole minutes, as the days of the calendar have them.
    [Test]
    public async Task The_bounds_T_Invest_names_within_a_minute_are_taken_up_to_the_whole_minute()
    {
        _api.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(
                Venue,
                TInvestAnswers.TradingDay(
                    Monday,
                    trading: true,
                    TInvestAnswers.Interval("regular_trading_session_main", At(Monday, hour: 6, minute: 0), At(Monday, hour: 15, minute: 54).AddSeconds(59)),
                    TInvestAnswers.Interval("closing_auction_main", At(Monday, hour: 15, minute: 55), At(Monday, hour: 15, minute: 59).AddSeconds(30)))));

        TInvestTradingSchedule schedule = await ReadAsync();

        Assert.That(
            schedule.Days.Single().MainSession,
            Is.EqualTo(new TInvestMainSession(At(Monday, hour: 6, minute: 0), At(Monday, hour: 15, minute: 55), At(Monday, hour: 16, minute: 0))));
    }

    [Test]
    public async Task A_day_without_a_closing_auction_ends_its_auction_with_the_trading()
    {
        _api.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(
                Venue,
                TInvestAnswers.TradingDay(
                    Monday,
                    trading: true,
                    TInvestAnswers.Interval("regular_trading_session_main", At(Monday, hour: 7, minute: 0), At(Monday, hour: 15, minute: 55)))));

        TInvestTradingSchedule schedule = await ReadAsync();

        Assert.That(schedule.Days.Single().MainSession?.ClosingAuctionEnd, Is.EqualTo(At(Monday, hour: 15, minute: 55)));
    }

    [Test]
    public void A_main_session_of_no_length_fails_the_read()
    {
        AnswerMonday(TInvestAnswers.Interval("regular_trading_session_main", At(Monday, hour: 7, minute: 0), At(Monday, hour: 7, minute: 0)));

        Assert.ThrowsAsync<ExchangeAnswerUnusableException>(ReadAsync);
    }

    [Test]
    public void A_main_session_on_another_day_than_the_one_named_fails_the_read()
    {
        // 21:00 UTC of Monday is the midnight of Tuesday in Moscow: a day named so would put the session of Monday on Tuesday.
        _api.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(Venue, TInvestAnswers.TradingDayNamedAt(At(Monday, hour: 21, minute: 0), trading: true, MainTrading(Monday))));

        ExchangeAnswerUnusableException? failure = Assert.ThrowsAsync<ExchangeAnswerUnusableException>(ReadAsync);

        Assert.That(failure!.Message, Does.Contain("2026-12-01"));
    }

    [Test]
    public void A_main_session_without_its_bounds_fails_the_read()
    {
        AnswerMonday(new TradingInterval { Type = "regular_trading_session_main" });

        Assert.ThrowsAsync<ExchangeAnswerUnusableException>(ReadAsync);
    }

    [Test]
    public void A_pause_of_the_requests_holds_them_until_T_Invest_resets_its_window()
    {
        _api.Fail("TradingSchedules", StatusCode.ResourceExhausted, "80002", new Metadata { { "x-ratelimit-reset", "20" } });

        ExchangePausedException? paused = Assert.ThrowsAsync<ExchangePausedException>(ReadAsync);

        Assert.That(paused!.Until, Is.EqualTo(Now.AddSeconds(20)));
    }

    [Test]
    public void A_read_its_caller_cancels_is_a_cancel_and_not_a_failure_of_T_Invest()
    {
        // The call ends with CANCELLED when its token is cancelled, as when the service stops.
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        _api.Fail("TradingSchedules", StatusCode.Cancelled);

        Assert.That(
            () => _schedule.ReadAsync(Venue, Now, Now.AddDays(7), cancel.Token),
            Throws.InstanceOf<OperationCanceledException>().With.Property(nameof(OperationCanceledException.CancellationToken)).EqualTo(cancel.Token));
    }

    [Test]
    public void A_refusal_with_a_text_tells_the_code_and_the_text()
    {
        _api.Fail("TradingSchedules", StatusCode.InvalidArgument, "30003", new Metadata { { "message", "from can't be less than the current date" } });

        ExchangeRefusedException? refused = Assert.ThrowsAsync<ExchangeRefusedException>(ReadAsync);

        Assert.Multiple(() =>
        {
            Assert.That(refused!.Code, Is.EqualTo("30003"));
            Assert.That(refused.Text, Is.EqualTo("from can't be less than the current date"));
        });
    }

    [Test]
    public void A_refusal_without_a_text_tells_only_the_code()
    {
        _api.Fail("TradingSchedules", StatusCode.InvalidArgument, "30003", []);

        ExchangeRefusedException? refused = Assert.ThrowsAsync<ExchangeRefusedException>(ReadAsync);

        Assert.That(refused!.Text, Is.Null);
    }

    [Test]
    public async Task A_weekday_keeps_the_main_session_and_not_the_morning_or_evening_one()
    {
        _api.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(
                Venue,
                TInvestAnswers.TradingDay(
                    Monday,
                    trading: true,
                    TInvestAnswers.Interval("regular_trading_session_morning", At(Monday, hour: 4, minute: 0), At(Monday, hour: 6, minute: 50)),
                    TInvestAnswers.Interval("regular_trading_session_main", At(Monday, hour: 7, minute: 0), At(Monday, hour: 15, minute: 55)),
                    TInvestAnswers.Interval("closing_auction_main", At(Monday, hour: 15, minute: 55), At(Monday, hour: 16, minute: 0)),
                    TInvestAnswers.Interval("regular_trading_session_evening", At(Monday, hour: 16, minute: 5), At(Monday, hour: 20, minute: 50)))));

        TInvestTradingSchedule schedule = await ReadAsync();

        Assert.That(
            schedule.Days,
            Is.EqualTo(
                new[]
                {
                    new TInvestTradingDay(
                        Monday,
                        new TInvestMainSession(At(Monday, hour: 7, minute: 0), At(Monday, hour: 15, minute: 55), At(Monday, hour: 16, minute: 0)))
                }));
    }

    [Test]
    public void An_answer_of_other_venues_only_fails_the_read_and_names_them()
    {
        _api.Respond("TradingSchedules", TInvestAnswers.TradingSchedule("MOEX", TInvestAnswers.TradingDay(Monday, trading: true, MainTrading(Monday))));

        ExchangeAnswerUnusableException? failure = Assert.ThrowsAsync<ExchangeAnswerUnusableException>(ReadAsync);

        Assert.That(failure!.Message, Does.Contain("MOEX"));
    }

    [Test]
    public void An_answer_of_the_venue_without_days_fails_the_read()
    {
        _api.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue));

        Assert.ThrowsAsync<ExchangeAnswerUnusableException>(ReadAsync);
    }

    [Test]
    public async Task Every_read_logs_the_venue_and_the_types_of_the_intervals_of_each_day()
    {
        _api.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(
                Venue,
                TInvestAnswers.TradingDay(
                    Monday,
                    trading: true,
                    TInvestAnswers.Interval("regular_trading_session_main", At(Monday, hour: 7, minute: 0), At(Monday, hour: 15, minute: 55)),
                    TInvestAnswers.Interval("closing_auction_main", At(Monday, hour: 15, minute: 55), At(Monday, hour: 16, minute: 0)))));

        await ReadAsync();

        FakeLogRecord day = _logger.Collector.GetSnapshot().Single(record => record.Message.Contains("2026-11-30"));
        Assert.Multiple(() =>
        {
            Assert.That(day.Level, Is.EqualTo(LogLevel.Information));
            Assert.That(day.Message, Does.Contain("2026-11-30T00:00:00"));
            Assert.That(day.Message, Does.Contain(Venue));
            Assert.That(day.Message, Does.Contain("regular_trading_session_main"));
            Assert.That(day.Message, Does.Contain("closing_auction_main"));
        });
    }

    [Test]
    public async Task The_call_asks_for_the_venue_and_the_period_as_given_with_the_token()
    {
        _api.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue, TInvestAnswers.TradingDay(Monday, trading: true, MainTrading(Monday))));

        await _schedule.ReadAsync(Venue, Now, Now.AddDays(7), CancellationToken.None);

        StubGrpcCall call = _api.Calls.Single();
        var request = (TradingSchedulesRequest)call.Request;
        Assert.Multiple(() =>
        {
            Assert.That(call.Method, Is.EqualTo("TradingSchedules"));
            Assert.That(request.Exchange, Is.EqualTo(Venue));
            Assert.That(request.From.ToDateTimeOffset(), Is.EqualTo(Now));
            Assert.That(request.To.ToDateTimeOffset(), Is.EqualTo(Now.AddDays(7)));
            Assert.That(call.Headers.GetValue("authorization"), Is.EqualTo($"Bearer {Token}"));
        });
    }

    [Test]
    public async Task The_types_of_the_intervals_of_the_answer_come_with_its_days()
    {
        var tuesday = new DateOnly(year: 2026, month: 12, day: 1);
        _api.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(
                Venue,
                TInvestAnswers.TradingDay(Monday, trading: true, TInvestAnswers.Interval("regular_trading_session", At(Monday, hour: 7, minute: 0), At(Monday, hour: 15, minute: 55))),
                TInvestAnswers.TradingDay(tuesday, trading: true, TInvestAnswers.Interval("regular_trading_session", At(tuesday, hour: 7, minute: 0), At(tuesday, hour: 15, minute: 55)))));

        TInvestTradingSchedule schedule = await ReadAsync();

        Assert.That(schedule.IntervalTypes, Is.EqualTo(new[] { "regular_trading_session" }));
    }

    [Test]
    public void Two_days_of_one_date_fail_the_read()
    {
        _api.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(
                Venue,
                TInvestAnswers.TradingDay(Monday, trading: true, MainTrading(Monday)),
                TInvestAnswers.TradingDayNamedAt(MoscowMidnight(Monday), trading: false)));

        ExchangeAnswerUnusableException? failure = Assert.ThrowsAsync<ExchangeAnswerUnusableException>(ReadAsync);

        Assert.That(failure!.Message, Does.Contain("2026-11-30"));
    }

    [Test]
    public async Task Without_a_token_no_call_goes()
    {
        await _services.DisposeAsync();
        _schedule = Schedule(" ");

        Assert.Multiple(() =>
        {
            Assert.ThrowsAsync<NotSupportedException>(ReadAsync);
            Assert.That(_api.Calls, Is.Empty);
        });
    }
}