using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Infrastructure;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure;

[TestFixture]
public class InfrastructureRegistrarTests
{
    private static InstrumentSyncSettings SyncSettings(Dictionary<string, string?> values)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        return services.GetRequiredService<IOptions<InstrumentSyncSettings>>().Value;
    }

    [TestCase("0")]
    [TestCase("60")]
    public void A_deadline_of_the_tickers_of_no_time_or_of_a_minute_and_more_is_refused(string seconds)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["TickerCollection:DeadlineSeconds"] = seconds })
            .Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<TickerCollectionSettings>>().Value);
    }

    [TestCase("CandleSync:HistoryDays")]
    [TestCase("CandleSync:IdleSeconds")]
    [TestCase("CandleSync:Parallelism")]
    public void A_loading_of_candles_with_a_setting_of_zero_is_refused(string setting)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["CandleSync:Bybit:Enabled"] = "true", ["CandleSync:TInvest:Enabled"] = "false", [setting] = "0" })
            .Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<CandleSyncSettings>>().Value);
    }

    [TestCase("FundingPaymentSync:HistoryDays")]
    [TestCase("FundingPaymentSync:Parallelism")]
    public void A_loading_of_funding_payments_of_no_days_or_of_no_contract_at_a_time_is_refused(string setting)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [setting] = "0" })
            .Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<FundingPaymentSyncSettings>>().Value);
    }

    [TestCase("OpenInterestSync:HistoryDays")]
    [TestCase("OpenInterestSync:IdleSeconds")]
    [TestCase("OpenInterestSync:Parallelism")]
    public void A_loading_of_open_interest_with_a_setting_of_zero_is_refused(string setting)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [setting] = "0" })
            .Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<OpenInterestSyncSettings>>().Value);
    }

    [TestCase("LongShortRatioSync:HistoryDays")]
    [TestCase("LongShortRatioSync:IdleSeconds")]
    [TestCase("LongShortRatioSync:Parallelism")]
    public void A_loading_of_the_long_short_ratio_with_a_setting_of_zero_is_refused(string setting)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [setting] = "0" })
            .Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<LongShortRatioSyncSettings>>().Value);
    }

    [TestCase("LiquidationStream:RefreshSeconds")]
    [TestCase("LiquidationStream:SaveSeconds")]
    public void A_stream_of_liquidations_with_a_setting_of_zero_is_refused(string setting)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [setting] = "0" })
            .Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<LiquidationStreamSettings>>().Value);
    }

    [TestCase("TradingSchedule:IntervalMinutes")]
    [TestCase("TradingSchedule:TInvest:DaysAhead")]
    public void A_trading_schedule_with_a_setting_of_zero_is_refused(string setting)
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [setting] = "0" })
            .Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<TradingScheduleSettings>>().Value);
    }

    [Test]
    public void A_stream_of_shares_without_a_token_is_refused()
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["CandleStream:TInvest:Enabled"] = "true" })
            .Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<CandleStreamSettings>>().Value);
    }

    [Test]
    public void A_sync_of_bybit_without_categories_is_refused()
    {
        Assert.Throws<OptionsValidationException>(() => SyncSettings(
            new Dictionary<string, string?>
            {
                ["InstrumentSync:IntervalMinutes"] = "60",
                ["InstrumentSync:Bybit:Enabled"] = "true"
            }));
    }

    [Test]
    public void A_sync_of_nothing_is_refused()
    {
        Assert.Throws<OptionsValidationException>(() => SyncSettings(
            new Dictionary<string, string?>
            {
                ["InstrumentSync:IntervalMinutes"] = "60",
                ["InstrumentSync:Bybit:Categories:0"] = "Spot"
            }));
    }

    [Test]
    public void A_sync_of_shares_alone_takes_the_token()
    {
        InstrumentSyncSettings settings = SyncSettings(
            new Dictionary<string, string?>
            {
                ["InstrumentSync:IntervalMinutes"] = "60",
                ["InstrumentSync:TInvest:Enabled"] = "true",
                ["TInvestApi:Token"] = "test-token"
            });

        Assert.Multiple(() =>
        {
            Assert.That(settings.TInvest.Enabled, Is.True);
            Assert.That(settings.Bybit.Enabled, Is.False);
        });
    }

    [Test]
    public void A_sync_of_shares_without_a_token_is_refused()
    {
        Assert.Throws<OptionsValidationException>(() => SyncSettings(
            new Dictionary<string, string?>
            {
                ["InstrumentSync:IntervalMinutes"] = "60",
                ["InstrumentSync:TInvest:Enabled"] = "true"
            }));
    }

    [Test]
    public void A_trading_calendar_whose_closing_auction_ends_before_the_trading_is_refused()
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["TradingSchedule:TInvest:Calendar:Periods:0:From"] = "2026-03-23",
                    ["TradingSchedule:TInvest:Calendar:Periods:0:MainStart"] = "10:00",
                    ["TradingSchedule:TInvest:Calendar:Periods:0:MainEnd"] = "18:55",
                    ["TradingSchedule:TInvest:Calendar:Periods:0:ClosingAuctionEnd"] = "18:50"
                })
            .Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<TradingScheduleSettings>>().Value);
    }

    [Test]
    public void A_trading_calendar_with_periods_not_in_the_order_of_their_dates_is_refused()
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["TradingSchedule:TInvest:Calendar:Periods:0:From"] = "2026-03-23",
                    ["TradingSchedule:TInvest:Calendar:Periods:0:MainStart"] = "10:00",
                    ["TradingSchedule:TInvest:Calendar:Periods:0:MainEnd"] = "18:55",
                    ["TradingSchedule:TInvest:Calendar:Periods:0:ClosingAuctionEnd"] = "19:00",
                    ["TradingSchedule:TInvest:Calendar:Periods:1:From"] = "2025-11-01",
                    ["TradingSchedule:TInvest:Calendar:Periods:1:MainStart"] = "10:00",
                    ["TradingSchedule:TInvest:Calendar:Periods:1:MainEnd"] = "18:40",
                    ["TradingSchedule:TInvest:Calendar:Periods:1:ClosingAuctionEnd"] = "18:50"
                })
            .Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<TradingScheduleSettings>>().Value);
    }

    [Test]
    public void A_trading_schedule_of_shares_without_a_token_is_refused()
    {
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["TradingSchedule:TInvest:Enabled"] = "true" })
            .Build();
        using ServiceProvider services = new ServiceCollection().AddLogging().AddInfrastructure(configuration).BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => _ = services.GetRequiredService<IOptions<TradingScheduleSettings>>().Value);
    }

    [Test]
    public void An_interval_of_zero_is_refused()
    {
        Assert.Throws<OptionsValidationException>(() => SyncSettings(
            new Dictionary<string, string?>
            {
                ["InstrumentSync:IntervalMinutes"] = "0",
                ["InstrumentSync:Bybit:Enabled"] = "true",
                ["InstrumentSync:Bybit:Categories:0"] = "Spot"
            }));
    }

    [Test]
    public void The_sync_takes_its_interval_and_exchanges_from_the_settings()
    {
        InstrumentSyncSettings settings = SyncSettings(
            new Dictionary<string, string?>
            {
                ["InstrumentSync:IntervalMinutes"] = "60",
                ["InstrumentSync:Bybit:Enabled"] = "true",
                ["InstrumentSync:Bybit:Categories:0"] = "Spot",
                ["InstrumentSync:Bybit:Categories:1"] = "Linear"
            });

        Assert.Multiple(() =>
        {
            Assert.That(settings.IntervalMinutes, Is.EqualTo(60));
            Assert.That(settings.Bybit.Enabled, Is.True);
            Assert.That(settings.Bybit.Categories, Is.EqualTo(new[] { BybitCategory.Spot, BybitCategory.Linear }));
            Assert.That(settings.TInvest.Enabled, Is.False);
        });
    }
}