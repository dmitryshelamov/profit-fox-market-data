using ProfitFox.MarketData.Application.Contracts.Instruments.Base;

namespace ProfitFox.MarketData.Application.Contracts.Instruments;

/// <summary>
///     A share of T-Invest as the API shows it: <see cref="Name" /> is the name of the company as T-Invest gives it, and
///     <see cref="ShortEnabled" /> tells whether T-Invest lets it be sold short. The venue of the share is not shown: nothing reads it.
/// </summary>
public sealed record TInvestListedShareInternal(
    string Uid,
    string Ticker,
    InstrumentRulesInternal Rules,
    string Name = "",
    bool ShortEnabled = false) : ListedInstrumentInternal;