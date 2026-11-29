using ProfitFox.MarketData.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Tests.Shared.Generators.Domain.ValueObjects.Instruments;

/// <summary>
///     Shares of TQBR as T-Invest lists them: SBER of Сбер Банк with a lot of 10, a price step of a kopeck, short selling allowed and the
///     venue <c>moex_mrng_evng_e_wknd_dlr</c>, and a new uid unless the test gives one.
/// </summary>
public static class TInvestListedShareGenerator
{
    public static TInvestListedShare Generate(
        string ticker = "SBER",
        decimal tickSize = 0.01m,
        string? uid = null,
        string name = "Сбер Банк",
        bool shortEnabled = true,
        string venue = "moex_mrng_evng_e_wknd_dlr")
    {
        return new TInvestListedShare(
            uid ?? Guid.NewGuid().ToString(),
            ticker,
            new InstrumentRules(tickSize, quantityStep: 10m, minQuantity: 10m),
            name,
            shortEnabled,
            venue);
    }
}