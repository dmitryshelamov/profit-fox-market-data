using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace ProfitFox.MarketData.Tests.Integration.Http;

/// <summary>
///     Builds the files of the archive of trades of Bybit as <c>public.bybit.com</c> lays them out: a gzipped CSV with a header. A file of
///     linear tells the time in seconds with a fraction and the quantity as <c>size</c>; one of spot tells the time in milliseconds and the
///     quantity as <c>volume</c>. The side is that of the taker, <c>Buy</c> or <c>Sell</c>.
/// </summary>
internal static class BybitTradeArchiveFiles
{
    private const string LinearHeader = "timestamp,symbol,side,size,price,tickDirection,trdMatchID,grossValue,homeNotional,foreignNotional,RPI";

    private const string SpotHeader = "id,timestamp,price,volume,side,rpi";

    /// <summary>
    ///     A file of linear with the trades of <paramref name="symbol" />.
    /// </summary>
    public static byte[] Linear(string symbol, params (DateTimeOffset Time, string Side, decimal Price, decimal Size)[] trades)
    {
        return Gzip(
            [
                LinearHeader,
                .. trades.Select(trade =>
                {
                    string seconds = (trade.Time.ToUnixTimeMilliseconds() / 1000m).ToString(CultureInfo.InvariantCulture);
                    string size = trade.Size.ToString(CultureInfo.InvariantCulture);
                    string price = trade.Price.ToString(CultureInfo.InvariantCulture);
                    string value = (trade.Size * trade.Price).ToString(CultureInfo.InvariantCulture);

                    return $"{seconds},{symbol},{trade.Side},{size},{price},ZeroMinusTick,aa81bc91,{value}e+08,{size},{value},0";
                })
            ]);
    }

    /// <summary>
    ///     A file of spot.
    /// </summary>
    public static byte[] Spot(params (DateTimeOffset Time, string Side, decimal Price, decimal Size)[] trades)
    {
        return Gzip(
            [
                SpotHeader,
                .. trades.Select((trade, id) => string.Create(
                    CultureInfo.InvariantCulture,
                    $"{id + 1},{trade.Time.ToUnixTimeMilliseconds()},{trade.Price},{trade.Size},{trade.Side},0"))
            ]);
    }

    private static byte[] Gzip(string[] lines)
    {
        using var packed = new MemoryStream();

        using (var gzip = new GZipStream(packed, CompressionMode.Compress))
        {
            gzip.Write(Encoding.UTF8.GetBytes(string.Join(separator: '\n', lines) + '\n'));
        }

        return packed.ToArray();
    }
}