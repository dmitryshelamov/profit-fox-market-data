using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;

using ProfitFox.MarketData.Application.Exceptions;
using ProfitFox.MarketData.Application.Ports.Candles;
using ProfitFox.MarketData.Domain.Entities.Instruments.Enums;
using ProfitFox.MarketData.Domain.ValueObjects.Candles;
using ProfitFox.MarketData.Domain.ValueObjects.Instruments;
using ProfitFox.MarketData.Infrastructure.Exchanges.Retry;

namespace ProfitFox.MarketData.Infrastructure.Exchanges.Bybit;

/// <summary>
///     Reads the daily archives of trades from <c>public.bybit.com</c>: a gzipped CSV a day of an instrument. A file is read as it comes,
///     summed by minute or told trade by trade; nothing of it is kept on disk. A file told trade by trade is read through the bandwidth of
///     the archive, when the app has one, and given up when no byte of it comes for a minute.
/// </summary>
internal sealed class BybitTradeArchiveClient(
    HttpClient http,
    ExchangeRetryExecutor retry,
    BybitArchiveBandwidth? bandwidth = null,
    TimeProvider? time = null) : IBybitTradeArchiveClient
{
    // A time of the archive below this is in seconds (linear), above it in milliseconds (spot).
    private const decimal FirstMillisecondTime = 100_000_000_000m;

    // The archive answers 403 to a request that names no client, which HttpClient does not do by itself.
    private static readonly ProductInfoHeaderValue Client = new ProductInfoHeaderValue("market-data", "1.0");

    public Task<IReadOnlyDictionary<DateTimeOffset, TradedVolume>?> GetTradesAsync(
        BybitListedInstrument listing,
        DateOnly day,
        CancellationToken cancellationToken)
    {
        return retry.ExecuteAsync(token => SumAsync(listing, day, token), cancellationToken);
    }

    // Read once: a failure on the way would tell the trades read before it twice if the file were read again.
    public async Task<long?> ReadTradesAsync(
        BybitListedInstrument listing,
        DateOnly day,
        Action<BybitArchiveTrade> traded,
        CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage? response = await GetAsync(listing, day, cancellationToken);

            if (response is null)
            {
                return null;
            }

            await using var body = new HeldArchiveStream(await response.Content.ReadAsStreamAsync(cancellationToken), bandwidth, time ?? TimeProvider.System);
            await using var unpacked = new GZipStream(body, CompressionMode.Decompress);
            using var reader = new StreamReader(unpacked);

            var columns = Columns.Of(await reader.ReadLineAsync(cancellationToken) ?? "", listing, day);

            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                if (line.Length > 0)
                {
                    traded(
                        new BybitArchiveTrade(
                            DateTimeOffset.FromUnixTimeMilliseconds(Milliseconds(line, columns)),
                            decimal.Parse(Field(line, columns.Price), NumberStyles.Float, CultureInfo.InvariantCulture),
                            decimal.Parse(Field(line, columns.Quantity), NumberStyles.Float, CultureInfo.InvariantCulture),
                            Bought(line, columns)));
                }
            }

            return body.Bytes;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException)
        {
            throw new TransientExchangeException($"The archive of trades of {listing.Symbol} of {day:O} cannot be read from Bybit.", exception);
        }
        catch (Exception exception) when (exception is FormatException or OverflowException)
        {
            throw new ExchangeAnswerUnusableException($"The archive of trades of {listing.Symbol} of {day:O} has a line that cannot be read.", exception);
        }
    }

    // The trades of the file summed by the minute they were made in; null when Bybit has no such file. A file that cannot be had or
    // breaks on the way is a transient failure: it is read again from the start. A file laid out in a way not known is not: reading it
    // again would not help.
    private async Task<IReadOnlyDictionary<DateTimeOffset, TradedVolume>?> SumAsync(
        BybitListedInstrument listing,
        DateOnly day,
        CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage? response = await GetAsync(listing, day, cancellationToken);

            if (response is null)
            {
                return null;
            }

            await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var unpacked = new GZipStream(body, CompressionMode.Decompress);
            using var reader = new StreamReader(unpacked);

            var columns = Columns.Of(await reader.ReadLineAsync(cancellationToken) ?? "", listing, day);
            var minutes = new Dictionary<DateTimeOffset, TradedVolume>();

            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                if (line.Length > 0)
                {
                    Count(line, columns, minutes);
                }
            }

            return minutes;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException)
        {
            throw new TransientExchangeException($"The archive of trades of {listing.Symbol} of {day:O} cannot be read from Bybit.", exception);
        }
    }

    // The answer of the archive, its body not read yet; null when Bybit has no such file. Any other failure is transient.
    private async Task<HttpResponseMessage?> GetAsync(BybitListedInstrument listing, DateOnly day, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Address(listing, day));
        request.Headers.UserAgent.Add(Client);

        HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            response.Dispose();

            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            response.Dispose();

            throw new TransientExchangeException($"Bybit answered {(int)response.StatusCode} for the archive of trades of {listing.Symbol} of {day:O}.");
        }

        return response;
    }

    // Linear and spot lay their files out apart: trading/BTCUSDT/BTCUSDT2026-11-13.csv.gz and spot/BTCUSDT/BTCUSDT_2026-11-13.csv.gz.
    private static string Address(BybitListedInstrument listing, DateOnly day)
    {
        return listing.Category switch
        {
            BybitCategory.Linear => $"trading/{listing.Symbol}/{listing.Symbol}{day:yyyy-MM-dd}.csv.gz",
            BybitCategory.Spot => $"spot/{listing.Symbol}/{listing.Symbol}_{day:yyyy-MM-dd}.csv.gz",
            _ => throw new NotSupportedException($"Bybit has no archive of trades of {listing.Category} instruments.")
        };
    }

    private static void Count(string line, Columns columns, Dictionary<DateTimeOffset, TradedVolume> minutes)
    {
        DateTimeOffset minute = MinuteRange.StartOfMinute(DateTimeOffset.FromUnixTimeMilliseconds(Milliseconds(line, columns)));
        var quantity = decimal.Parse(Field(line, columns.Quantity), NumberStyles.Float, CultureInfo.InvariantCulture);

        minutes[minute] = minutes.GetValueOrDefault(minute, TradedVolume.None).Add(quantity, Bought(line, columns));
    }

    // The time of a trade in milliseconds: linear tells seconds with a fraction, spot milliseconds.
    private static long Milliseconds(string line, Columns columns)
    {
        var time = decimal.Parse(Field(line, columns.Time), NumberStyles.Float, CultureInfo.InvariantCulture);

        return time < FirstMillisecondTime ? (long)(time * 1000m) : (long)time;
    }

    // The side is that of the taker: a buy is a trade the buyer started.
    private static bool Bought(string line, Columns columns)
    {
        return Field(line, columns.Side).Equals("buy", StringComparison.OrdinalIgnoreCase);
    }

    private static ReadOnlySpan<char> Field(ReadOnlySpan<char> line, int index)
    {
        for (var skipped = 0; skipped < index; skipped++)
        {
            int comma = line.IndexOf(',');

            if (comma < 0)
            {
                throw new FormatException("A line of an archive of trades of Bybit is shorter than its header.");
            }

            line = line[(comma + 1)..];
        }

        int end = line.IndexOf(',');

        return end < 0 ? line : line[..end];
    }

    // Where the time, the side, the price and the quantity of a trade are in a line: linear names the quantity size, spot names it
    // volume.
    private sealed record Columns(int Time, int Side, int Price, int Quantity)
    {
        public static Columns Of(string header, BybitListedInstrument listing, DateOnly day)
        {
            string[] names = header.Split(',');
            int time = Array.IndexOf(names, "timestamp");
            int side = Array.IndexOf(names, "side");
            int price = Array.IndexOf(names, "price");
            int quantity = Math.Max(Array.IndexOf(names, "size"), Array.IndexOf(names, "volume"));

            if (time < 0 || side < 0 || price < 0 || quantity < 0)
            {
                throw new FormatException($"The archive of trades of {listing.Symbol} of {day:O} has an unknown header: {header}");
            }

            return new Columns(time, side, price, quantity);
        }
    }
}