using ProfitFox.MarketData.Tests.Integration.Databases;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[TestFixture]
public class CreateTInvestTradingDaysTableMigrationTests
{
    [SetUp]
    public async Task SetUp()
    {
        _database = await ScratchDatabase.CreateAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _database.DisposeAsync();
    }

    // The migration before this one.
    private const long Previous = 202611290001;

    private ScratchDatabase _database = null!;

    [Test]
    public async Task Down_drops_the_table_and_up_creates_it_again()
    {
        _database.MigrateUp();
        bool up = await _database.HasTableAsync("tinvest_trading_days");

        _database.MigrateDown(Previous);
        bool down = await _database.HasTableAsync("tinvest_trading_days");
        _database.MigrateUp();
        bool upAgain = await _database.HasTableAsync("tinvest_trading_days");

        Assert.Multiple(() =>
        {
            Assert.That(up, Is.True);
            Assert.That(down, Is.False);
            Assert.That(upAgain, Is.True);
        });
    }

    [Test]
    public async Task The_table_keeps_the_venue_of_each_day()
    {
        _database.MigrateUp();

        Assert.That(await _database.HasColumnAsync("tinvest_trading_days", "venue"), Is.True);
    }
}