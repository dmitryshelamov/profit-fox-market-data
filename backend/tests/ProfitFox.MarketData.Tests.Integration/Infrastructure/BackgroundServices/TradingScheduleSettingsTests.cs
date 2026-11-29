using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;
using ProfitFox.MarketData.Infrastructure;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.BackgroundServices;

[TestFixture]
public class TradingScheduleSettingsTests
{
    [SetUp]
    public void SetUp()
    {
        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["TradingSchedule:TInvest:Calendar:Periods:0:From"] = "2025-11-01",
                    ["TradingSchedule:TInvest:Calendar:Periods:0:MainStart"] = "10:00",
                    ["TradingSchedule:TInvest:Calendar:Periods:0:MainEnd"] = "18:40",
                    ["TradingSchedule:TInvest:Calendar:Periods:0:ClosingAuctionEnd"] = "18:50",
                    ["TradingSchedule:TInvest:Calendar:NonTradingDates:0"] = "2026-01-01"
                })
            .Build();
        _services = new ServiceCollection().AddLogging().AddInfrastructure(_configuration).BuildServiceProvider();
        _settings = _services.GetRequiredService<IOptionsMonitor<TradingScheduleSettings>>();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _services.DisposeAsync();
    }

    private static readonly DateOnly Friday = new DateOnly(year: 2026, month: 3, day: 6);

    private IConfigurationRoot _configuration = null!;
    private ServiceProvider _services = null!;
    private IOptionsMonitor<TradingScheduleSettings> _settings = null!;

    // Like a save of the settings file: the value changes and the configuration tells its readers.
    private void Save(string key, string? value)
    {
        _configuration[key] = value;
        _configuration.Reload();
    }

    private TInvestTradingDay? FridayByTheCalendar()
    {
        return _settings.CurrentValue.TInvest.Calendar.ToDomain().DayOf(Friday);
    }

    [Test]
    public void A_broken_calendar_keeps_the_last_valid_one()
    {
        TInvestMainSession? before = FridayByTheCalendar()?.MainSession;

        // Here the reload throws to the test; in the app it fails inside the file watcher and the app runs on.
        Assert.Throws<AggregateException>(() => Save("TradingSchedule:TInvest:Calendar:Periods:0:ClosingAuctionEnd", "18:00"));

        Assert.That(FridayByTheCalendar()?.MainSession, Is.EqualTo(before).And.Not.Null);
    }

    [Test]
    public void A_new_non_trading_date_applies_without_a_restart()
    {
        TInvestTradingDay? before = FridayByTheCalendar();

        Save("TradingSchedule:TInvest:Calendar:NonTradingDates:1", "2026-03-06");

        Assert.Multiple(() =>
        {
            Assert.That(before?.MainSession, Is.Not.Null);
            Assert.That(FridayByTheCalendar(), Is.EqualTo(new TInvestTradingDay(Friday, MainSession: null)));
        });
    }
}