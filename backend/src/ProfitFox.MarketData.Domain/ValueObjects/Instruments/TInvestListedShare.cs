using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.Instruments.Base;

namespace ProfitFox.MarketData.Domain.ValueObjects.Instruments;

/// <summary>
///     A share of the main board TQBR of MOEX as T-Invest lists it: <see cref="Uid" /> identifies it, <see cref="Ticker" /> names it, and
///     the rules step the price by its price increment and the quantity, in shares, by its lot.
/// </summary>
public sealed record TInvestListedShare : ListedInstrument
{
    /// <summary>
    ///     The id of the share in T-Invest; it stays when the ticker changes, and the candles of T-Invest are asked by it.
    /// </summary>
    public string Uid { get; }

    /// <summary>
    ///     The ticker of the share on TQBR: SBER.
    /// </summary>
    public string Ticker { get; }

    public InstrumentRules Rules { get; }

    /// <summary>
    ///     The name of the company as T-Invest gives it: Сбер Банк; empty when T-Invest gives none.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     Whether T-Invest lets the share be sold short.
    /// </summary>
    public bool ShortEnabled { get; }

    /// <summary>
    ///     The venue of T-Invest whose trading schedule the share keeps (<c>moex_mrng_evng_e_wknd_dlr</c>): an opaque id, as
    ///     <see cref="Uid" />; empty when T-Invest gives none.
    /// </summary>
    public string Venue { get; }

    public override Exchange Exchange => Exchange.TInvest;

    /// <exception cref="ArgumentException">The uid or the ticker is blank.</exception>
    public TInvestListedShare(string uid, string ticker, InstrumentRules rules, string name = "", bool shortEnabled = false, string venue = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(uid);
        ArgumentException.ThrowIfNullOrWhiteSpace(ticker);

        Uid = uid;
        Ticker = ticker;
        Rules = rules;
        Name = name;
        ShortEnabled = shortEnabled;
        Venue = venue;
    }
}