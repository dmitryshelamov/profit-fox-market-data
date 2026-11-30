using ProfitFox.MarketData.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Unit.Domain.ValueObjects.Instruments;

[TestFixture]
public class TInvestListedShareTests
{
    private const string Uid = "e6123145-9665-43e0-8413-cd61b8aa9b13";

    private const string Venue = "moex_mrng_evng_e_wknd_dlr";

    private static readonly InstrumentRules Rules = new InstrumentRules(tickSize: 0.01m, quantityStep: 10m, minQuantity: 10m);

    [TestCase("", "SBER")]
    [TestCase(" ", "SBER")]
    [TestCase("e6123145-9665-43e0-8413-cd61b8aa9b13", "")]
    [TestCase("e6123145-9665-43e0-8413-cd61b8aa9b13", " ")]
    public void Blank_uid_or_ticker_is_rejected(string uid, string ticker)
    {
        Assert.Throws<ArgumentException>(() => new TInvestListedShare(uid, ticker, Rules));
    }

    [TestCase("Сбер Банк", true, "Сбер Банк", false)]
    [TestCase("Тинькофф", true, "Т-Технологии", true)]
    public void Listings_with_a_different_name_or_short_flag_differ(string name, bool shortEnabled, string otherName, bool otherShortEnabled)
    {
        Assert.That(
            new TInvestListedShare(Uid, "SBER", Rules, name, shortEnabled, Venue),
            Is.Not.EqualTo(new TInvestListedShare(Uid, "SBER", Rules, otherName, otherShortEnabled, Venue)));
    }

    [Test]
    public void A_listing_without_a_name_or_a_venue_is_created()
    {
        var share = new TInvestListedShare(Uid, "SBER", Rules, name: "", shortEnabled: false, venue: "");

        Assert.Multiple(() =>
        {
            Assert.That(share.Name, Is.Empty);
            Assert.That(share.Venue, Is.Empty);
        });
    }

    [Test]
    public void Listings_on_different_venues_differ()
    {
        Assert.That(
            new TInvestListedShare(Uid, "SBER", Rules, "Сбер Банк", shortEnabled: true, Venue),
            Is.Not.EqualTo(new TInvestListedShare(Uid, "SBER", Rules, "Сбер Банк", shortEnabled: true, "MOEX")));
    }

    [Test]
    public void Listings_with_the_same_name_short_flag_and_venue_are_equal()
    {
        Assert.That(
            new TInvestListedShare(Uid, "SBER", Rules, "Сбер Банк", shortEnabled: true, Venue),
            Is.EqualTo(new TInvestListedShare(Uid, "SBER", Rules, "Сбер Банк", shortEnabled: true, Venue)));
    }
}