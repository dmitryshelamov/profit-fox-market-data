using ProfitFox.MarketData.Tests.Integration.Databases;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[TestFixture]
public class CreateTradePriceCoverageTableMigrationTests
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
    private const long Previous = 202612140004;

    private ScratchDatabase _database = null!;

    [Test]
    public async Task Down_drops_the_table_and_up_creates_it_again()
    {
        _database.MigrateUp();
        bool up = await _database.HasTableAsync("trade_price_coverage");

        _database.MigrateDown(Previous);
        bool down = await _database.HasTableAsync("trade_price_coverage");
        _database.MigrateUp();
        bool upAgain = await _database.HasTableAsync("trade_price_coverage");

        Assert.Multiple(() =>
        {
            Assert.That(up, Is.True);
            Assert.That(down, Is.False);
            Assert.That(upAgain, Is.True);
        });
    }
}