using ProfitFox.MarketData.Domain.Entities.Instruments;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.Repositories;
using ProfitFox.MarketData.Domain.ValueObjects.Instruments;

namespace ProfitFox.MarketData.Application.Queries.TradingSchedule;

/// <summary>
///     The venue whose schedule is taken for the schedule of every share of the catalog, the one a read saves and a query answers by, and
///     how many listed shares of the catalog are on it and on other venues.
/// </summary>
public sealed record TInvestScheduleVenue(string Name, int SharesOnVenue, int SharesElsewhere)
{
    /// <summary>
    ///     The venue of the <paramref name="setting" /> when it is set, else the one of most listed shares of the T-Invest
    ///     <paramref name="shares" />; a share without a venue does not count. On a tie it is the <paramref name="previous" /> venue, the one
    ///     read last, when it is among them, so one share more or less does not flip the venue back and forth, and else the first by name.
    ///     Null when there is none.
    /// </summary>
    public static TInvestScheduleVenue? Of(IReadOnlyList<Instrument> shares, string? setting, string? previous = null)
    {
        string[] venues =
        [
            .. shares
                .Where(share => share.DelistedAt is null)
                .Select(share => ((TInvestListedShare)share.Listing).Venue)
                .Where(venue => !string.IsNullOrWhiteSpace(venue))
        ];

        string? name = string.IsNullOrWhiteSpace(setting)
            ? venues.GroupBy(venue => venue)
                .OrderByDescending(group => group.Count())
                .ThenByDescending(group => group.Key == previous)
                .ThenBy(group => group.Key, StringComparer.Ordinal)
                .FirstOrDefault()
                ?.Key
            : setting;

        if (name is null)
        {
            return null;
        }

        int onVenue = venues.Count(venue => venue == name);

        return new TInvestScheduleVenue(name, onVenue, venues.Length - onVenue);
    }

    /// <summary>
    ///     The venue <see cref="Of" /> the T-Invest shares of the catalog, the <paramref name="setting" /> and the venue read last.
    /// </summary>
    public static async Task<TInvestScheduleVenue?> SelectAsync(
        IInstrumentRepository instruments,
        ITInvestTradingDayRepository days,
        string? setting,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<Instrument> shares = await instruments.GetByExchangeAsync(Exchange.TInvest, cancellationToken);

        return Of(shares, setting, await days.GetLastReadVenueAsync(cancellationToken));
    }
}