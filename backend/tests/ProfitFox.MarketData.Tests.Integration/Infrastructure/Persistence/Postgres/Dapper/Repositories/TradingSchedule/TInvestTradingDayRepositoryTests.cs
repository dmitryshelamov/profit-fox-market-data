using Microsoft.Extensions.DependencyInjection;

using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.TradingSchedule;
using ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.TradingSchedule;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Postgres.Dapper.Repositories.TradingSchedule;

[TestFixture]
public class TInvestTradingDayRepositoryTests
{
    [SetUp]
    public async Task SetUp()
    {
        await IntegrationEnvironment.ResetDatabase();
        _services = IntegrationEnvironment.Services();
        _repository = _services.GetRequiredService<ITInvestTradingDayRepository>();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _services.DisposeAsync();
    }

    private static readonly DateTimeOffset ReadAt = new DateTimeOffset(year: 2026, month: 11, day: 30, hour: 12, minute: 0, second: 0, TimeSpan.Zero);

    private static readonly DateOnly Friday = new DateOnly(year: 2026, month: 11, day: 27);

    private static readonly DateOnly Monday = new DateOnly(year: 2026, month: 11, day: 30);

    private static readonly DateOnly Thursday = new DateOnly(year: 2026, month: 12, day: 3);

    private static readonly DateOnly Saturday = new DateOnly(year: 2026, month: 12, day: 5);

    private ServiceProvider _services = null!;
    private ITInvestTradingDayRepository _repository = null!;

    [Test]
    public async Task A_day_the_next_read_does_not_tell_stays_as_it_was()
    {
        TInvestTradingDay friday = TInvestTradingDayGenerator.Generate(Friday);
        await _repository.SaveAsync([friday], ReadAt.AddDays(-3), CancellationToken.None);

        await _repository.SaveAsync([TInvestTradingDayGenerator.Generate(Monday), TInvestTradingDayGenerator.Generate(Thursday)], ReadAt, CancellationToken.None);
        IReadOnlyList<TInvestTradingDay> stored = await _repository.GetAsync(Friday, Friday, CancellationToken.None);

        Assert.That(stored, Is.EqualTo(new[] { friday }));
    }

    [Test]
    public async Task A_new_answer_about_a_day_replaces_the_stored_one()
    {
        await _repository.SaveAsync([TInvestTradingDayGenerator.Generate(Thursday, end: new TimeOnly(hour: 15, minute: 55))], ReadAt, CancellationToken.None);

        await _repository.SaveAsync([TInvestTradingDayGenerator.Generate(Thursday, end: new TimeOnly(hour: 15, minute: 40))], ReadAt.AddHours(1), CancellationToken.None);
        IReadOnlyList<TInvestTradingDay> stored = await _repository.GetAsync(Thursday, Thursday, CancellationToken.None);

        Assert.That(
            stored.Single().MainSession?.End,
            Is.EqualTo(new DateTimeOffset(Thursday, new TimeOnly(hour: 15, minute: 40), TimeSpan.Zero)));
    }

    [Test]
    public async Task Only_the_days_of_the_period_come_back_by_their_date()
    {
        TInvestTradingDay monday = TInvestTradingDayGenerator.Generate(Monday);
        TInvestTradingDay thursday = TInvestTradingDayGenerator.Generate(Thursday);
        TInvestTradingDay saturday = TInvestTradingDayGenerator.GenerateWithoutSession(Saturday);
        await _repository.SaveAsync([saturday, thursday, monday, TInvestTradingDayGenerator.Generate(Friday)], ReadAt, CancellationToken.None);

        IReadOnlyList<TInvestTradingDay> stored = await _repository.GetAsync(Monday, Saturday, CancellationToken.None);

        Assert.That(stored, Is.EqualTo(new[] { monday, thursday, saturday }));
    }
}