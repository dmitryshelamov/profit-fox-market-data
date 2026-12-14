using NSubstitute;

using ProfitFox.MarketData.Application.Ports.Trades;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Infrastructure.BackgroundServices;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.BackgroundServices;

[TestFixture]
public class TradeRelayTests
{
    [SetUp]
    public void SetUp()
    {
        _relay = new TradeRelay();
        _walls = [];
        _collection = Substitute.For<IBybitTradeListener>();
        _relay.ListenToLinear(_walls.Add);
        _relay.Listen(_collection);
    }

    private static readonly DateTimeOffset Time = new DateTimeOffset(year: 2026, month: 12, day: 13, hour: 14, minute: 5, second: 0, TimeSpan.Zero);

    private TradeRelay _relay = null!;
    private List<BybitStreamTrade> _walls = null!;
    private IBybitTradeListener _collection = null!;

    [Test]
    public void A_collection_that_listens_late_hears_the_symbols_heard_before_and_not_the_ones_lost_since()
    {
        var relay = new TradeRelay();
        relay.Heard(BybitCategory.Linear, ["SOLUSDT", "BTCUSDT"], Time);
        relay.Lost(BybitCategory.Linear, ["BTCUSDT"]);
        relay.Heard(BybitCategory.Spot, ["SOLUSDT"], Time.AddSeconds(5));

        relay.Listen(_collection);

        Assert.Multiple(() =>
        {
            _collection.Received(1).Heard(BybitCategory.Linear, Arg.Is<IReadOnlyCollection<string>>(symbols => symbols!.SequenceEqual(new[] { "SOLUSDT" })), Time);
            _collection.Received(1)
                .Heard(BybitCategory.Spot, Arg.Is<IReadOnlyCollection<string>>(symbols => symbols!.SequenceEqual(new[] { "SOLUSDT" })), Time.AddSeconds(5));
            _collection.Received(2).Heard(Arg.Any<BybitCategory>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<DateTimeOffset>());
        });
    }

    [Test]
    public void A_trade_goes_to_the_collection_even_when_the_walls_fail_on_it()
    {
        var linear = new BybitStreamTrade(BybitCategory.Linear, "SOLUSDT", Time, Price: 58.10m, Size: 2m, TakerIsBuyer: true);
        _relay.ListenToLinear(_ => throw new InvalidOperationException("The walls failed."));

        Assert.Throws<InvalidOperationException>(() => _relay.Traded(linear));

        _collection.Received(1).Traded(linear);
    }

    [Test]
    public void A_trade_of_a_linear_contract_goes_to_the_walls_and_to_the_collection_and_one_of_spot_only_to_the_collection()
    {
        var linear = new BybitStreamTrade(BybitCategory.Linear, "SOLUSDT", Time, Price: 58.10m, Size: 2m, TakerIsBuyer: true);
        var spot = new BybitStreamTrade(BybitCategory.Spot, "SOLUSDT", Time, Price: 58.11m, Size: 3m, TakerIsBuyer: false);

        _relay.Traded(linear);
        _relay.Traded(spot);

        Assert.Multiple(() =>
        {
            Assert.That(_walls, Is.EqualTo(new[] { linear }));
            _collection.Received(1).Traded(linear);
            _collection.Received(1).Traded(spot);
        });
    }

    [Test]
    public void The_symbols_heard_and_lost_go_to_the_collection()
    {
        _relay.Heard(BybitCategory.Spot, ["SOLUSDT"], Time);
        _relay.Lost(BybitCategory.Linear, ["BTCUSDT"]);

        Assert.Multiple(() =>
        {
            _collection.Received(1).Heard(BybitCategory.Spot, Arg.Is<IReadOnlyCollection<string>>(symbols => symbols!.SequenceEqual(new[] { "SOLUSDT" })), Time);
            _collection.Received(1).Lost(BybitCategory.Linear, Arg.Is<IReadOnlyCollection<string>>(symbols => symbols!.SequenceEqual(new[] { "BTCUSDT" })));
        });
    }
}