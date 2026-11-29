using Npgsql;

using ProfitFox.MarketData.Tests.Integration.Databases;

namespace ProfitFox.MarketData.Tests.Integration.Infrastructure.Persistence.Postgres.FluentMigrator.Migrations;

[TestFixture]
public class AddVenueToTInvestTradingDaysMigrationTests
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

    // The migration before this one, which created the table without the venue.
    private const long Previous = 202611290002;

    private ScratchDatabase _database = null!;

    // A day stored as the version before stored it: without a venue.
    private Task StoreWithoutVenueAsync(string date, string readAt)
    {
        return _database.ExecuteAsync($"INSERT INTO tinvest_trading_days (date, read_at) VALUES ('{date}', '{readAt}')");
    }

    private Task StoreAsync(string venue, string date, string readAt)
    {
        return _database.ExecuteAsync($"INSERT INTO tinvest_trading_days (venue, date, read_at) VALUES ('{venue}', '{date}', '{readAt}')");
    }

    [Test]
    public async Task Down_keeps_the_day_read_last_of_each_date_and_drops_the_venue()
    {
        _database.MigrateUp();
        await StoreAsync("moex_mrng_evng_e_wknd_dlr", "2026-11-30", "2026-11-30T12:00:00Z");
        await StoreAsync("MOEX", "2026-11-30", "2026-11-30T13:00:00Z");
        await StoreAsync("moex_mrng_evng_e_wknd_dlr", "2026-12-01", "2026-11-30T12:00:00Z");

        _database.MigrateDown(Previous);
        bool venue = await _database.HasColumnAsync("tinvest_trading_days", "venue");
        string[] kept = await _database.ReadAsync("SELECT date::text || ' ' || to_char(read_at AT TIME ZONE 'UTC', 'HH24:MI') FROM tinvest_trading_days ORDER BY date");
        _database.MigrateUp();
        bool venueAgain = await _database.HasColumnAsync("tinvest_trading_days", "venue");

        Assert.Multiple(() =>
        {
            Assert.That(venue, Is.False);
            Assert.That(kept, Is.EqualTo(new[] { "2026-11-30 13:00", "2026-12-01 12:00" }));
            Assert.That(venueAgain, Is.True);
        });
    }

    [Test]
    public async Task Up_gives_the_stored_days_the_venue_of_the_shares_and_keeps_a_date_of_two_venues_apart()
    {
        _database.MigrateUp(Previous);
        await StoreWithoutVenueAsync("2026-11-30", "2026-11-30T12:00:00Z");

        _database.MigrateUp();
        await StoreAsync("MOEX", "2026-11-30", "2026-11-30T13:00:00Z");
        string[] venues = await _database.ReadAsync("SELECT venue FROM tinvest_trading_days ORDER BY venue");

        Assert.That(venues, Is.EqualTo(new[] { "MOEX", "moex_mrng_evng_e_wknd_dlr" }));
    }

    [Test]
    public async Task Up_goes_over_a_table_that_already_keeps_the_venue_in_its_key()
    {
        // A stand that ran the second edit of the migration before this one, which made the venue part of the key in place.
        _database.MigrateUp(Previous);
        await _database.ExecuteAsync(
            """
            ALTER TABLE tinvest_trading_days ADD COLUMN venue text NOT NULL;
            ALTER TABLE tinvest_trading_days DROP CONSTRAINT tinvest_trading_days_pk;
            ALTER TABLE tinvest_trading_days ADD CONSTRAINT tinvest_trading_days_pk PRIMARY KEY (venue, date);
            """);
        await StoreAsync("MOEX", "2026-11-30", "2026-11-30T12:00:00Z");
        await StoreAsync("moex_mrng_evng_e_wknd_dlr", "2026-11-30", "2026-11-30T13:00:00Z");

        _database.MigrateUp();
        string[] venues = await _database.ReadAsync("SELECT venue FROM tinvest_trading_days ORDER BY venue");
        string[] key = await _database.ReadAsync(
            """
            SELECT column_name FROM information_schema.key_column_usage
            WHERE constraint_name = 'tinvest_trading_days_pk' ORDER BY ordinal_position
            """);

        Assert.Multiple(() =>
        {
            Assert.That(venues, Is.EqualTo(new[] { "MOEX", "moex_mrng_evng_e_wknd_dlr" }));
            Assert.That(key, Is.EqualTo(new[] { "venue", "date" }));
        });
    }

    [Test]
    public void Up_leaves_the_venue_without_a_default()
    {
        _database.MigrateUp();

        Assert.ThrowsAsync<PostgresException>(() => _database.ExecuteAsync("INSERT INTO tinvest_trading_days (date, read_at) VALUES ('2026-11-30', now())"));
    }
}