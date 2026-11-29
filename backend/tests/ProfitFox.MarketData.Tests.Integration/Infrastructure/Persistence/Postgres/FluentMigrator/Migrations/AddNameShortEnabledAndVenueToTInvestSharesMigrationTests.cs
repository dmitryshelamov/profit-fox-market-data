using ProfitFox.MarketData.Tests.Integration.Databases;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[TestFixture]
public class AddNameShortEnabledAndVenueToTInvestSharesMigrationTests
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
    private const long Previous = 202611250001;

    private static readonly string[] Columns = ["name", "short_enabled", "venue"];

    private ScratchDatabase _database = null!;

    private async Task<bool[]> HasColumnsAsync()
    {
        return await Task.WhenAll(Columns.Select(column => _database.HasColumnAsync("tinvest_shares", column)));
    }

    [Test]
    public async Task Down_drops_the_columns_and_up_adds_them_again()
    {
        _database.MigrateUp();
        bool[] up = await HasColumnsAsync();

        _database.MigrateDown(Previous);
        bool[] down = await HasColumnsAsync();
        _database.MigrateUp();
        bool[] upAgain = await HasColumnsAsync();

        Assert.Multiple(() =>
        {
            Assert.That(up, Is.All.True);
            Assert.That(down, Is.All.False);
            Assert.That(upAgain, Is.All.True);
        });
    }
}