using ProfitFox.MarketData.Domain.Entities.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Unit.Domain.Entities.OrderBooks;

[TestFixture]
public class OrderBookWallsTests
{
    [SetUp]
    public void SetUp()
    {
        _book = OrderBook.Create(Depth);
        _walls = OrderBookWalls.Create(InstrumentId, Rules);
        _time = Start;
    }

    // The book shows 100 levels a side.
    private const int Depth = 100;

    private static readonly Guid InstrumentId = Guid.Parse("0193a1f0-0000-7000-8000-000000000001");

    // A wall goes to storage however short it stood, so a test reads every wall that ended from the ones to save.
    private static readonly WallRules Rules = new WallRules(share: 0.01m, TimeSpan.FromSeconds(60), TimeSpan.Zero, maxPerSide: 50);

    // The book is sampled from 14:25:00 on: the threshold is there from the 60th sample, at 14:25:59.
    private static readonly DateTimeOffset Start = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 14, minute: 25, second: 0, TimeSpan.Zero);

    private static readonly DateTimeOffset Minute = Start.AddMinutes(1);

    private OrderBook _book = null!;
    private OrderBookWalls _walls = null!;
    private DateTimeOffset _time;

    // A book of SOLUSDT with no wall: 100 buy orders from 239.90 down to 230.00 and 100 sell orders from 240.10 up to 250.00, 1000 each,
    // about 48 000 000 in all; its threshold is about 480 000, so a level of 240.00 with 3333 is worth a wall.
    private void Calm()
    {
        _book.Snapshot(
            Enumerable.Range(start: 0, count: Depth).Select(level => new OrderBookLevel(239.90m - level * 0.10m, size: 1000m)),
            Enumerable.Range(start: 0, count: Depth).Select(level => new OrderBookLevel(240.10m + level * 0.10m, size: 1000m)));
    }

    private void Level(OrderBookSide side, decimal price, decimal size)
    {
        OrderBookLevel[] level = [new OrderBookLevel(price, size)];
        _book.Update(side == OrderBookSide.Bid ? level : [], side == OrderBookSide.Ask ? level : []);
    }

    // Samples the book once a second, from the time of the last sample on.
    private List<Wall> Sample(int count = 1)
    {
        var refused = new List<Wall>();

        for (var second = 0; second < count; second++)
        {
            refused.AddRange(_walls.Observe(_book, _book.Sample(_time)!));
            _time = _time.AddSeconds(1);
        }

        return refused;
    }

    // The calm book for a minute, then the sell orders of 240.00 with 3333 from 14:26:00: a wall from 14:27:00 on.
    private void WallAt240()
    {
        Calm();
        Sample(count: 60);
        Level(OrderBookSide.Ask, price: 240.00m, size: 3333m);
        Sample(count: 61);
    }

    // A wall of sell orders of 240.00 with 3333 stored open a day ago at a threshold of 480 000, saved the last time a minute before the
    // first sample.
    private void Restored()
    {
        _walls.Restore(
            [
                new StoredWall(
                    new Wall(
                        InstrumentId,
                        OrderBookSide.Ask,
                        price: 240.00m,
                        Start.AddDays(-1),
                        endedAt: null,
                        end: null,
                        placed: 3333m,
                        remaining: 3333m,
                        traded: 0m,
                        fills: 0,
                        threshold: 480_000m),
                    Start.AddMinutes(-1))
            ]);
    }

    private Wall? OpenAt(decimal price)
    {
        return _walls.Open.SingleOrDefault(wall => wall.Price == price);
    }

    private Wall Ended()
    {
        return _walls.TakeToSave(_time.AddHours(1)).Single(wall => wall.EndedAt is not null);
    }

    [Test]
    public void A_growth_of_the_level_of_a_wall_adds_to_what_was_placed()
    {
        WallAt240();
        _walls.Trade(price: 240.00m, size: 300m, takerIsBuyer: true, _time);
        Level(OrderBookSide.Ask, price: 240.00m, size: 2000m);
        Sample();

        Level(OrderBookSide.Ask, price: 240.00m, size: 2600m);
        Sample();

        Wall wall = OpenAt(240.00m)!;
        Assert.Multiple(() =>
        {
            Assert.That(wall.Placed, Is.EqualTo(3933m));
            Assert.That(wall.Remaining, Is.EqualTo(2600m));
            Assert.That(wall.Filled, Is.EqualTo(300m));
            Assert.That(wall.Cancelled, Is.EqualTo(1033m));
        });
    }

    [Test]
    public void A_level_that_comes_back_after_its_wall_ended_is_a_new_wall()
    {
        WallAt240();
        Level(OrderBookSide.Ask, price: 240.00m, size: 0m);
        Sample();
        DateTimeOffset back = _time.AddMinutes(5);
        _time = back;

        Level(OrderBookSide.Ask, price: 240.00m, size: 3333m);
        Sample(count: 61);

        Assert.That(OpenAt(240.00m)?.StartedAt, Is.EqualTo(back));
    }

    [Test]
    public void A_level_that_drops_below_the_threshold_before_a_minute_is_no_wall()
    {
        Calm();
        Sample(count: 60);
        Level(OrderBookSide.Ask, price: 240.00m, size: 3333m);
        Sample(count: 40);

        Level(OrderBookSide.Ask, price: 240.00m, size: 1000m);
        Sample(count: 30);

        Assert.That(_walls.Open, Is.Empty);
    }

    [Test]
    public void A_level_that_stood_a_minute_on_a_side_with_fifty_walls_is_given_back_and_no_wall()
    {
        Calm();
        Sample(count: 60);

        for (var level = 0; level < 51; level++)
        {
            Level(OrderBookSide.Bid, 239.90m - level * 0.10m, size: 5000m);
        }

        List<Wall> refused = Sample(count: 61);

        Assert.Multiple(() =>
        {
            Assert.That(_walls.Open.Count(wall => wall.Side == OrderBookSide.Bid), Is.EqualTo(50));
            Assert.That(refused, Is.Not.Empty);
            Assert.That(refused.Select(wall => wall.Price), Is.All.EqualTo(234.90m));
        });
    }

    [Test]
    public void A_level_worth_the_threshold_on_every_sample_for_a_minute_becomes_a_wall_that_starts_at_its_first_sample()
    {
        Calm();
        Sample(count: 60);
        Level(OrderBookSide.Ask, price: 240.00m, size: 3333m);

        Sample(count: 60);
        Wall? beforeTheMinute = OpenAt(240.00m);
        Sample();

        Wall? wall = OpenAt(240.00m);
        Assert.Multiple(() =>
        {
            Assert.That(beforeTheMinute, Is.Null);
            Assert.That(wall?.Side, Is.EqualTo(OrderBookSide.Ask));
            Assert.That(wall?.StartedAt, Is.EqualTo(Minute));
            Assert.That(wall?.EndedAt, Is.Null);
            Assert.That(wall?.Placed, Is.EqualTo(3333m));
            Assert.That(wall?.Remaining, Is.EqualTo(3333m));
        });
    }

    [Test]
    public void A_trade_and_a_level_gone_give_the_same_wall_in_either_order()
    {
        WallAt240();
        DateTimeOffset traded = _time.AddMilliseconds(-300);
        _walls.Trade(price: 240.00m, size: 3300m, takerIsBuyer: true, traded);
        Level(OrderBookSide.Ask, price: 240.00m, size: 0m);
        Sample();
        Wall tradeFirst = Ended();

        SetUp();
        WallAt240();
        traded = _time.AddMilliseconds(-300);
        Level(OrderBookSide.Ask, price: 240.00m, size: 0m);
        Sample();
        _walls.Trade(price: 240.00m, size: 3300m, takerIsBuyer: true, traded);
        Wall levelFirst = Ended();

        Assert.Multiple(() =>
        {
            Assert.That(levelFirst, Is.EqualTo(tradeFirst));
            Assert.That(levelFirst.End, Is.EqualTo(WallEnd.Filled));
            Assert.That(levelFirst.Filled, Is.EqualTo(3300m));
            Assert.That(levelFirst.Cancelled, Is.EqualTo(33m));
        });
    }

    [Test]
    public void A_trade_and_a_change_of_the_level_give_the_same_wall_in_either_order()
    {
        WallAt240();
        _walls.Trade(price: 240.00m, size: 100m, takerIsBuyer: true, _time);
        Level(OrderBookSide.Ask, price: 240.00m, size: 3233m);
        Sample();
        Wall tradeFirst = OpenAt(240.00m)!;

        SetUp();
        WallAt240();
        Level(OrderBookSide.Ask, price: 240.00m, size: 3233m);
        Sample();
        _walls.Trade(price: 240.00m, size: 100m, takerIsBuyer: true, _time);
        Wall changeFirst = OpenAt(240.00m)!;

        Assert.Multiple(() =>
        {
            Assert.That(changeFirst, Is.EqualTo(tradeFirst));
            Assert.That(changeFirst.Filled, Is.EqualTo(100m));
            Assert.That(changeFirst.Cancelled, Is.Zero);
        });
    }

    [Test]
    public void A_second_wall_at_the_same_price_that_ends_while_the_first_waits_for_late_trades_leaves_both_to_save()
    {
        _walls = OrderBookWalls.Create(InstrumentId, new WallRules(share: 0.01m, TimeSpan.FromSeconds(1), TimeSpan.Zero, maxPerSide: 50));
        Calm();
        Sample(count: 60);

        for (var wall = 0; wall < 2; wall++)
        {
            Level(OrderBookSide.Ask, price: 240.00m, size: 3333m);
            Sample(count: 2);
            Level(OrderBookSide.Ask, price: 240.00m, size: 0m);
            Sample();
        }

        IReadOnlyList<Wall> ended = _walls.TakeToSave(_time.AddHours(1));
        Assert.That(
            ended.Where(wall => wall.Price == 240.00m).Select(wall => wall.StartedAt),
            Is.EqualTo(new[] { Start.AddSeconds(60), Start.AddSeconds(63) }));
    }

    [Test]
    public void A_trade_after_the_end_of_a_wall_does_not_count_for_it()
    {
        WallAt240();
        Level(OrderBookSide.Ask, price: 240.00m, size: 0m);
        Sample();

        _walls.Trade(price: 240.00m, size: 3300m, takerIsBuyer: true, _time);

        Wall wall = Ended();
        Assert.Multiple(() =>
        {
            Assert.That(wall.End, Is.EqualTo(WallEnd.Cancelled));
            Assert.That(wall.Fills, Is.Zero);
        });
    }

    [Test]
    public void A_wall_of_a_book_collected_no_more_ends_lost_at_the_time_it_was_left()
    {
        WallAt240();
        DateTimeOffset left = _time.AddMinutes(3);

        _walls.Lose(left);

        Wall wall = Ended();
        Assert.Multiple(() =>
        {
            Assert.That(_walls.Open, Is.Empty);
            Assert.That(wall.End, Is.EqualTo(WallEnd.Lost));
            Assert.That(wall.EndedAt, Is.EqualTo(left));
        });
    }

    [Test]
    public void A_trade_of_the_other_side_at_the_price_of_a_wall_does_not_count()
    {
        WallAt240();

        _walls.Trade(price: 240.00m, size: 100m, takerIsBuyer: false, _time);

        Wall wall = OpenAt(240.00m)!;
        Assert.Multiple(() =>
        {
            Assert.That(wall.Traded, Is.Zero);
            Assert.That(wall.Fills, Is.Zero);
        });
    }

    [Test]
    public void A_wall_of_buy_orders_beyond_the_edge_of_their_side_ends_out_of_view()
    {
        // 99 buy orders down to 230.00 and a wall of 228.00, the 100th: then a buy order of 239.95 pushes 228.00 out of view.
        Calm();
        Level(OrderBookSide.Bid, price: 239.90m, size: 0m);
        Sample(count: 60);
        Level(OrderBookSide.Bid, price: 228.00m, size: 2500m);
        Sample(count: 61);

        _book.Update([new OrderBookLevel(price: 239.95m, size: 1000m), new OrderBookLevel(price: 228.00m, size: 0m)], []);
        Sample();

        Wall wall = Ended();
        Assert.Multiple(() =>
        {
            Assert.That(wall.Side, Is.EqualTo(OrderBookSide.Bid));
            Assert.That(wall.End, Is.EqualTo(WallEnd.OutOfView));
            Assert.That(wall.Remaining, Is.EqualTo(2500m));
        });
    }

    [Test]
    public void A_wall_restored_from_storage_is_checked_against_its_own_threshold_on_the_first_sample()
    {
        Restored();
        Calm();
        Level(OrderBookSide.Ask, price: 240.00m, size: 3333m);
        Sample();
        Wall? checkedOnTheFirstSample = OpenAt(240.00m);

        Level(OrderBookSide.Ask, price: 240.00m, size: 0m);
        Sample();

        Wall wall = Ended();
        Assert.Multiple(() =>
        {
            Assert.That(_walls.Threshold, Is.Null);
            Assert.That(checkedOnTheFirstSample?.StartedAt, Is.EqualTo(Start.AddDays(-1)));
            Assert.That(wall.End, Is.EqualTo(WallEnd.Cancelled));
            Assert.That(wall.EndedAt, Is.EqualTo(Start.AddSeconds(1)));
        });
    }

    [Test]
    public void A_wall_restored_from_storage_whose_level_is_gone_ends_lost_on_the_first_sample()
    {
        Restored();
        Calm();

        Sample();

        Wall wall = Ended();
        Assert.Multiple(() =>
        {
            Assert.That(wall.End, Is.EqualTo(WallEnd.Lost));
            Assert.That(wall.EndedAt, Is.EqualTo(Start.AddMinutes(-1)));
        });
    }

    [Test]
    public void A_wall_beyond_the_edge_of_a_side_not_visible_whole_ends_out_of_view_with_the_size_it_was_last_seen_with()
    {
        // 99 sell orders up to 250.00 and a wall of 252.00, the 100th: then a sell order of 240.05 pushes 252.00 out of view.
        Calm();
        Level(OrderBookSide.Ask, price: 240.10m, size: 0m);
        Sample(count: 60);
        Level(OrderBookSide.Ask, price: 252.00m, size: 2500m);
        Sample(count: 61);
        Level(OrderBookSide.Ask, price: 252.00m, size: 2400m);
        Sample();

        _book.Update([], [new OrderBookLevel(price: 240.05m, size: 1000m), new OrderBookLevel(price: 252.00m, size: 0m)]);
        Sample();

        Wall wall = Ended();
        Assert.Multiple(() =>
        {
            Assert.That(OpenAt(252.00m), Is.Null);
            Assert.That(wall.End, Is.EqualTo(WallEnd.OutOfView));
            Assert.That(wall.EndedAt, Is.EqualTo(_time.AddSeconds(-1)));
            Assert.That(wall.Remaining, Is.EqualTo(2400m));
        });
    }

    [Test]
    public void A_wall_untouched_stays_when_the_threshold_grows_to_more_than_twice_its_own()
    {
        WallAt240();
        decimal own = OpenAt(240.00m)!.Threshold;

        // Buy orders of 230.00 worth 230 000 000 make the threshold about 2 800 000, and the wall of 800 000 less than half of it.
        Level(OrderBookSide.Bid, price: 230.00m, size: 1_000_000m);
        Sample(count: 300);

        Wall? wall = OpenAt(240.00m);
        Assert.Multiple(() =>
        {
            Assert.That(_walls.Threshold, Is.GreaterThan(2 * 240.00m * 3333m));
            Assert.That(wall?.Threshold, Is.EqualTo(own));
            Assert.That(wall?.EndedAt, Is.Null);
            Assert.That(wall?.Remaining, Is.EqualTo(3333m));
        });
    }

    [Test]
    public void A_wall_whose_level_goes_after_trades_took_most_of_it_ends_filled()
    {
        WallAt240();

        _walls.Trade(price: 240.00m, size: 3300m, takerIsBuyer: true, _time);
        Level(OrderBookSide.Ask, price: 240.00m, size: 0m);
        Sample();

        Wall wall = Ended();
        Assert.Multiple(() =>
        {
            Assert.That(OpenAt(240.00m), Is.Null);
            Assert.That(wall.End, Is.EqualTo(WallEnd.Filled));
            Assert.That(wall.EndedAt, Is.EqualTo(_time.AddSeconds(-1)));
            Assert.That(wall.Filled, Is.EqualTo(3300m));
            Assert.That(wall.Cancelled, Is.EqualTo(33m));
            Assert.That(wall.Remaining, Is.Zero);
        });
    }

    [Test]
    public void A_wall_whose_level_goes_without_trades_ends_cancelled()
    {
        WallAt240();

        Level(OrderBookSide.Ask, price: 240.00m, size: 0m);
        Sample();

        Wall wall = Ended();
        Assert.Multiple(() =>
        {
            Assert.That(wall.End, Is.EqualTo(WallEnd.Cancelled));
            Assert.That(wall.Filled, Is.Zero);
            Assert.That(wall.Cancelled, Is.EqualTo(3333m));
        });
    }

    [Test]
    public void A_wall_whose_level_is_worth_less_than_half_the_threshold_ends()
    {
        WallAt240();

        Level(OrderBookSide.Ask, price: 240.00m, size: 900m);
        Sample();

        Wall wall = Ended();
        Assert.Multiple(() =>
        {
            Assert.That(wall.End, Is.EqualTo(WallEnd.Cancelled));
            Assert.That(wall.Remaining, Is.EqualTo(900m));
            Assert.That(wall.Cancelled, Is.EqualTo(2433m));
        });
    }

    [Test]
    public void There_is_no_threshold_and_no_wall_before_sixty_samples()
    {
        Calm();
        Level(OrderBookSide.Ask, price: 240.00m, size: 3333m);

        Sample(count: 30);

        Assert.Multiple(() =>
        {
            Assert.That(_walls.Threshold, Is.Null);
            Assert.That(_walls.Open, Is.Empty);
        });
    }

    [Test]
    public void The_threshold_is_there_after_the_first_hour_as_long_as_the_hour_holds_sixty_samples()
    {
        // A sample every second for an hour, then none until the hour holds the last 59 of them and the next one.
        Calm();
        Sample(count: 3600);
        _time = _time.AddSeconds(3540);

        Sample();

        Assert.That(_walls.Threshold, Is.Not.Null);
    }

    [Test]
    public void The_threshold_is_gone_once_the_last_hour_holds_fewer_than_sixty_samples()
    {
        Calm();
        Sample(count: 60);
        decimal? threshold = _walls.Threshold;
        _time = _time.AddHours(2);

        Sample();

        Assert.Multiple(() =>
        {
            Assert.That(threshold, Is.Not.Null);
            Assert.That(_walls.Threshold, Is.Null);
        });
    }

    [Test]
    public void The_threshold_is_the_median_of_the_samples_of_the_last_hour_only()
    {
        // A book worth 80 000 000 for a minute, then one worth 40 000 000 every ten seconds for more than an hour.
        _book.Snapshot([new OrderBookLevel(price: 200.00m, size: 200_000m)], [new OrderBookLevel(price: 250.00m, size: 160_000m)]);
        Sample(count: 60);
        _book.Snapshot([new OrderBookLevel(price: 200.00m, size: 100_000m)], [new OrderBookLevel(price: 250.00m, size: 80_000m)]);

        for (var sample = 0; sample < 370; sample++)
        {
            Sample();
            _time = _time.AddSeconds(9);
        }

        Assert.That(_walls.Threshold, Is.EqualTo(400_000m));
    }

    [Test]
    public void The_threshold_is_the_share_of_the_median_value_of_the_visible_book_over_the_last_hour()
    {
        // The visible book of SOLUSDT is worth 80 000 000.
        _book.Snapshot([new OrderBookLevel(price: 200.00m, size: 200_000m)], [new OrderBookLevel(price: 250.00m, size: 160_000m)]);

        Sample(count: 60);

        Assert.That(_walls.Threshold, Is.EqualTo(800_000m));
    }

    [Test]
    public void Trades_against_a_wall_fill_it_up_to_what_left_its_level_and_what_left_without_trades_is_cancelled()
    {
        WallAt240();
        _walls.Trade(price: 240.00m, size: 100m, takerIsBuyer: true, _time);
        _walls.Trade(price: 240.00m, size: 200m, takerIsBuyer: true, _time);
        Level(OrderBookSide.Ask, price: 240.00m, size: 3033m);
        Sample();
        Wall filled = OpenAt(240.00m)!;

        Level(OrderBookSide.Ask, price: 240.00m, size: 2000m);
        Sample();
        Wall cancelled = OpenAt(240.00m)!;

        Assert.Multiple(() =>
        {
            Assert.That(filled.Placed, Is.EqualTo(3333m));
            Assert.That(filled.Remaining, Is.EqualTo(3033m));
            Assert.That(filled.Filled, Is.EqualTo(300m));
            Assert.That(filled.Cancelled, Is.Zero);
            Assert.That(filled.Fills, Is.EqualTo(2));
            Assert.That(cancelled.Placed, Is.EqualTo(3333m));
            Assert.That(cancelled.Remaining, Is.EqualTo(2000m));
            Assert.That(cancelled.Filled, Is.EqualTo(300m));
            Assert.That(cancelled.Cancelled, Is.EqualTo(1033m));
        });
    }
}