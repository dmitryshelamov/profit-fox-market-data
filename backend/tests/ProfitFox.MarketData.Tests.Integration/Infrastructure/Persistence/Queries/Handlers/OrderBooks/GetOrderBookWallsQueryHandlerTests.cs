using MediatR;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using ProfitFox.MarketData.Application.Contracts.OrderBooks;
using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Queries.OrderBooks;
using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.OrderBooks.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.OrderBooks;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.Entities.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.OrderBooks;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Queries.Handlers.OrderBooks;

[TestFixture]
public class GetOrderBookWallsQueryHandlerTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services(services => services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now)));
        _scope = _services.CreateAsyncScope();
        _walls = _scope.ServiceProvider.GetRequiredService<IOrderBookWallRepository>();
        await _scope.ServiceProvider.GetRequiredService<IInstrumentRepository>().SaveAsync([Sol, SolSpot], CancellationToken.None);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset Hour = new DateTimeOffset(year: 2026, month: 12, day: 11, hour: 10, minute: 0, second: 0, TimeSpan.Zero);

    // The moment of the reads: an open wall stood until then.
    private static readonly DateTimeOffset Now = Hour.AddHours(5);

    private static readonly Instrument Sol = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateLinear("SOL"));

    private static readonly Instrument SolSpot = InstrumentGenerator.Generate(BybitListedInstrumentGenerator.GenerateSpot("SOL"));

    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private IOrderBookWallRepository _walls = null!;

    private Task<OrderBookWallsInternal> ReadAsync(Guid instrumentId, WallWindow window)
    {
        return _scope.ServiceProvider.GetRequiredService<ISender>().Send(new GetOrderBookWallsQuery(instrumentId, window), CancellationToken.None);
    }

    private Task SaveAsync(params Wall[] walls)
    {
        return _walls.SaveAsync(walls, Now, CancellationToken.None);
    }

    private static Wall Ended(DateTimeOffset startedAt, DateTimeOffset endedAt, decimal price = 240.00m, decimal placed = 3333m)
    {
        return WallGenerator.Generate(Sol.Id, startedAt, price: price, placed: placed, endedAt: endedAt, end: WallEnd.Filled);
    }

    [Test]
    public async Task A_pair_whose_book_is_not_collected_has_no_walls()
    {
        OrderBookWallsInternal read = await ReadAsync(SolSpot.Id, new WallWindow(Hour, Hour.AddHours(1)));

        Assert.Multiple(() =>
        {
            Assert.That(read.Walls, Is.Empty);
            Assert.That(read.Next, Is.Null);
        });
    }

    [Test]
    public async Task A_wall_open_in_the_window_comes_with_no_end()
    {
        await SaveAsync(WallGenerator.Generate(Sol.Id, Hour.AddMinutes(30)));

        WallInternal wall = (await ReadAsync(Sol.Id, new WallWindow(Hour, Hour.AddHours(1)))).Walls.Single();

        Assert.That(
            wall,
            Is.EqualTo(
                new WallInternal(
                    "ask",
                    Price: 240.00m,
                    Hour.AddMinutes(30),
                    EndedAt: null,
                    End: null,
                    Placed: 3333m,
                    Remaining: 3033m,
                    Filled: 300m,
                    Cancelled: 0m,
                    Fills: 2)));
    }

    [Test]
    public async Task A_wall_wider_than_the_window_comes_with_its_whole_start_and_end_and_one_outside_does_not()
    {
        await SaveAsync(
            Ended(Hour.AddHours(-1), Hour.AddHours(3)),
            Ended(Hour.AddHours(-2), Hour.AddMinutes(-1), price: 241m),
            Ended(Hour.AddHours(1), Hour.AddHours(2), price: 242m));

        WallInternal wall = (await ReadAsync(Sol.Id, new WallWindow(Hour, Hour.AddHours(1)))).Walls.Single();

        Assert.Multiple(() =>
        {
            Assert.That(wall.StartedAt, Is.EqualTo(Hour.AddHours(-1)));
            Assert.That(wall.EndedAt, Is.EqualTo(Hour.AddHours(3)));
            Assert.That(wall.End, Is.EqualTo("filled"));
        });
    }

    [Test]
    public async Task A_window_of_1500_walls_gives_the_1000_latest_and_a_cursor_to_the_other_500()
    {
        await SaveAsync([.. Enumerable.Range(start: 0, count: 1500).Select(wall => Ended(Hour.AddSeconds(wall), Hour.AddSeconds(wall + 600)))]);

        OrderBookWallsInternal first = await ReadAsync(Sol.Id, new WallWindow(Hour, Hour.AddHours(2)));
        OrderBookWallsInternal rest = await ReadAsync(Sol.Id, new WallWindow(Hour, Hour.AddHours(2), after: WallCursor.Parse(first.Next!)));

        Assert.Multiple(() =>
        {
            Assert.That(first.Walls, Has.Count.EqualTo(1000));
            Assert.That(first.Walls[0].StartedAt, Is.EqualTo(Hour.AddSeconds(1499)));
            Assert.That(rest.Walls, Has.Count.EqualTo(500));
            Assert.That(rest.Next, Is.Null);
            Assert.That(
                first.Walls.Concat(rest.Walls).Select(wall => wall.StartedAt),
                Is.EqualTo(Enumerable.Range(start: 0, count: 1500).Reverse().Select(wall => Hour.AddSeconds(wall))));
        });
    }

    [Test]
    public async Task A_window_of_1500_walls_of_one_start_gives_them_in_two_answers_with_no_gap_and_no_repeat()
    {
        await SaveAsync([.. Enumerable.Range(start: 0, count: 1500).Select(wall => Ended(Hour, Hour.AddMinutes(10), price: 200m + wall * 0.01m))]);

        OrderBookWallsInternal first = await ReadAsync(Sol.Id, new WallWindow(Hour, Hour.AddHours(1)));
        OrderBookWallsInternal rest = await ReadAsync(Sol.Id, new WallWindow(Hour, Hour.AddHours(1), after: WallCursor.Parse(first.Next!)));

        Assert.Multiple(() =>
        {
            Assert.That(first.Walls, Has.Count.EqualTo(1000));
            Assert.That(rest.Walls, Has.Count.EqualTo(500));
            Assert.That(rest.Next, Is.Null);
            Assert.That(
                first.Walls.Concat(rest.Walls).Select(wall => wall.Price),
                Is.EquivalentTo(Enumerable.Range(start: 0, count: 1500).Select(wall => 200m + wall * 0.01m)));
        });
    }

    [Test]
    public async Task A_wall_open_since_a_month_before_the_window_comes_in_it()
    {
        await SaveAsync(WallGenerator.Generate(Sol.Id, Hour.AddDays(-30)));

        WallInternal wall = (await ReadAsync(Sol.Id, new WallWindow(Hour, Hour.AddHours(1)))).Walls.Single();

        Assert.That(wall.StartedAt, Is.EqualTo(Hour.AddDays(-30)));
    }

    [Test]
    public void An_instrument_the_catalog_does_not_have_is_not_found()
    {
        Assert.ThrowsAsync<InstrumentNotFoundException>(() => ReadAsync(Guid.NewGuid(), new WallWindow(Hour, Hour.AddHours(1))));
    }

    [Test]
    public async Task Only_the_walls_that_stood_as_long_as_asked_come_an_open_one_counted_up_to_now()
    {
        await SaveAsync(
            Ended(Hour, Hour.AddMinutes(6)),
            Ended(Hour.AddMinutes(1), Hour.AddHours(3), price: 241m),
            WallGenerator.Generate(Sol.Id, Hour.AddMinutes(2), price: 242m));

        OrderBookWallsInternal read = await ReadAsync(Sol.Id, new WallWindow(Hour, Hour.AddHours(1), minSeconds: 3600));

        Assert.That(read.Walls.Select(wall => wall.Price), Is.EqualTo(new[] { 242m, 241m }));
    }

    [Test]
    public async Task Only_the_walls_worth_as_much_as_asked_come()
    {
        // Placed times price: 2500 * 240 is 600 000, 10 000 * 240 is 2 400 000.
        await SaveAsync(Ended(Hour, Hour.AddMinutes(6), placed: 2500m), Ended(Hour.AddMinutes(1), Hour.AddMinutes(9), placed: 10_000m));

        OrderBookWallsInternal read = await ReadAsync(Sol.Id, new WallWindow(Hour, Hour.AddHours(1), minTurnover: 1_000_000m));

        Assert.That(read.Walls.Select(wall => wall.Placed), Is.EqualTo(new[] { 10_000m }));
    }
}