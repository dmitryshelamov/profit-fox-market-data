using ProfitFox.MarketData.Application.Exceptions;

namespace ProfitFox.MarketData.Application.Ports.TradingSchedule;

/// <summary>
///     The trading schedule of a venue of T-Invest, as T-Invest tells it now.
/// </summary>
public interface ITInvestTradingScheduleClient
{
    /// <summary>
    ///     The days of the trading of <paramref name="venue" /> (a venue as T-Invest names it, <c>moex_mrng_evng_e_wknd_dlr</c>) that T-Invest
    ///     tells in <c>[from, to]</c>, each with its main session or none.
    /// </summary>
    /// <exception cref="NotSupportedException">The app has no token of T-Invest; no call goes.</exception>
    /// <exception cref="ExchangeRefusedException">T-Invest refused the request, with its code.</exception>
    /// <exception cref="ExchangeTokenRejectedException">T-Invest does not accept the token.</exception>
    /// <exception cref="ExchangePausedException">T-Invest limited the requests.</exception>
    /// <exception cref="TransientExchangeException">T-Invest is unavailable for now.</exception>
    /// <exception cref="ExchangeAnswerUnusableException">
    ///     The answer cannot be the schedule: no day of the venue, a day without a date or with a broken main session, two answers about one day, a failure no
    ///     retry mends.
    /// </exception>
    Task<TInvestTradingSchedule> ReadAsync(string venue, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}