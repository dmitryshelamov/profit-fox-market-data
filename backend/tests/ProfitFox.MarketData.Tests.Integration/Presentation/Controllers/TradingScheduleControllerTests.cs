using System.Net;
using System.Text.Json;

using Grpc.Core;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using ProfitFox.MarketData.Domain.Entities.Candles;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;
using ProfitFox.MarketData.Presentation;
using ProfitFox.MarketData.Tests.Integration.Grpc;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.TradingSchedule;

using Tinkoff.InvestApi.V1;

namespace ProfitFox.MarketData.Tests.Integration.Presentation.Controllers;

[TestFixture]
public class TradingScheduleControllerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _app.TInvest.Calls.Clear();
    }

    private const string SberUid = "e6123145-9665-43e0-8413-cd61b8aa9b13";

    private const string Venue = "moex_mrng_evng_e_wknd_dlr";

    // Monday noon in UTC: today is 2026-11-30 in Moscow too.
    private static readonly DateTimeOffset Now = new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 12, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new DateOnly(year: 2026, month: 11, day: 30);

    private MarketDataTestApplication _app = null!;
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void StartApp()
    {
        _app = new MarketDataTestApplication();
        _factory = At(_app);
        _client = _factory.CreateClient();
    }

    [OneTimeTearDown]
    public async Task StopApp()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _app.DisposeAsync();
    }

    // The app at Now on its clock.
    private static WebApplicationFactory<Program> At(WebApplicationFactory<Program> app, params (string Key, string Value)[] settings)
    {
        return At(app, Now, settings);
    }

    private static WebApplicationFactory<Program> At(WebApplicationFactory<Program> app, DateTimeOffset now, params (string Key, string Value)[] settings)
    {
        return app.WithWebHostBuilder(builder =>
        {
            foreach ((string key, string value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FakeTimeProvider(now)));
        });
    }

    // Days told in the schedule of the venue of the catalog, which a read of the schedule answers by.
    private async Task StoreAsync(params TInvestTradingDay[] days)
    {
        await ListShareAsync();
        await StoreAsync(Venue, days);
    }

    private static async Task StoreAsync(string venue, params TInvestTradingDay[] days)
    {
        await using ServiceProvider services = IntegrationEnvironment.Services();
        await services.GetRequiredService<ITInvestTradingDayRepository>().SaveAsync(venue, days, Now, CancellationToken.None);
    }

    // A share of the catalog on the venue, so a read of the schedule has one.
    private async Task ListShareAsync()
    {
        _app.TInvest.Respond("Shares", TInvestAnswers.Shares(TInvestAnswers.Share("SBER", SberUid, exchange: Venue)));
        await _client.PostAsync("api/instruments/tinvest/sync", content: null);
    }

    // The catalog after a sync of these shares: their tickers and venues.
    private async Task CatalogAsync(params (string Ticker, string Venue)[] shares)
    {
        _app.TInvest.Respond(
            "Shares",
            TInvestAnswers.Shares([.. shares.Select(share => TInvestAnswers.Share(share.Ticker, Guid.NewGuid().ToString(), exchange: share.Venue))]));
        await _client.PostAsync("api/instruments/tinvest/sync", content: null);
    }

    private async Task<JsonElement[]> DaysAsync(HttpClient client, string from, string to)
    {
        using var answer = JsonDocument.Parse(await client.GetStringAsync($"api/trading-schedule/tinvest?from={from}&to={to}"));

        return [.. answer.RootElement.EnumerateArray().Select(day => day.Clone())];
    }

    private Task<JsonElement[]> DaysAsync(string from, string to)
    {
        return DaysAsync(_client, from, to);
    }

    private static DateTimeOffset At(DateOnly date, int hour, int minute)
    {
        return new DateTimeOffset(date, new TimeOnly(hour, minute), TimeSpan.Zero);
    }

    // A day of the schedule for each of count dates from from on: a weekday with the main session of 10:00–18:55 in Moscow, a weekend day
    // without trading.
    private static TradingDay[] TradingDays(DateOnly from, int count)
    {
        return
        [
            .. Enumerable.Range(start: 0, count)
                .Select(offset => from.AddDays(offset))
                .Select(date => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday
                    ? TInvestAnswers.TradingDay(date, trading: false)
                    : TInvestAnswers.TradingDay(
                        date,
                        trading: true,
                        TInvestAnswers.Interval("regular_trading_session_main", At(date, hour: 7, minute: 0), At(date, hour: 15, minute: 55))))
        ];
    }

    private static TradingSchedulesRequest AskedOf(StubGrpcCall call)
    {
        return (TradingSchedulesRequest)call.Request;
    }

    [TestCase("from=2026-12-02&to=2026-12-01")]
    [TestCase("from=2025-01-01&to=2026-11-30")]
    [TestCase("to=2026-11-30")]
    public async Task A_check_of_the_calendar_without_a_period_of_up_to_366_days_is_a_bad_request(string query)
    {
        HttpResponseMessage check = await _client.GetAsync($"api/trading-schedule/tinvest/calendar-check?instrumentId={Guid.NewGuid()}&{query}");

        Assert.That(check.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase("from=2026-11-30")]
    [TestCase("to=2026-11-30")]
    [TestCase("from=2026-12-02&to=2026-12-01")]
    [TestCase("from=2025-01-01&to=2026-11-30")]
    public async Task A_read_without_a_period_of_up_to_366_days_is_a_bad_request(string query)
    {
        HttpResponseMessage read = await _client.GetAsync($"api/trading-schedule/tinvest?{query}");

        Assert.That(read.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase(StatusCode.Unauthenticated, HttpStatusCode.BadGateway)]
    [TestCase(StatusCode.DataLoss, HttpStatusCode.BadGateway)]
    [TestCase(StatusCode.Unknown, HttpStatusCode.ServiceUnavailable)]
    [TestCase(StatusCode.PermissionDenied, HttpStatusCode.BadGateway)]
    [TestCase(StatusCode.Aborted, HttpStatusCode.ServiceUnavailable)]
    [TestCase(StatusCode.Unavailable, HttpStatusCode.ServiceUnavailable)]
    public async Task A_sync_T_Invest_fails_answers_by_what_the_failure_means(StatusCode failure, HttpStatusCode expected)
    {
        await ListShareAsync();
        _app.TInvest.Fail("TradingSchedules", failure);

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync", content: null);

        Assert.That(sync.StatusCode, Is.EqualTo(expected));
    }

    [TestCase("force=true")]
    [TestCase("force=true&dryRun=true&from=2026-11-30&to=2026-11-30")]
    public async Task A_forced_sync_without_named_days_or_on_a_dry_run_is_a_bad_request(string query)
    {
        await ListShareAsync();

        HttpResponseMessage sync = await _client.PostAsync($"api/trading-schedule/tinvest/sync?{query}", content: null);

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(_app.TInvest.Calls.Where(call => call.Method == "TradingSchedules"), Is.Empty);
        });
    }

    [TestCase("from=2026-11-30")]
    [TestCase("to=2026-11-30")]
    [TestCase("from=2026-12-02&to=2026-12-01")]
    public async Task A_sync_with_half_a_period_or_a_wrong_one_is_a_bad_request(string query)
    {
        HttpResponseMessage sync = await _client.PostAsync($"api/trading-schedule/tinvest/sync?{query}", content: null);

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(_app.TInvest.Calls.Where(call => call.Method == "TradingSchedules"), Is.Empty);
        });
    }

    [Test]
    public async Task A_change_of_the_venue_of_most_shares_after_a_read_keeps_its_past_days_and_leaves_out_its_days_ahead()
    {
        // The read of Monday noon saved the days of the venue of the catalog; then two shares on MOEX made MOEX the venue of most shares.
        var friday = new DateOnly(year: 2026, month: 11, day: 27);
        await StoreAsync(TInvestTradingDayGenerator.Generate(friday, end: new TimeOnly(hour: 15, minute: 40)), TInvestTradingDayGenerator.Generate(Today));
        await CatalogAsync(("SBER", Venue), ("GAZP", "MOEX"), ("LKOH", "MOEX"));

        JsonElement[] days = await DaysAsync("2026-11-27", "2026-11-30");

        Assert.Multiple(() =>
        {
            Assert.That(days.Select(day => day.GetProperty("date").GetString()), Is.EqualTo(new[] { "2026-11-27", "2026-11-28", "2026-11-29" }));
            Assert.That(days[0].GetProperty("mainSession").GetProperty("end").GetString(), Is.EqualTo("2026-11-27T15:40:00+00:00"));
            Assert.That(days[0].GetProperty("source").GetString(), Is.EqualTo("exchange"));
            Assert.That(days[0].GetProperty("venue").GetString(), Is.EqualTo(Venue));
            Assert.That(days[1].GetProperty("source").GetString(), Is.EqualTo("calendar"));
        });
    }

    [Test]
    public async Task A_check_of_the_calendar_for_an_instrument_the_catalog_does_not_have_is_not_found()
    {
        HttpResponseMessage check = await _client.GetAsync($"api/trading-schedule/tinvest/calendar-check?instrumentId={Guid.NewGuid()}&from=2026-11-23&to=2026-11-27");

        Assert.That(check.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task A_check_of_the_calendar_lists_the_days_it_disagrees_with_the_stored_candles_on()
    {
        // Friday 2026-11-27 is covered without a candle: the calendar gives it a main session.
        await ListShareAsync();
        await using ServiceProvider services = IntegrationEnvironment.Services();
        Guid shareId = (await services.GetRequiredService<IInstrumentRepository>().GetByExchangeAsync(Exchange.TInvest, CancellationToken.None)).Single().Id;
        var series = CandleSeries.Create(shareId);
        series.Cover(new MinuteRange(At(new DateOnly(year: 2026, month: 11, day: 27), hour: 0, minute: 0), At(new DateOnly(year: 2026, month: 11, day: 28), hour: 0, minute: 0)), []);
        await services.GetRequiredService<ICandleSeriesRepository>().SaveAsync(series, CancellationToken.None);

        using var check = JsonDocument.Parse(await _client.GetStringAsync($"api/trading-schedule/tinvest/calendar-check?instrumentId={shareId}&from=2026-11-27&to=2026-11-27"));

        Assert.Multiple(() =>
        {
            Assert.That(check.RootElement.GetProperty("sessionWithoutCandles").EnumerateArray().Select(day => day.GetString()), Is.EqualTo(new[] { "2026-11-27" }));
            Assert.That(check.RootElement.GetProperty("candlesWithoutSession").GetArrayLength(), Is.Zero);
            Assert.That(check.RootElement.GetProperty("notCovered").GetArrayLength(), Is.Zero);
        });
    }

    [Test]
    public async Task A_day_T_Invest_told_is_not_changed_by_the_calendar()
    {
        var friday = new DateOnly(year: 2026, month: 11, day: 27);
        await StoreAsync(TInvestTradingDayGenerator.Generate(friday, end: new TimeOnly(hour: 15, minute: 55)));

        // The calendar would end the trading of that day at 18:40 in Moscow, 15:40 UTC.
        await using WebApplicationFactory<Program> app = At(
            _app,
            ("TradingSchedule:TInvest:Calendar:Periods:1:MainEnd", "18:40"),
            ("TradingSchedule:TInvest:Calendar:Periods:1:ClosingAuctionEnd", "18:50"));
        using HttpClient client = app.CreateClient();
        JsonElement day = (await DaysAsync(client, "2026-11-27", "2026-11-27")).Single();

        Assert.Multiple(() =>
        {
            Assert.That(day.GetProperty("mainSession").GetProperty("end").GetString(), Is.EqualTo("2026-11-27T15:55:00+00:00"));
            Assert.That(day.GetProperty("source").GetString(), Is.EqualTo("exchange"));
        });
    }

    // The calendar the service ships with: MOEX starts the main session at 09:00 in Moscow since 2026-09-14, an hour earlier than before.
    [Test]
    public async Task A_past_day_of_the_shipped_calendar_starts_at_nine_in_moscow_since_14_september_2026()
    {
        JsonElement[] days = await DaysAsync("2026-09-11", "2026-09-14");

        JsonElement friday = days.Single(day => day.GetProperty("date").GetString() == "2026-09-11");
        JsonElement monday = days.Single(day => day.GetProperty("date").GetString() == "2026-09-14");
        Assert.Multiple(() =>
        {
            Assert.That(friday.GetProperty("source").GetString(), Is.EqualTo("calendar"));
            Assert.That(friday.GetProperty("mainSession").GetProperty("start").GetString(), Is.EqualTo("2026-09-11T07:00:00+00:00"));
            Assert.That(monday.GetProperty("source").GetString(), Is.EqualTo("calendar"));
            Assert.That(monday.GetProperty("mainSession").GetProperty("start").GetString(), Is.EqualTo("2026-09-14T06:00:00+00:00"));
            Assert.That(monday.GetProperty("mainSession").GetProperty("end").GetString(), Is.EqualTo("2026-09-14T15:55:00+00:00"));
            Assert.That(monday.GetProperty("mainSession").GetProperty("closingAuctionEnd").GetString(), Is.EqualTo("2026-09-14T16:00:00+00:00"));
        });
    }

    // The calendar the service ships with: on these holidays of 2026 MOEX traded shares only as on a weekend (from 09:50 in Moscow, no
    // morning session), which is not a main session.
    [TestCase("2026-02-23")]
    [TestCase("2026-05-01")]
    [TestCase("2026-06-12")]
    [TestCase("2026-11-04")]
    public async Task A_holiday_of_the_shipped_calendar_traded_as_a_weekend_has_no_main_session(string holiday)
    {
        JsonElement day = (await DaysAsync(holiday, holiday)).Single();

        Assert.Multiple(() =>
        {
            Assert.That(day.GetProperty("source").GetString(), Is.EqualTo("calendar"));
            Assert.That(day.GetProperty("mainSession").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task A_day_T_Invest_told_with_a_main_session_is_shown_with_its_bounds_in_utc()
    {
        await StoreAsync(TInvestTradingDayGenerator.Generate(Today));

        JsonElement day = (await DaysAsync("2026-11-30", "2026-11-30")).Single();

        JsonElement session = day.GetProperty("mainSession");
        Assert.Multiple(() =>
        {
            Assert.That(day.GetProperty("date").GetString(), Is.EqualTo("2026-11-30"));
            Assert.That(session.GetProperty("start").GetString(), Is.EqualTo("2026-11-30T07:00:00+00:00"));
            Assert.That(session.GetProperty("end").GetString(), Is.EqualTo("2026-11-30T15:55:00+00:00"));
            Assert.That(session.GetProperty("closingAuctionEnd").GetString(), Is.EqualTo("2026-11-30T16:00:00+00:00"));
            Assert.That(day.GetProperty("source").GetString(), Is.EqualTo("exchange"));
            Assert.That(day.GetProperty("venue").GetString(), Is.EqualTo(Venue));
        });
    }

    [Test]
    public async Task A_day_T_Invest_told_without_a_main_session_has_none()
    {
        await StoreAsync(TInvestTradingDayGenerator.GenerateWithoutSession(new DateOnly(year: 2026, month: 12, day: 5)));

        JsonElement day = (await DaysAsync("2026-12-05", "2026-12-05")).Single();

        Assert.Multiple(() =>
        {
            Assert.That(day.GetProperty("mainSession").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(day.GetProperty("source").GetString(), Is.EqualTo("exchange"));
        });
    }

    [Test]
    public async Task A_dry_run_answers_what_T_Invest_told_and_saves_nothing()
    {
        await ListShareAsync();
        _app.TInvest.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue, TradingDays(Today, count: 8)));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync?dryRun=true", content: null);
        using var answer = JsonDocument.Parse(await sync.Content.ReadAsStringAsync());
        JsonElement[] stored = await DaysAsync("2026-11-30", "2026-12-07");

        JsonElement[] days = [.. answer.RootElement.GetProperty("days").EnumerateArray()];
        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(answer.RootElement.GetProperty("venue").GetString(), Is.EqualTo(Venue));
            Assert.That(
                answer.RootElement.GetProperty("intervalTypes").EnumerateArray().Select(type => type.GetString()),
                Is.EqualTo(new[] { "regular_trading_session_main" }));
            Assert.That(days.Select(day => day.GetProperty("date").GetString()).Last(), Is.EqualTo("2026-12-07"));
            Assert.That(days[0].GetProperty("mainSession").GetProperty("end").GetString(), Is.EqualTo("2026-11-30T15:55:00+00:00"));
            Assert.That(days[5].GetProperty("mainSession").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(answer.RootElement.GetProperty("rejection").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(stored, Is.Empty);
        });
    }

    [Test]
    public async Task A_dry_run_tries_the_exchange_it_names()
    {
        await ListShareAsync();
        _app.TInvest.Respond("TradingSchedules", TInvestAnswers.TradingSchedule("MOEX", TradingDays(Today, count: 8)));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync?dryRun=true&exchange=MOEX", content: null);
        using var answer = JsonDocument.Parse(await sync.Content.ReadAsStringAsync());

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(AskedOf(_app.TInvest.Calls.Single(call => call.Method == "TradingSchedules")).Exchange, Is.EqualTo("MOEX"));
            Assert.That(answer.RootElement.GetProperty("venue").GetString(), Is.EqualTo("MOEX"));
        });
    }

    [Test]
    public async Task A_forced_sync_of_named_days_replaces_a_stored_main_session_that_started()
    {
        await StoreAsync(TInvestTradingDayGenerator.Generate(Today));
        _app.TInvest.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue, TInvestAnswers.TradingDay(Today, trading: false)));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync?from=2026-11-30&to=2026-11-30&force=true", content: null);
        using var answer = JsonDocument.Parse(await sync.Content.ReadAsStringAsync());
        JsonElement today = (await DaysAsync("2026-11-30", "2026-11-30")).Single();

        // A weekday without a session alone is too few to judge, so it is told; the venue traded today, so it is saved.
        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(answer.RootElement.GetProperty("keptSessions").GetArrayLength(), Is.Zero);
            Assert.That(answer.RootElement.GetProperty("uncheckedWeekdays").EnumerateArray().Select(date => date.GetString()), Is.EqualTo(new[] { "2026-11-30" }));
            Assert.That(today.GetProperty("mainSession").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task A_past_day_T_Invest_did_not_tell_is_given_by_the_calendar()
    {
        JsonElement day = (await DaysAsync("2026-03-20", "2026-03-20")).Single();

        JsonElement session = day.GetProperty("mainSession");
        Assert.Multiple(() =>
        {
            Assert.That(session.GetProperty("start").GetString(), Is.EqualTo("2026-03-20T07:00:00+00:00"));
            Assert.That(session.GetProperty("end").GetString(), Is.EqualTo("2026-03-20T15:40:00+00:00"));
            Assert.That(session.GetProperty("closingAuctionEnd").GetString(), Is.EqualTo("2026-03-20T15:50:00+00:00"));
            Assert.That(day.GetProperty("source").GetString(), Is.EqualTo("calendar"));
            Assert.That(day.GetProperty("venue").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task A_past_day_another_venue_told_only_without_main_sessions_is_given_by_the_calendar()
    {
        // MOEX never had a main session stored: its day without one may be intervals of other types, not a holiday.
        await ListShareAsync();
        await StoreAsync("MOEX", TInvestTradingDayGenerator.GenerateWithoutSession(new DateOnly(year: 2026, month: 11, day: 27)));

        JsonElement day = (await DaysAsync("2026-11-27", "2026-11-27")).Single();

        Assert.Multiple(() =>
        {
            Assert.That(day.GetProperty("source").GetString(), Is.EqualTo("calendar"));
            Assert.That(day.GetProperty("mainSession").ValueKind, Is.EqualTo(JsonValueKind.Object));
        });
    }

    [Test]
    public async Task A_past_day_only_another_venue_told_comes_from_that_venue()
    {
        var friday = new DateOnly(year: 2026, month: 11, day: 27);
        await ListShareAsync();
        await StoreAsync("MOEX", TInvestTradingDayGenerator.Generate(friday, end: new TimeOnly(hour: 15, minute: 40)));

        JsonElement day = (await DaysAsync("2026-11-27", "2026-11-27")).Single();

        Assert.Multiple(() =>
        {
            Assert.That(day.GetProperty("mainSession").GetProperty("end").GetString(), Is.EqualTo("2026-11-27T15:40:00+00:00"));
            Assert.That(day.GetProperty("source").GetString(), Is.EqualTo("exchange"));
            Assert.That(day.GetProperty("venue").GetString(), Is.EqualTo("MOEX"));
        });
    }

    [Test]
    public async Task A_refusal_of_T_Invest_is_a_bad_request_with_its_code_and_changes_no_stored_day()
    {
        await StoreAsync(TInvestTradingDayGenerator.Generate(new DateOnly(year: 2026, month: 10, day: 1)));
        _app.TInvest.Fail("TradingSchedules", StatusCode.InvalidArgument, "30003", []);

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync?from=2026-10-01&to=2026-10-07", content: null);
        using var problem = JsonDocument.Parse(await sync.Content.ReadAsStringAsync());
        JsonElement[] days = await DaysAsync("2026-10-01", "2026-10-01");

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(problem.RootElement.GetProperty("code").GetString(), Is.EqualTo("30003"));
            Assert.That(days.Single().GetProperty("source").GetString(), Is.EqualTo("exchange"));
        });
    }

    [Test]
    public async Task A_sync_after_the_session_of_today_started_does_not_take_it_away()
    {
        await StoreAsync(TInvestTradingDayGenerator.Generate(Today));
        TradingDay[] days = TradingDays(Today, count: 8);
        days[0] = TInvestAnswers.TradingDay(Today, trading: false);
        _app.TInvest.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue, days));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync", content: null);
        using var answer = JsonDocument.Parse(await sync.Content.ReadAsStringAsync());
        JsonElement today = (await DaysAsync("2026-11-30", "2026-11-30")).Single();

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(answer.RootElement.GetProperty("keptSessions").EnumerateArray().Select(date => date.GetString()), Is.EqualTo(new[] { "2026-11-30" }));
            Assert.That(today.GetProperty("mainSession").GetProperty("start").GetString(), Is.EqualTo("2026-11-30T07:00:00+00:00"));
        });
    }

    [Test]
    public async Task A_sync_answered_for_fewer_days_than_asked_tells_the_days_not_told_yet()
    {
        await ListShareAsync();
        _app.TInvest.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue, TradingDays(Today, count: 5)));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync", content: null);
        using var answer = JsonDocument.Parse(await sync.Content.ReadAsStringAsync());

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(answer.RootElement.GetProperty("untold").EnumerateArray().Select(date => date.GetString()), Is.EqualTo(new[] { "2026-12-05", "2026-12-06" }));
            Assert.That(answer.RootElement.GetProperty("keptSessions").GetArrayLength(), Is.Zero);
            Assert.That(answer.RootElement.GetProperty("uncheckedWeekdays").GetArrayLength(), Is.Zero);
        });
    }

    [Test]
    public async Task A_sync_asked_for_days_from_today_reads_from_now_to_the_end_of_the_last_day()
    {
        await ListShareAsync();
        _app.TInvest.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue, TradingDays(Today, count: 4)));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync?from=2026-11-30&to=2026-12-03", content: null);

        TradingSchedulesRequest asked = AskedOf(_app.TInvest.Calls.Single(call => call.Method == "TradingSchedules"));
        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(asked.Exchange, Is.EqualTo(Venue));
            Assert.That(asked.From.ToDateTimeOffset(), Is.EqualTo(Now));
            Assert.That(asked.To.ToDateTimeOffset(), Is.EqualTo(new DateTimeOffset(year: 2026, month: 12, day: 3, hour: 21, minute: 0, second: 0, TimeSpan.Zero)));
        });
    }

    [Test]
    public async Task A_sync_before_the_catalog_has_a_venue_is_a_bad_request()
    {
        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync", content: null);

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(_app.TInvest.Calls.Where(call => call.Method == "TradingSchedules"), Is.Empty);
        });
    }

    [Test]
    public async Task A_sync_of_an_answer_with_a_broken_day_is_a_bad_gateway_and_saves_nothing()
    {
        await ListShareAsync();
        TradingDay[] days = TradingDays(Today, count: 8);
        days[1].Intervals.Add(TInvestAnswers.Interval("closing_auction_main", At(Today.AddDays(1), hour: 15, minute: 0), At(Today.AddDays(1), hour: 15, minute: 30)));
        _app.TInvest.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue, days));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync", content: null);
        JsonElement[] stored = await DaysAsync("2026-11-30", "2026-12-07");

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.BadGateway));
            Assert.That(stored, Is.Empty);
        });
    }

    [Test]
    public async Task A_sync_of_an_answer_without_days_of_the_venue_is_a_bad_gateway()
    {
        await ListShareAsync();
        _app.TInvest.Respond("TradingSchedules", TInvestAnswers.TradingSchedule("MOEX", TradingDays(Today, count: 8)));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync", content: null);
        HttpResponseMessage dryRun = await _client.PostAsync("api/trading-schedule/tinvest/sync?dryRun=true", content: null);

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.BadGateway));
            Assert.That(dryRun.StatusCode, Is.EqualTo(HttpStatusCode.BadGateway));
        });
    }

    [Test]
    public async Task A_sync_of_past_days_T_Invest_tells_saves_them_as_told_by_the_exchange()
    {
        var monday = new DateOnly(year: 2026, month: 11, day: 23);
        await ListShareAsync();
        _app.TInvest.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(
                Venue,
                [
                    .. Enumerable.Range(start: 0, count: 5)
                        .Select(offset => monday.AddDays(offset))
                        .Select(date => TInvestAnswers.TradingDay(
                            date,
                            trading: true,
                            TInvestAnswers.Interval("regular_trading_session_main", At(date, hour: 7, minute: 0), At(date, hour: 15, minute: 55))))
                ]));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync?from=2026-11-23&to=2026-11-27", content: null);
        JsonElement[] days = await DaysAsync("2026-11-23", "2026-11-27");

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(days.Select(day => day.GetProperty("source").GetString()), Is.EqualTo(Enumerable.Repeat("exchange", count: 5)));
        });
    }

    [Test]
    public async Task A_sync_of_weekdays_without_a_main_session_of_a_venue_that_did_not_trade_in_two_weeks_is_a_bad_gateway()
    {
        await StoreAsync(TInvestTradingDayGenerator.Generate(Today.AddDays(-20)));
        _app.TInvest.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(Venue, TInvestAnswers.TradingDay(Today, trading: false), TInvestAnswers.TradingDay(Today.AddDays(1), trading: false)));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync", content: null);
        JsonElement[] days = await DaysAsync("2026-11-30", "2026-12-01");

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.BadGateway));
            Assert.That(days, Is.Empty);
        });
    }

    [Test]
    public async Task A_sync_of_weekdays_without_a_main_session_of_a_venue_that_traded_lately_tells_them_unchecked()
    {
        await StoreAsync(TInvestTradingDayGenerator.Generate(Today.AddDays(-10)));
        _app.TInvest.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(Venue, TInvestAnswers.TradingDay(Today, trading: false), TInvestAnswers.TradingDay(Today.AddDays(1), trading: false)));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync", content: null);
        using var answer = JsonDocument.Parse(await sync.Content.ReadAsStringAsync());

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(
                answer.RootElement.GetProperty("uncheckedWeekdays").EnumerateArray().Select(date => date.GetString()),
                Is.EqualTo(new[] { "2026-11-30", "2026-12-01" }));
        });
    }

    [Test]
    public async Task A_sync_that_names_an_exchange_without_a_dry_run_is_a_bad_request()
    {
        await ListShareAsync();

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync?exchange=MOEX", content: null);

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(_app.TInvest.Calls.Where(call => call.Method == "TradingSchedules"), Is.Empty);
        });
    }

    [Test]
    public async Task A_sync_without_a_period_reads_from_now_as_many_days_ahead_as_the_background()
    {
        await ListShareAsync();
        _app.TInvest.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue, TradingDays(Today, count: 8)));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync", content: null);

        TradingSchedulesRequest asked = AskedOf(_app.TInvest.Calls.Single(call => call.Method == "TradingSchedules"));
        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(asked.From.ToDateTimeOffset(), Is.EqualTo(Now));
            Assert.That(asked.To.ToDateTimeOffset(), Is.EqualTo(Now.AddDays(7)));
        });
    }

    [Test]
    public async Task A_sync_without_a_token_is_a_bad_request_and_asks_nothing()
    {
        await ListShareAsync();
        await using var app = new MarketDataTestApplication(tinvestToken: "");
        await using WebApplicationFactory<Program> factory = At(app);
        using HttpClient client = factory.CreateClient();

        HttpResponseMessage sync = await client.PostAsync("api/trading-schedule/tinvest/sync", content: null);

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(app.TInvest.Calls, Is.Empty);
        });
    }

    [Test]
    public async Task A_tie_of_the_venues_of_the_catalog_keeps_the_venue_read_last()
    {
        // By name MOEX would go first, and today would vanish until the next read.
        await CatalogAsync(("SBER", Venue), ("GAZP", "MOEX"));
        await StoreAsync(Venue, TInvestTradingDayGenerator.Generate(Today));

        JsonElement[] days = await DaysAsync("2026-11-30", "2026-11-30");

        Assert.That(days.Single().GetProperty("venue").GetString(), Is.EqualTo(Venue));
    }

    [Test]
    public async Task An_answer_without_a_main_session_on_a_week_is_a_bad_gateway()
    {
        await ListShareAsync();
        _app.TInvest.Respond(
            "TradingSchedules",
            TInvestAnswers.TradingSchedule(
                Venue,
                [
                    .. Enumerable.Range(start: 0, count: 8)
                        .Select(offset => Today.AddDays(offset))
                        .Select(date => TInvestAnswers.TradingDay(
                            date,
                            trading: true,
                            TInvestAnswers.Interval("regular_trading_session", At(date, hour: 7, minute: 0), At(date, hour: 15, minute: 55))))
                ]));

        HttpResponseMessage sync = await _client.PostAsync("api/trading-schedule/tinvest/sync", content: null);
        JsonElement[] days = await DaysAsync("2026-11-30", "2026-12-07");

        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.BadGateway));
            Assert.That(days, Is.Empty);
        });
    }

    [Test]
    public async Task Days_nobody_knows_are_left_out_and_the_rest_come_by_date()
    {
        await StoreAsync(
            TInvestTradingDayGenerator.Generate(new DateOnly(year: 2026, month: 12, day: 7)),
            TInvestTradingDayGenerator.Generate(new DateOnly(year: 2026, month: 12, day: 4)));

        JsonElement[] days = await DaysAsync("2026-12-04", "2026-12-09");

        Assert.That(days.Select(day => day.GetProperty("date").GetString()), Is.EqualTo(new[] { "2026-12-04", "2026-12-07" }));
    }

    [Test]
    public async Task Late_in_the_evening_of_utc_the_day_of_moscow_is_the_next_one()
    {
        // 22:00 UTC on Monday is 01:00 on Tuesday in Moscow: Monday is past, and a sync from Tuesday starts now.
        var late = new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 22, minute: 0, second: 0, TimeSpan.Zero);
        var tuesday = new DateOnly(year: 2026, month: 12, day: 1);
        await ListShareAsync();
        _app.TInvest.Respond("TradingSchedules", TInvestAnswers.TradingSchedule(Venue, TradingDays(tuesday, count: 3)));
        await using WebApplicationFactory<Program> app = At(_app, late);
        using HttpClient client = app.CreateClient();

        HttpResponseMessage sync = await client.PostAsync("api/trading-schedule/tinvest/sync?from=2026-12-01&to=2026-12-03", content: null);
        JsonElement monday = (await DaysAsync(client, "2026-11-30", "2026-11-30")).Single();

        TradingSchedulesRequest asked = AskedOf(_app.TInvest.Calls.Single(call => call.Method == "TradingSchedules"));
        Assert.Multiple(() =>
        {
            Assert.That(sync.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(asked.From.ToDateTimeOffset(), Is.EqualTo(late));
            Assert.That(asked.To.ToDateTimeOffset(), Is.EqualTo(new DateTimeOffset(year: 2026, month: 12, day: 3, hour: 21, minute: 0, second: 0, TimeSpan.Zero)));
            Assert.That(monday.GetProperty("source").GetString(), Is.EqualTo("calendar"));
        });
    }

    [Test]
    public async Task Only_the_days_of_the_venue_read_now_are_answered()
    {
        await StoreAsync(TInvestTradingDayGenerator.Generate(Today));
        await StoreAsync("MOEX", TInvestTradingDayGenerator.GenerateWithoutSession(Today));

        await using WebApplicationFactory<Program> moex = At(_app, ("TradingSchedule:TInvest:Exchange", "MOEX"));
        using HttpClient client = moex.CreateClient();
        JsonElement ofCatalog = (await DaysAsync("2026-11-30", "2026-11-30")).Single();
        JsonElement ofSetting = (await DaysAsync(client, "2026-11-30", "2026-11-30")).Single();

        Assert.Multiple(() =>
        {
            Assert.That(ofCatalog.GetProperty("mainSession").ValueKind, Is.EqualTo(JsonValueKind.Object));
            Assert.That(ofSetting.GetProperty("mainSession").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task Today_and_the_days_ahead_only_another_venue_told_are_left_out()
    {
        await ListShareAsync();
        await StoreAsync("MOEX", TInvestTradingDayGenerator.Generate(Today), TInvestTradingDayGenerator.Generate(Today.AddDays(1)));

        JsonElement[] days = await DaysAsync("2026-11-30", "2026-12-01");

        Assert.That(days, Is.Empty);
    }

    [Test]
    public async Task Today_and_tomorrow_are_not_guessed_by_the_calendar()
    {
        JsonElement[] days = await DaysAsync("2026-11-27", "2026-12-01");

        Assert.That(days.Select(day => day.GetProperty("date").GetString()), Is.EqualTo(new[] { "2026-11-27", "2026-11-28", "2026-11-29" }));
    }
}