using Bybit.Net.Clients;
using Bybit.Net.Interfaces.Clients;
using Bybit.Net.Objects.Options;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ProfitFox.MarketData.Application.Ports.Candles;
using ProfitFox.MarketData.Application.Ports.Funding;
using ProfitFox.MarketData.Application.Ports.Instruments;
using ProfitFox.MarketData.Application.Ports.Liquidations;
using ProfitFox.MarketData.Application.Ports.LongShortRatio;
using ProfitFox.MarketData.Application.Ports.OpenInterest;
using ProfitFox.MarketData.Application.Ports.OrderBooks;
using ProfitFox.MarketData.Application.Ports.Tickers;

namespace ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

internal static class BybitRegistrar
{
    // The topics the socket client puts on a connection before it opens another, as profit-fox streams the whole market; Bybit takes
    // about eight times as many by the length of their names.
    private const int StreamTopicsPerConnection = 100;

    /// <summary>
    ///     The key of the client of the sockets of the order books.
    /// </summary>
    public const string OrderBookSockets = "order-books";

    private static readonly Uri TradeArchiveAddress = new Uri("https://public.bybit.com/");

    /// <summary>
    ///     The public API, the public streams and the public archive of trades of Bybit and one gate for the process, which every client
    ///     of its API sends its requests through, each attempt counted in the metrics; an app with a broken BybitApi section stops at
    ///     start, and a section broken later keeps its last valid settings.
    /// </summary>
    public static void Configure(IConfiguration configuration, IServiceCollection services)
    {
        services.AddOptions<BybitApiSettings>()
            .Bind(configuration.GetSection(BybitApiSettings.Section))
            .Validate(bybit => bybit.RequestsPerSecond > 0, "BybitApi:RequestsPerSecond must be above zero.")
            .Validate(bybit => bybit.LimitPauseSeconds > 0, "BybitApi:LimitPauseSeconds must be above zero.")
            .Validate(bybit => bybit.BanPauseMinutes > 0, "BybitApi:BanPauseMinutes must be above zero.")
            .ValidateOnStart();
        LastValidOptionsMonitor<BybitApiSettings>.Register(services);

        services.AddBybit(options => options.Socket.SocketIndividualSubscriptionCombineTarget = StreamTopicsPerConnection);

        // The SDK takes its HTTP client from the factory, so the counter on every client of the factory counts its requests.
        services.AddTransient<BybitRestMetricsHandler>();
        services.ConfigureHttpClientDefaults(http => http.AddHttpMessageHandler<BybitRestMetricsHandler>());
        services.AddSingleton<BybitRequestGate>();
        services.AddScoped<IBybitInstrumentsClient, BybitInstrumentsClient>();
        services.AddScoped<IExchangeCandlesClient, BybitCandlesClient>();
        services.AddScoped<IBybitTickersClient, BybitTickersClient>();
        services.AddScoped<IBybitFundingPaymentsClient, BybitFundingPaymentsClient>();
        services.AddScoped<IBybitOpenInterestClient, BybitOpenInterestClient>();
        services.AddScoped<IBybitLongShortRatioClient, BybitLongShortRatioClient>();
        services.AddSingleton<IBybitCandleStreamClient, BybitCandleStreamClient>();
        services.AddSingleton<IBybitLiquidationStreamClient, BybitLiquidationStreamClient>();
        // The books have connections of their own: the client of the sockets puts a new subscription on a connection with room, which
        // would put the heaviest stream on the connections of the candles.
        services.AddKeyedSingleton<IBybitSocketClient>(
            OrderBookSockets,
            (provider, _) => new BybitSocketClient(
                Options.Create(new BybitSocketOptions { SocketIndividualSubscriptionCombineTarget = StreamTopicsPerConnection }),
                provider.GetRequiredService<ILoggerFactory>()));
        services.AddSingleton<IBybitOrderBookStreamClient, BybitOrderBookStreamClient>();

        // A singleton, so a book of a pair it gave serves every request for five seconds.
        services.AddSingleton<IBybitOrderBookClient, BybitOrderBookClient>();

        // One bandwidth for every read of the archive, whatever client reads.
        services.AddSingleton<BybitArchiveBandwidth>();
        services.AddHttpClient<IBybitTradeArchiveClient, BybitTradeArchiveClient>(http => http.BaseAddress = TradeArchiveAddress);
    }
}